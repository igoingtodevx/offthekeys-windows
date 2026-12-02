using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Linq;
using System.Threading.Tasks;

namespace Voica;

/// <summary>
/// Self-test without network or GUI (spec §12): <c>Voica.exe --test-all</c>.
/// Covers pure logic and restores any mutated state. Grows with each phase.
/// </summary>
public static class SelfTest
{
    public static bool Run()
    {
        int passed = 0, failed = 0;
        void Check(string name, bool cond)
        {
            if (cond) { passed++; Console.WriteLine($"  [+] {name}"); }
            else { failed++; Console.WriteLine($"  [-] {name}"); }
        }

        Console.WriteLine("Voica self-test");

        // The suite mutates the real settings file, so take a whole-settings snapshot and put it
        // back whatever happens — restoring field by field is what let AI correction get switched
        // off behind the user's back.
        var settingsSnapshot = Prefs.Snapshot();
        try
        {

        // --- AppInfo / version ---
        // A CI build of a release candidate carries the suffix (spec §13), so the numeric core is
        // what has to parse — the whole string does not.
        Check("version parses to 3+ components",
            Updater.Core(AppInfo.Version).Split('.').Length >= 3 && AppInfo.Version != "0.0.0");
        Check("repo target is offthekeys-desktop",
            AppInfo.RepoOwner == "igoingtodevx" && AppInfo.RepoName == "offthekeys-desktop");
        Check("update check asks the renamed endpoint",
            Updater.VersionEndpoint.AbsoluteUri == "https://sejerlaenner.tech/offthekeys/version.json");

        // --- Rename from Dictate Desktop: the old data folder moves over completely ---
        var renameRoot = Path.Combine(Path.GetTempPath(), $"okeys-rename-{Guid.NewGuid():N}");
        var oldDir = Path.Combine(renameRoot, "DictateDesktop");
        var newDir = Path.Combine(renameRoot, "Offthekeys");
        Directory.CreateDirectory(Path.Combine(oldDir, "audio"));
        File.WriteAllText(Path.Combine(oldDir, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(oldDir, "audio", "rec-x.wav"), "x");
        Check("rename: old folder moved whole", LegacyMigration.MoveDataDir(oldDir, newDir)
            && !Directory.Exists(oldDir) && File.Exists(Path.Combine(newDir, "settings.json"))
            && File.Exists(Path.Combine(newDir, "audio", "rec-x.wav")));
        Directory.CreateDirectory(oldDir);
        File.WriteAllText(Path.Combine(oldDir, "credentials.dat"), "k");
        File.WriteAllText(Path.Combine(oldDir, "settings.json"), "old");
        Check("rename: half-moved folder merged, nothing left under the old name", LegacyMigration.MoveDataDir(oldDir, newDir)
            && !Directory.Exists(oldDir) && File.ReadAllText(Path.Combine(newDir, "settings.json")) == "{}"
            && File.Exists(Path.Combine(newDir, "credentials.dat")));
        Check("rename: nothing to move is no-op", !LegacyMigration.MoveDataDir(oldDir, newDir));
        try { Directory.Delete(renameRoot, recursive: true); } catch { }
        Check("app name is Offthekeys", AppInfo.Name == "Offthekeys");

        // --- Localization (spec §12) ---
        Check("loc picks language", Loc.T("en", "de") == (Loc.IsGerman ? "de" : "en"));
        Check("loc strings present", !string.IsNullOrEmpty(S.MenuSettings) && !string.IsNullOrEmpty(S.SettingsTitle));

        // --- Paths ---
        Check("data dir under APPDATA\\Offthekeys",
            Paths.DataDir.EndsWith("Offthekeys", StringComparison.OrdinalIgnoreCase));
        Check("audio dir under data dir",
            Paths.AudioDir.StartsWith(Paths.DataDir, StringComparison.OrdinalIgnoreCase));

        // --- Groq constants ---
        // --- STT model / language selection (spec §2) ---
        Check("groq default stt model", GroqClient.DefaultSttModel == "whisper-large-v3-turbo");
        Check("stt model list", GroqClient.SttModels.Length == 2
            && GroqClient.SttModels[0] == "whisper-large-v3-turbo" && GroqClient.SttModels[1] == "whisper-large-v3");
        Check("stt model normalize", GroqClient.NormalizeSttModel("whisper-large-v3") == "whisper-large-v3"
            && GroqClient.NormalizeSttModel("qwen-nope") == GroqClient.DefaultSttModel
            && GroqClient.NormalizeSttModel(null) == GroqClient.DefaultSttModel);
        Check("language list and normalize",
            GroqClient.Languages[0] == "auto"
            && GroqClient.NormalizeLanguage("de") == "de" && GroqClient.NormalizeLanguage("xx") == "auto");

        var savedStt = Prefs.SttModel; var savedLang = Prefs.Language;
        Prefs.SttModel = "whisper-large-v3"; Prefs.Language = "en";
        Check("prefs stt/language round-trip", Prefs.SttModel == "whisper-large-v3" && Prefs.Language == "en");
        Prefs.SttModel = "bogus"; Prefs.Language = "bogus";
        Check("prefs stt/language reject invalid",
            Prefs.SttModel == GroqClient.DefaultSttModel && Prefs.Language == "auto");
        Prefs.SttModel = savedStt; Prefs.Language = savedLang;
        Check("groq endpoint host", GroqClient.Endpoint.Host == "api.groq.com");
        Check("groq models endpoint host", GroqClient.ModelsEndpoint.Host == "api.groq.com");

        // Vocabulary → prompt: see SelfTestDictate (Dictate 6.4.0 prompt rules).

        // --- Microphone level meter (spec §3/§4.2) ---
        // A clipped sample is -32768, and Math.Abs on a short throws for exactly that value. The
        // exception used to travel out of the capture callback and kill the recording silently:
        // 5:48 of speech came back as 40 seconds. The peak must survive full-scale input.
        Check("peak survives a full-scale negative sample",
            Recorder.PeakAmplitude(new byte[] { 0x00, 0x80 }, 2) == 32768
            && Recorder.PeakAmplitude(new byte[] { 0xFF, 0x7F }, 2) == 32767);
        Check("peak takes the loudest sample and ignores a trailing odd byte",
            Recorder.PeakAmplitude(new byte[] { 0x10, 0x00, 0x00, 0x80, 0x20, 0x00 }, 6) == 32768
            && Recorder.PeakAmplitude(new byte[] { 0x00, 0x01, 0x7F }, 3) == 256
            && Recorder.PeakAmplitude(Array.Empty<byte>(), 0) == 0);

        // --- Layout-switch conflict (spec §4, Windows only) ---
        // The registry stores the combination as a string: "1" is Alt+Shift, "2" Ctrl+Shift. No
        // value means the Windows default, which IS Alt+Shift — the machine that reproduced the
        // conflict has the Toggle key present and empty.
        Check("alt+shift is recognised, absence included",
            LayoutSwitch.MeansAltShift("1") && LayoutSwitch.MeansAltShift(" 1 ")
            && LayoutSwitch.MeansAltShift(null) && LayoutSwitch.MeansAltShift("")
            && !LayoutSwitch.MeansAltShift("2") && !LayoutSwitch.MeansAltShift("3"));
        // Only a BARE left Alt collides: the hook swallows it whole. The right Alt never switches
        // layouts, and a combination leaves its modifiers working.
        Check("only a bare left alt collides with the layout switch",
            LayoutSwitch.CollidesWithLayoutSwitch(new HotkeyBinding { MainVk = HotkeyBinding.VK_LMENU })
            && !LayoutSwitch.CollidesWithLayoutSwitch(new HotkeyBinding { MainVk = HotkeyBinding.VK_RMENU })
            && !LayoutSwitch.CollidesWithLayoutSwitch(HotkeyBinding.Default)
            && !LayoutSwitch.CollidesWithLayoutSwitch(
                new HotkeyBinding { Ctrl = true, Shift = true, MainVk = HotkeyBinding.VK_SPACE }));

        // --- Network / proxy (spec §9.5) ---
        // The override exists so proxy behaviour can be exercised without a corporate network.
        Check("proxy override parses host:port, with or without a scheme",
            Net.ParseOverride("127.0.0.1:8888")?.Port == 8888
            && Net.ParseOverride("http://proxy.corp:3128")?.Host == "proxy.corp"
            && Net.ParseOverride(" 10.0.0.1:80 ")?.Host == "10.0.0.1");
        Check("proxy override ignores what it cannot use",
            Net.ParseOverride(null) is null && Net.ParseOverride("") is null
            && Net.ParseOverride("   ") is null && Net.ParseOverride("nonsense") is null);
        // .NET 8 names a tunnelled proxy failure outright; a plain 407 covers the rest. Both have
        // to be recognised through the exception chain, because callers see them wrapped.
        Check("a proxy failure is told apart from an ordinary network error",
            Net.IsProxyAuthFailure(new HttpRequestException("tunnel", null, System.Net.HttpStatusCode.ProxyAuthenticationRequired))
            && Net.IsProxyAuthFailure(new InvalidOperationException("outer",
                new HttpRequestException("inner", null, System.Net.HttpStatusCode.ProxyAuthenticationRequired)))
            && !Net.IsProxyAuthFailure(new HttpRequestException("plain network"))
            && !Net.IsProxyAuthFailure(new TimeoutException()));
        // One translation point: a proxy failure names the proxy, everything else keeps its own
        // message. macOS shipped the opposite — the proxy named in one place out of four.
        var proxyText = Net.Describe(
            new HttpRequestException("x", null, System.Net.HttpStatusCode.ProxyAuthenticationRequired),
            new Uri("https://api.groq.com/openai/v1/audio/transcriptions"));
        Check("proxy failures are translated, others pass through",
            proxyText != "x" && proxyText.Length > 0
            && Net.Describe(new TimeoutException("timed out"), new Uri("https://example.com")) == "timed out");
        var proxySnapshot = Prefs.UseSystemProxy;
        Prefs.UseSystemProxy = false;
        Check("the proxy switch persists", !Prefs.UseSystemProxy);

        // The Network tab's line (spec §11.4) has to tell the three routes apart, and the switch
        // has to actually mean "go direct" — a line that says "system proxy" while the app goes
        // straight out is the defect macOS shipped and the stub caught.
        var groq = GroqClient.Endpoint;
        Check("with the switch off the route reads direct",
            Net.Resolve(groq) == (Net.ProxySource.Direct, (Uri?)null));

        Prefs.UseSystemProxy = true;
        var envSnapshot = Environment.GetEnvironmentVariable(Net.ProxyOverrideVariable);
        Environment.SetEnvironmentVariable(Net.ProxyOverrideVariable, "127.0.0.1:18899");
        var forced = Net.Resolve(groq);
        Check("an override is reported as forced, and by its address",
            forced.Source == Net.ProxySource.Forced
            && forced.Address?.Host == "127.0.0.1" && forced.Address?.Port == 18899);
        Environment.SetEnvironmentVariable(Net.ProxyOverrideVariable, envSnapshot);

        // Windows answers "no proxy for this address" by handing back the address itself. Taking
        // that at face value would name the destination as its own proxy.
        var defaultProxy = System.Net.WebRequest.DefaultWebProxy;
        try
        {
            System.Net.WebRequest.DefaultWebProxy = new System.Net.WebProxy(
                new Uri($"http://{groq.Host}:{groq.Port}"));
            Check("a proxy that is the destination itself means direct",
                Net.Resolve(groq).Source == Net.ProxySource.Direct);
        }
        finally
        {
            System.Net.WebRequest.DefaultWebProxy = defaultProxy;
        }
        Prefs.UseSystemProxy = proxySnapshot;

        // --- No key: refuse before the recording starts (spec §9) ---
        // Refusing AFTER the speech costs the speech. Offthekeys has only the cloud engine.
        Check("no key refuses before the recording starts",
            DictationController.MustRefuseNoKey(hasKey: false)
            && !DictationController.MustRefuseNoKey(hasKey: true));

        // --- Deterministic term fixing (spec §6.2) ---
        // Fixtures frozen from the methodology run of 2026-08-20: the rules were driven over the
        // whole real history (24 dictations, 0 changes — plain Russian business speech) plus this
        // hand-written trap set. Both sides are mandatory and the negatives matter more: a miss is
        // picked up by the LLM right after, a corrupted word is not.
        const string vocab62 = "Claude Code, Cowork, ChatGPT, Voica, focus-radio, ЕИС, оферта, "
                             + "Groq, API, GigaAM, Tailscale, app-connector, exit-node, DeepSeek";
        string Fix(string s) => TermFix.Apply(s, vocab62);
        bool Untouched(string s) => Fix(s) == s;

        Check("skeleton drops vowels and folds c to k, but not q",
            TermFix.Skeleton("DeepSeek") == "dpsk" && TermFix.Skeleton("Claude Code") == "kldkd"
            && TermFix.Skeleton("Greek") == "grk" && TermFix.Skeleton("Groq") == "grq");
        Check("skeleton transliterates cyrillic to the same shape",
            TermFix.Skeleton("Dпсик") == "dpsk" && TermFix.Skeleton("Dpсиcк") == "dpsk"
            && TermFix.Skeleton("клодкод") == "kldkd");
        Check("similarity is 1 - levenshtein / max length",
            Math.Abs(TermFix.Similarity("deepsc", "deepseek") - 0.625) < 0.001
            && Math.Abs(TermFix.Similarity("greek", "groq") - 0.4) < 0.001
            && Math.Abs(TermFix.Similarity("vice", "voica") - 0.6) < 0.001);

        Check("mixed alphabet is fixed on the skeleton alone",
            Fix("Открой Dпсик и посмотри ответ.") == "Открой DeepSeek и посмотри ответ."
            && Fix("Через Dpсиcк я проверил.") == "Через DeepSeek я проверил.");
        // Mixed alphabet is proof of mangling, so one consonant may drift (0.8 here).
        Check("mixed alphabet tolerates one consonant off the skeleton",
            Fix("Спроси у Dпсиcт про это.") == "Спроси у DeepSeek про это.");
        // Plain Latin needs closeness on top of the skeleton. The bar is 0.5 since macOS 0.9.18,
        // lowered on a measurement rather than a case: `Depsic` is a live mangling that lands
        // exactly on 0.50, and over both histories nothing else changed.
        Check("latin candidate needs letter closeness too",
            Fix("Модель Deepsc отвечает быстро.") == "Модель DeepSeek отвечает быстро."
            && Fix("Claude Code Depsic Tailscale — это инструмент.")
                == "Claude Code DeepSeek Tailscale — это инструмент.");
        // ⚠️ What keeps Greek out of Groq is the skeleton (grk against grq), not this threshold —
        // the spec used to name the threshold and that was wrong.
        Check("traps: Greek survives a lower threshold",
            Untouched("The Greek alphabet is old.")
            && TermFix.Skeleton("Greek") != TermFix.Skeleton("Groq"));
        Check("cyrillic candidate needs an exact skeleton",
            Fix("Надо чатгпт спросить.") == "Надо ChatGPT спросить."
            && Fix("Дипсик и Клод отвечают.") == "DeepSeek и Клод отвечают.");
        Check("window glues one word into a two-word term and back",
            Fix("Запусти клодкод в терминале.") == "Запусти Claude Code в терминале."
            && Fix("Он сказал: клод код лучше.") == "Он сказал: Claude Code лучше."
            && Fix("Поставь Tail scale на ноутбук.") == "Поставь Tailscale на ноутбук."
            && Fix("Проверь апп-коннектор.") == "Проверь app-connector.");
        Check("punctuation and spacing around the word survive",
            Fix("Открой Dпсик, потом — Deepsc!") == "Открой DeepSeek, потом — DeepSeek!");

        // Traps: ordinary Russian speech that sounds like a term. Live ones from the spec plus
        // `vice versa`, which only the corpus run found.
        Check("traps: sound-alikes are left alone",
            Untouched("Вика прислала кода на 200 строк.") && Untouched("Папа звонил утром.")
            && Untouched("Усы у него длинные.") && Untouched("Депеша пришла вчера.")
            && Untouched("Колодка тормозная стёрлась."));
        Check("traps: short skeletons and plain english are left alone",
            Untouched("The Greek alphabet is old.") && Untouched("Это работает vice versa.")
            && Untouched("Локальный движок гигаам скачивается."));
        // Why q is not folded into k: Grok is a product of its own, and on a folded skeleton it
        // would match Groq at a letter closeness of 0.75.
        Check("traps: Grok stays Grok", Untouched("Спросил у Grok вчера."));
        Check("russian terms are never substituted",
            Untouched("Отправь аферту сегодня.") && Untouched("Контракт с ЕИС города Радужный."));
        Check("the window never eats a neighbour",
            Untouched("Я работаю в Cowork каждый день.") && Untouched("Пиши в Voica сегодня.")
            && Fix("Дипсик и Клод.") == "DeepSeek и Клод.");
        Check("no vocabulary, no rules",
            TermFix.Apply("Открой Dпсик.", "") == "Открой Dпсик."
            && TermFix.Apply("Открой Dпсик.", null) == "Открой Dпсик.");
        Check("vocabulary splits on commas and newlines",
            TermFix.ParseTerms(" Groq ,\n DeepSeek \n\n Groq ").SequenceEqual(new[] { "Groq", "DeepSeek" }));

        // --- History search (spec §7) ---
        var searchRows = new[]
        {
            new Transcription(1, DateTimeOffset.UnixEpoch, "Запусти Claude Code в терминале.", null, null, null, null, "Запусти клодкод в терминале."),
            new Transcription(2, DateTimeOffset.UnixEpoch, "Отправь оферту сегодня.", null, null, null, null, null),
        };
        Check("search matches the shown text, case-insensitively",
            HistorySearch.Filter(searchRows, "claude code").Count == 1
            && HistorySearch.Filter(searchRows, "ОФЕРТУ").Single().Id == 2);
        // People remember what they SAID, not what the rules and the model made of it (spec §7).
        Check("search also matches the engine's raw text",
            HistorySearch.Filter(searchRows, "клодкод").Single().Id == 1);
        Check("empty query keeps the whole history, misses return nothing",
            HistorySearch.Filter(searchRows, "  ").Count == 2
            && HistorySearch.Filter(searchRows, null).Count == 2
            && HistorySearch.Filter(searchRows, "тайлскейл").Count == 0);
        // Finding the record is half the job on a long dictation — the place inside it has to show.
        var ranges = HistorySearch.MatchRanges("Claude Code и ещё раз claude code", "Claude");
        Check("match ranges cover every occurrence, case-insensitively",
            ranges.Count == 2 && ranges[0] == (0, 6) && ranges[1] == (22, 6));
        Check("match ranges are empty without a query",
            HistorySearch.MatchRanges("текст", "  ").Count == 0
            && HistorySearch.MatchRanges(null, "текст").Count == 0
            && HistorySearch.MatchRanges("текст", "нет").Count == 0);

        // The metadata line under the record's text: empty parts are skipped, not shown blank.
        var metaParts = HistoryFormat.MetaLine(
            new Transcription(1, DateTimeOffset.UnixEpoch, "t", "ru", 3.25, null, "gigaam-v3")).Split(" · ");
        Check("meta line joins what the record has",
            metaParts.Length == 4 && metaParts[1] == "ru" && metaParts[3] == "gigaam-v3"
            && !HistoryFormat.MetaLine(new Transcription(1, DateTimeOffset.UnixEpoch, "t", null, null, null, "  "))
                .Contains('·'));

        Check("a raw-only match is reported as such",
            HistorySearch.MatchedOnlyInRaw(searchRows[0], "клодкод")
            && !HistorySearch.MatchedOnlyInRaw(searchRows[0], "Claude")
            && !HistorySearch.MatchedOnlyInRaw(searchRows[1], "оферту")
            && !HistorySearch.MatchedOnlyInRaw(searchRows[0], ""));

        // --- Our own native libraries must outlive a temp clean-up ---
        {
            var dirs = NativeLibs.UnpackDirs(
                @"C:\Users\u\AppData\Local\Temp\.net\Voica\abc\;C:\Users\u\AppData\Local\Programs\Voica\;C:\WINDOWS\System32;",
                @"C:\Users\u\AppData\Local\Programs\Voica\", @"C:\WINDOWS");
            Check("native libs: only the unpack folder is held, not the app folder, never Windows",
                dirs.SequenceEqual(new[] { @"C:\Users\u\AppData\Local\Temp\.net\Voica\abc" }));
            Check("native libs: nothing to hold is not an error",
                NativeLibs.UnpackDirs(null, @"C:\app", @"C:\WINDOWS").Count == 0
                && NativeLibs.UnpackDirs(@"C:\app\", @"C:\app", @"C:\WINDOWS").Count == 0
                && NativeLibs.UnpackDirs(@"C:\WindowsApps\x", @"C:\app", @"C:\WINDOWS").Count == 1);
            Check("native libs: a missing or foreign library is recognised through its wrappers",
                NativeLibs.IsMissingNativeLibrary(new TypeInitializationException("Microsoft.ML.OnnxRuntime.NativeMethods", new EntryPointNotFoundException()))
                && NativeLibs.IsMissingNativeLibrary(new DllNotFoundException())
                && NativeLibs.IsMissingNativeLibrary(new AggregateException(new InvalidOperationException("x", new DllNotFoundException())))
                && !NativeLibs.IsMissingNativeLibrary(new InvalidOperationException("Local model is not installed."))
                && !NativeLibs.IsMissingNativeLibrary(null));
        }

        // --- Lending the clipboard to a dictation (spec §5) ---
        // What can be saved is decided from the list of formats alone, so it is checked without
        // touching the real clipboard — the self-test must not disturb what the person has copied.
        {
            string? Name(uint f) => f switch
            {
                0xC001 => "HTML Format", 0xC002 => "FileGroupDescriptorW", 0xC003 => "FileContents",
                0xC004 => "DataObject", 0xC005 => "Ole Private Data", 0xC006 => "Rich Text Format",
                _ => null,
            };
            var text = ClipboardKeeper.PlanCapture(new uint[] { 13, 16, 1, 7 }, Name);
            Check("clipboard: text is saved once, not in its synthesized ANSI copies",
                text.Possible && text.Capture.SequenceEqual(new uint[] { 13, 16 }));
            var ansi = ClipboardKeeper.PlanCapture(new uint[] { 1 }, Name);
            Check("clipboard: ANSI-only text is still saved", ansi.Possible && ansi.Capture.SequenceEqual(new uint[] { 1 }));
            var image = ClipboardKeeper.PlanCapture(new uint[] { 17, 2, 8 }, Name);
            Check("clipboard: an image is saved as its first DIB only",
                image.Possible && image.Capture.SequenceEqual(new uint[] { 17 }));
            var web = ClipboardKeeper.PlanCapture(new uint[] { 0xC001, 13, 0xC006, 0xC004, 0xC005 }, Name);
            Check("clipboard: only the live data-object handle is left out, the OLE data is kept",
                web.Possible && web.Capture.SequenceEqual(new uint[] { 0xC001, 13, 0xC006, 0xC005 }));
            var attachment = ClipboardKeeper.PlanCapture(new uint[] { 0xC002, 0xC003, 13 }, Name);
            Check("clipboard: virtual files cannot be kept at all", !attachment.Possible && attachment.Capture.Count == 0);
            var files = ClipboardKeeper.PlanCapture(new uint[] { 15 }, Name);
            Check("clipboard: a file list is saved", files.Possible && files.Capture.SequenceEqual(new uint[] { 15 }));
            var handles = ClipboardKeeper.PlanCapture(new uint[] { 2, 3, 9, 0x82, 0x201, 0x301 }, Name);
            Check("clipboard: handles that are not memory are never copied", !handles.Possible);
            var chart = ClipboardKeeper.PlanCapture(new uint[] { 14, 3 }, Name);
            Check("clipboard: a vector picture is saved as its enhanced metafile only",
                chart.Possible && chart.Capture.SequenceEqual(new uint[] { 14 }));
            Check("clipboard: an empty clipboard is returned empty",
                ClipboardKeeper.PlanCapture(Array.Empty<uint>(), Name) is { Possible: true, Capture.Count: 0 });
            Check("clipboard: restore delay — default, remote session, override",
                ClipboardKeeper.RestoreDelay(null, "notepad") == TimeSpan.FromMilliseconds(500)
                && ClipboardKeeper.RestoreDelay(null, "mstsc") == TimeSpan.FromSeconds(5)
                && ClipboardKeeper.RestoreDelay(null, null) == TimeSpan.FromMilliseconds(500)
                && ClipboardKeeper.RestoreDelay("1200", "mstsc") == TimeSpan.FromMilliseconds(1200)
                && ClipboardKeeper.RestoreDelay("abc", "notepad") == TimeSpan.FromMilliseconds(500)
                && ClipboardKeeper.RestoreDelay("5", "notepad") == TimeSpan.FromMilliseconds(500));
            Check("clipboard: markers are recognised by name",
                ClipboardKeeper.IsMarker("ExcludeClipboardContentFromMonitorProcessing")
                && ClipboardKeeper.IsMarker("canincludeinclipboardhistory")
                && !ClipboardKeeper.IsMarker("HTML Format") && !ClipboardKeeper.IsMarker(null));
            Check("clipboard: a format announced with nothing behind it is not a hole",
                ClipboardKeeper.IsOptional("EnterpriseDataProtectionId")
                && !ClipboardKeeper.IsOptional("Rich Text Format") && !ClipboardKeeper.IsOptional(null)
                && !ClipboardKeeper.IsMarker("EnterpriseDataProtectionId"));
            var keepSaved = Prefs.KeepTextInClipboard;
            Prefs.KeepTextInClipboard = !keepSaved;
            Check("clipboard: the switch persists", Prefs.KeepTextInClipboard == !keepSaved);
            Prefs.KeepTextInClipboard = keepSaved;
        }

        // --- LLM post-processing prompt (spec §6.1) ---
        Check("chat endpoint host", GroqClient.ChatEndpoint.Host == "api.groq.com");

        // --- Dynamic chat-model resolution / self-healing (spec §6.1) ---
        // ⚠️ Every Resolve passes its 403 marks EXPLICITLY. Reading them from Prefs would pick up the
        // real marks a live check leaves on this machine, and the test would fail for no fault of
        // the code.
        var NoBlocked = Array.Empty<string>();
        Check("chat denylist filters non-chat",
            !ChatModels.IsChatModel("whisper-large-v3") && !ChatModels.IsChatModel("playai-tts")
            && !ChatModels.IsChatModel("meta-llama/llama-guard-4-12b")
            && !ChatModels.IsChatModel("distil-whisper-large-v3-en")
            && ChatModels.IsChatModel("openai/gpt-oss-120b"));
        // Groq's agentic systems are not chat models for our purposes (spec §6.1).
        Check("chat denylist filters compound",
            !ChatModels.IsChatModel("groq/compound") && !ChatModels.IsChatModel("compound-mini"));
        // allam sorts first alphabetically, so without this it becomes the last-resort pick for
        // correcting Russian terms. The substring must not swallow the meta-llama family.
        Check("chat denylist filters allam but spares meta-llama",
            !ChatModels.IsChatModel("allam-2-7b")
            && ChatModels.IsChatModel("meta-llama/llama-4-scout-17b-16e-instruct")
            && ChatModels.IsChatModel("llama-3.1-8b-instant"));
        Check("chat resolve never falls back to allam",
            ChatModels.Resolve(new[] { "allam-2-7b", "some-new-model" }, ChatModels.Auto, NoBlocked) == "some-new-model"
            && ChatModels.Resolve(new[] { "allam-2-7b" }, ChatModels.Auto, NoBlocked) is null);
        Check("chat chain and seed hold only live models",
            ChatModels.Seed == "openai/gpt-oss-120b"
            && ChatModels.PriorityChain[0] == ChatModels.Seed
            && !ChatModels.PriorityChain.Contains("llama-3.3-70b-versatile")
            && !ChatModels.PriorityChain.Contains("gemma2-9b-it")
            && !ChatModels.PriorityChain.Contains("qwen/qwen3.6-27b")
            && ChatModels.PriorityChain[1] == "qwen/qwen3.8-27b"
            && ChatModels.PriorityChain.All(ChatModels.IsChatModel));
        Check("chat resolve prefers priority chain",
            ChatModels.Resolve(new[] { "llama-3.1-8b-instant", "openai/gpt-oss-20b", "openai/gpt-oss-120b" }, ChatModels.Auto, NoBlocked)
                == "openai/gpt-oss-120b");
        Check("chat resolve honours explicit choice",
            ChatModels.Resolve(new[] { "openai/gpt-oss-20b", "openai/gpt-oss-120b" }, "openai/gpt-oss-20b", NoBlocked) == "openai/gpt-oss-20b");
        Check("chat resolve drops retired choice",
            ChatModels.Resolve(new[] { "openai/gpt-oss-20b" }, "qwen/qwen3-32b", NoBlocked) == "openai/gpt-oss-20b");
        Check("chat resolve falls back to first live",
            ChatModels.Resolve(new[] { "some-new-model" }, ChatModels.Auto, NoBlocked) == "some-new-model");
        Check("chat resolve null when nothing usable",
            ChatModels.Resolve(new[] { "whisper-large-v3", "playai-tts" }, ChatModels.Auto, NoBlocked) is null);
        // 403 step-down (spec §6.1): refused models leave the automatic pick, fallback included.
        Check("chat resolve skips a refused head",
            ChatModels.Resolve(new[] { "openai/gpt-oss-120b", "qwen/qwen3.8-27b" }, ChatModels.Auto,
                new[] { "openai/gpt-oss-120b" }) == "qwen/qwen3.8-27b");
        Check("chat resolve skips several refused links",
            ChatModels.Resolve(new[] { "openai/gpt-oss-120b", "openai/gpt-oss-20b", "qwen/qwen3.8-27b" }, ChatModels.Auto,
                new[] { "openai/gpt-oss-120b", "qwen/qwen3.8-27b" }) == "openai/gpt-oss-20b");
        Check("chat resolve null when everything is refused",
            ChatModels.Resolve(new[] { "openai/gpt-oss-120b" }, ChatModels.Auto, new[] { "openai/gpt-oss-120b" }) is null);
        Check("chat resolve fallback skips refused",
            ChatModels.Resolve(new[] { "aaa-model", "zzz-model" }, ChatModels.Auto, new[] { "aaa-model" }) == "zzz-model");
        Check("chat resolve keeps a refused manual choice",
            ChatModels.Resolve(new[] { "openai/gpt-oss-120b", "qwen/qwen3.8-27b" }, "qwen/qwen3.8-27b",
                new[] { "qwen/qwen3.8-27b" }) == "qwen/qwen3.8-27b");
        Check("key fingerprint is short, stable, key-bound and never the key",
            ChatModels.KeyFingerprint("gsk_test_a") == ChatModels.KeyFingerprint("gsk_test_a")
            && ChatModels.KeyFingerprint("gsk_test_a") != ChatModels.KeyFingerprint("gsk_test_b")
            && ChatModels.KeyFingerprint("gsk_test_a").Length == 16
            && !ChatModels.KeyFingerprint("gsk_test_a").Contains("gsk")
            && ChatModels.KeyFingerprint("abc") == "ba7816bf8f01cfea"   // SHA-256("abc"), as on macOS
            && ChatModels.KeyFingerprint(null) == "" && ChatModels.KeyFingerprint("") == "");
        // A retired model is 404 model_not_found OR 400 model_decommissioned — the second by its
        // error CODE, never its wording, and a bare 400 is not a retired model (spec §6.1).
        Check("decommissioned is read from the error code",
            GroqClient.IsDecommissioned(400,
                "{\"error\":{\"message\":\"The model `gemma2-9b-it` has been decommissioned and is no longer supported.\",\"type\":\"invalid_request_error\",\"code\":\"model_decommissioned\"}}")
            && GroqClient.IsDecommissioned(400, "{\"error\":{\"message\":\"reworded any day\",\"code\":\"model_decommissioned\"}}"));
        Check("decommissioned is never read from the wording",
            !GroqClient.IsDecommissioned(400, "{\"error\":{\"message\":\"The model has been decommissioned\",\"code\":\"invalid_request\"}}")
            && !GroqClient.IsDecommissioned(400, "{\"error\":{\"message\":\"The model has been decommissioned\"}}"));
        Check("a bare or foreign 400 is not a retired model",
            !GroqClient.IsDecommissioned(400, "")
            && !GroqClient.IsDecommissioned(400, null)
            && !GroqClient.IsDecommissioned(400, "not json")
            && !GroqClient.IsDecommissioned(400, "{\"error\":\"model_decommissioned\"}")
            && !GroqClient.IsDecommissioned(404, "{\"error\":{\"code\":\"model_decommissioned\"}}"));
        Check("chat resolve fallback is the first id in order, not the API's",
            ChatModels.Resolve(new[] { "zzz-model", "aaa-model" }, ChatModels.Auto, NoBlocked) == "aaa-model");
        // Which refusals heal and retry, and when a retry happens at all (spec §6.1; mirrors macOS).
        Check("refusal: 404 retired, 403 blocked, decommissioned 400 retired",
            GroqClient.ChatRefusal(404, null) == 404 && GroqClient.ChatRefusal(403, null) == 403
            && GroqClient.ChatRefusal(400, "{\"error\":{\"code\":\"model_decommissioned\"}}") == 404);
        Check("refusal: other answers are not healed on",
            GroqClient.ChatRefusal(400, "{\"error\":{\"code\":\"invalid_value\"}}") is null
            && GroqClient.ChatRefusal(400, null) is null && GroqClient.ChatRefusal(400, "<html>") is null
            && GroqClient.ChatRefusal(200, null) is null && GroqClient.ChatRefusal(500, null) is null
            && GroqClient.ChatRefusal(401, null) is null);
        Check("retry: once, in auto, onto another model",
            GroqClient.ShouldRetryChat(true, "a", "b", ChatModels.Auto)
            && !GroqClient.ShouldRetryChat(false, "a", "b", ChatModels.Auto)
            && !GroqClient.ShouldRetryChat(true, "a", "b", "a")
            && !GroqClient.ShouldRetryChat(true, "a", null, ChatModels.Auto)
            && !GroqClient.ShouldRetryChat(true, "a", "a", ChatModels.Auto));
        Check("chat choiceRetired detects gone model",
            ChatModels.ChoiceRetired(new[] { "openai/gpt-oss-20b" }, "llama-3.3-70b-versatile")
            && !ChatModels.ChoiceRetired(new[] { "openai/gpt-oss-20b" }, ChatModels.Auto));

        var savedChat = Prefs.ChatModel; var savedResolved = Prefs.ResolvedChatModel;
        Prefs.ChatModel = "openai/gpt-oss-20b";
        Check("prefs chatModel round-trip and active", Prefs.ChatModel == "openai/gpt-oss-20b" && Prefs.ActiveChatModel == "openai/gpt-oss-20b");
        Prefs.ChatModel = "gemma2-9b-it";   // decommissioned → migrated to auto on read
        Check("prefs migrates the decommissioned gemma choice", Prefs.ChatModel == ChatModels.Auto);
        Prefs.ChatModel = "qwen/qwen3-32b";   // retired → migrated to auto on read
        Check("prefs migrates retired chat model", Prefs.ChatModel == ChatModels.Auto);
        Prefs.ChatModel = "llama-3.3-70b-versatile";   // withdrawn by Groq 2026-08-16
        Prefs.ResolvedChatModel = "llama-3.3-70b-versatile";
        Check("prefs migrates the withdrawn llama choice and its cached resolution",
            Prefs.ChatModel == ChatModels.Auto && Prefs.ResolvedChatModel == ChatModels.Seed
            && Prefs.ActiveChatModel == ChatModels.Seed);
        Prefs.ChatModel = "qwen/qwen3.6-27b";   // switched off by Groq 2026-09-14
        Prefs.ResolvedChatModel = "qwen/qwen3.6-27b";
        Check("prefs migrates the switched-off qwen3.6 choice and its cached resolution",
            Prefs.ChatModel == ChatModels.Auto && Prefs.ResolvedChatModel == ChatModels.Seed);
        Prefs.ChatModel = ChatModels.Auto; Prefs.ResolvedChatModel = "openai/gpt-oss-120b";
        Check("prefs active uses cached resolution", Prefs.ActiveChatModel == "openai/gpt-oss-120b");

        // 403 marks live in settings.json — snapshot them with the rest and restore below.
        var savedPrefs = Prefs.Snapshot();
        Prefs.ClearBlockedChatModels();
        Prefs.MarkChatModelBlocked("openai/gpt-oss-120b", "aaa");
        Check("blocked mark round-trip",
            Prefs.BlockedChatModels("aaa").SequenceEqual(new[] { "openai/gpt-oss-120b" }));
        Check("blocked marks don't cross keys", Prefs.BlockedChatModels("bbb").Count == 0);
        Prefs.MarkChatModelBlocked("qwen/qwen3.8-27b", "aaa");
        Prefs.MarkChatModelBlocked("qwen/qwen3.8-27b", "aaa");
        Check("blocked marks accumulate without duplicates", Prefs.BlockedChatModels("aaa").Count == 2);
        Prefs.MarkChatModelBlocked("openai/gpt-oss-20b", "bbb");
        Check("a mark for another key replaces the old key's marks",
            Prefs.BlockedChatModels("aaa").Count == 0 && Prefs.BlockedChatModels("bbb").Count == 1);
        Prefs.ClearBlockedChatModels();
        Check("blocked marks cleared", Prefs.BlockedChatModels("bbb").Count == 0);
        Prefs.MarkChatModelBlocked("openai/gpt-oss-120b", "");
        Check("no key → no marks", Prefs.BlockedChatModels("").Count == 0);
        Prefs.Restore(savedPrefs);
        Prefs.ChatModel = savedChat; Prefs.ResolvedChatModel = savedResolved;
        // --- Reasoning cleanup and the plausibility guard (spec §6.1) ---
        Check("strip removes a plain think block",
            GroqClient.StripReasoning("<think>размышляю</think>готовый текст") == "готовый текст");
        Check("strip is case-insensitive and takes attributes",
            GroqClient.StripReasoning("<Think type=\"x\">хм</THINK> текст") == "текст");
        Check("strip handles several blocks and newlines inside",
            GroqClient.StripReasoning("<think>раз\nдва</think>а<think>ещё\nблок</think>б") == "аб");
        // An unclosed tag means max_completion_tokens cut the answer mid-thought (spec §6.1).
        Check("strip drops everything after an unclosed tag",
            GroqClient.StripReasoning("текст <think>думаю и думаю") == "текст");
        Check("strip leaves an ordinary answer alone",
            GroqClient.StripReasoning("  привет kubectl  ") == "привет kubectl");
        // Boundary is measured off the original, not a hardcoded count (spec §6.1: len * 2 + 50).
        var guardSource = "коротко";
        Check("plausibility rejects empty and rambling answers",
            !GroqClient.IsPlausibleCorrection("исходный текст", "")
            && !GroqClient.IsPlausibleCorrection(guardSource, new string('x', guardSource.Length * 2 + 51)));
        Check("plausibility accepts a normal correction and the exact limit",
            GroqClient.IsPlausibleCorrection("привет кубер стил", "привет kubectl")
            && GroqClient.IsPlausibleCorrection(guardSource, new string('x', guardSource.Length * 2 + 50)));

        var savedLlm = Prefs.LlmPostProcess;
        Prefs.LlmPostProcess = !savedLlm;
        Check("prefs llmPostProcess round-trip", Prefs.LlmPostProcess == !savedLlm);
        Prefs.LlmPostProcess = savedLlm;

        // --- Reset-settings semantics (spec §11): vocabulary is user content, survives reset ---
        // Reset wipes the chat model and its cached resolution too, so snapshot both — otherwise
        // running the self-test silently drops a model the user picked by hand (spec §6.1).
        var rsChat = Prefs.ChatModel; var rsResolved = Prefs.ResolvedChatModel;
        var rsVocab = Prefs.Vocabulary; var rsLlm = Prefs.LlmPostProcess; var rsDays = Prefs.RetentionDays;
        Prefs.Vocabulary = "__voica_reset_test__"; Prefs.LlmPostProcess = true; Prefs.RetentionDays = 7;
        var keepVocab = Prefs.Vocabulary;
        Prefs.Reset(); Prefs.Vocabulary = keepVocab;   // the reset-settings flow
        Check("reset-settings keeps vocabulary, resets the rest",
            Prefs.Vocabulary == "__voica_reset_test__" && !Prefs.LlmPostProcess && Prefs.RetentionDays == 30);
        Prefs.Vocabulary = rsVocab; Prefs.LlmPostProcess = rsLlm; Prefs.RetentionDays = rsDays;
        Prefs.ChatModel = rsChat; Prefs.ResolvedChatModel = rsResolved;

        Check("groq network-error flag",
            new GroqException("x", isNetworkError: true).IsNetworkError && !new GroqException("y").IsNetworkError);

        // --- History export (spec §7) ---
        var exportRecords = new[]
        {
            new Transcription(2, DateTimeOffset.FromUnixTimeSeconds(1_800_000_000), "Привет, \"мир\"", "Russian", 2.5, null, "whisper-large-v3-turbo"),
            new Transcription(1, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), "Line, with comma", null, null, "a.wav", null),
        };
        Check("export extensions",
            HistoryExport.Extension(ExportFormat.Markdown) == ".md"
            && HistoryExport.Extension(ExportFormat.Csv) == ".csv"
            && HistoryExport.Extension(ExportFormat.Json) == ".json");

        var md = HistoryExport.Render(exportRecords, ExportFormat.Markdown);
        Check("export markdown structure",
            md.StartsWith("# Voica — history (2)") && md.Contains("## ")
            && md.Contains("_Russian · 2.5s · whisper-large-v3-turbo_") && md.Contains("Привет, \"мир\""));

        var csv = HistoryExport.Render(exportRecords, ExportFormat.Csv);
        Check("export csv header and escaping",
            csv.StartsWith("created_at,text,language,duration_sec,model\r\n")
            && csv.Contains("\"Привет, \"\"мир\"\"\"")          // quote + comma → quoted, quotes doubled
            && csv.Contains("\"Line, with comma\"")
            && csv.Contains(",2.50,"));
        Check("export csv encoding has BOM",
            HistoryExport.EncodingFor(ExportFormat.Csv).GetPreamble().Length == 3
            && HistoryExport.EncodingFor(ExportFormat.Markdown).GetPreamble().Length == 0);

        var json = HistoryExport.Render(exportRecords, ExportFormat.Json);
        Check("export json fields and omission",
            json.Contains("\"created_at\"") && json.Contains("\"duration_sec\": 2.5")
            && json.Contains("\"audio_filename\": \"a.wav\"")
            && !json.Contains("\"language\": null") && json.Contains("Привет"));
        Check("export json keys sorted",
            json.IndexOf("\"created_at\"", StringComparison.Ordinal) < json.IndexOf("\"id\"", StringComparison.Ordinal)
            && json.IndexOf("\"id\"", StringComparison.Ordinal) < json.IndexOf("\"text\"", StringComparison.Ordinal));
        Check("export suggested filename",
            HistoryExport.SuggestedFileName(ExportFormat.Json).StartsWith("voica-history-")
            && HistoryExport.SuggestedFileName(ExportFormat.Json).EndsWith(".json"));

        // --- Updater version comparison (spec §10) ---
        Check("update normalize v-prefix", Updater.Normalize("v0.5.0") == "0.5.0");
        Check("update isNewer patch", Updater.IsNewer("0.4.1", "0.4.0"));
        Check("update isNewer minor", Updater.IsNewer("0.5.0", "0.4.9"));
        Check("update not newer equal", !Updater.IsNewer("0.4.0", "0.4.0"));
        Check("update not newer older", !Updater.IsNewer("0.3.9", "0.4.0"));
        Check("update double-digit", Updater.IsNewer("0.10.0", "0.9.0"));

        // Release candidates (spec §13). The suffix must come off before the dots are counted,
        // and it decides only when the numbers tie.
        Check("a candidate's numbers survive the suffix",
            Updater.Core("v0.8.2-rc.1") == "0.8.2" && Updater.Candidate("v0.8.2-rc.1") == 1
            && Updater.Candidate("0.8.2") is null);
        Check("a candidate does not read as an older version",
            !Updater.IsNewer("0.8.1", "0.8.2-rc.1") && Updater.IsNewer("0.8.2-rc.1", "0.8.1"));
        Check("the release is newer than its own candidate",
            Updater.IsNewer("0.8.2", "0.8.2-rc.1") && !Updater.IsNewer("0.8.2-rc.1", "0.8.2"));
        Check("later candidates win, identical ones do not",
            Updater.IsNewer("0.8.2-rc.2", "0.8.2-rc.1")
            && !Updater.IsNewer("0.8.2-rc.1", "0.8.2-rc.2")
            && !Updater.IsNewer("0.8.2-rc.1", "0.8.2-rc.1"));

        // The daily window belongs to the ATTEMPT, not to its outcome (spec §10): in a closed
        // network the check fails every launch, and a slot taken only on success means a
        // twenty-second timeout at every start of every day.
        var lastCheckSnapshot = Prefs.LastUpdateCheck;
        var checkOnLaunchSnapshot = Prefs.CheckUpdatesOnLaunch;
        Prefs.CheckUpdatesOnLaunch = true;
        Prefs.LastUpdateCheck = null;
        Check("never checked means check now", Updater.ShouldCheckOnLaunch());
        Updater.TakeDailySlot();
        Check("taking the slot closes it for the day", !Updater.ShouldCheckOnLaunch());
        Prefs.LastUpdateCheck = DateTime.UtcNow - TimeSpan.FromHours(25);
        Check("the slot reopens after a day", Updater.ShouldCheckOnLaunch());
        Prefs.CheckUpdatesOnLaunch = false;
        Check("the launch check obeys its switch", !Updater.ShouldCheckOnLaunch());
        Prefs.CheckUpdatesOnLaunch = checkOnLaunchSnapshot;
        Prefs.LastUpdateCheck = lastCheckSnapshot;

        // --- Hotkey binding (spec §4) ---
        Check("hotkey default is ctrl+win (like Wispr Flow)",
            HotkeyBinding.Default.Ctrl && HotkeyBinding.Default.Win && HotkeyBinding.Default.IsChord);
        Check("hotkey parse legacy names",
            HotkeyBinding.Parse("RightAlt").MainVk == HotkeyBinding.VK_RMENU
            && HotkeyBinding.Parse("LeftAlt").MainVk == HotkeyBinding.VK_LMENU);
        var comboKey = new HotkeyBinding { Ctrl = true, Shift = true, MainVk = HotkeyBinding.VK_SPACE };
        Check("hotkey combo storage round-trip", HotkeyBinding.Parse(comboKey.ToStorage()) == comboKey);
        Check("hotkey combo display", comboKey.DisplayName() == "Ctrl+Shift+Space");
        Check("hotkey combo valid", comboKey.IsValid());
        // Two keys are a valid combination — one modifier plus a main key. Asked about directly:
        // three keys were never a requirement.
        Check("hotkey two-key combos are valid",
            new HotkeyBinding { Ctrl = true, MainVk = HotkeyBinding.VK_SPACE }.IsValid()
            && new HotkeyBinding { Alt = true, MainVk = 0x51 }.IsValid()          // Alt+Q
            && new HotkeyBinding { Win = true, MainVk = 0x5A }.IsValid());        // Win+Z
        Check("hotkey bare letter invalid",
 !(new HotkeyBinding { MainVk = 0x41 }).IsValid());        // bare 'A'
        Check("hotkey bare ctrl invalid", !(new HotkeyBinding { MainVk = HotkeyBinding.VK_LCONTROL }).IsValid());
        Check("hotkey bare capslock valid", new HotkeyBinding { MainVk = HotkeyBinding.VK_CAPITAL }.IsValid());
        Check("hotkey parse fallback to default", HotkeyBinding.Parse("garbage") == HotkeyBinding.Default);
        Check("hotkey presets include right alt and capslock",
            HotkeyBinding.Presets.Any(p => p.MainVk == HotkeyBinding.VK_RMENU)
            && HotkeyBinding.Presets.Any(p => p.MainVk == HotkeyBinding.VK_CAPITAL));

        var savedHotkey = Prefs.Hotkey;
        Prefs.Hotkey = comboKey;
        Check("prefs hotkey round-trip", Prefs.Hotkey == comboKey);
        Prefs.Hotkey = savedHotkey;

        Check("double-tap window is 0.35 s", HotkeyManager.DoubleTapWindow == TimeSpan.FromMilliseconds(350));
        var savedDoubleTap = Prefs.DoubleTapToStart;
        Prefs.DoubleTapToStart = !savedDoubleTap;
        Check("prefs doubleTap round-trip", Prefs.DoubleTapToStart == !savedDoubleTap);
        Prefs.DoubleTapToStart = savedDoubleTap;

        // --- Dictation overlay geometry / wave math (spec §4.2) ---
        Check("overlay centers on the work area",
            OverlayLayout.Left(workLeft: 0, workWidth: 1920, width: 200) == 860
            && OverlayLayout.Left(workLeft: -1920, workWidth: 1920, width: 200) == -1060);
        Check("overlay sits above the work area bottom",
            OverlayLayout.Top(workTop: 0, workHeight: 1040, height: 80, margin: 40) == 920);
        Check("overlay bar scale clamps to 0..1",
            OverlayLayout.BarScale(0) == 0 && OverlayLayout.BarScale(-1) == 0
            && OverlayLayout.BarScale(1) == 1 && OverlayLayout.BarScale(50) == 1);
        Check("overlay bar scale is monotonic and lifts quiet speech",
            OverlayLayout.BarScale(0.05) < OverlayLayout.BarScale(0.2)
            && OverlayLayout.BarScale(0.05) > 0.05);
        Check("overlay bar height spans min..max",
            OverlayLayout.BarHeight(0, 1) == OverlayLayout.MinBarHeight
            && OverlayLayout.BarHeight(1, 1) == OverlayLayout.MaxBarHeight
            && OverlayLayout.BarHeight(2, 1) == OverlayLayout.MaxBarHeight);
        Check("overlay wave has a symmetric 7-bar weight profile (macOS parity)",
            OverlayLayout.BarWeights.Length == 7
            && OverlayLayout.BarWeights[0] == OverlayLayout.BarWeights[6]
            && OverlayLayout.BarWeights[1] == OverlayLayout.BarWeights[5]
            && OverlayLayout.BarWeights[2] == OverlayLayout.BarWeights[4]
            && OverlayLayout.BarWeights[3] == 1.0);
        Check("overlay wave fits the 72 px well",
            OverlayLayout.BarWeights.Length * (OverlayLayout.BarWidth + OverlayLayout.BarGap) <= 72);

        var savedOverlay = Prefs.ShowOverlay;
        Prefs.ShowOverlay = !savedOverlay;
        Check("prefs showOverlay round-trip", Prefs.ShowOverlay == !savedOverlay);
        Prefs.ShowOverlay = savedOverlay;

        // --- AutoInsert native INPUT struct size (regression guard for SendInput) ---
        Check("INPUT struct size matches arch",
            AutoInsert.NativeInputSize == (Environment.Is64BitProcess ? 40 : 28));

        // --- Offthekeys additions ---
        SelfTestDictate.RunPure(Check, SpeechGate.ModelPath(), Path.Combine(AppContext.BaseDirectory, "fixtures"));
        // Verify the actual loaded DLLs after the real VAD fixture tests, including
        // in the extracted single-file release. No accidental fallback to the TTS build.
        if (OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture
            == System.Runtime.InteropServices.Architecture.X64)
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            bool LoadedHash(string name, string expected)
            {
                foreach (System.Diagnostics.ProcessModule module in process.Modules)
                    if (string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase))
                    {
                        using var stream = File.OpenRead(module.FileName);
                        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))
                            .Equals(expected, StringComparison.OrdinalIgnoreCase);
                    }
                return false;
            }
            Check("native VAD: loaded pinned no-TTS sherpa", LoadedHash("sherpa-onnx-c-api.dll",
                "f59c9bd62354daf198f9a464d3447e63940b88d75bb18547e37cc7638781533f"));
            Check("native VAD: unchanged ONNX Runtime", LoadedHash("onnxruntime.dll",
                "756c938b0f2d14c45c7ad469c6429041d7e905ee6c6ad6049aa67ce937567e97"));
        }
        SelfTestDictate.RunApp(Check);

