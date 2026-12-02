using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Voica;

/// <summary>
/// Orchestrates the dictation loop and state machine (spec §4): idle → recording →
/// transcribing → idle. Wires the hotkey to the recorder, Groq, and text delivery.
/// Lives on the UI thread; its events are raised there.
/// </summary>
public sealed class DictationController : IDisposable
{
    private readonly HotkeyManager _hotkey = new();
    private readonly Recorder _recorder = new();
    private readonly Dispatcher _dispatcher;

    private DictationState _state = DictationState.Idle;

    /// <summary>Raised when the state changes (for the tray icon).</summary>
    public event Action<DictationState>? StateChanged;
    /// <summary>Raised with a user-facing error message.</summary>
    public event Action<string>? Error;
    /// <summary>Raised with a low-severity informational message.</summary>
    public event Action<string>? Notice;
    /// <summary>Raised with recognized text when the output mode is Window.</summary>
    public event Action<string>? ResultReady;
    /// <summary>The cloud engine is chosen and no key is set — raised INSTEAD of starting (spec §9).</summary>
    public event Action? KeyMissing;

    public DictationController(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _hotkey.Started += OnPttStart;
        _hotkey.Stopped += OnPttStop;
        _hotkey.Toggled += OnToggle;
        _hotkey.Cancelled += OnHotkeyCancel;
        _hotkey.HandsFreeStarted += OnPttStart;
        _recorder.CaptureLost += OnCaptureLost;
    }

    public DictationState State => _state;

    /// <summary>Current microphone peak (0..1) for the overlay wave (spec §4.2); 0 unless recording.</summary>
    public double InputLevel => _recorder.Level;

    /// <summary>Installs the hotkey and applies current settings.</summary>
    public void Start()
    {
        ApplySettings();
        _hotkey.Start();
    }

    /// <summary>Re-reads hotkey mode/key from settings (call after Settings changes).</summary>
    public void ApplySettings()
    {
        _hotkey.Mode = Prefs.Mode;
        _hotkey.Binding = Prefs.Hotkey;
        _hotkey.DoubleTapToStart = Prefs.DoubleTapToStart;
        _hotkey.IsIdle = () => _state == DictationState.Idle;
        _hotkey.ResetTrigger();
        _hotkeyOwns = false;
    }

    /// <summary>The running recording was started by the hotkey (a tap may then throw it away).</summary>
    private bool _hotkeyOwns;

    private void OnPttStart()
    {
        if (_state == DictationState.Idle) BeginRecording();
        else if (_state == DictationState.Recording) return;   // started elsewhere; the release decides
        _hotkeyOwns = _state == DictationState.Recording;
        // Not idle (still transcribing) or the start failed (no key, no microphone): the hotkey must not stay
        // in a hands-free state that the next press would "end".
        if (!_hotkeyOwns) _hotkey.StartRefused();
    }

    private void OnPttStop()
    {
        _hotkeyOwns = false;
        if (_state == DictationState.Recording) _ = EndRecordingAndTranscribeAsync();
    }

    /// <summary>
    /// Hybrid: the press was a tap or a shortcut. A capture the hotkey started is thrown away silently; a
    /// recording started from the bubble or the tray is stopped and transcribed instead — a tap on the hotkey
    /// during it means "done", and throwing away someone's dictation on a key press would cost the dictation.
    /// </summary>
    private void OnHotkeyCancel()
    {
        if (_state != DictationState.Recording) return;
        bool owned = _hotkeyOwns;
        _hotkeyOwns = false;
        if (owned) CancelCore();
        else _ = EndRecordingAndTranscribeAsync();
    }

    private void OnToggle()
    {
        if (_state == DictationState.Idle) BeginRecording();
        else if (_state == DictationState.Recording) _ = EndRecordingAndTranscribeAsync();
        // Ignore while transcribing.
    }

    /// <summary>
    /// Manual start/stop from the tray menu (spec §4.1). Always toggle semantics regardless of
    /// the hotkey mode: idle → start, recording → stop, transcribing → ignored.
    /// </summary>
    public void ToggleDictation()
    {
        _hotkey.ResetTrigger();
        _hotkeyOwns = false;
        OnToggle();
    }

    /// <summary>
    /// Cancels the current recording from the overlay's «×» (spec §4.2): the audio is thrown away
    /// and nothing is transcribed. No-op unless recording.
    /// </summary>
    public void CancelDictation()
    {
        _hotkey.ResetTrigger();
        _hotkeyOwns = false;
        CancelCore();
    }

    private void CancelCore()
    {
        if (_state != DictationState.Recording) return;
        _recorder.Cancel();          // stops capture and deletes the temp WAV
        SetState(DictationState.Idle);
        Log.Info("recording cancelled by the user");
    }

