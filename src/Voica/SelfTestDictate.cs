using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Voica;

/// <summary>
/// Checks for the Offthekeys additions. <see cref="RunPure"/> holds platform-neutral logic and also runs
/// under Linux via tests/LogicTests; <see cref="RunApp"/> needs the Windows app types and runs only inside
/// <c>--test-all</c> (see SelfTestDictate.App.cs).
/// </summary>
public static partial class SelfTestDictate
{
    /// <param name="vadModelPath">silero_vad.onnx on disk (the host knows where it lives).</param>
    /// <param name="fixturesDir">Folder with silence-2s.wav, noise-3s.wav and speech-de.wav.</param>
    public static void RunPure(Action<string, bool> check, string vadModelPath, string fixturesDir)
    {
        Prompts(check);
        Trim(check);
        Vad(check, vadModelPath, fixturesDir);
        Trigger(check);
        Router(check);
        Capture(check);
        Bubble(check);
        Styles(check);
        Delivery(check);
        Upload(check);
        Retained(check);
        check("fullscreen: only exclusive D3D fullscreen blocks the hotkey", ForegroundState.BlocksHotkey(3)
            && !ForegroundState.BlocksHotkey(2) && !ForegroundState.BlocksHotkey(4) && !ForegroundState.BlocksHotkey(5)
            && !ForegroundState.BlocksHotkey(1));
    }

    // --- A failed dictation is kept so it can be sent again instead of spoken again ---
    private static void Retained(Action<string, bool> check)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"dictate-retained-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            check("retained: nothing kept at first", RetainedAudio.Find(dir) is null);
            var rec = Path.Combine(dir, "rec-1.wav");
            File.WriteAllText(rec, "one");
            var kept = RetainedAudio.Keep(rec, dir);
            check("retained: kept and moved", !File.Exists(rec) && kept == RetainedAudio.Find(dir) && File.ReadAllText(kept!) == "one");
            var rec2 = Path.Combine(dir, "rec-2.wav");
            File.WriteAllText(rec2, "two");
            RetainedAudio.Keep(rec2, dir);
            check("retained: only the latest is kept", File.ReadAllText(RetainedAudio.Find(dir)!) == "two"
                && Directory.GetFiles(dir).Length == 1);
            var taken = RetainedAudio.Take(dir, Path.Combine(dir, "resend.wav"));
            check("retained: take hands it over", taken is not null && File.Exists(taken) && RetainedAudio.Find(dir) is null);
            check("retained: missing source is not an error", RetainedAudio.Keep(Path.Combine(dir, "gone.wav"), dir) is null);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    // --- Groq takes at most 25 MB per file; bigger recordings go out as AAC ---
    private static void Upload(Action<string, bool> check)
    {
        check("upload: threshold", !UploadAudio.NeedsCompression(24L * 1024 * 1024) && UploadAudio.NeedsCompression(24L * 1024 * 1024 + 1)
            && UploadAudio.MaxUploadBytes == 24L * 1024 * 1024);
    }

