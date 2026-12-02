using System;
using System.IO;
using System.Linq;

namespace Voica;

/// <summary>Offthekeys checks that need the Windows app types; they run only inside <c>--test-all</c>.</summary>
public static partial class SelfTestDictate
{
    public static void RunApp(Action<string, bool> check)
    {
        check("languages: auto first + de", GroqClient.Languages[0] == "auto" && GroqClient.Languages.Contains("de")
            && GroqClient.Languages.Length == 97);

        // --- Groq request exactly like Dictate 6.4.0 (model, json, language only if fixed, prompt only if any, no temperature) ---
        var f = GroqClient.TranscriptionFields(null, "auto", "");
        check("groq fields: defaults like dictate", f.Count == 2 && f[0].Key == "model" && f[0].Value == "whisper-large-v3-turbo"
            && f[1].Key == "response_format" && f[1].Value == "json");
        var g = GroqClient.TranscriptionFields("whisper-large-v3", "de", "Groq");
        check("groq fields: language + prompt", g.Any(p => p.Key == "model" && p.Value == "whisper-large-v3")
            && g.Any(p => p.Key == "language" && p.Value == "de")
            && g.Any(p => p.Key == "prompt" && p.Value == "Hallo. Vielen Dank. Groq"));
        check("groq fields: auto with words sends prompt, no language", GroqClient.TranscriptionFields(null, "auto", "Groq")
            is var h && h.Any(p => p.Key == "prompt" && p.Value == "Groq") && !h.Any(p => p.Key == "language"));
        check("groq fields: no temperature", !g.Any(p => p.Key == "temperature") && !f.Any(p => p.Key == "temperature"));
        check("groq: 429 maps to rate-limit text", GroqClient.MapErrorForTest(429, "{}", "whisper-large-v3-turbo") == S.GroqRateLimit);
        check("groq: error body is not exposed",
            !GroqClient.MapErrorForTest(400, "private dictated text", "whisper-large-v3-turbo").Contains("private dictated text"));
        check("groq: retry policy", GroqClient.ShouldRetryTranscription(isNetworkError: true, status: null)
            && GroqClient.ShouldRetryTranscription(false, 503) && !GroqClient.ShouldRetryTranscription(false, 429)
            && !GroqClient.ShouldRetryTranscription(false, 401) && !GroqClient.ShouldRetryTranscription(false, 400));
        check("groq: exception carries status", new GroqException("x", status: 503).Status == 503
            && new GroqException("y", isNetworkError: true).Status is null);

        // --- AI smoothing: German prompt, also without a vocabulary, off by default ---
        var sp = GroqClient.SmoothPromptText("äh also hallo", null);
        check("smooth: works without vocabulary", sp.Contains("TRANSKRIPT:\näh also hallo") && !sp.Contains("Begriffe")
            && sp.StartsWith("Du bereinigst ein diktiertes Transkript."));
        check("smooth: vocabulary listed", GroqClient.SmoothPromptText("x", "Groq, Reaper").Contains("Schreibe diese Begriffe genau so: Groq, Reaper"));

        check("upload: content type", GroqClient.ContentTypeFor("a.wav") == "audio/wav" && GroqClient.ContentTypeFor("a.m4a") == "audio/mp4"
            && GroqClient.ContentTypeFor(@"C:\x\b.trim.WAV") == "audio/wav");

        var fixture = Path.Combine(AppContext.BaseDirectory, "fixtures", "speech-de.wav");
        var copy = Path.Combine(Path.GetTempPath(), $"dictate-aac-{Guid.NewGuid():N}.wav");
        string? aac = null;
        try
        {
            File.Copy(fixture, copy);
            aac = UploadAudio.ToAac(copy);
            check("upload: aac smaller than wav", File.Exists(aac) && new FileInfo(aac).Length > 1000
                && new FileInfo(aac).Length < new FileInfo(copy).Length);
        }
        catch (Exception ex) { Console.WriteLine($"      aac: {ex.Message}"); check("upload: aac smaller than wav", false); }
        finally { try { File.Delete(copy); if (aac is not null) File.Delete(aac); } catch { } }

        // --- German UI, name ---
        check("loc: german or english", Loc.T("en", "de") == (Loc.IsGerman ? "de" : "en"));
        check("loc: no cyrillic left", !typeof(S).GetProperties().Select(p => p.GetValue(null) as string ?? "")
            .Any(text => text.Any(ch => ch >= '\u0400' && ch <= '\u04FF')));
        check("app name", S.AppName == "Offthekeys" && S.Tray == "Offthekeys");

        // --- Autostart and the update check through the download page ---
        check("autostart: quoted path", Autostart.CommandLine(@"C:\Tools\Offthekeys.exe") == "\"C:\\Tools\\Offthekeys.exe\""
            && Autostart.ValueName == "Offthekeys" && Autostart.RunKey == @"Software\Microsoft\Windows\CurrentVersion\Run");
        check("update json: parse", Updater.ParseVersionJson("{\"version\":\"1.0.1\",\"url\":\"https://sejerlaenner.tech/\"}")
            is ("1.0.1", "https://sejerlaenner.tech/")
            && Updater.ParseVersionJson("{}") is null && Updater.ParseVersionJson("kaputt") is null
            && Updater.ParseVersionJson("{\"version\":\"1.0.1\"}") is null);
        check("update URL: HTTPS on expected host only",
            Updater.IsTrustedDownloadUrl("https://sejerlaenner.tech/tools/offthekeys")
            && !Updater.IsTrustedDownloadUrl("http://sejerlaenner.tech/")
            && !Updater.IsTrustedDownloadUrl("file:///C:/test.exe")
            && !Updater.IsTrustedDownloadUrl("https://sejerlaenner.tech.example.org/")
            && !Updater.IsTrustedDownloadUrl("https://someone@sejerlaenner.tech/"));
        check("update json: endpoint on the portfolio", Updater.VersionEndpoint.Host == "sejerlaenner.tech"
            && Updater.VersionEndpoint.AbsolutePath == "/offthekeys/version.json");

        // --- ONNX Runtime telemetry (ETW, official Windows builds, on by default) must be off ---
        check("ort telemetry disabled", OrtTelemetry.DisableProcessWide());
        check("vad model extracted", new FileInfo(SpeechGate.ModelPath()).Length == SpeechGate.ModelBytes);
    }
}