    /// <summary>
    /// The microphone stopped handing over audio mid-recording (spec §3). Everything captured so
    /// far is still transcribed — it is the user's speech — but the dictation ends right now and
    /// says so. Speaking for another five minutes into a dead microphone is the failure this
    /// exists to prevent; the reason is in the log.
    /// </summary>
    private void OnCaptureLost(string? reason)
    {
        // The driver's callback thread is not ours.
        _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_state != DictationState.Recording) return;
            _hotkey.ResetTrigger();
            _hotkeyOwns = false;
            RaiseNotice(S.NoticeCaptureLost);
            _ = EndRecordingAndTranscribeAsync();
        }));
    }

    /// <summary>
    /// The same refusal for the other engine: the cloud is chosen and there is no key (spec §9).
    ///
    /// ⚠️ §2.5 states the rule for the model, but the reason belongs to both: it is about the
    /// person's time, not about which engine is selected. Without a key the recording is just as
    /// untranscribable, and finding that out after speaking for five minutes costs the five
    /// minutes. Reported live on 0.9.0-rc.1 by the owner, who deleted the key and watched the bar
    /// come up as if everything were fine.
    /// </summary>
    public static bool MustRefuseNoKey(bool hasKey) => !hasKey;

    private void BeginRecording()
    {
        if (MustRefuseNoKey(KeyStore.HasKey))
        {
            Log.Error("cloud engine is selected but no Groq key is set");
            KeyMissing?.Invoke();
            return;
        }

        try
        {
            _recorder.Start();
            SetState(DictationState.Recording);
            Log.Info("recording started");
        }
        catch (Exception ex)
        {
            SetState(DictationState.Idle);
            Log.Error("recording start failed", ex);
            RaiseError(string.Format(S.ErrRecordingStartFmt, ex.Message));
        }
    }

    private async Task EndRecordingAndTranscribeAsync()
    {
        SetState(DictationState.Transcribing);

        Recording? recording;
        try
        {
            recording = await _recorder.StopAsync();
        }
        catch (Exception ex)
        {
            SetState(DictationState.Idle);
            Log.Error("recording stop failed", ex);
            RaiseError(string.Format(S.ErrRecordingFailedFmt, ex.Message));
            return;
        }

        if (recording is null)
        {
            // Too short — treated as an accidental press (spec §3).
            Log.Info("recording discarded (shorter than 0.3 s)");
            SetState(DictationState.Idle);
            return;
        }

        Log.Info($"recording stopped: {recording.DurationSeconds:0.00}s, file {Path.GetFileName(recording.FilePath)}");
        await TranscribeAndDeliverAsync(recording);
    }

    /// <summary>The kept recording of the last failed dictation can be sent again (tray menu).</summary>
    public bool CanResend => RetainedAudio.Find(Paths.DataDir) is not null;

    /// <summary>Sends the last failed dictation again — no need to speak it again.</summary>
    public async Task ResendLastAsync()
    {
        if (_state != DictationState.Idle) return;
        Paths.EnsureCreated();
        var path = RetainedAudio.Take(Paths.DataDir, Path.Combine(Paths.AudioDir, $"resend-{DateTime.Now:yyyyMMdd-HHmmss}.wav"));
        if (path is null) return;
        double seconds = Math.Max(0, (new FileInfo(path).Length - 44) / (double)(WavPcm.SampleRate * 2));
        Log.Info($"resending the kept recording ({seconds:0.0}s)");
        SetState(DictationState.Transcribing);
        await TranscribeAndDeliverAsync(new Recording(path, seconds));
    }

    /// <summary>
    /// A dictation that failed after it was spoken is kept for "send again" instead of being deleted: losing a
    /// long dictation to a dropped connection or a Groq limit would cost the whole dictation.
    /// </summary>
    private void KeepForResend(string recordingPath, string message)
    {
        string? kept = null;
        try { kept = RetainedAudio.Keep(recordingPath, Paths.DataDir); }
        catch (Exception ex) { Log.Error("could not keep the failed recording", ex); }
        if (kept is not null) Log.Info("failed recording kept for resend");
        RaiseError(kept is null ? message : $"{message}\n\n{S.ErrKeptForResend}");
    }

    private async Task TranscribeAndDeliverAsync(Recording recording)
    {

        var key = KeyStore.Load();
        if (key is null)
        {
            // Same safety net as the model check above: the key can be deleted while the recording
            // runs. The refusal the user actually sees is the one at the start.
            TryDelete(recording.FilePath);
            SetState(DictationState.Idle);
            Log.Error("no Groq API key available");
            KeyMissing?.Invoke();
            return;
        }

        string uploadPath = recording.FilePath;
        string? trimmedPath = null;
        string? compressedPath = null;
        try
        {
            // Dictate's silence gate before spending an upload (fail-open): no speech → nothing is sent,
            // long pauses are cut so a gappy dictation uploads less. History keeps the original recording.
            // Off the UI thread: the keyboard hook lives there, and a busy UI thread stalls every key press
            // system-wide until Windows silently removes the hook.
            bool skipSilent = Prefs.SkipSilentRecordings, trimGaps = Prefs.TrimSilentGaps;
            var gate = await Task.Run(() => SpeechGate.PrepareUpload(recording.FilePath, skipSilent, trimGaps, SpeechGate.Analyze));
            Log.Info(gate.Note);
            if (gate.NoSpeech)
            {
                TryDelete(recording.FilePath);
                RaiseHint(S.NoticeNoSpeech);
                return;
            }
            if (gate.TrimmedPath is not null)
            {
                trimmedPath = gate.TrimmedPath;
                uploadPath = trimmedPath;
            }

            // Groq takes at most 25 MB per file: a very long dictation goes out as AAC.
            long uploadBytes = new FileInfo(uploadPath).Length;
            if (UploadAudio.NeedsCompression(uploadBytes))
            {
                var toCompress = uploadPath;
                compressedPath = await Task.Run(() => UploadAudio.ToAac(toCompress));
                uploadPath = compressedPath;
                Log.Info($"long recording compressed: {uploadBytes / 1024} KB → {new FileInfo(uploadPath).Length / 1024} KB");
            }

            Log.Info("transcribing…");
            // Model/language come from settings (spec §2); history records what actually ran.
            var sttModel = Prefs.SttModel;
            TranscriptionResult result;
            try
            {
                result = await GroqClient.TranscribeAsync(uploadPath, key, Prefs.Vocabulary,
                    sttModel, Prefs.Language);
            }
            catch (GroqException ex) when (GroqClient.ShouldRetryTranscription(ex.IsNetworkError, ex.Status))
            {
                // A dropped connection or a 5xx usually heals within seconds; losing a long dictation to
                // it would cost the whole dictation. Exactly one retry, then the error goes to the user.
                Log.Info("transcription failed — retrying once in 2 s");
                await Task.Delay(TimeSpan.FromSeconds(2));
                result = await GroqClient.TranscribeAsync(uploadPath, key, Prefs.Vocabulary,
                    sttModel, Prefs.Language);
            }
            var modelUsed = sttModel;
            // response_format=json (as Dictate sends it) carries no duration; the recording knows it.
            if (result.Duration is null) result = result with { Duration = recording.DurationSeconds };

            // Whisper answers silence with its own prompt (Dictate #77): the style sentence alone is no speech.
            if (DictatePrompts.LooksLikeStylePromptEcho(result.Text, DictatePrompts.StyleBasePrompt(Prefs.Language)))
            {
                Log.Info("prompt echo — treated as no speech");
                TryDelete(recording.FilePath);
                RaiseHint(S.NoticeNoSpeech);
                return;
            }
            Log.Info($"transcribed: {result.Text.Length} chars, lang={result.Language ?? "?"}, dur={result.Duration?.ToString("0.00") ?? "?"}");

            if (!string.IsNullOrWhiteSpace(result.Text))
            {
                var finalText = result.Text;

                var ruled = Prefs.FixTermsByRules ? TermFix.Apply(finalText, Prefs.Vocabulary) : finalText;
                if (!string.Equals(ruled, finalText, StringComparison.Ordinal))
                {
                    Log.Info("term rules: corrected");
                    finalText = ruled;
                }

                // AI smoothing: opt-in (off by default), needs key + network, fail-open — on any problem the
                // Whisper text is delivered. The state stays Transcribing while this runs.
                if (Prefs.LlmPostProcess && key is not null)
                {
                    // A 403 (model blocked for the Groq org) is reported once per model per
                    // session — it cannot heal itself, unlike a 404 (spec §6.1).
                    // Compare against what went in — the rules of §6.2 may already have changed it.
                    var beforeLlm = finalText;
                    finalText = await GroqClient.PostProcessAsync(finalText, key, Prefs.Vocabulary, RaiseNotice);
                    if (finalText != beforeLlm)
                        Log.Info($"llm post-process: corrected ({beforeLlm.Length} → {finalText.Length} chars)");
                    else
                        Log.Info("llm post-process: no changes (or skipped/fail-open)");
                }

                Deliver(finalText);

                // Persist the FINAL (corrected) text to history (spec §6.1). Store honors
                // "store audio" (spec §8) — it keeps or deletes the temp WAV (already in AudioDir).
                // The engine's own text rides along; Store drops it when correction changed
                // nothing, so a filled raw_text always means "these two differ" (spec §7).
                if (Prefs.StoreHistory)
                {
                    var id = Store.Shared.Insert(finalText, result.Language, result.Duration,
                        modelUsed, recording.FilePath, rawText: result.Text);
                    Log.Info($"saved to history id={id?.ToString() ?? "null"}");
                }
                else
                {
                    TryDelete(recording.FilePath);   // history off: neither text nor audio stays on disk
                }
            }
            else
            {
                Log.Info("empty transcription — nothing to deliver");
                TryDelete(recording.FilePath);
                RaiseHint(S.NoticeNoSpeech);
            }
        }
        catch (GroqException ex)
        {
            Log.Error("groq error", ex);
            KeepForResend(recording.FilePath, ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error("transcription failed", ex);
            // One of our own native libraries is gone (a temp clean-up got to it before it was
            // loaded): the raw message names a type initializer and helps nobody, while the cure is
            // one restart — the runtime unpacks what is missing at start.
            if (NativeLibs.IsMissingNativeLibrary(ex))
                KeepForResend(recording.FilePath, S.ErrNativeLibraryMissing);
            // Whatever slipped past GroqClient's own handling still goes through the one
            // translation point (spec §9.5); anything that is not a network failure keeps its text.
            else
                KeepForResend(recording.FilePath, Net.Describe(ex, GroqClient.Endpoint));
        }
        finally
        {
            if (trimmedPath is not null) TryDelete(trimmedPath);
            if (compressedPath is not null) TryDelete(compressedPath);
            SetState(DictationState.Idle);
        }
    }

    private void Deliver(string text)
    {
        var mode = Prefs.Output;
        if (mode == OutputMode.Insert)
        {
            text = DeliveryText.WithTrailingSpace(text, Prefs.AppendSpace);
            // Windows drops synthesized input into programs running as administrator (UIPI): there the text
            // must stay in the clipboard, no paste is attempted, and the person is told so.
            bool elevated = AutoInsert.ForegroundIsElevated();
            bool keep = DeliveryText.MustKeepInClipboard(Prefs.KeepTextInClipboard, elevated);

            // The insert IS a paste, so the text goes through the clipboard either way (spec §5).
            // What differs is what the clipboard holds afterwards: the dictation, or — when the
            // person asked for that — what they had copied before.
            string? keptReason = null;
            bool lent = !keep && ClipboardKeeper.Lend(text, out keptReason);
            if (!lent) AutoInsert.CopyToClipboard(text);

            if (elevated)
            {
                Log.Info($"target runs as administrator — text left in the clipboard, {text.Length} chars");
                RaiseNotice(S.NoticeElevatedTarget);
                return;
            }

            AutoInsert.SendCtrlV();
            if (lent) ClipboardKeeper.GiveBackLater(_dispatcher);

            // Could not keep the previous contents (too big, rendered on demand, virtual files):
            // the old behaviour is the fallback, and the person is told where their text is.
            bool fellBack = !keep && !lent;
            if (fellBack) Log.Info($"clipboard: previous contents not kept — {keptReason}");
            Log.Info($"delivered via insert ({(lent ? "clipboard lent" : "clipboard")} + Ctrl+V), {text.Length} chars");
            if (Prefs.NotifyOnInsert)
                RaiseNotice(lent ? S.NoticeInsertedOnly : fellBack ? S.NoticeInsertedClipboardLost : S.NoticeInserted);
        }
        else
        {
            // Nothing is pasted here, so nothing needs the clipboard: with the switch off the text
            // is copied only by the window's own Copy button.
            if (Prefs.KeepTextInClipboard) AutoInsert.CopyToClipboard(text);
            Log.Info($"delivered via window, {text.Length} chars");
            OnUi(() => ResultReady?.Invoke(text));
        }
    }

    private void SetState(DictationState state)
    {
        _state = state;
        OnUi(() => StateChanged?.Invoke(state));
    }

    private void RaiseError(string message) => OnUi(() => Error?.Invoke(message));

    private void RaiseNotice(string message) => OnUi(() => Notice?.Invoke(message));

    /// <summary>A routine hint after a dictation ("No speech recognized"): only when the person wants them.</summary>
    private void RaiseHint(string message)
    {
        if (Prefs.NotifyOnInsert) RaiseNotice(message);
    }

    private void OnUi(Action action)
    {
        if (_dispatcher.CheckAccess()) action();
        else _dispatcher.Invoke(action);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }

    public void Dispose()
    {
        _hotkey.Dispose();
        _recorder.Dispose();
    }
}