    // --- Bubble styles: six looks to pick from, animation math that follows the voice ---
    private static void Styles(Action<string, bool> check)
    {
        check("styles: six, round-trip", BubbleStyles.All.Count == 6
            && BubbleStyles.All.All(st => BubbleStyles.Parse(BubbleStyles.ToStorage(st)) == st));
        check("styles: unknown falls back to orb", BubbleStyles.Parse("nope") == BubbleStyle.Orb && BubbleStyles.Parse(null) == BubbleStyle.Orb);
        check("styles: speech defaults to Dictate blue", BubbleStyles.DefaultAccent(BubbleStyle.Speech) == "#30B7E6"
            && BubbleStyles.DefaultAccent(BubbleStyle.Orb) == "#4FB3FF");
        check("styles: accent parse", BubbleStyles.ParseAccent("#FF8A3D", BubbleStyle.Orb) == (0xFF, 0x8A, 0x3D)
            && BubbleStyles.ParseAccent("kaputt", BubbleStyle.Speech) == (0x30, 0xB7, 0xE6)
            && BubbleStyles.ParseAccent(null, BubbleStyle.Orb) == (0x4F, 0xB3, 0xFF));
        check("math: pulse stays in 0..1", Enumerable.Range(0, 200).Select(i => BubbleMath.Pulse(i * 0.037, 1.3)).All(v => v >= 0 && v <= 1));
        check("math: level scale follows the voice", BubbleMath.LevelScale(0, 0.8, 1.15) == 0.8
            && BubbleMath.LevelScale(1, 0.8, 1.15) == 1.15 && BubbleMath.LevelScale(0.1, 0.8, 1.15) < BubbleMath.LevelScale(0.5, 0.8, 1.15));
        var quiet = BubbleMath.Bars(0.7, 0, 9, 4, 26);
        var loud = BubbleMath.Bars(0.7, 0.8, 9, 4, 26);
        check("math: bars stay in bounds", quiet.Length == 9 && quiet.Concat(loud).All(h => h >= 4 && h <= 26));
        check("math: loud bars are taller than quiet ones", loud.Sum() > quiet.Sum() * 1.5);
        check("math: ripple runs 0..1 and restarts", BubbleMath.Ripple(0, 1.8, 0) == 0 && BubbleMath.Ripple(0.9, 1.8, 0) == 0.5
            && BubbleMath.Ripple(1.8, 1.8, 0) == 0 && BubbleMath.Ripple(0, 1.8, 0.5) == 0.5);
        check("math: elapsed as m:ss", BubbleMath.Elapsed(7.9) == "0:07" && BubbleMath.Elapsed(125) == "2:05");
    }

    // --- Delivery: a trailing space so dictations do not run together; elevated targets keep the clipboard ---
    private static void Delivery(Action<string, bool> check)
    {
        check("deliver: trailing space", DeliveryText.WithTrailingSpace("Hallo.", true) == "Hallo. "
            && DeliveryText.WithTrailingSpace("Hallo.\n", true) == "Hallo.\n"
            && DeliveryText.WithTrailingSpace("Hallo. ", true) == "Hallo. "
            && DeliveryText.WithTrailingSpace("Hallo.", false) == "Hallo."
            && DeliveryText.WithTrailingSpace("", true) == "");
        check("deliver: elevated keeps clipboard", DeliveryText.MustKeepInClipboard(false, true)
            && !DeliveryText.MustKeepInClipboard(false, false) && DeliveryText.MustKeepInClipboard(true, false));
    }

