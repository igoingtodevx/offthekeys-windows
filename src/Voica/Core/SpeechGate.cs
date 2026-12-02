// Portions adapted from Dictate Keyboard 6.4.0, Copyright (C) 2026 DevEmperor (Dictate).
// Dictate-derived portions are licensed under Apache-2.0; original Voica portions remain MIT.
// Modified for Offthekeys (C# port); see LICENSES/Apache-2.0.txt and NOTICE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SherpaOnnx;

namespace Voica;

/// <summary>What the silence gate decided for one recording.</summary>
/// <param name="NoSpeech">Nothing was said: send nothing.</param>
/// <param name="TrimmedPath">A shorter copy to upload instead of the recording, or null to upload it as is.</param>
/// <param name="Note">One line for the log.</param>
public sealed record UploadPlan(bool NoSpeech, string? TrimmedPath, string Note);

/// <summary>One VAD pass over a recording: the samples and where speech is (sample ranges, end exclusive).</summary>
public sealed record SpeechAnalysis(float[] Samples, int SampleRate, IReadOnlyList<(int Start, int EndExclusive)> Segments)
{
    public bool HasSpeech => Segments.Count > 0;
}

/// <summary>
/// Dictate 6.4.0's silence gate (<c>SpeechGate.kt</c>, Apache-2.0, see NOTICE), on the same library and model:
/// Silero VAD through sherpa-onnx 1.13.3 with Dictate's parameters. A recording without speech is not sent
/// (no "ghost text" from Whisper), and pauses longer than 2 s are cut down to 400 ms before upload. Both fail
/// open: if the VAD cannot run, the recording goes out untouched.
/// </summary>
public static partial class SpeechGate
{
    /// <summary>A pause longer than this is collapsed (Dictate <c>TRIM_MAX_SILENCE_MS</c>).</summary>
    public const int MaxSilenceMs = 2000;
    /// <summary>What a collapsed pause keeps, split before and after (Dictate <c>TRIM_KEEP_SILENCE_MS</c>).</summary>
    public const int KeepSilenceMs = 400;
    /// <summary>Trimming less than this is not worth a second file (Dictate <c>MIN_TRIM_MS</c>).</summary>
    public const int MinTrimMs = 500;
    private const int Window = 512;

    private static readonly object Gate = new();
    private static VoiceActivityDetector? _vad;
    private static string? _vadModel;

    /// <summary>Runs Silero over 16 kHz mono samples. Null when the VAD cannot run (fail-open).</summary>
    public static SpeechAnalysis? Analyze(float[] samples16k, string modelPath)
    {
        if (samples16k.Length == 0) return new SpeechAnalysis(samples16k, 16000, Array.Empty<(int, int)>());
        lock (Gate)
        {
            try
            {
                var vad = Detector(modelPath);
                vad.Reset();
                var segments = new List<(int Start, int EndExclusive)>();
                var window = new float[Window];
                for (int i = 0; i < samples16k.Length; i += Window)
                {
                    int n = Math.Min(Window, samples16k.Length - i);
                    float[] chunk = n == Window ? window : new float[n];
                    Array.Copy(samples16k, i, chunk, 0, n);
                    vad.AcceptWaveform(chunk);
                    Drain(vad, segments);
                }
                vad.Flush();
                Drain(vad, segments);
                return new SpeechAnalysis(samples16k, 16000, segments);
            }
            catch (Exception)
            {
                _vad?.Dispose();
                _vad = null;
                return null;
            }
        }
    }

    private static void Drain(VoiceActivityDetector vad, List<(int Start, int EndExclusive)> segments)
    {
        while (!vad.IsEmpty())
        {
            var seg = vad.Front();
            int len = seg.Samples.Length;
            if (len > 0 && seg.Start >= 0) segments.Add((seg.Start, seg.Start + len));
            vad.Pop();
        }
    }

    private static VoiceActivityDetector Detector(string modelPath)
    {
        if (_vad is not null && _vadModel == modelPath) return _vad;
        _vad?.Dispose();
        var config = new VadModelConfig();
        config.SileroVad.Model = modelPath;
        config.SileroVad.Threshold = 0.5f;
        config.SileroVad.MinSilenceDuration = 0.25f;
        config.SileroVad.MinSpeechDuration = 0.25f;
        config.SileroVad.WindowSize = Window;
        config.SileroVad.MaxSpeechDuration = 20f;
        config.SampleRate = 16000;
        config.NumThreads = 2;
        _vad = new VoiceActivityDetector(config, 30);
        _vadModel = modelPath;
        return _vad;
    }

