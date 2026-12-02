using System;
using System.IO;

namespace Voica;

/// <summary>
/// Audio retention (spec §8): on launch, delete audio files older than N days and clear their
/// <c>audio_filename</c> (the text stays). N = <see cref="Prefs.RetentionDays"/>; 0 means keep forever.
/// </summary>
public static class Retention
{
    public static void RunOnLaunch()
    {
        try
        {
            if (Prefs.WipePending)
            {
                // Settings migrated to maximum privacy: what older versions stored goes, once.
                Store.Shared.DeleteAll();
                var kept = RetainedAudio.Find(Paths.DataDir);
                if (kept is not null) File.Delete(kept);
                // The old log held the time and length of every dictation since install.
                try { if (File.Exists(Log.FilePath)) File.Delete(Log.FilePath); } catch { /* best effort */ }
                Prefs.WipePending = false;
                Log.Info("privacy: stored dictations, recordings and log of the older version deleted");
            }

            int orphans = Store.Shared.DeleteOrphanAudio();
            if (orphans > 0) Log.Info($"privacy: {orphans} leftover recording file(s) of unfinished dictations deleted");

            // The one failed recording kept for "send again" does not stay longer than a day.
            var failed = RetainedAudio.Find(Paths.DataDir);
            if (failed is not null && File.GetLastWriteTimeUtc(failed) < DateTime.UtcNow.AddDays(-1))
            {
                File.Delete(failed);
                Log.Info("privacy: failed recording older than a day deleted");
            }

            int days = Prefs.RetentionDays;
            if (days <= 0) return;   // 0 = keep audio forever

            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            int affected = Store.Shared.PurgeAudioOlderThan(cutoff);
            if (affected > 0)
                Log.Info($"retention: cleared audio for {affected} record(s) older than {days} day(s)");
        }
        catch (Exception ex)
        {
            Log.Error("retention cleanup failed", ex);
        }
    }
}