    // --- Hotkey router: what the keyboard hook does with each real key event ---
    private static void Router(Action<string, bool> check)
    {
        const int LCtrl = HotkeyBinding.VK_LCONTROL, RCtrl = HotkeyBinding.VK_RCONTROL, LWin = HotkeyBinding.VK_LWIN,
            Space = HotkeyBinding.VK_SPACE, LAlt = HotkeyBinding.VK_LMENU, C = 0x43;
        var chord = new HotkeyBinding { Ctrl = true, Win = true };
        check("binding: ctrl+win chord", chord.IsChord && chord.IsValid() && HotkeyBinding.Parse(chord.ToStorage()) == chord
            && HotkeyBinding.Default == chord && !new HotkeyBinding { Ctrl = true }.IsValid());
        var r = new HotkeyRouter { Binding = chord };
        check("router: chord press on second modifier", r.OnKey(LCtrl, true) == RouteResult.Pass
            && r.OnKey(LWin, true) == new RouteResult(false, KeySignal.Press, false));
        check("router: chord release masks the win key", r.OnKey(LWin, false) == new RouteResult(true, KeySignal.Release, true)
            && r.OnKey(LCtrl, false) == RouteResult.Pass);
        r = new HotkeyRouter { Binding = chord };
        r.OnKey(LCtrl, true); r.OnKey(LWin, true);
        check("router: chord + space promotes to hands-free, space swallowed", r.OnKey(Space, true) == new RouteResult(true, KeySignal.PromoteHandsFree, false)
            && r.OnKey(Space, false) == new RouteResult(true, KeySignal.None, false));
        r = new HotkeyRouter { Binding = chord };
        r.OnKey(LCtrl, true); r.OnKey(LWin, true);
        check("router: chord + other key is a shortcut", r.OnKey(C, true) == new RouteResult(false, KeySignal.Other, false));
        r = new HotkeyRouter { Binding = chord };
        r.OnKey(LCtrl, true); r.OnKey(C, true);
        check("router: modifier then letter then win is no chord", r.OnKey(LWin, true) == RouteResult.Pass);
        // Normal typing before the hotkey (no modifier held) must not swallow the next Ctrl+Win press: it did in
        // 1.1.0, so after typing a word the first tap of a double tap was lost and hands-free never started.
        r = new HotkeyRouter { Binding = chord };
        r.OnKey(C, true); r.OnKey(C, false);
        check("router: typing before the chord does not block it", r.OnKey(LCtrl, true) == RouteResult.Pass
            && r.OnKey(LWin, true) == new RouteResult(false, KeySignal.Press, false));
        r = new HotkeyRouter { Binding = chord };
        r.OnKey(C, true); r.OnKey(C, false);
        var tr = new HybridTrigger();
        TimeSpan t = TimeSpan.Zero;
        TriggerAction Feed(int vk, bool down, int ms)
        {
            t += TimeSpan.FromMilliseconds(ms);
            var s = r.OnKey(vk, down).Signal;
            return s == KeySignal.Press ? tr.KeyDown(t) : s == KeySignal.Release ? tr.KeyUp(t) : TriggerAction.None;
        }
        Feed(LCtrl, true, 0); Feed(LWin, true, 20); Feed(LWin, false, 90); Feed(LCtrl, false, 10);
        Feed(LCtrl, true, 120);
        check("router+trigger: double tap of ctrl+win after typing starts hands-free", Feed(LWin, true, 20) == TriggerAction.BeginHandsFree);
        var winSpace = new HotkeyBinding { Win = true, MainVk = Space };
        r = new HotkeyRouter { Binding = winSpace };
        check("router: win+space combo swallows space", r.OnKey(LWin, true) == RouteResult.Pass
            && r.OnKey(Space, true) == new RouteResult(true, KeySignal.Press, false)
            && r.OnKey(Space, true) == new RouteResult(true, KeySignal.None, false)
            && r.OnKey(Space, false) == new RouteResult(true, KeySignal.Release, false));
        check("router: win released after win+space is masked (no start menu)", r.OnKey(LWin, false) == new RouteResult(true, KeySignal.None, true));
        r = new HotkeyRouter { Binding = winSpace };
        check("router: plain win tap is left alone", r.OnKey(LWin, true) == RouteResult.Pass && r.OnKey(LWin, false) == RouteResult.Pass);
        var altSpace = new HotkeyBinding { Alt = true, MainVk = Space };
        r = new HotkeyRouter { Binding = altSpace };
        r.OnKey(LAlt, true); r.OnKey(Space, true); r.OnKey(Space, false);
        check("router: alt released after alt+space is masked (no menu bar)", r.OnKey(LAlt, false) == new RouteResult(true, KeySignal.None, true));
        r = new HotkeyRouter { Binding = new HotkeyBinding { MainVk = RCtrl } };
        check("router: right ctrl passes through", r.OnKey(RCtrl, true) == new RouteResult(false, KeySignal.Press, false)
            && r.OnKey(C, true) == new RouteResult(false, KeySignal.Other, false)
            && r.OnKey(RCtrl, false) == new RouteResult(false, KeySignal.Release, false));
        r = new HotkeyRouter { Binding = new HotkeyBinding { MainVk = HotkeyBinding.VK_RMENU } };
        check("router: bare right alt is swallowed", r.OnKey(HotkeyBinding.VK_RMENU, true) == new RouteResult(true, KeySignal.Press, false)
            && r.OnKey(HotkeyBinding.VK_RMENU, false) == new RouteResult(true, KeySignal.Release, false));
    }

