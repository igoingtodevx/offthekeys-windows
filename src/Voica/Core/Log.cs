using System;
using System.IO;

namespace Voica;

/// <summary>
/// Minimal append-only diagnostic log at %APPDATA%\Offthekeys\voica.log: errors only (see Verbose), capped,
/// never any dictated text. No telemetry, local only
/// (spec §12). Best-effort: logging never throws into the caller.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private const long MaxBytes = 256 * 1024;

    public static string FilePath => Path.Combine(Paths.DataDir, "voica.log");

    /// <summary>
    /// Routine events (recording started, N chars delivered…) are written only when OFFTHEKEYS_DEBUG_LOG=1 is set:
    /// by default the log holds errors only, so it is no record of when and how much someone dictated.
    /// </summary>
    public static readonly bool Verbose = Environment.GetEnvironmentVariable("OFFTHEKEYS_DEBUG_LOG") == "1";

    public static void Info(string message) { if (Verbose) Write("INFO", message); }

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name} (0x{ex.HResult:X8})");

    private static void Write(string level, string message)
    {
        try
        {
            Paths.EnsureCreated();
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                // Capped: the log is for the last problem, not a diary of when you dictated.
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes) File.Delete(FilePath);
                File.AppendAllText(FilePath, line);
            }
        }
        catch
        {
            // Never let logging break the app.
        }
    }
}
