using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Voica.UI;

/// <summary>
/// Refreshes <see cref="ForegroundState"/> every 1.5 s (UI thread, outside the keyboard hook) and reports when the
/// front window starts or stops running as administrator, so the bubble can say that the hotkey does not work there.
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1500) };

    /// <summary>Raised with the new "front window is elevated" value whenever it changes.</summary>
    public event Action<bool>? ElevatedChanged;

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    public ForegroundWatcher()
    {
        _timer.Tick += (_, _) => Refresh();
    }

    public void Start()
    {
        Refresh();
        _timer.Start();
    }

    private void Refresh()
    {
        bool elevated = AutoInsert.ForegroundIsElevated();
        bool fullscreen = SHQueryUserNotificationState(out int state) == 0 && ForegroundState.BlocksHotkey(state);
        ForegroundState.ExclusiveFullscreen = fullscreen;
        if (elevated != ForegroundState.Elevated)
        {
            ForegroundState.Elevated = elevated;
            ElevatedChanged?.Invoke(elevated);
        }
    }

    public void Dispose() => _timer.Stop();
}