    // --- Capturing a new hotkey in Settings (reads the raw keys, so Win+Space and Ctrl+Win work) ---
    private static void Capture(Action<string, bool> check)
    {
        const int LCtrl = HotkeyBinding.VK_LCONTROL, RCtrl = HotkeyBinding.VK_RCONTROL, LWin = HotkeyBinding.VK_LWIN,
            LShift = HotkeyBinding.VK_LSHIFT, Space = HotkeyBinding.VK_SPACE;
        var c = new HotkeyCapture();
        c.OnKey(LWin, true);
        var s = c.OnKey(Space, true);
        check("capture: win+space", s.Result == new HotkeyBinding { Win = true, MainVk = Space });
        c = new HotkeyCapture();
        c.OnKey(LShift, true); c.OnKey(LWin, true);
        check("capture: shift+win+space", c.OnKey(Space, true).Result == new HotkeyBinding { Shift = true, Win = true, MainVk = Space });
        c = new HotkeyCapture();
        c.OnKey(LCtrl, true); c.OnKey(LWin, true); c.OnKey(LWin, false);
        check("capture: ctrl+win chord on release", c.OnKey(LCtrl, false).Result == new HotkeyBinding { Ctrl = true, Win = true });
        c = new HotkeyCapture();
        c.OnKey(RCtrl, true);
        check("capture: bare right ctrl on release", c.OnKey(RCtrl, false).Result == new HotkeyBinding { MainVk = RCtrl });
        c = new HotkeyCapture();
        c.OnKey(LWin, true);
        var lone = c.OnKey(LWin, false);
        check("capture: lone win is refused", lone.Result is null && lone.Hint == CaptureHint.NeedSecondKey);
        c = new HotkeyCapture();
        check("capture: lone letter needs a modifier", c.OnKey(0x41, true) is { Result: null, Hint: CaptureHint.NeedModifier });
        c = new HotkeyCapture();
        check("capture: escape cancels", c.OnKey(0x1B, true).Cancel);
        var germanBefore = HotkeyBinding.GermanNames;
        try
        {
            HotkeyBinding.GermanNames = true;
            c = new HotkeyCapture();
            c.OnKey(LShift, true);
            check("capture: german preview while holding", c.OnKey(LWin, true).Preview == "Umschalt+Win+…");
        }
        finally { HotkeyBinding.GermanNames = germanBefore; }
    }

    // --- Always-visible bubble: click vs drag, kept on screen, recording bar grows out of it ---
    private static void Bubble(Action<string, bool> check)
    {
        check("bubble: click vs drag", OverlayLayout.IsClick(2, -3) && !OverlayLayout.IsClick(5, 0) && !OverlayLayout.IsClick(0, -4));
        var c = OverlayLayout.Clamp(3000, 2000, 40, 40, 0, 0, 1920, 1040);
        check("bubble: clamp off-screen", c.Left == 1880 && c.Top == 1000);
        var neg = OverlayLayout.Clamp(-500, -20, 40, 40, 0, 0, 1920, 1040);
        check("bubble: clamp off-screen left/top", neg.Left == 0 && neg.Top == 0);
        var second = OverlayLayout.Clamp(2500, 500, 40, 40, 1920, 0, 2560, 1400);
        check("bubble: clamp keeps second monitor", second.Left == 2500 && second.Top == 500);
        var inside = OverlayLayout.Clamp(100, 100, 40, 40, 0, 0, 1920, 1040);
        check("bubble: clamp keeps inside", inside.Left == 100 && inside.Top == 100);
        var a = OverlayLayout.AnchorBottomCenter(500, 900, 40, 240, 60);
        check("bubble: capsule anchored", a.Left == 500 + 20 - 120 && a.Top == 900 + 40 - 60);
        var wide = OverlayLayout.AnchorBottomCenter(500, 900, 120, 40, 240, 60);
        check("bubble: wide bubble anchored", wide.Left == 500 + 60 - 120 && wide.Top == 900 + 40 - 60);
    }

