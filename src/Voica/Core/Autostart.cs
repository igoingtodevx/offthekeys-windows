using System;
using Microsoft.Win32;

namespace Voica;

/// <summary>"Start with Windows": a value under the user's Run key (no admin rights needed).</summary>
public static class Autostart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "Offthekeys";

    /// <summary>The Run value for an exe path: quoted, so a path with spaces starts the right program.</summary>
    public static string CommandLine(string exePath) => $"\"{exePath}\"";

    /// <summary>True when the Run value points at this very exe.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            var exe = Environment.ProcessPath;
            return exe is not null && key?.GetValue(ValueName) is string value
                && string.Equals(value, CommandLine(exe), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    /// <summary>Adds or removes the Run value for this exe.</summary>
    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && Environment.ProcessPath is { } exe) key.SetValue(ValueName, CommandLine(exe));
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
