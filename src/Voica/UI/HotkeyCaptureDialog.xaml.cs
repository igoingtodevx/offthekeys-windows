using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace Voica.UI;

/// <summary>
/// Captures a custom hotkey through its own low-level keyboard hook, so keys Windows keeps for itself (Win+Space
/// switches the input language) still arrive, and Ctrl+Win can be captured by pressing and releasing it. While the
/// dialog is open every key goes to it and nowhere else — the dictation hotkey and Windows do not react. The
/// decisions live in <see cref="HotkeyCapture"/>.
/// </summary>
public partial class HotkeyCaptureDialog : Window
{
    /// <summary>The captured binding (valid only when <see cref="Window.DialogResult"/> is true).</summary>
    public HotkeyBinding? Result { get; private set; }

    private readonly HotkeyCapture _capture = new();
    private readonly LowLevelKeyboardProc _proc;   // kept alive while hooked
    private IntPtr _hook = IntPtr.Zero;
    private readonly System.Collections.Generic.HashSet<int> _down = new();   // close only once every key is up again

    public HotkeyCaptureDialog()
    {
        InitializeComponent();
        _proc = HookCallback;
        Loaded += (_, _) => Install();
        Closed += (_, _) => Uninstall();
    }

    private void Install()
    {
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module.ModuleName), 0);
        if (_hook == IntPtr.Zero) Log.Error($"capture hook failed (error {Marshal.GetLastWin32Error()})");
    }

    private void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0) return CallNextHookEx(_hook, nCode, wParam, lParam);
        uint flags = (uint)Marshal.ReadInt32(lParam, 8);
        if ((flags & LLKHF_INJECTED) != 0) return CallNextHookEx(_hook, nCode, wParam, lParam);

        int vk = Marshal.ReadInt32(lParam);
        int msg = wParam.ToInt32();
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = msg is WM_KEYUP or WM_SYSKEYUP;
        if (!down && !up) return CallNextHookEx(_hook, nCode, wParam, lParam);

        if (down) _down.Add(vk); else _down.Remove(vk);   // a set: auto-repeat must not count twice
        var step = _capture.OnKey(vk, down);
        int stillDown = _down.Count;
        // Never do window work inside the hook: hand the step to the UI thread.
        Dispatcher.BeginInvoke(new Action(() => Apply(step, stillDown)));
        return 1;   // the key belongs to the dialog — no Start menu, no language switch, no dictation
    }

    private void Apply(CaptureStep step, int keysDown)
    {
        if (step.Cancel)
        {
            Finish(false);
            return;
        }
        if (step.Preview.Length > 0) PreviewText.Text = step.Preview;
        HintText.Text = step.Hint switch
        {
            CaptureHint.NeedMainKey => S.CaptureHintMainKey,
            CaptureHint.NeedModifier => S.CaptureHintNeedModifier,
            CaptureHint.NeedSecondKey => S.CaptureHintNeedSecondKey,
            _ => HintText.Text,
        };
        if (step.Result is not null) Result = step.Result;
        // Commit once everything is released: closing earlier would let the remaining key-ups reach Windows
        // (a lone Win release opens the Start menu).
        if (Result is not null && keysDown == 0) Finish(true);
    }

    private void Finish(bool ok)
    {
        if (!IsLoaded) return;
        Uninstall();
        DialogResult = ok;
        Close();
    }

    // --- Win32 ---

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const uint LLKHF_INJECTED = 0x10;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);
}