    // --- Hotkey: hold to talk + double tap for hands-free, Right Ctrl by default (AltGr-safe) ---
    private static void Trigger(Action<string, bool> check)
    {
        static TimeSpan ms(int v) => TimeSpan.FromMilliseconds(v);
        var t = new HybridTrigger();
        check("trigger: hold", t.KeyDown(ms(0)) == TriggerAction.BeginCapture && t.KeyUp(ms(900)) == TriggerAction.Finish);
        t = new HybridTrigger();
        check("trigger: single tap cancels", t.KeyDown(ms(0)) == TriggerAction.BeginCapture && t.KeyUp(ms(120)) == TriggerAction.Cancel);
        check("trigger: double tap hands-free", t.KeyDown(ms(300)) == TriggerAction.BeginHandsFree
            && t.KeyUp(ms(380)) == TriggerAction.None && t.HandsFree);
        check("trigger: tap ends hands-free", t.KeyDown(ms(5000)) == TriggerAction.None
            && t.KeyUp(ms(5100)) == TriggerAction.Finish && !t.HandsFree);
        t = new HybridTrigger();
        check("trigger: slow second tap is new capture", t.KeyDown(ms(0)) == TriggerAction.BeginCapture
            && t.KeyUp(ms(100)) == TriggerAction.Cancel && t.KeyDown(ms(900)) == TriggerAction.BeginCapture);
        t = new HybridTrigger();
        check("trigger: combo cancels", t.KeyDown(ms(0)) == TriggerAction.BeginCapture && t.OtherKeyDown() == TriggerAction.Cancel
            && t.KeyUp(ms(600)) == TriggerAction.None);
        t = new HybridTrigger(); t.KeyDown(ms(0)); t.KeyUp(ms(100)); t.KeyDown(ms(200)); t.KeyUp(ms(260));
        check("trigger: combo ignored in hands-free", t.KeyDown(ms(3000)) == TriggerAction.None && t.OtherKeyDown() == TriggerAction.None
            && t.KeyUp(ms(3100)) == TriggerAction.None && t.HandsFree);
        t = new HybridTrigger(); t.KeyDown(ms(0)); t.KeyUp(ms(100));
        check("trigger: combo on the hands-free-starting press cancels", t.KeyDown(ms(250)) == TriggerAction.BeginHandsFree
            && t.OtherKeyDown() == TriggerAction.Cancel && !t.HandsFree && t.KeyUp(ms(300)) == TriggerAction.None
            && t.KeyDown(ms(2000)) == TriggerAction.BeginCapture);
        t = new HybridTrigger(); t.KeyDown(ms(0)); t.KeyUp(ms(100)); t.KeyDown(ms(200));
        t.StartRefused();
        check("trigger: refused start drops hands-free", !t.HandsFree && t.KeyUp(ms(260)) == TriggerAction.None
            && t.KeyDown(ms(3000)) == TriggerAction.BeginCapture && t.KeyUp(ms(3900)) == TriggerAction.Finish);
        t = new HybridTrigger(); t.KeyDown(ms(0)); t.KeyUp(ms(100)); t.KeyDown(ms(200)); t.KeyUp(ms(260));
        t.Reset();
        check("trigger: reset drops hands-free", !t.HandsFree && t.KeyDown(ms(9000)) == TriggerAction.BeginCapture);
        t = new HybridTrigger();
        t = new HybridTrigger();
        check("trigger: promote keeps recording hands-free", t.KeyDown(ms(0)) == TriggerAction.BeginCapture
            && t.PromoteHandsFree() == TriggerAction.None && t.HandsFree && t.KeyUp(ms(400)) == TriggerAction.None
            && t.KeyDown(ms(3000)) == TriggerAction.None && t.KeyUp(ms(3100)) == TriggerAction.Finish);
        check("trigger: auto-repeat ignored", t.KeyDown(ms(0)) == TriggerAction.BeginCapture && t.KeyDown(ms(30)) == TriggerAction.None
            && t.KeyDown(ms(60)) == TriggerAction.None && t.KeyUp(ms(1000)) == TriggerAction.Finish);

        check("hotkey: right ctrl pass-through", new HotkeyBinding { MainVk = HotkeyBinding.VK_RCONTROL }.IsPassThrough
            && new HotkeyBinding { MainVk = HotkeyBinding.VK_RCONTROL }.IsValid());
        check("hotkey: right alt still swallowed", !new HotkeyBinding { MainVk = HotkeyBinding.VK_RMENU }.IsPassThrough
            && new HotkeyBinding { MainVk = HotkeyBinding.VK_RMENU }.IsValid());
        check("hotkey: legacy RightAlt stays right alt", HotkeyBinding.Parse("RightAlt").MainVk == HotkeyBinding.VK_RMENU);
        check("hotkey: presets start with ctrl+win, then right ctrl", HotkeyBinding.Presets[0] == HotkeyBinding.Default
            && HotkeyBinding.Presets[1].MainVk == HotkeyBinding.VK_RCONTROL);
        check("hotkey: left ctrl bare stays invalid", !new HotkeyBinding { MainVk = HotkeyBinding.VK_LCONTROL }.IsValid());
        var germanBefore = HotkeyBinding.GermanNames;
        try
        {
            HotkeyBinding.GermanNames = true;
            check("hotkey: german names", HotkeyBinding.Default.DisplayName() == "Strg+Win"
                && new HotkeyBinding { MainVk = HotkeyBinding.VK_RCONTROL }.DisplayName() == "Rechte Strg"
                && new HotkeyBinding { Ctrl = true, Shift = true, MainVk = HotkeyBinding.VK_SPACE }.DisplayName() == "Strg+Umschalt+Leertaste"
                && new HotkeyBinding { MainVk = HotkeyBinding.VK_RMENU }.DisplayName() == "Rechte Alt (AltGr)");
            HotkeyBinding.GermanNames = false;
            check("hotkey: english names", HotkeyBinding.Default.DisplayName() == "Ctrl+Win"
                && new HotkeyBinding { MainVk = HotkeyBinding.VK_RCONTROL }.DisplayName() == "Right Ctrl"
                && new HotkeyBinding { Ctrl = true, Shift = true, MainVk = HotkeyBinding.VK_SPACE }.DisplayName() == "Ctrl+Shift+Space");
        }
        finally { HotkeyBinding.GermanNames = germanBefore; }
    }

