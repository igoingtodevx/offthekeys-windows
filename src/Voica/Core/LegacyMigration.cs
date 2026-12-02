using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Voica;

/// <summary>
/// 1.2.0 renamed Dictate Desktop to Offthekeys. On the first start of the renamed app everything of the old name
/// moves over, so nobody loses their key or settings and nothing of the old app is left behind: the running old
/// app is stopped (it would hold the data files and a second keyboard hook), its data folder is moved, and its
/// autostart entry is replaced by one for this exe. Runs before anything else touches the data folder.
/// </summary>
public static class LegacyMigration
{
    public const string OldProcessName = "DictateDesktop";
    public const string OldAutostartValue = "DictateDesktop";

    public static string OldDataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DictateDesktop");

    /// <summary>What happened, for the log once it exists (the log lives in the data folder being moved).</summary>
    public static string? Report { get; private set; }

    public static void Run()
    {
        bool stopped = StopOldApp();
        bool moved = MoveDataDir(OldDataDir, Paths.DataDir);
        bool autostart = MoveAutostart();
        if (stopped || moved || autostart)
            Report = $"rename: old app stopped={stopped}, data moved={moved}, autostart moved={autostart}";
    }

    private static bool StopOldApp()
    {
        bool any = false;
        foreach (var p in Process.GetProcessesByName(OldProcessName))
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                p.Kill();
                p.WaitForExit(3000);
                any = true;
            }
            catch { /* best effort */ }
            finally { p.Dispose(); }
        }
        return any;
    }

    /// <summary>
    /// Moves <paramref name="oldDir"/> to <paramref name="newDir"/>. If both exist (an earlier move failed half-way),
    /// files missing in the new folder are moved over, the rest of the old folder is deleted — nothing of a
    /// dictation may stay behind under the old name. True when the old folder existed.
    /// </summary>
    public static bool MoveDataDir(string oldDir, string newDir)
    {
        if (!Directory.Exists(oldDir)) return false;
        try
        {
            if (!Directory.Exists(newDir))
            {
                Directory.Move(oldDir, newDir);
                return true;
            }
            foreach (var file in Directory.EnumerateFiles(oldDir, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(newDir, Path.GetRelativePath(oldDir, file));
                if (File.Exists(target)) { File.Delete(file); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(file, target);
            }
            Directory.Delete(oldDir, recursive: true);
        }
        catch { /* retried at the next start */ }
        return true;
    }

    private static bool MoveAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Autostart.RunKey, writable: true);
            if (key?.GetValue(OldAutostartValue) is null) return false;
            key.DeleteValue(OldAutostartValue, throwOnMissingValue: false);
            Autostart.Set(true);
            return true;
        }
        catch { return false; }
    }
}
