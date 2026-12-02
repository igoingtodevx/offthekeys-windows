using System;
using System.IO;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Voica;

public static partial class UploadAudio
{
    /// <summary>
    /// Re-encodes a WAV as AAC in an .m4a next to it (Windows Media Foundation, built into Windows 10) and returns
    /// its path. The AAC encoder only takes 44.1/48 kHz, so the audio is resampled first; 96 kbit/s keeps
    /// about 35 minutes under the limit. Throws <see cref="GroqException"/> with a readable message when Media
    /// Foundation is missing (Windows "N" editions without the Media Feature Pack).
    /// </summary>
    public static string ToAac(string wavPath)
    {
        var outPath = Path.ChangeExtension(wavPath, ".m4a");
        try
        {
            MediaFoundationApi.Startup();
            using var reader = new WaveFileReader(wavPath);
            using var resampled = new MediaFoundationResampler(reader, new WaveFormat(44100, 16, 1)) { ResamplerQuality = 60 };
            MediaFoundationEncoder.EncodeToAac(resampled, outPath, 96000);
            return outPath;
        }
        catch (Exception ex) when (ex is not GroqException)
        {
            Log.Error("AAC encoding failed", ex);
            try { if (File.Exists(outPath)) File.Delete(outPath); } catch { /* best effort */ }
            throw new GroqException(S.ErrRecordingTooLong);
        }
    }
}