    /// <summary>
    /// The whole step before an upload, meant to run off the UI thread: read the recording, run the VAD, drop
    /// a silent one (when <paramref name="skipSilent"/>), write a trimmed copy next to it (when
    /// <paramref name="trimGaps"/> and there is something to cut). Never throws: anything that goes wrong means
    /// "upload the recording as it is" (Dictate fails open the same way).
    /// </summary>
    public static UploadPlan PrepareUpload(string wavPath, bool skipSilent, bool trimGaps, Func<float[], SpeechAnalysis?> analyze)
    {
        if (!skipSilent && !trimGaps) return new UploadPlan(false, null, "speech gate off");
        try
        {
            var samples = WavPcm.ReadMono16k(wavPath);
            var analysis = analyze(samples);
            if (analysis is null) return new UploadPlan(false, null, "speech gate unavailable — sending as recorded");
            if (!analysis.HasSpeech)
                return skipSilent
                    ? new UploadPlan(true, null, "speech gate: no speech — nothing sent")
                    : new UploadPlan(false, null, "speech gate: no speech, gate off — sending as recorded");
            if (!trimGaps || TrimPlan(analysis.Segments, samples.Length, WavPcm.SampleRate) is not { } plan)
                return new UploadPlan(false, null, "speech gate: speech, nothing to trim");

            var trimmed = Path.ChangeExtension(wavPath, ".trim.wav");
            WavPcm.WriteRanges(samples, WavPcm.SampleRate, plan, trimmed);
            int keptMs = (int)(plan.Sum(r => (long)(r.End - r.Start)) * 1000 / WavPcm.SampleRate);
            return new UploadPlan(false, trimmed, $"speech gate: pauses trimmed ({samples.Length * 1000L / WavPcm.SampleRate} ms → {keptMs} ms)");
        }
        catch (Exception ex)
        {
            return new UploadPlan(false, null, $"speech gate failed ({ex.Message}) — sending as recorded");
        }
    }

    /// <summary>
    /// Which sample ranges to keep, exactly as Dictate's <c>writeTrimmedWav</c>: speech always in full, a pause
    /// up to <paramref name="maxSilenceMs"/> kept whole, a longer one reduced to half of
    /// <paramref name="keepSilenceMs"/> after the speech before it and half before the speech after it. Null
    /// when there is no speech or less than <see cref="MinTrimMs"/> would be removed.
    /// </summary>
    public static IReadOnlyList<(int Start, int End)>? TrimPlan(IReadOnlyList<(int Start, int EndExclusive)> segments,
        int total, int sampleRate, int maxSilenceMs = MaxSilenceMs, int keepSilenceMs = KeepSilenceMs)
    {
        if (segments.Count == 0 || total == 0 || sampleRate <= 0) return null;
        int maxSilence = (int)((long)maxSilenceMs * sampleRate / 1000);
        int pad = (int)((long)keepSilenceMs * sampleRate / 1000) / 2;
        var kept = new List<(int Start, int End)>();
        void Keep(int s, int e)
        {
            s = Math.Clamp(s, 0, total);
            e = Math.Clamp(e, 0, total);
            if (e > s) kept.Add((s, e));
        }

        int cursor = 0;
        foreach (var (segStart, segEnd) in segments)
        {
            if (segStart - cursor > maxSilence)
            {
                Keep(cursor, cursor + pad);
                Keep(segStart - pad, segStart);
            }
            else
            {
                Keep(cursor, segStart);
            }
            Keep(segStart, segEnd);
            cursor = Math.Max(cursor, segEnd);
        }
        if (total - cursor > maxSilence) Keep(cursor, cursor + pad); else Keep(cursor, total);

        long keptCount = 0;
        foreach (var (s, e) in kept) keptCount += e - s;
        if (total - keptCount < (long)MinTrimMs * sampleRate / 1000) return null;
        return kept;
    }
}