    // --- Silence trimming: Dictate's writeTrimmedWav (pauses over 2 s shrink to 400 ms) ---
    private static void Trim(Action<string, bool> check)
    {
        // Values in samples at 16 kHz (1 ms = 16 samples); pad = 400 ms / 2 = 3200.
        var seg = new List<(int, int)> { (16000, 32000), (96000, 112000) };   // 1 s lead, 4 s gap, 1 s tail
        var plan = SpeechGate.TrimPlan(seg, total: 128000, sampleRate: 16000);
        // kept: 1 s lead (gap <= 2 s stays) + 1 s speech + 2 x pad around the long gap + 1 s speech + 1 s tail
        check("trim: long gap collapsed", plan is not null && plan.Sum(r => r.End - r.Start) == 70400
            && plan.Any(r => r == (32000, 35200)) && plan.Any(r => r == (92800, 96000)));
        check("trim: short gap kept", SpeechGate.TrimPlan(new List<(int, int)> { (0, 16000), (32000, 48000) }, 48000, 16000) is null);
        check("trim: no speech null", SpeechGate.TrimPlan(new List<(int, int)>(), 48000, 16000) is null);
        check("trim: long silent tail collapsed", SpeechGate.TrimPlan(new List<(int, int)> { (0, 16000) }, 16000 + 3 * 16000, 16000)
            is { } tail && tail.Sum(r => r.End - r.Start) == 16000 + 3200);
    }

