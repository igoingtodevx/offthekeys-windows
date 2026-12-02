namespace Voica;

/// <summary>
/// Groq accepts at most 25 MB per file. A 16 kHz mono WAV reaches that after about 13 minutes of speech
/// (after the pause trimming), so bigger recordings are sent as AAC instead (see UploadAudio.Aac.cs).
/// </summary>
public static partial class UploadAudio
{
    /// <summary>Upload limit with a margin under Groq's 25 MB.</summary>
    public const long MaxUploadBytes = 24L * 1024 * 1024;

    /// <summary>True when a file of this size has to be compressed before it goes to Groq.</summary>
    public static bool NeedsCompression(long bytes) => bytes > MaxUploadBytes;
}
