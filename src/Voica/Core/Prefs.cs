using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voica;

/// <summary>
/// Application settings persisted as JSON at %APPDATA%\Voica\settings.json.
/// Defaults follow the spec; the Windows hotkey/mode defaults differ from macOS
/// intentionally (spec §4): Toggle + Right Alt. Key storage is separate (see <see cref="KeyStore"/>).
/// </summary>
public static class Prefs
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private static Data _data = Load();   // after JsonOptions: static fields initialize in text order

    /// <summary>Backing data; property initializers double as defaults for missing JSON members.</summary>
    private sealed class Data
    {
        public int RetentionDays { get; set; } = 30;             // spec §8
        public bool StoreHistory { get; set; } = false;          // maximum privacy: no dictation text kept on disk
        public bool StoreAudio { get; set; } = false;            // maximum privacy: no recordings kept on disk
        public string DictationMode { get; set; } = "hybrid";    // hold + double tap (Offthekeys default)
        public string Hotkey { get; set; } = "";                 // binding storage form; "" = default
        public string HotkeyKey { get; set; } = "";              // legacy fixed-list value (migrated)
        public string OutputMode { get; set; } = "insert";       // spec §5
        public bool CheckUpdatesOnLaunch { get; set; } = true;   // spec §10
        public long LastUpdateCheckUnix { get; set; } = 0;       // 0 = never
        public string Vocabulary { get; set; } = "";             // spec §6
        public bool LlmPostProcess { get; set; } = false;        // spec §6.1, opt-in
        public string ChatModel { get; set; } = ChatModels.Auto;         // spec §6.1: "auto" | model id
        public string ResolvedChatModel { get; set; } = ChatModels.Seed; // cached resolution
        public List<string> BlockedChatModels { get; set; } = new();     // spec §6.1: 403 marks…
        public string BlockedChatModelsKey { get; set; } = "";           // …for this key fingerprint
        public bool DoubleTapToStart { get; set; } = true;        // spec §4 (Toggle mode)
        public string SttModel { get; set; } = GroqClient.DefaultSttModel;   // spec §2
        public string Language { get; set; } = "auto";           // spec §2: "auto" | "ru" | "en"
        public bool NotifyOnInsert { get; set; } = false;        // balloons after a dictation (Inserted, No speech): off
        public bool KeepTextInClipboard { get; set; } = false;   // Offthekeys: what you had copied comes back
        public bool ClipboardHistory { get; set; } = true;       // dictations show up in Win+V like anything copied
        public bool AppendSpace { get; set; } = true;            // a space after each dictation
        public bool ShowOverlay { get; set; } = true;            // spec §4.2, on by default
        public bool BubbleAlwaysVisible { get; set; } = true;    // the dictation bubble stays on screen when idle
        public string BubbleStyle { get; set; } = "orb";         // designs 1–6, see BubbleStyles
        public string BubbleAccent { get; set; } = "";           // "#RRGGBB"; "" = the style's own colour
        public int? BubbleLeft { get; set; }                     // physical pixels; null = bottom center
        public int? BubbleTop { get; set; }

        // Rules that change words each get their own switch (spec §6.2/§6.3/§6.4): without one, a
        // rule that ever gets somebody's words wrong could only be escaped by updating the app.
        public bool SkipSilentRecordings { get; set; } = true;    // Dictate 6.4.0 default: no speech → nothing sent
        public bool TrimSilentGaps { get; set; } = true;          // Dictate 6.4.0 default: pauses > 2 s → 400 ms
        public bool FixTermsByRules { get; set; } = true;         // spec §6.2, on by default

        // Spec §9.5: the app must work where the only way out is a proxy. Routing already works —
        // .NET reads the system settings itself — so this switch exists for the opposite case: a
        // proxy left misconfigured in the system blocks the app, and turning it off goes direct.
        public bool UseSystemProxy { get; set; } = true;          // spec §9.5, on by default

        // One-time migrations of settings files written by older versions. Missing in the JSON = 0.
        public int Revision { get; set; } = 0;
        public bool WipePending { get; set; } = false;          // revision 2: delete stored dictations at next launch
    }

    /// <summary>The settings revision this version writes; see <see cref="Migrate"/>.</summary>
    private const int CurrentRevision = 2;

    private static Data Load()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
            {
                var json = File.ReadAllText(Paths.SettingsFile);
                var data = JsonSerializer.Deserialize<Data>(json, JsonOptions);
                if (data is not null)
                {
                    if (Migrate(data)) TrySave(data);
                    return data;
                }
            }
        }
        catch
        {
            // Corrupt/unreadable settings fall back to defaults rather than crashing.
        }
        return new Data { Revision = CurrentRevision };
    }

    /// <summary>
    /// Brings a settings file from an older version up to date. Returns true when something changed.
    /// Save() writes every member, so a changed default never reaches people who already have the file:
    /// 1.0.0/1.0.1 stored NotifyOnInsert = true, and 1.0.2's "notifications off" only applied to new installs.
    /// </summary>
    private static bool Migrate(Data data)
    {
        if (data.Revision >= CurrentRevision) return false;
        if (data.Revision < 1) data.NotifyOnInsert = false;   // Windows notifications after a dictation: off
        if (data.Revision < 2)
        {
            // Maximum privacy (1.1.1): nothing of a dictation stays on disk unless switched on, and what older
            // versions stored (every text, 30 days of audio) is deleted once at the next launch.
            data.StoreHistory = false;
            data.StoreAudio = false;
            data.WipePending = true;
        }
        data.Revision = CurrentRevision;
        return true;
    }

    private static void TrySave(Data data)
    {
        try
        {
            Paths.EnsureCreated();
            File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(data, JsonOptions));
        }
        catch { /* the migration is applied in memory either way */ }
    }

    private static void Save()
    {
        Paths.EnsureCreated();
        var json = JsonSerializer.Serialize(_data, JsonOptions);
        File.WriteAllText(Paths.SettingsFile, json);
    }

    // --- Typed accessors ---

    public static int RetentionDays
    {
        get { lock (Gate) return _data.RetentionDays; }
        set { lock (Gate) { _data.RetentionDays = value; Save(); } }
    }

    /// <summary>
    /// Dictations land in the Windows clipboard history (Win+V) exactly like text you copy yourself — and, only if
    /// cloud clipboard is switched on in Windows, are synced like it. Off: marked so Windows records nothing.
    /// </summary>
    public static bool ClipboardHistory
    {
        get { lock (Gate) return _data.ClipboardHistory; }
        set { lock (Gate) { _data.ClipboardHistory = value; Save(); } }
    }

    /// <summary>Keep dictations (text) in History. Off by default: nothing of a dictation stays on disk.</summary>
    public static bool StoreHistory
    {
        get { lock (Gate) return _data.StoreHistory; }
        set { lock (Gate) { _data.StoreHistory = value; Save(); } }
    }

    /// <summary>Stored dictations of an older version still have to be deleted (see Migrate).</summary>
    public static bool WipePending
    {
        get { lock (Gate) return _data.WipePending; }
        set { lock (Gate) { _data.WipePending = value; Save(); } }
    }

    public static bool StoreAudio
    {
        get { lock (Gate) return _data.StoreAudio; }
        set { lock (Gate) { _data.StoreAudio = value; Save(); } }
    }

    public static DictationMode Mode
    {
        get
        {
            lock (Gate) return _data.DictationMode.ToLowerInvariant() switch
            {
                "ptt" => DictationMode.Ptt,
                "toggle" => DictationMode.Toggle,
                _ => DictationMode.Hybrid,
            };
        }
        set
        {
            lock (Gate)
            {
                _data.DictationMode = value switch { DictationMode.Ptt => "ptt", DictationMode.Toggle => "toggle", _ => "hybrid" };
                Save();
            }
        }
    }

    public static HotkeyBinding Hotkey
    {
        get
        {
            lock (Gate)
            {
                if (!string.IsNullOrWhiteSpace(_data.Hotkey))
                    return HotkeyBinding.Parse(_data.Hotkey);

                // Migrate legacy fixed-list value (RightAlt/LeftAlt/…); anything else → default.
                return _data.HotkeyKey.Trim().ToLowerInvariant() switch
                {
                    "leftalt" => new HotkeyBinding { MainVk = HotkeyBinding.VK_LMENU },
                    _ => HotkeyBinding.Default,
                };
            }
        }
        set { lock (Gate) { _data.Hotkey = value.ToStorage(); Save(); } }
    }

    public static OutputMode Output
    {
        get { lock (Gate) return _data.OutputMode.Equals("window", StringComparison.OrdinalIgnoreCase) ? OutputMode.Window : OutputMode.Insert; }
        set { lock (Gate) { _data.OutputMode = value == OutputMode.Window ? "window" : "insert"; Save(); } }
    }

    public static bool CheckUpdatesOnLaunch
    {
        get { lock (Gate) return _data.CheckUpdatesOnLaunch; }
        set { lock (Gate) { _data.CheckUpdatesOnLaunch = value; Save(); } }
    }

    /// <summary>Last update-check moment (for the once-a-day throttle, spec §10). Null = never.</summary>
    public static DateTime? LastUpdateCheck
    {
        get { lock (Gate) return _data.LastUpdateCheckUnix == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(_data.LastUpdateCheckUnix).UtcDateTime; }
        set { lock (Gate) { _data.LastUpdateCheckUnix = value is null ? 0 : new DateTimeOffset(value.Value.ToUniversalTime()).ToUnixTimeSeconds(); Save(); } }
    }

    public static string Vocabulary
    {
        get { lock (Gate) return _data.Vocabulary; }
        set { lock (Gate) { _data.Vocabulary = value ?? ""; Save(); } }
    }

    /// <summary>Require a double tap to start recording in Toggle mode (spec §4, default on).</summary>
    public static bool DoubleTapToStart
    {
        get { lock (Gate) return _data.DoubleTapToStart; }
        set { lock (Gate) { _data.DoubleTapToStart = value; Save(); } }
    }

    /// <summary>Cloud speech-to-text model (spec §2). Unknown stored values fall back to the default.</summary>
    public static string SttModel
    {
        get { lock (Gate) return GroqClient.NormalizeSttModel(_data.SttModel); }
        set { lock (Gate) { _data.SttModel = GroqClient.NormalizeSttModel(value); Save(); } }
    }

    /// <summary>Recognition language for the cloud engine (spec §2): "auto" (default), "ru" or "en".</summary>
    public static string Language
    {
        get { lock (Gate) return GroqClient.NormalizeLanguage(_data.Language); }
        set { lock (Gate) { _data.Language = GroqClient.NormalizeLanguage(value); Save(); } }
    }

    /// <summary>Whether to fix vocabulary terms via the Groq LLM after transcription (spec §6.1, opt-in).</summary>
    public static bool LlmPostProcess
    {
        get { lock (Gate) return _data.LlmPostProcess; }
        set { lock (Gate) { _data.LlmPostProcess = value; Save(); } }
    }

    /// <summary>Recordings without speech are not sent to Groq (Dictate's silence gate, on by default).</summary>
    public static bool SkipSilentRecordings
    {
        get { lock (Gate) return _data.SkipSilentRecordings; }
        set { lock (Gate) { _data.SkipSilentRecordings = value; Save(); } }
    }

    /// <summary>Pauses longer than 2 s are cut to 400 ms before upload (Dictate's trimming, on by default).</summary>
    public static bool TrimSilentGaps
    {
        get { lock (Gate) return _data.TrimSilentGaps; }
        set { lock (Gate) { _data.TrimSilentGaps = value; Save(); } }
    }

    /// <summary>Whether vocabulary terms are fixed by rule (spec §6.2, on by default).</summary>
    public static bool FixTermsByRules
    {
        get { lock (Gate) return _data.FixTermsByRules; }
        set { lock (Gate) { _data.FixTermsByRules = value; Save(); } }
    }

    /// <summary>Whether requests go through the system proxy (spec §9.5, on by default).</summary>
    public static bool UseSystemProxy
    {
        get { lock (Gate) return _data.UseSystemProxy; }
        set { lock (Gate) { _data.UseSystemProxy = value; Save(); } }
    }

    /// <summary>
    /// Chat model for AI term correction (spec §6.1): <c>"auto"</c> (default) or an explicit id.
    /// Models Groq has retired are migrated back to "auto" on read.
    /// </summary>
    public static string ChatModel
    {
        get
        {
            lock (Gate)
            {
                var v = _data.ChatModel;
                if (string.IsNullOrWhiteSpace(v) || RetiredChatModels.Contains(v)) return ChatModels.Auto;
                return v;
            }
        }
        set { lock (Gate) { _data.ChatModel = string.IsNullOrWhiteSpace(value) ? ChatModels.Auto : value; Save(); } }
    }

    /// <summary>
    /// Models Groq has withdrawn; a saved choice pointing at one falls back to "auto" and a cached
    /// resolution falls back to the seed (spec §6.1). The list is maintained by hand and grows as
    /// models are retired — self-healing on a 404 is not enough on its own, or a user whose manual
    /// pick is dead would pay one failed request on every single dictation.
    /// </summary>
    private static readonly string[] RetiredChatModels =
    {
        "qwen/qwen3-32b",
        "llama-3.3-70b-versatile",   // withdrawn by Groq 2026-08-16
        "qwen/qwen3.6-27b",          // switched off by Groq 2026-09-14 → qwen/qwen3.8-27b
        "gemma2-9b-it",              // decommissioned: answers 400 model_decommissioned, not 404
    };

    /// <summary>Last successfully resolved chat model — used offline and on first run (spec §6.1).</summary>
    public static string ResolvedChatModel
    {
        get
        {
            lock (Gate)
            {
                var v = _data.ResolvedChatModel;
                return string.IsNullOrWhiteSpace(v) || RetiredChatModels.Contains(v) ? ChatModels.Seed : v;
            }
        }
        set { lock (Gate) { _data.ResolvedChatModel = value; Save(); } }
    }

    /// <summary>
    /// Models the key with this fingerprint got a 403 on (spec §6.1): Groq serves them, the
    /// organisation has not enabled them. Empty for any other key — marks never cross keys — and
    /// for no key at all. See <see cref="ChatModels.Resolve"/> for how they are used.
    /// </summary>
    public static IReadOnlyCollection<string> BlockedChatModels(string fingerprint)
    {
        lock (Gate)
        {
            if (fingerprint.Length == 0 || _data.BlockedChatModelsKey != fingerprint) return Array.Empty<string>();
            return _data.BlockedChatModels?.ToArray() ?? Array.Empty<string>();
        }
    }

    /// <summary>Marks a model refused (403) for this key; a mark for another key is replaced.</summary>
    public static void MarkChatModelBlocked(string model, string fingerprint)
    {
        if (fingerprint.Length == 0 || string.IsNullOrWhiteSpace(model)) return;
        lock (Gate)
        {
            if (_data.BlockedChatModelsKey != fingerprint || _data.BlockedChatModels is null)
            {
                _data.BlockedChatModels = new List<string>();
                _data.BlockedChatModelsKey = fingerprint;
            }
            if (!_data.BlockedChatModels.Contains(model)) _data.BlockedChatModels.Add(model);
            Save();
        }
    }

    /// <summary>
    /// Drops every 403 mark (spec §6.1). The check in Settings does this before it probes — a mark
    /// is not forever, or a model enabled in the console after the refusal would stay shunned
    /// until the app was reinstalled.
    /// </summary>
    public static void ClearBlockedChatModels()
    {
        lock (Gate)
        {
            if ((_data.BlockedChatModels?.Count ?? 0) == 0 && string.IsNullOrEmpty(_data.BlockedChatModelsKey)) return;
            _data.BlockedChatModels = new List<string>();
            _data.BlockedChatModelsKey = "";
            Save();
        }
    }

    /// <summary>The model actually sent to Groq: an explicit choice, else the cached resolution.</summary>
    public static string ActiveChatModel
    {
        get
        {
            var chosen = ChatModel;
            return chosen == ChatModels.Auto ? ResolvedChatModel : chosen;
        }
    }

    /// <summary>
    /// Whether the dictation stays in the clipboard after delivery (spec §5). On is the long-standing
    /// behaviour — the text is the fallback when there was no field to insert into. Off, the clipboard
    /// is only borrowed for the paste and the previous contents come back (see <see cref="ClipboardKeeper"/>).
    /// </summary>
    public static bool KeepTextInClipboard
    {
        get { lock (Gate) return _data.KeepTextInClipboard; }
        set { lock (Gate) { _data.KeepTextInClipboard = value; Save(); } }
    }

    /// <summary>Append a space after the inserted dictation so consecutive dictations do not run together.</summary>
    public static bool AppendSpace
    {
        get { lock (Gate) return _data.AppendSpace; }
        set { lock (Gate) { _data.AppendSpace = value; Save(); } }
    }

    /// <summary>Whether to show the "Inserted" balloon after a successful insert.</summary>
    public static bool NotifyOnInsert
    {
        get { lock (Gate) return _data.NotifyOnInsert; }
        set { lock (Gate) { _data.NotifyOnInsert = value; Save(); } }
    }

    /// <summary>
    /// Show the floating dictation capsule at the bottom of the screen (spec §4.2, default on).
    /// While it is on the tray icon stays neutral; off falls back to the icon-only indication.
    /// </summary>
    public static bool ShowOverlay
    {
        get { lock (Gate) return _data.ShowOverlay; }
        set { lock (Gate) { _data.ShowOverlay = value; Save(); } }
    }

    /// <summary>The bubble stays on screen while idle; a click on it starts or stops a dictation.</summary>
    public static bool BubbleAlwaysVisible
    {
        get { lock (Gate) return _data.BubbleAlwaysVisible; }
        set { lock (Gate) { _data.BubbleAlwaysVisible = value; Save(); } }
    }

    /// <summary>The bubble's look (designs 1–6).</summary>
    public static BubbleStyle BubbleStyleChoice
    {
        get { lock (Gate) return BubbleStyles.Parse(_data.BubbleStyle); }
        set { lock (Gate) { _data.BubbleStyle = BubbleStyles.ToStorage(value); Save(); } }
    }

    /// <summary>The bubble's colour as "#RRGGBB"; empty means the chosen style's own colour.</summary>
    public static string BubbleAccent
    {
        get { lock (Gate) return _data.BubbleAccent ?? ""; }
        set { lock (Gate) { _data.BubbleAccent = value ?? ""; Save(); } }
    }

    /// <summary>Where the user put the bubble (top-left, physical pixels), or null for the default spot.</summary>
    public static (int Left, int Top)? BubblePosition
    {
        get { lock (Gate) return _data.BubbleLeft is int l && _data.BubbleTop is int t ? (l, t) : null; }
        set { lock (Gate) { _data.BubbleLeft = value?.Left; _data.BubbleTop = value?.Top; Save(); } }
    }

    /// <summary>
    /// Serializes every setting — used by the self-test, which mutates real settings and must put
    /// them back. Field-by-field restore was tried and failed: Reset() clears 18 settings while the
    /// test remembered 12, so each run silently switched AI correction off on the user's machine.
    /// A whole-object snapshot has nothing to forget.
    /// </summary>
    public static string Snapshot()
    {
        lock (Gate) return JsonSerializer.Serialize(_data, JsonOptions);
    }

    /// <summary>Restores a <see cref="Snapshot"/>, in memory and on disk.</summary>
    public static void Restore(string snapshot)
    {
        lock (Gate)
        {
            var data = JsonSerializer.Deserialize<Data>(snapshot, JsonOptions);
            if (data is null) return;
            _data = data;
            Save();
        }
    }

    /// <summary>Resets all settings to defaults (for Delete all data, spec §11).</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            _data = new Data { Revision = CurrentRevision };   // a reset file must not be migrated again
            Save();
        }
    }
}