    // --- Silero VAD via sherpa-onnx 1.13.3, parameters as Dictate's SpeechGate.kt ---
    // Expected segments were computed with sherpa-onnx 1.13.3 (Python) on the same model and files.
    private static void Vad(Action<string, bool> check, string modelPath, string dir)
    {
        static bool Near(int a, int b) => Math.Abs(a - b) <= 512;
        var silence = SpeechGate.Analyze(WavPcm.ReadMono16k(Path.Combine(dir, "silence-2s.wav")), modelPath);
        check("vad: silence is not speech", silence is { HasSpeech: false });
        var noise = SpeechGate.Analyze(WavPcm.ReadMono16k(Path.Combine(dir, "noise-3s.wav")), modelPath);
        check("vad: noise is not speech", noise is { HasSpeech: false });
        var samples = WavPcm.ReadMono16k(Path.Combine(dir, "speech-de.wav"));
        check("wav: read length", samples.Length == 96855);
        var sp = SpeechGate.Analyze(samples, modelPath);
        var expected = new[] { (2656, 8800), (13408, 26720), (78944, 96768) };
        check("vad: speech segments", sp is { HasSpeech: true } && sp.Segments.Count == 3
            && sp.Segments.Zip(expected).All(p => Near(p.First.Start, p.Second.Item1) && Near(p.First.EndExclusive, p.Second.Item2)));
        var plan = sp is null ? null : SpeechGate.TrimPlan(sp.Segments, sp.Samples.Length, 16000);
        check("vad: speech trimmed", plan is not null && Math.Abs(plan.Sum(r => r.End - r.Start) - 51031) <= 2048);
        // The whole pre-upload step as the app runs it (off the UI thread): gate, trim, write.
        var tmpDir = Path.Combine(Path.GetTempPath(), $"dictate-prep-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            Func<float[], SpeechAnalysis?> run = x => SpeechGate.Analyze(x, modelPath);
            var silentCopy = Path.Combine(tmpDir, "silent.wav");
            File.Copy(Path.Combine(dir, "silence-2s.wav"), silentCopy);
            check("prepare: silence is not sent", SpeechGate.PrepareUpload(silentCopy, true, true, run) is { NoSpeech: true, TrimmedPath: null });
            check("prepare: silence sent when gate off", SpeechGate.PrepareUpload(silentCopy, false, true, run) is { NoSpeech: false, TrimmedPath: null });
            var speechCopy = Path.Combine(tmpDir, "speech.wav");
            File.Copy(Path.Combine(dir, "speech-de.wav"), speechCopy);
            var prepared = SpeechGate.PrepareUpload(speechCopy, true, true, run);
            check("prepare: speech trimmed to a new file", prepared is { NoSpeech: false, TrimmedPath: { } tp }
                && tp != speechCopy && File.Exists(tp) && Math.Abs(WavPcm.ReadMono16k(tp).Length - 51031) <= 2048);
            check("prepare: nothing to do when both off", SpeechGate.PrepareUpload(speechCopy, false, false, run) is { NoSpeech: false, TrimmedPath: null });
            check("prepare: vad unavailable fails open", SpeechGate.PrepareUpload(speechCopy, true, true, _ => null) is { NoSpeech: false, TrimmedPath: null });
            check("prepare: unreadable file fails open", SpeechGate.PrepareUpload(Path.Combine(tmpDir, "missing.wav"), true, true, run) is { NoSpeech: false, TrimmedPath: null });
        }
        finally { try { Directory.Delete(tmpDir, recursive: true); } catch { } }

        var outPath = Path.Combine(Path.GetTempPath(), $"dictate-trim-{Guid.NewGuid():N}.wav");
        try
        {
            if (plan is not null) WavPcm.WriteRanges(samples, 16000, plan, outPath);
            var back = File.Exists(outPath) ? WavPcm.ReadMono16k(outPath) : Array.Empty<float>();
            check("wav: trimmed file round-trip", plan is not null && back.Length == plan.Sum(r => r.End - r.Start)
                && Math.Abs(back[0] - samples[plan[0].Start]) < 1e-3f);
        }
        finally { try { File.Delete(outPath); } catch { } }
    }

