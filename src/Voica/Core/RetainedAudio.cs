using System.IO;

namespace Voica;

/// <summary>
/// The last dictation that could not be transcribed (network down, Groq limit, error) is kept as one file, so it
/// can be sent again from the tray menu instead of being spoken again — Dictate keeps failed audio the same way.
/// Only the latest one is kept.
/// </summary>
public static class RetainedAudio
{
    public const string FileName = "last-failed.wav";

    /// <summary>Moves the recording into <paramref name="dir"/> as the kept one; null when there was no file.</summary>
    public static string? Keep(string recordingPath, string dir)
    {
        if (!File.Exists(recordingPath)) return null;
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, FileName);
        File.Move(recordingPath, target, overwrite: true);
        return target;
    }

    /// <summary>The kept recording, or null.</summary>
    public static string? Find(string dir)
    {
        var path = Path.Combine(dir, FileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Hands the kept recording over to <paramref name="destination"/> for a new attempt; null when none.</summary>
    public static string? Take(string dir, string destination)
    {
        var path = Find(dir);
        if (path is null) return null;
        File.Move(path, destination, overwrite: true);
        return destination;
    }
}
