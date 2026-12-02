// Portions adapted from Dictate Keyboard 6.4.0, Copyright (C) 2026 DevEmperor (Dictate).
// Dictate-derived portions are licensed under Apache-2.0; original Voica portions remain MIT.
// Modified for Offthekeys (C# port); see LICENSES/Apache-2.0.txt and NOTICE.
using System;
using System.IO;
using System.Reflection;

namespace Voica;

/// <summary>The Silero model ships inside the exe and is unpacked next to the settings on first use.</summary>
public static partial class SpeechGate
{
    /// <summary>Size of Dictate 6.4.0's <c>silero_vad.onnx</c> (Dictate checks the same number).</summary>
    public const long ModelBytes = 643_854;

    private const string ResourceName = "Voica.Resources.silero_vad.onnx";

    /// <summary>%APPDATA%\Offthekeys\silero_vad.onnx, written from the embedded copy if missing or wrong.</summary>
    public static string ModelPath()
    {
        var path = Path.Combine(Paths.DataDir, "silero_vad.onnx");
        var info = new FileInfo(path);
        if (info.Exists && info.Length == ModelBytes) return path;
        Paths.EnsureCreated();
        using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"embedded resource {ResourceName} missing");
        var tmp = path + ".tmp";
        using (var target = File.Create(tmp)) source.CopyTo(target);
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    /// <summary>The app's entry point: the embedded model, fail-open.</summary>
    public static SpeechAnalysis? Analyze(float[] samples16k)
    {
        try { return Analyze(samples16k, ModelPath()); }
        catch (Exception) { return null; }
    }
}
