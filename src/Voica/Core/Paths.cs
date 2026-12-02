using System;
using System.IO;

namespace Voica;

/// <summary>
/// Application data locations, kept outside the executable so they survive updates
/// (spec §7, §9): %APPDATA%\Offthekeys\ with history.sqlite, audio\, credentials.dat.
/// </summary>
public static class Paths
{
    /// <summary>%APPDATA%\Offthekeys</summary>
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Offthekeys");

    /// <summary>%APPDATA%\Offthekeys\audio</summary>
    public static string AudioDir { get; } = Path.Combine(DataDir, "audio");

    /// <summary>%APPDATA%\Offthekeys\history.sqlite</summary>
    public static string DatabaseFile { get; } = Path.Combine(DataDir, "history.sqlite");

    /// <summary>%APPDATA%\Offthekeys\credentials.dat (DPAPI-protected Groq key).</summary>
    public static string CredentialsFile { get; } = Path.Combine(DataDir, "credentials.dat");

    /// <summary>%APPDATA%\Offthekeys\settings.json</summary>
    public static string SettingsFile { get; } = Path.Combine(DataDir, "settings.json");

    /// <summary>Creates the data directories if missing. Safe to call repeatedly.</summary>
    public static void EnsureCreated()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(AudioDir);
    }
}