        // --- Prefs round-trip (restore originals) ---
        var savedDays = Prefs.RetentionDays;
        Prefs.RetentionDays = 7;
        Check("prefs retentionDays round-trip", Prefs.RetentionDays == 7);
        Prefs.RetentionDays = savedDays;

        var savedOutput = Prefs.Output;
        Prefs.Output = OutputMode.Window;
        Check("prefs output round-trip", Prefs.Output == OutputMode.Window);
        Prefs.Output = savedOutput;

        var savedMode = Prefs.Mode;
        Prefs.Mode = DictationMode.Ptt;
        Check("prefs mode round-trip", Prefs.Mode == DictationMode.Ptt);
        Prefs.Mode = savedMode;

        var savedVocab = Prefs.Vocabulary;
        Prefs.Vocabulary = "test-term";
        Check("prefs vocabulary round-trip", Prefs.Vocabulary == "test-term");
        Prefs.Vocabulary = savedVocab;

        var savedNotify = Prefs.NotifyOnInsert;
        Prefs.NotifyOnInsert = !savedNotify;
        Check("prefs notifyOnInsert round-trip", Prefs.NotifyOnInsert == !savedNotify);
        Prefs.NotifyOnInsert = savedNotify;

        // --- Prefs.Reset() yields the Windows defaults (spec §4/§5/§8/§11) ---
        var snapMode = Prefs.Mode; var snapHotkey = Prefs.Hotkey; var snapOut = Prefs.Output;
        var snapDays = Prefs.RetentionDays; var snapStore = Prefs.StoreAudio; var snapHistory = Prefs.StoreHistory;
        var snapVocab2 = Prefs.Vocabulary; var snapCheck = Prefs.CheckUpdatesOnLaunch;
        var snapOverlay = Prefs.ShowOverlay; var snapTap = Prefs.DoubleTapToStart;
        var snapNotify = Prefs.NotifyOnInsert;
        var snapChat = Prefs.ChatModel; var snapResolved = Prefs.ResolvedChatModel;
        Prefs.Reset();
        Check("reset yields windows defaults",
            Prefs.Mode == DictationMode.Hybrid && Prefs.Hotkey == HotkeyBinding.Default
            && Prefs.Output == OutputMode.Insert && Prefs.RetentionDays == 30
            && !Prefs.StoreAudio && !Prefs.StoreHistory && Prefs.ClipboardHistory && !Prefs.WipePending && Prefs.Vocabulary == "" && Prefs.CheckUpdatesOnLaunch
            && !Prefs.NotifyOnInsert && !Prefs.LlmPostProcess
            && Prefs.SttModel == GroqClient.DefaultSttModel && Prefs.Language == "auto"
            && Prefs.DoubleTapToStart && Prefs.ShowOverlay
            // The term rules are on by default (spec §6.2); AI smoothing is off.
            && Prefs.FixTermsByRules
            // The system proxy is used by default (spec §9.5) — that is what .NET does anyway.
            && Prefs.UseSystemProxy
            // Offthekeys: clipboard given back, trailing space, Dictate's silence gate, bubble on.
            && !Prefs.KeepTextInClipboard && Prefs.AppendSpace
            && Prefs.SkipSilentRecordings && Prefs.TrimSilentGaps && Prefs.BubbleAlwaysVisible);
        Prefs.Mode = snapMode; Prefs.Hotkey = snapHotkey; Prefs.Output = snapOut;
        Prefs.RetentionDays = snapDays; Prefs.StoreAudio = snapStore; Prefs.StoreHistory = snapHistory;
        Prefs.Vocabulary = snapVocab2; Prefs.CheckUpdatesOnLaunch = snapCheck;
        Prefs.ShowOverlay = snapOverlay; Prefs.DoubleTapToStart = snapTap;
        Prefs.NotifyOnInsert = snapNotify;
        Prefs.ChatModel = snapChat; Prefs.ResolvedChatModel = snapResolved;

