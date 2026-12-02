namespace Voica;

/// <summary>
/// What the window in front currently allows, refreshed every 1.5 s on the UI thread (see ForegroundWatcher) and
/// read by the keyboard hook without any work inside the hook.
/// </summary>
public static class ForegroundState
{
    /// <summary>The front window runs as administrator: Windows hides its keys from our hook and blocks pasting.</summary>
    public static volatile bool Elevated;

    /// <summary>A game runs in exclusive fullscreen: Right Ctrl belongs to the game, not to dictation.</summary>
    public static volatile bool ExclusiveFullscreen;

    /// <summary>
    /// SHQueryUserNotificationState values: only QUNS_RUNNING_D3D_FULL_SCREEN (3) blocks the hotkey. QUNS_BUSY (2,
    /// e.g. a terminal or browser in F11 fullscreen) must not — dictating into a fullscreen terminal is the point.
    /// </summary>
    public static bool BlocksHotkey(int notificationState) => notificationState == 3;
}
