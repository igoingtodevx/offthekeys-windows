using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Voica;

/// <summary>
/// Global hotkey via a low-level keyboard hook (spec §4). Detects hold/release for PTT and press
/// edges for Toggle. Supports both a bare dedicated key and a modifier combination
/// (see <see cref="HotkeyBinding"/>):
/// <list type="bullet">
/// <item>Bare key → the key is fully <b>swallowed</b> (dedicated to dictation).</item>
/// <item>Combo → only the main key is swallowed, and only while the required modifiers are held,
/// so the modifiers keep working normally and system shortcuts aren't broken.</item>
/// </list>
/// Must be created and disposed on a thread with a message loop (the WPF UI thread); its callbacks
/// fire there, so handlers can touch the UI.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    /// <summary>PTT: hotkey pressed.</summary>
    public event Action? Started;
    /// <summary>PTT: hotkey released.</summary>
    public event Action? Stopped;
    /// <summary>Toggle: one press flips recording on/off.</summary>
    public event Action? Toggled;
    /// <summary>Hybrid: the press was a tap or part of a shortcut — throw the capture away.</summary>
    public event Action? Cancelled;
    /// <summary>Hybrid: double tap — record hands-free until the next tap.</summary>
    public event Action? HandsFreeStarted;

    public DictationMode Mode { get; set; } = DictationMode.Hybrid;

    private readonly HybridTrigger _trigger = new();
    private readonly HotkeyRouter _router = new();

    /// <summary>Forget the hold/double-tap state (a dictation was started or stopped another way).</summary>
    public void ResetTrigger() => _trigger.Reset();

    /// <summary>The dictation did not start on this press (busy, no key, no microphone).</summary>
    public void StartRefused() => _trigger.StartRefused();
    public HotkeyBinding Binding { get; set; } = HotkeyBinding.Default;

    /// <summary>
    /// Toggle mode only (spec §4): require two presses within <see cref="DoubleTapWindow"/> to
    /// START recording, so a stray single press can't begin a dictation. Stopping is always a
    /// single press. Ignored in PTT mode.
    /// </summary>
    public bool DoubleTapToStart { get; set; } = true;

    /// <summary>Maximum gap between the two presses of a double tap (spec §4).</summary>
    public static readonly TimeSpan DoubleTapWindow = TimeSpan.FromMilliseconds(350);

    /// <summary>Set by the owner so the hook knows whether a press should start or stop.</summary>
    public Func<bool>? IsIdle { get; set; }

    private DateTime _lastToggleTap = DateTime.MinValue;

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const uint LLKHF_INJECTED = 0x10;   // KBDLLHOOKSTRUCT.flags: event came from SendInput

    private readonly LowLevelKeyboardProc _proc;   // kept alive to prevent GC of the callback
    private IntPtr _hook = IntPtr.Zero;
    private System.Windows.Threading.Dispatcher? _dispatcher;

    private bool _isDown;         // logical: recording (PTT) / toggle armed


    public HotkeyManager()
    {
        _proc = HookCallback;
    }

    public void Start()
    {
        if (_hook != IntPtr.Zero) return;
        _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module.ModuleName), 0);
        if (_hook == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to install keyboard hook (error {Marshal.GetLastWin32Error()}).");
    }

    public void Stop()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _isDown = false;
        _trigger.Reset();
        _router.Reset();
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vk = Marshal.ReadInt32(lParam);                    // KBDLLHOOKSTRUCT.vkCode
            uint flags = (uint)Marshal.ReadInt32(lParam, 8);       // KBDLLHOOKSTRUCT.flags

            // Ignore injected input (our own Ctrl+V and masked releases): it must neither be routed nor be able
            // to trigger or satisfy the hotkey.
            if ((flags & LLKHF_INJECTED) != 0)
                return CallNextHookEx(_hook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
            if (!down && !up) return CallNextHookEx(_hook, nCode, wParam, lParam);

            _router.Binding = Binding;
            var route = _router.OnKey(vk, down);

            switch (route.Signal)
            {
                case KeySignal.Press:
                    if (Mode == DictationMode.Hybrid) HandleHybrid(down: true, up: false);
                    else HandlePress(down: true, up: false);
                    break;
                case KeySignal.Release:
                    if (Mode == DictationMode.Hybrid) HandleHybrid(down: false, up: true);
                    else HandlePress(down: false, up: true);
                    break;
                case KeySignal.Other:
                    if (Mode == DictationMode.Hybrid) Dispatch(_trigger.OtherKeyDown());
                    break;
                case KeySignal.PromoteHandsFree:
                    if (Mode == DictationMode.Hybrid) Dispatch(_trigger.PromoteHandsFree());
                    break;
            }

            if (route.MaskRelease)
            {
                // Win/Alt released after the hotkey: Windows would read a lone tap (Start menu / menu bar).
                // The real release is swallowed and re-sent behind an unassigned key, as AutoHotkey does.
                AutoInsert.SendMaskedRelease(vk);
                return 1;
            }
            if (route.Swallow) return 1;
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void HandlePress(bool down, bool up)
    {
        if (down && ForegroundState.ExclusiveFullscreen && !_isDown) return;   // the key belongs to the game
        // Dispatch asynchronously: subscriber work (e.g. opening the mic) must not run inside the
        // low-level hook callback — a callback slower than the system's LowLevelHooksTimeout
        // (~300 ms) gets the hook silently removed, and it stalls keyboard input system-wide.
        if (down && !_isDown)
        {
            _isDown = true;
            if (Mode == DictationMode.Ptt)
            {
                if (Started is { } started) _dispatcher?.BeginInvoke(started);
            }
            else if (ShouldFireToggle())
            {
                if (Toggled is { } toggled) _dispatcher?.BeginInvoke(toggled);
            }
        }
        else if (up && _isDown)
        {
            _isDown = false;
            if (Mode == DictationMode.Ptt && Stopped is { } stopped)
                _dispatcher?.BeginInvoke(stopped);
        }
    }

    private void HandleHybrid(bool down, bool up)
    {
        var now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (down && ForegroundState.ExclusiveFullscreen) return;   // the key belongs to the game
        if (down) Dispatch(_trigger.KeyDown(now));
        else if (up) Dispatch(_trigger.KeyUp(now));
    }

    /// <summary>Hands a trigger decision to the UI thread (never run subscriber work inside the hook).</summary>
    private void Dispatch(TriggerAction action)
    {
        Action? handler = action switch
        {
            TriggerAction.BeginCapture => Started,
            TriggerAction.BeginHandsFree => HandsFreeStarted,
            TriggerAction.Finish => Stopped,
            TriggerAction.Cancel => Cancelled,
            _ => null,
        };
        if (handler is not null) _dispatcher?.BeginInvoke(handler);
    }

    /// <summary>
    /// Decides whether this Toggle press acts now (spec §4). Starting needs a double tap when the
    /// option is on; stopping — and everything else — stays a single press.
    /// </summary>
    private bool ShouldFireToggle()
    {
        bool idle = IsIdle?.Invoke() ?? true;
        if (!DoubleTapToStart || !idle)
        {
            _lastToggleTap = DateTime.MinValue;
            return true;
        }

        var now = DateTime.UtcNow;
        bool isSecondTap = now - _lastToggleTap <= DoubleTapWindow;
        _lastToggleTap = isSecondTap ? DateTime.MinValue : now;   // consume the pair
        return isSecondTap;
    }

    public void Dispose() => Stop();

    // --- Win32 ---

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