    // --- Dictate 6.4.0 transcription prompt: style sentence, custom words, echo guard ---
    private static void Prompts(Action<string, bool> check)
    {
        check("prompt: map size", DictatePrompts.PunctuationByLanguage.Count == 96);
        check("prompt: de", DictatePrompts.PunctuationPromptFor("de") == "Hallo. Vielen Dank.");
        check("prompt: en", DictatePrompts.PunctuationPromptFor("en") == "Hello. Thank you very much.");
        check("prompt: region falls back", DictatePrompts.PunctuationPromptFor("de-AT") == "Hallo. Vielen Dank."
            && DictatePrompts.PunctuationPromptFor("DE") == "Hallo. Vielen Dank.");
        check("prompt: auto/detect none", DictatePrompts.PunctuationPromptFor("auto") is null
            && DictatePrompts.PunctuationPromptFor("detect") is null && DictatePrompts.PunctuationPromptFor(null) is null
            && DictatePrompts.PunctuationPromptFor("xx") is null);
        check("words: parse", DictatePrompts.ParseCustomWords(" Groq, Claude Code\n\nReaper ,")
            .SequenceEqual(new[] { "Groq", "Claude Code", "Reaper" }));
        check("words: append", DictatePrompts.AppendCustomWords("Hallo. Vielen Dank.", "Groq, Reaper") == "Hallo. Vielen Dank. Groq, Reaper"
            && DictatePrompts.AppendCustomWords(null, "Groq") == "Groq"
            && DictatePrompts.AppendCustomWords("  ", "") is null
            && DictatePrompts.AppendCustomWords(" Hallo. ", null) == "Hallo.");
        check("request prompt: auto no words", DictatePrompts.RequestPrompt("auto", "") is null);
        check("request prompt: auto words", DictatePrompts.RequestPrompt("auto", "Groq") == "Groq");
        check("request prompt: de words", DictatePrompts.RequestPrompt("de", "Groq") == "Hallo. Vielen Dank. Groq");
        check("request prompt: 800 tail", DictatePrompts.RequestPrompt("auto", new string('a', 900))!.Length == 800);
        var en = "Hello. Thank you very much.";
        check("echo: exact/case/punct", DictatePrompts.LooksLikeStylePromptEcho(en, en)
            && DictatePrompts.LooksLikeStylePromptEcho("hello thank you very much", en)
            && DictatePrompts.LooksLikeStylePromptEcho("HELLO, THANK YOU VERY MUCH!", en));
        check("echo: de", DictatePrompts.LooksLikeStylePromptEcho("Hallo. Vielen Dank.", "Hallo. Vielen Dank."));
        check("echo: trailing word", DictatePrompts.LooksLikeStylePromptEcho("Hello. Thank you very much. Okay", en));
        check("echo: real speech", !DictatePrompts.LooksLikeStylePromptEcho("Thank you.", en)
            && !DictatePrompts.LooksLikeStylePromptEcho("Thank you for the update on the project timeline.", en));
        check("echo: old default", DictatePrompts.LooksLikeStylePromptEcho(
            "This sentence has capitalization and punctuation.", "This sentence has capitalization and punctuation."));
        check("echo: empty", !DictatePrompts.LooksLikeStylePromptEcho("", en) && !DictatePrompts.LooksLikeStylePromptEcho(en, null)
            && !DictatePrompts.LooksLikeStylePromptEcho(en, "") && !DictatePrompts.LooksLikeStylePromptEcho("   ", en));
    }

}
