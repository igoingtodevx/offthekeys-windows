using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Voica.UI;

/// <summary>Interactive Windows CI probe. No dictation controller, API key, audio or preference writes.</summary>
internal static class BubbleInteractionTest
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    private static uint Down => GetSystemMetrics(23) == 0 ? 2u : 8u;
    private static uint Up => GetSystemMetrics(23) == 0 ? 4u : 16u;
    private static void Mouse(uint flag) => mouse_event(flag, 0, 0, 0, UIntPtr.Zero);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static int RunTarget()
    {
        var app = new Application();
        var input = new TextBox { Text = "Focus must stay here" };
        var window = new Window { Title = "Offthekeys isolated test target", Width = 400, Height = 180, Content = input };
        window.Loaded += (_, _) => input.Focus();
        return app.Run(window);
    }

    internal static int Run()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int exit = 1;
        app.Startup += async (_, _) =>
        {
            Process? target = null;
            OverlayWindow? overlay = null;
            try
            {
                target = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--bubble-test-target") { UseShellExecute = false });
                Require(target != null, "Could not start target");
                IntPtr hwnd = IntPtr.Zero;
                for (int i = 0; i < 50 && hwnd == IntPtr.Zero; i++)
                {
                    await Task.Delay(100);
                    target!.Refresh();
                    hwnd = target.MainWindowHandle;
                }
                Require(hwnd != IntPtr.Zero, "No target HWND");
                SetForegroundWindow(hwnd);
                await Task.Delay(250);
                Require(GetForegroundWindow() == hwnd, "Interactive foreground unavailable on this runner");

                foreach (var style in BubbleStyles.All)
                {
                    overlay = new OverlayWindow(() => 0) { BubbleMode = true };
                    overlay.ApplyStyle(style, Colors.DeepSkyBlue);
                    int clicks = 0, moves = 0;
                    (int X, int Y) saved = default;
                    overlay.Clicked += () => clicks++;
                    overlay.BubbleMoved += (x, y) => { moves++; saved = (x, y); };
                    overlay.ShowIdle();
                    await Task.Delay(200);
                    var area = ScreenPlacement.WorkAreaAt(0, 0);
                    Require(ScreenPlacement.WindowRectPx(overlay, out _, out _, out int w, out int h), "Missing bubble bounds");
                    int x = area.Left + area.Width / 4, y = area.Top + area.Height / 3;
                    ScreenPlacement.MoveTo(overlay, x, y);
                    await Task.Delay(150);
                    Require(SetCursorPos(x + w / 2, y + h / 2), "Cannot position cursor");
                    await Task.Delay(100);
                    Mouse(Down);
                    await Task.Delay(100);
                    Mouse(Up);
                    await Task.Delay(200);
                    Require(clicks == 1 && moves == 0, $"{style}: click not delivered exactly once");
                    Require(GetForegroundWindow() == hwnd, $"{style}: click stole focus");

                    // Move beyond the initial window before the next timer tick.
                    Mouse(Down);
                    await Task.Delay(100);
                    int dx = Math.Min(w + 40, area.Width / 3), dy = 70;
                    Require(SetCursorPos(x + w / 2 + dx, y + h / 2 + dy), "Cannot move cursor");
                    await Task.Delay(250);
                    Mouse(Up);
                    await Task.Delay(200);
                    Require(clicks == 1 && moves == 1, $"{style}: drag triggered click or was lost");
                    Require(saved == (x + dx, y + dy), $"{style}: wrong saved position {saved}");
                    Require(overlay.IsVisible && GetForegroundWindow() == hwnd, $"{style}: drag hid bubble or stole focus");
                    Require(!ScreenPlacement.OwnWindowInForegroundExcept(overlay), $"{style}: foreground misclassified");
                    Require(ScreenPlacement.WindowRectPx(overlay, out int actualX, out int actualY, out _, out _) &&
                        actualX == saved.X && actualY == saved.Y, $"{style}: actual and saved positions differ");

                    // Cancel an interrupted press; releasing must not start recording.
                    Mouse(Down);
                    await Task.Delay(100);
                    overlay.HideOverlay();
                    Mouse(Up);
                    await Task.Delay(150);
                    Require(clicks == 1 && moves == 1, $"{style}: hidden press triggered action");
                    overlay.ShowIdle();
                    await Task.Delay(100);
                    Require(overlay.IsVisible && GetForegroundWindow() == hwnd, $"{style}: failed to reappear");
                    overlay.Close();
                    overlay = null;
                    Console.WriteLine($"PASS {style}: click, drag, position, foreground, interrupted press");
                }
                exit = 0;
            }
            catch (Exception ex) { Console.WriteLine($"FAIL bubble interaction: {ex}"); }
            finally
            {
                Mouse(Up);
                overlay?.Close();
                if (target is not null)
                {
                    if (!target.HasExited) { target.CloseMainWindow(); if (!target.WaitForExit(2000)) target.Kill(); }
                    target.Dispose();
                }
                app.Shutdown(exit);
            }
        };
        return app.Run();
    }
}