        // --- KeyStore round-trip (restore the exact original file, if any) ---
        var savedKey = KeyStore.Load();
        var savedCred = System.IO.File.Exists(Paths.CredentialsFile)
            ? System.IO.File.ReadAllBytes(Paths.CredentialsFile) : null;
        KeyStore.Save("voica-selftest-key");
        Check("keystore save/load", KeyStore.Load() == "voica-selftest-key");
        if (savedCred is not null) System.IO.File.WriteAllBytes(Paths.CredentialsFile, savedCred);
        else KeyStore.Delete();
        Check("keystore restored", KeyStore.Load() == savedKey);

        // --- Store: insert/delete round-trip, count unchanged (spec §7) ---
        using (var sqlite = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
        {
            sqlite.Open();
            using var command = sqlite.CreateCommand();
            command.CommandText = "SELECT sqlite_version()";
            var version = command.ExecuteScalar()?.ToString();
            Check("SQLite runtime patched", Version.TryParse(version, out var sqliteVersion)
                && sqliteVersion >= new Version(3, 50, 2));
        }
        int before = Store.Shared.Count();
        var id = Store.Shared.Insert("__voica_selftest__", "ru", 1.0, "test", null);
        Check("store insert", id is not null && Store.Shared.All().Any(t => t.Id == id.Value));
        if (id is not null) Store.Shared.Delete(id.Value);
        Check("store delete", id is not null && Store.Shared.All().All(t => t.Id != id.Value));
        Check("store count unchanged", Store.Shared.Count() == before);

        // --- Store: concurrent stress — serialized access must not corrupt (spec §7) ---
        int stressBefore = Store.Shared.Count();
        var stressIds = new ConcurrentBag<long>();
        Parallel.For(0, 50, i =>
        {
            var sid = Store.Shared.Insert($"__voica_stress__{i}", null, null, "stress", null);
            if (sid is not null) stressIds.Add(sid.Value);
            _ = Store.Shared.All();   // read concurrently with others' inserts
        });
        Check("store concurrent inserts", stressIds.Count == 50);
        // Batch delete doubles as the cleanup for the stress rows (spec §7).
        int batchDeleted = Store.Shared.DeleteMany(stressIds.ToList());
        Check("store batch delete removes the whole selection",
            batchDeleted == stressIds.Count && Store.Shared.Count() == stressBefore);
        Check("store batch delete on empty list is a no-op", Store.Shared.DeleteMany(Array.Empty<long>()) == 0);

        // --- raw_text: engine text before correction (spec §7) ---
        var rawId = Store.Shared.Insert("исправленный текст", null, null, "test", null,
            rawText: "сырой текст");
        var rawRow = rawId is null ? null : Store.Shared.All().FirstOrDefault(t => t.Id == rawId.Value);
        Check("store keeps raw_text when correction changed the text",
            rawRow?.RawText == "сырой текст" && rawRow.Text == "исправленный текст");
        if (rawId is not null) Store.Shared.Delete(rawId.Value);

        var sameId = Store.Shared.Insert("одинаковый текст", null, null, "test", null,
            rawText: "одинаковый текст");
        var sameRow = sameId is null ? null : Store.Shared.All().FirstOrDefault(t => t.Id == sameId.Value);
        Check("store drops raw_text when nothing changed", sameRow is not null && sameRow.RawText is null);
        if (sameId is not null) Store.Shared.Delete(sameId.Value);

        // The column must appear in databases created before it existed: CREATE TABLE IF NOT
        // EXISTS leaves an old table alone, so the migration is what carries them (spec §7).
        var legacyDb = Path.Combine(Path.GetTempPath(), $"voica-legacy-{Guid.NewGuid():N}.sqlite");
        try
        {
            using (var legacy = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={legacyDb}"))
            {
                legacy.Open();
                using var create = legacy.CreateCommand();
                create.CommandText = """
                    CREATE TABLE transcriptions (
                        id INTEGER PRIMARY KEY AUTOINCREMENT, created_at INTEGER NOT NULL,
                        text TEXT NOT NULL, language TEXT, duration_sec REAL,
                        audio_filename TEXT, model TEXT);
                    """;
                create.ExecuteNonQuery();
            }
            Check("legacy database gains raw_text and survives a second run",
                Store.MigrateRawText(legacyDb) && Store.MigrateRawText(legacyDb)
                && Store.HasRawTextColumn(legacyDb));
        }
        finally
        {
            try { File.Delete(legacyDb); } catch { }
        }

        var rawJson = HistoryExport.Render(
            new[] { new Transcription(7, DateTimeOffset.UnixEpoch, "итог", null, null, null, "m", "сырое") },
            ExportFormat.Json);
        Check("json export carries raw_text, csv header does not",
            rawJson.Contains("raw_text")
            && !HistoryExport.Render(Array.Empty<Transcription>(), ExportFormat.Csv).Contains("raw_text"));
        Check("json export omits raw_text when there is none",
            !HistoryExport.Render(
                new[] { new Transcription(8, DateTimeOffset.UnixEpoch, "итог", null, null, null, "m") },
                ExportFormat.Json).Contains("raw_text"));

        // Audio retention (spec §8): a stored recording keeps its file next to the record.
        var savedStoreAudio = Prefs.StoreAudio;
        Prefs.StoreAudio = true;
        var keepWav = Path.Combine(Paths.AudioDir, $"rec-selftest-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(keepWav, new byte[2048]);
        var keepId = Store.Shared.Insert("__voica_audio_selftest__", null, null, "test", keepWav);
        var keepRow = keepId is null ? null : Store.Shared.All().FirstOrDefault(t => t.Id == keepId.Value);
        Check("store keeps audio when enabled",
            keepRow?.AudioPath is not null && File.Exists(keepRow.AudioPath));

        // Retention must NOT be exercised with a future cutoff here: this runs against the real
        // database, and that would delete every stored recording the user owns. Only verify that a
        // past cutoff is a no-op; the destructive path is covered by the app's launch cleanup.
        int purged = Store.Shared.PurgeAudioOlderThan(DateTimeOffset.FromUnixTimeSeconds(0));
        var keepRow2 = keepId is null ? null : Store.Shared.All().FirstOrDefault(t => t.Id == keepId.Value);
        Check("retention past cutoff is a no-op",
            purged == 0 && keepRow2?.AudioFilename is not null && File.Exists(keepWav));
        // Leftovers of an unfinished dictation go at launch; a recording the history points at stays.
        var orphanWav = Path.Combine(Paths.AudioDir, $"rec-selftest-orphan-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(orphanWav, new byte[2048]);
        int orphansDeleted = Store.Shared.DeleteOrphanAudio();
        Check("orphan audio deleted, referenced audio kept",
            orphansDeleted >= 1 && !File.Exists(orphanWav) && File.Exists(keepWav));
        if (keepId is not null) Store.Shared.Delete(keepId.Value);   // also removes its audio file

        Prefs.StoreAudio = false;
        var dropWav = Path.Combine(Paths.AudioDir, $"rec-selftest-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(dropWav, new byte[2048]);
        var dropId = Store.Shared.Insert("__voica_noaudio_selftest__", null, null, "test", dropWav);
        var dropRow = dropId is null ? null : Store.Shared.All().FirstOrDefault(t => t.Id == dropId.Value);
        Check("store drops audio when disabled",
            dropRow is not null && dropRow.AudioFilename is null && !File.Exists(dropWav));
        if (dropId is not null) Store.Shared.Delete(dropId.Value);

        Prefs.StoreAudio = savedStoreAudio;

        Console.WriteLine($"Result: {passed} passed, {failed} failed");
        return failed == 0;
        }
        finally
        {
            Prefs.Restore(settingsSnapshot);
        }
    }
}
