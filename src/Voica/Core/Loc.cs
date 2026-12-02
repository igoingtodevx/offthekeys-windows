using System.Globalization;

namespace Voica;

/// <summary>
/// Localization (spec §12): UI in English or German by the system language, decided once at
/// startup. <see cref="S"/> exposes every user-facing string; format templates use {0}/{1}.
/// XAML uses these via {x:Static l:S.Name}; code-behind reads them directly.
/// </summary>
public static class Loc
{
    /// <summary>True if the system UI language is German.</summary>
    public static bool IsGerman { get; } =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Picks the German or English variant.</summary>
    public static string T(string en, string de) => IsGerman ? de : en;
}

/// <summary>User-facing strings (spec §12). Plain values are ready to use; *Fmt values are templates.</summary>
public static class S
{
    // Tray menu
    public static string MenuDictate => Loc.T("Dictate", "Diktieren");
    public static string MenuSettings => Loc.T("Settings…", "Einstellungen…");
    public static string MenuHistory => Loc.T("History…", "Verlauf…");
    public static string MenuCheckUpdates => Loc.T("Check for Updates…", "Nach Updates suchen…");
    public static string MenuDownloadUpdateFmt => Loc.T("Download update {0}…", "Update {0} herunterladen…");
    public static string MenuAbout => Loc.T("About Offthekeys", "Über Offthekeys");
    public static string MenuQuit => Loc.T("Quit", "Beenden");

    // Tray tooltips
    public static string AppName => AppInfo.Name;
    public static string Tray => AppName;
    public static string TrayRecording => Loc.T("Offthekeys — recording…", "Offthekeys – Aufnahme…");
    public static string TrayTranscribing => Loc.T("Offthekeys — transcribing…", "Offthekeys – wird erkannt…");

    // Dictation overlay (spec §4.2)
    public static string OverlayTranscribing => Loc.T("Transcribing…", "Wird erkannt…");
    public static string OverlayCancelTip => Loc.T("Cancel — discard the recording", "Abbrechen, Aufnahme verwerfen");
    public static string OverlayStopTip => Loc.T("Stop and transcribe", "Stoppen und erkennen");
    public static string ChkOverlay => Loc.T(
        "Show a recording bar at the bottom of the screen",
        "Aufnahmeleiste unten am Bildschirm zeigen");
    public static string OverlayHint => Loc.T(
        "A floating capsule shows the level while recording, with buttons to cancel (discard the audio) or stop and transcribe. While it is on, the tray icon stays neutral; turn it off and the icon indicates the state instead.",
        "Während der Aufnahme zeigt eine schwebende Kapsel den Pegel, mit Knöpfen zum Abbrechen (die Aufnahme wird verworfen) und zum Stoppen und Erkennen. Solange sie an ist, bleibt das Tray-Symbol unverändert. Schaltest du sie aus, zeigt stattdessen das Symbol den Zustand.");

    // Notices / errors (runtime)
    public static string NoticeInserted => Loc.T("Inserted (also copied to clipboard).", "Eingefügt (auch in die Zwischenablage kopiert).");
    public static string NoticeInsertedOnly => Loc.T("Inserted.", "Eingefügt.");
    public static string ErrNativeLibraryMissing => Loc.T(
        "A file Offthekeys needs was removed from the temporary folder while it was running (a disk clean-up does this). Quit Offthekeys from the tray and start it again — it restores the file at start. This dictation could not be recognized.",
        "Eine Datei, die Offthekeys braucht, wurde während des Betriebs aus dem Temp-Ordner gelöscht (das macht z. B. die Datenträgerbereinigung). Beende Offthekeys über das Tray-Symbol und starte es neu, beim Start wird die Datei wiederhergestellt. Dieses Diktat konnte nicht erkannt werden.");
    public static string NoticeInsertedClipboardLost => Loc.T(
        "Inserted. What was in the clipboard could not be kept — the dictation is there now.",
        "Eingefügt. Der vorherige Inhalt der Zwischenablage ließ sich nicht behalten, dort liegt jetzt das Diktat.");
    public static string ChkBubble => Loc.T(
        "Always show the dictation bubble (click: start/stop, drag: move)",
        "Diktier-Bubble immer zeigen (Klick: Start/Stopp, Ziehen: verschieben)");
    public static string BubbleTip => Loc.T("Click to dictate · drag to move", "Klicken zum Diktieren · ziehen zum Verschieben");
    public static string ChkAppendSpace => Loc.T(
        "Add a space after the inserted text",
        "Nach dem eingefügten Text ein Leerzeichen anhängen");
    public static string NoticeElevatedTarget => Loc.T(
        "That window runs as administrator, so Windows does not allow inserting. The text is in the clipboard — paste it with Ctrl+V.",
        "Dieses Fenster läuft als Administrator, dort lässt Windows kein Einfügen zu. Der Text liegt in der Zwischenablage, einfügen mit Strg+V.");
    public static string BubbleRecordingTip => Loc.T("Click: done · Right click: discard", "Klick: fertig · Rechtsklick: verwerfen");
    public static string LblBubbleStyle => Loc.T("Bubble style", "Bubble-Stil");
    public static string LblBubbleColor => Loc.T("Colour", "Farbe");
    public static string BubbleStyleName(BubbleStyle style) => style switch
    {
        BubbleStyle.Pill => Loc.T("2 · Glass pill", "2 · Glas-Pille"),
        BubbleStyle.Slim => Loc.T("3 · Slim bar", "3 · Schmale Leiste"),
        BubbleStyle.Dot => Loc.T("4 · Dot", "4 · Punkt"),
        BubbleStyle.Speech => Loc.T("5 · Speech bubble", "5 · Sprechblase"),
        BubbleStyle.Ring => Loc.T("6 · Ring", "6 · Ring"),
        _ => Loc.T("1 · Orb", "1 · Orb"),
    };
    public static string BubbleElevatedTip => Loc.T(
        "The window in front runs as administrator: Windows blocks the hotkey and pasting there. Click the bubble to dictate — the text will be in the clipboard (Ctrl+V).",
        "Das Fenster vorne läuft als Administrator: Dort sperrt Windows die Taste und das Einfügen. Bubble klicken zum Diktieren, der Text liegt dann in der Zwischenablage (Strg+V).");
    public static string ChkSkipSilent => Loc.T(
        "Don't send recordings without speech (no ghost text from silence)",
        "Aufnahmen ohne Sprache nicht senden (kein Geistertext aus Stille)");
    public static string ChkTrimGaps => Loc.T(
        "Shorten pauses longer than 2 seconds before sending",
        "Pausen über 2 Sekunden vor dem Senden kürzen");
    public static string NoticeNoSpeech => Loc.T("No speech recognized.", "Keine Sprache erkannt.");
    public static string NoticeCaptureLost => Loc.T(
        "The microphone stopped sending audio — transcribing what was recorded.",
        "Das Mikrofon liefert keinen Ton mehr. Das bisher Aufgenommene wird erkannt.");

    // A model that arrived by hand can be truncated or from the wrong release; the checksums are
    // published in the README next to the manual-install instructions.

    // Network / proxy (spec §9.5). The address is the only thing interpolated: where it came from
    // is a separate line on the Network tab, so the message never mixes two languages.
    public static string ErrProxyAuthFmt => Loc.T(
        "Could not get through the proxy {0} — it wants credentials, or it is not answering.",
        "Kein Durchkommen über den Proxy {0}: Er verlangt Anmeldedaten oder antwortet nicht.");
    public static string NetTimeout => Loc.T("The request timed out.", "Die Anfrage hat zu lange gedauert.");
    public static string ErrNoKey => Loc.T("No Groq API key set. Add it in Settings.", "Kein Groq-API-Key hinterlegt. Trag ihn in den Einstellungen ein.");
    // Shown at the START of a dictation, like the missing model (§2.5): naming what is missing and
    // leading to where it is fixed, before anything has been said.
    public static string ErrNoKeyAsk => Loc.T(
        "No Groq API key is set — there is nothing to transcribe with. Add your key in Settings (free at console.groq.com)."
        + "\n\nOpen Settings?",
        "Es ist kein Groq-API-Key hinterlegt, ohne ihn kann nichts erkannt werden. Trag deinen Key in den Einstellungen ein (kostenlos auf console.groq.com)."
        + "\n\nEinstellungen öffnen?");
    public static string ErrRecordingStartFmt => Loc.T("Couldn't start recording: {0}", "Aufnahme konnte nicht starten: {0}");
    public static string ErrRecordingFailedFmt => Loc.T("Recording failed: {0}", "Aufnahme fehlgeschlagen: {0}");
    public static string ErrHotkeyFmt => Loc.T("Couldn't register the global hotkey: {0}", "Der globale Hotkey ließ sich nicht registrieren: {0}");

    // Update alerts
    public static string UpdateAvailableAskFmt => Loc.T("Offthekeys {0} is available. Open the download page?", "Offthekeys {0} ist verfügbar. Downloadseite öffnen?");
    public static string UpdateUpToDateFmt => Loc.T("You're on the latest version ({0}).", "Du hast die neueste Version ({0}).");
    public static string UpdateNoReleases => Loc.T("No releases have been published yet.", "Es wurde noch keine Version veröffentlicht.");
    public static string UpdateErrorFmt => Loc.T("Couldn't check for updates: {0}", "Suche nach Updates fehlgeschlagen: {0}");

    // Groq messages (spec §2)
    public static string GroqRejected => Loc.T("Groq rejected the API key. Check it in Settings.", "Groq hat den API-Key abgelehnt. Prüf ihn in den Einstellungen.");
    public static string GroqTooLong => Loc.T("Recording is too long — split it into shorter parts.", "Die Aufnahme ist zu lang. Teil sie in kürzere Stücke auf.");
    public static string ErrRecordingTooLong => Loc.T(
        "The recording is too long for Groq (over 24 MB) and could not be compressed on this PC. Please dictate in shorter parts.",
        "Die Aufnahme ist zu lang für Groq (über 24 MB) und ließ sich auf diesem PC nicht verkleinern. Bitte in kürzeren Stücken diktieren.");
    public static string ErrKeptForResend => Loc.T(
        "The recording is kept: tray menu → \"Send last recording again\".",
        "Die Aufnahme ist aufbewahrt: Tray-Menü → „Letzte Aufnahme erneut senden“.");
    public static string MenuResend => Loc.T("Send last recording again", "Letzte Aufnahme erneut senden");
    public static string GroqRateLimit => Loc.T("Groq rate limit reached. Please wait and try again.", "Groq-Limit erreicht. Warte kurz und versuch es noch mal.");
    public static string SttBlockedFmt => Loc.T(
        "Model {0} is blocked for your Groq org. Allow it at console.groq.com → Settings → Limits, or pick another model in Settings → Dictation.",
        "Das Modell {0} ist für deine Groq-Organisation gesperrt. Gib es auf console.groq.com → Settings → Limits frei oder wähle unter Einstellungen → Diktieren ein anderes Modell.");
    public static string GroqReturnedFmt => Loc.T("Groq returned HTTP {0}.", "Groq meldet HTTP {0}.");
    public static string GroqTimeout => Loc.T("Groq request timed out. Please try again.", "Groq hat nicht rechtzeitig geantwortet. Versuch es noch mal.");
    public static string GroqNetworkFmt => Loc.T("Network error contacting Groq: {0}", "Netzwerkfehler bei der Verbindung zu Groq: {0}");
    public static string GroqNoText => Loc.T("Groq response did not contain text.", "Die Antwort von Groq enthielt keinen Text.");
    public static string GroqParse => Loc.T("Could not parse Groq response.", "Die Antwort von Groq ließ sich nicht lesen.");
    public static string KeyValidValid => Loc.T("Key is valid.", "Der Key funktioniert.");
    public static string KeyValidRejected => Loc.T("Key was rejected by Groq.", "Groq hat den Key abgelehnt.");
    public static string KeyValidTimeout => Loc.T("Validation timed out.", "Die Prüfung hat zu lange gedauert.");

    // Settings window
    public static string SettingsTitle => Loc.T("Offthekeys — Settings", "Offthekeys – Einstellungen");
    public static string TabGeneral => Loc.T("General", "Allgemein");
    public static string TabDictation => Loc.T("Dictation", "Diktieren");
    public static string TabVocabulary => Loc.T("Vocabulary", "Wortliste");
    public static string TabData => Loc.T("Data", "Daten");
    public static string TabNetwork => Loc.T("Network", "Netzwerk");
    public static string TabAbout => Loc.T("About", "Info");

    // Network tab (spec §9.5/§11.4). The route line is deliberately separate from the error
    // message: the error names the ADDRESS, this line explains where that address came from.
    public static string LblProxy => Loc.T("Proxy", "Proxy");
    public static string ChkUseSystemProxy => Loc.T("Use the system proxy", "System-Proxy verwenden");
    public static string ProxyHint => Loc.T(
        "On by default. Offthekeys authenticates with your Windows sign-in, so a corporate proxy asking for credentials is answered without any password being typed or stored here. Turn it off to ignore the system settings and go straight out: a proxy left misconfigured in Windows blocks the app just as effectively as a missing one. The setting covers every request Offthekeys makes — Groq and the update check.",
        "Standardmäßig an. Offthekeys meldet sich mit deiner Windows-Anmeldung an. Ein Firmen-Proxy, der Anmeldedaten verlangt, bekommt sie also, ohne dass hier ein Passwort eingegeben oder gespeichert wird. Schalte es aus, um die Systemeinstellungen zu übergehen und direkt ins Netz zu gehen: Ein in Windows falsch eingestellter Proxy blockiert die App genauso wie ein fehlender. Die Einstellung gilt für alle Anfragen von Offthekeys, also Groq und die Update-Prüfung.");
    public static string ProxyRouteSystemFmt => Loc.T(
        "Requests go through the system proxy {0}.",
        "Anfragen laufen über den System-Proxy {0}.");
    public static string ProxyRouteForcedFmt => Loc.T(
        "Requests go through the proxy {0}, set for this run by {1}.",
        "Anfragen laufen über den Proxy {0}, für diesen Start festgelegt durch {1}.");
    public static string ProxyRouteDirect => Loc.T(
        "Requests go straight out — Windows offers no proxy for these addresses.",
        "Anfragen gehen direkt ins Netz, Windows nennt für diese Adressen keinen Proxy.");
    public static string ProxyRouteOff => Loc.T(
        "Requests go straight out — the system proxy is turned off here.",
        "Anfragen gehen direkt ins Netz, der System-Proxy ist hier ausgeschaltet.");
    public static string LblUpdates => Loc.T("Updates", "Updates");
    public static string BtnCheckNow => Loc.T("Check now", "Jetzt prüfen");
    public static string BtnDownloadUpdateFmt => Loc.T("Download {0}", "{0} herunterladen");
    public static string AboutLicense => Loc.T(
        "© 2026 Ivan Ushakov (Voica) · changes © 2026 igoingtodevx · MIT and Apache-2.0 licences",
        "© 2026 Ivan Ushakov (Voica) · Änderungen © 2026 igoingtodevx · MIT- und Apache-2.0-Lizenzen");

    public static string LblDictationMode => Loc.T("Dictation mode", "Diktiermodus");
    public static string ModeHybrid => Loc.T("Hold to talk, double tap for hands-free (recommended)", "Halten zum Sprechen, Doppeltipp für freihändig (empfohlen)");
    public static string ModePtt => Loc.T("Push-to-talk (hold)", "Push-to-talk (gedrückt halten)");
    public static string ModeToggle => Loc.T("Toggle (press to start / stop)", "Umschalten (drücken für Start / Stopp)");
    public static string LblHotkey => Loc.T("Hotkey", "Hotkey");
    public static string BtnCustom => Loc.T("Custom…", "Eigener…");
    public static string HotkeyCurrentFmt => Loc.T("Current: {0}", "Aktuell: {0}");

    // Shown only when a bare Left Alt meets a system layout switch on Alt+Shift (spec §4).
    public static string HotkeyLayoutWarning => Loc.T(
        "⚠ The system switches the keyboard layout with Alt+Shift, and a bare hotkey is taken over entirely — the layout will stop switching. Take Right Ctrl or a combination.",
        "⚠ Windows wechselt das Tastaturlayout mit Alt+Umschalt, und eine einzelne Taste wird komplett belegt. Dann wechselt das Layout nicht mehr. Nimm die rechte Strg-Taste oder eine Kombination.");
    public static string HotkeyHint => Loc.T(
        "A single key is reserved for dictation while Offthekeys runs. A combination (e.g. Ctrl+Shift+Space) only triggers when pressed together, so it won't break other shortcuts.",
        "Eine einzelne Taste ist fürs Diktieren belegt, solange Offthekeys läuft. Eine Kombination (z. B. Strg+Umschalt+Leertaste) löst nur aus, wenn alle Tasten zusammen gedrückt werden, und stört andere Tastenkürzel nicht.");
    // Cloud STT model / language (spec §2)
    public static string LblSttModel => Loc.T("Cloud model", "Cloud-Modell");
    public static string SttTurbo => Loc.T("whisper-large-v3-turbo (faster)", "whisper-large-v3-turbo (schneller)");
    public static string SttLarge => Loc.T("whisper-large-v3 (more accurate)", "whisper-large-v3 (genauer)");
    public static string LblLanguage => Loc.T("Language", "Sprache");
    public static string LangAuto => Loc.T("Auto-detect", "Automatisch erkennen");
    /// <summary>Display name of a recognition language: "Auto-detect", or the language's own name plus its code.</summary>
    public static string LanguageLabel(string code)
    {
        if (code == "auto") return LangAuto;
        try
        {
            var name = System.Globalization.CultureInfo.GetCultureInfo(code).NativeName;
            if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("Unknown", System.StringComparison.OrdinalIgnoreCase))
                return $"{char.ToUpper(name[0])}{name[1..]} ({code})";
        }
        catch (System.Globalization.CultureNotFoundException) { }
        return code;
    }
    public static string SttHint => Loc.T(
        "Auto-detect covers about a hundred languages. Picking a fixed language helps with short phrases that auto-detect gets wrong.",
        "Die automatische Erkennung kennt rund hundert Sprachen. Eine feste Sprache hilft bei kurzen Sätzen, die sie sonst falsch zuordnet.");

    public static string ChkDoubleTap => Loc.T("Double-tap to start", "Doppeltipp zum Starten");
    public static string LblCloudSection => Loc.T("Cloud recognition", "Erkennung in der Cloud");
    public static string DoubleTapHint => Loc.T(
        "In Toggle mode, recording starts only on two quick presses — a stray press won't begin a dictation. Stopping is always a single press. May clash with other apps' shortcuts; doesn't affect push-to-talk or the tray's Dictate item.",
        "Im Modus Umschalten startet die Aufnahme nur bei zwei schnellen Tastendrücken, ein versehentlicher Druck startet also kein Diktat. Gestoppt wird immer mit einem Druck. Kann mit Tastenkürzeln anderer Apps kollidieren. Auf Push-to-talk und den Tray-Eintrag „Diktieren“ wirkt es nicht.");

    public static string LblOutput => Loc.T("Output", "Ausgabe");
    public static string OutputInsert => Loc.T("Insert into focused field", "In das aktive Feld einfügen");
    public static string OutputWindow => Loc.T("Show result window", "Ergebnisfenster zeigen");
    public static string ChkKeepInClipboard => Loc.T(
        "Keep the dictation in the clipboard",
        "Diktat in der Zwischenablage lassen");
    public static string KeepInClipboardHint => Loc.T(
        "On: after a dictation its text stays in the clipboard, replacing what you had copied — a fallback when there was no field to insert into.\n\nOff (default): the clipboard is only borrowed for the paste, and about half a second later what you had copied is back — text, links, formatted text, files and images. Very large or unusual contents (over 64 MB, an e-mail attachment, a program that is not responding) are not kept: the dictation stays in the clipboard and the notification says so.\n\nOne thing cannot be returned: the program you copied from stops treating the contents as its own. Excel then pastes values instead of formulas, and Word pastes by its \"Pasting from other programs\" setting — choose \"Keep Source Formatting\" there to keep tables and styles.\n\nWith History switched on, any dictation can be copied again from there.",
        "An: Nach einem Diktat bleibt sein Text in der Zwischenablage und ersetzt, was du vorher kopiert hattest. Praktisch, wenn es kein Feld zum Einfügen gab.\n\nAus (Standard): Die Zwischenablage wird nur fürs Einfügen ausgeliehen, und etwa eine halbe Sekunde später ist wieder da, was du kopiert hattest: Text, Links, formatierter Text, Dateien und Bilder. Sehr große oder ungewöhnliche Inhalte (über 64 MB, ein E-Mail-Anhang, ein Programm, das nicht reagiert) werden nicht behalten. Dann bleibt das Diktat in der Zwischenablage, und die Benachrichtigung sagt es dir.\n\nEines lässt sich nicht zurückholen: Das Programm, aus dem du kopiert hast, betrachtet den Inhalt nicht mehr als seinen eigenen. Excel fügt dann Werte statt Formeln ein, und Word fügt nach seiner Einstellung „Einfügen aus anderen Programmen“ ein. Wähl dort „Ursprüngliche Formatierung beibehalten“, damit Tabellen und Formatvorlagen erhalten bleiben.\n\nIst der Verlauf eingeschaltet, kannst du jedes Diktat dort neu kopieren.");
    public static string ChkClipboardHistory => Loc.T(
        "Dictations in the Windows clipboard history (Win+V)", "Diktate im Windows-Zwischenablageverlauf (Win+V)");
    public static string ClipboardHistoryHint => Loc.T(
        "On (default): a dictation is treated like text you copy yourself — it shows up in Win+V, and only if you switched on cloud clipboard in Windows settings is it synced like that text.\n\nOff: the app asks Windows not to include dictated text in Win+V or cloud clipboard. Other clipboard software may still read it.",
        "An (Standard): Ein Diktat wird behandelt wie Text, den du selbst kopierst. Es erscheint in Win+V, und nur wenn du in den Windows-Einstellungen die Cloud-Zwischenablage eingeschaltet hast, wird es wie dieser Text synchronisiert.\n\nAus: Die App fordert Windows auf, Diktate nicht in Win+V oder der Cloud-Zwischenablage zu speichern. Andere Zwischenablage-Programme können sie weiterhin lesen.");
    public static string ChkStoreHistory => Loc.T("Keep dictations in History", "Diktate im Verlauf speichern");
    public static string StoreHistoryHint => Loc.T(
        "Off (default): the app does not keep a transcript history. Windows clipboard history and failed recordings for retry are separate.",
        "Aus (Standard): Die App speichert keinen Transkriptionsverlauf. Windows-Zwischenablageverlauf und fehlgeschlagene Aufnahmen für einen erneuten Versuch sind davon unabhängig.");
    public static string ChkStoreAudio => Loc.T("Also keep the audio recordings", "Auch die Audioaufnahmen speichern");
    public static string HistOff => Loc.T(
        "History is off: dictations are not stored. Turn it on under Settings → Data.",
        "Der Verlauf ist aus: Diktate werden nicht gespeichert. Einschalten unter Einstellungen → Daten.");
    public static string ChkNotify => Loc.T("Windows notifications after dictating", "Windows-Meldungen nach dem Diktat");
    public static string ChkCheckUpdates => Loc.T("Check for updates on launch", "Beim Start nach Updates suchen");
    public static string LblRetention => Loc.T("Delete audio older than", "Audio löschen, wenn älter als");
    public static string RetentionSuffix => Loc.T("days  (0 = keep forever)", "Tage  (0 = für immer behalten)");
    public static string LblVocabulary => Loc.T("Vocabulary", "Wortliste");
    // Wording mirrors macOS 0.9.15 (`settings.vocab.hint`): since §6.2 the vocabulary works on its
    // own — rules first, no key and no network — and the prompt hint is the cloud's extra.
    public static string VocabHint => Loc.T(
        "Terms speech recognition often mishears — names, jargon, anglicisms. E.g.: Kubernetes, kubectl, Groq. Offthekeys pulls garbled spellings back to the ones listed here by rule — no key, no internet. Groq also gets the list as a hint during recognition (not a strict rule).",
        "Begriffe, die die Spracherkennung oft falsch versteht: Namen, Fachwörter, Anglizismen. Z. B.: Kubernetes, kubectl, Groq. Verhörte Schreibweisen zieht Offthekeys per Regel auf die hier eingetragenen zurück, ohne Key und ohne Internet. Groq bekommt die Liste außerdem als Hinweis bei der Erkennung mit (keine feste Regel).");
    public static string VocabCounterFmt => "{0} / {1}";

    // AI term correction (spec §6.1)
    // Text clean-up (spec §6.3/§6.4) — rules that change words, each with its own switch.
    public static string LblCleanup => Loc.T("Text clean-up", "Text aufräumen");

    // Term rules (spec §6.2) — the switch sits above the AI pass: first what always works and
    // costs nothing, then the optional extra.
    public static string ChkTermRules => Loc.T("Fix terms by rules", "Begriffe per Regel korrigieren");
    public static string TermRulesHint => Loc.T(
        "Garbled spellings are pulled back to the ones you listed, right on this PC: no key, no internet. The rules stay quiet when unsure. Turn this off if they ever get one of your words wrong.",
        "Verhörte Schreibweisen werden direkt auf diesem PC auf die Einträge deiner Wortliste zurückgeführt, ohne Key und ohne Internet. Im Zweifel lassen die Regeln ein Wort in Ruhe. Schalte das aus, falls sie mal eines deiner Wörter falsch ändern.");

    // First run without a key (spec §11.3): the key field is where the cursor is, so the way out
    // is said right there — and deliberately without a button.
    public static string KeyNoKeyHint => Loc.T(
        "The key is free at console.groq.com → API Keys → Create API Key.",
        "Den Key gibt es kostenlos auf console.groq.com → API Keys → Create API Key.");

    public static string ChkLlm => Loc.T(
        "AI smoothing: remove fillers, fix punctuation (extra Groq request)",
        "KI-Glätten: Füllwörter raus, Satzzeichen richtig (zusätzliche Groq-Anfrage)");
    public static string LlmHint => Loc.T(
        "An extra pass after Whisper: a Groq language model removes fillers and slips and fixes punctuation and capitals, without rewording. Your vocabulary terms are spelled as listed. Adds about 1–2 s and needs the API key and internet. If the request fails, the Whisper text is inserted, so it never makes things worse. Off by default — like Dictate on the phone.",
        "Ein zusätzlicher Durchgang nach Whisper: Ein Groq-Sprachmodell entfernt Füllwörter und Versprecher und setzt Satzzeichen und Großschreibung, ohne umzuformulieren. Begriffe aus deiner Wortliste werden genau so geschrieben. Dauert etwa 1–2 s länger und braucht Key und Internet. Klappt die Anfrage nicht, wird der Whisper-Text eingefügt, schlechter wird es also nie. Standardmäßig aus, wie bei Dictate am Handy.");
    public static string LlmChecking => Loc.T("Checking model availability…", "Prüfe, ob das Modell verfügbar ist…");
    public static string LlmAvailable => Loc.T("✓ Model is available.", "✓ Modell ist verfügbar.");
    public static string LlmAvailableFmt => Loc.T("✓ Model is available: {0}", "✓ Modell ist verfügbar: {0}");
    public static string LlmSwitchedFmt => Loc.T(
        "Selected model is unavailable — switched to {0}.",
        "Das gewählte Modell ist nicht verfügbar, gewechselt zu {0}.");
    public static string LlmNoModels => Loc.T(
        "No suitable chat model is available for this key.",
        "Für diesen Key ist kein passendes Chat-Modell verfügbar.");
    public static string LblChatModel => Loc.T("Correction model", "Modell fürs Glätten");
    public static string ChatModelAuto => Loc.T("Recommended (automatic)", "Empfohlen (automatisch)");
    public static string LlmUnavailableFmt => Loc.T("✗ {0}", "✗ {0}");
    public static string LlmBlockedFmt => Loc.T(
        "Model {0} is blocked for your Groq org. Allow it at console.groq.com → Settings → Limits.",
        "Das Modell {0} ist für deine Groq-Organisation gesperrt. Gib es auf console.groq.com → Settings → Limits frei.");
    public static string LlmNotFoundFmt => Loc.T(
        "Model {0} is unavailable (Groq may have renamed or removed it) — please update the app.",
        "Das Modell {0} ist nicht verfügbar (Groq hat es vielleicht umbenannt oder entfernt). Bitte aktualisiere die App.");
    // 403 step-down (spec §6.1): both models and the place to fix it, so the better one can come back.
    public static string LlmSteppedDownFmt => Loc.T(
        "Model {0} isn't enabled for your organisation — switched to {1}. To get it back, enable it at console.groq.com → Settings → Limits.",
        "Das Modell {0} ist für deine Organisation nicht freigegeben, gewechselt zu {1}. Um es zurückzubekommen, gib es auf console.groq.com → Settings → Limits frei.");
    public static string NoticeChatBlockedFmt => Loc.T(
        "AI term correction didn't run: the model {0} isn't enabled for your Groq organisation. Enable it at console.groq.com → Settings → Limits.",
        "KI-Glätten lief nicht: Das Modell {0} ist für deine Groq-Organisation nicht freigegeben. Gib es auf console.groq.com → Settings → Limits frei.");
    public static string NoticeChatSteppedFmt => Loc.T(
        "AI term correction: the model {0} isn't enabled for your Groq organisation — carrying on with {1}. To get the previous one back, enable it at console.groq.com → Settings → Limits.",
        "KI-Glätten: Das Modell {0} ist für deine Groq-Organisation nicht freigegeben, weiter geht es mit {1}. Um das vorherige zurückzubekommen, gib es auf console.groq.com → Settings → Limits frei.");

    // Reset settings (spec §11)
    public static string BtnResetSettings => Loc.T("Reset settings…", "Einstellungen zurücksetzen…");
    public static string ResetTitle => Loc.T("Reset settings?", "Einstellungen zurücksetzen?");
    public static string ResetMsg => Loc.T(
        "Settings will return to their defaults. Your API key, history, audio, and vocabulary are kept.",
        "Die Einstellungen werden auf die Standardwerte zurückgesetzt. API-Key, Verlauf, Audio und Wortliste bleiben erhalten.");
    public static string ResetDone => Loc.T("Settings reset to defaults.", "Einstellungen auf Standard zurückgesetzt.");
    public static string LblApiKey => Loc.T("Groq API key", "Groq-API-Key");
    public static string ChkShow => Loc.T("Show", "Anzeigen");
    public static string BtnValidate => Loc.T("Validate", "Prüfen");
    public static string BtnSave => Loc.T("Save", "Speichern");
    public static string BtnDeleteAll => Loc.T("Delete all data…", "Alle Daten löschen…");
    public static string BtnClose => Loc.T("Close", "Schließen");
    public static string KeySaved => Loc.T("A key is saved (encrypted with DPAPI).", "Ein Key ist gespeichert (mit DPAPI verschlüsselt).");
    public static string KeyEnv => Loc.T("Using GROQ_API_KEY from the environment.", "GROQ_API_KEY aus der Umgebung wird verwendet.");
    public static string KeyNone => Loc.T("No key set. Paste your Groq key and click Save.", "Kein Key hinterlegt. Füg deinen Groq-Key ein und klick auf Speichern.");
    public static string KeyEnterValidate => Loc.T("Enter a key to validate.", "Gib einen Key zum Prüfen ein.");
    public static string KeyValidating => Loc.T("Validating…", "Wird geprüft…");
    public static string KeyValidOk => Loc.T("✓ Key is valid.", "✓ Der Key funktioniert.");
    public static string KeyInvalidFmt => Loc.T("✗ {0}", "✗ {0}");
    public static string KeyEnterSave => Loc.T("Enter a key to save.", "Gib einen Key zum Speichern ein.");
    public static string KeySavedNow => Loc.T("Key saved (encrypted with DPAPI).", "Key gespeichert (mit DPAPI verschlüsselt).");
    public static string AllDeleted => Loc.T("All data deleted. Settings reset to defaults.", "Alle Daten gelöscht. Einstellungen auf Standard zurückgesetzt.");
    // The saved key is gone, but the development fallback (§9) can still supply one, and a filled
    // key field right after "everything is deleted" reads as a deletion that did not happen.
    public static string AllDeletedEnvKey => Loc.T(
        "The stored key was deleted, but GROQ_API_KEY is still set in your environment and is being used. Offthekeys does not change Windows environment variables — clear it there if you want it gone.",
        "Der gespeicherte Key ist gelöscht, aber in deiner Umgebung ist noch GROQ_API_KEY gesetzt, und der wird verwendet. Offthekeys ändert keine Windows-Umgebungsvariablen. Entferne sie dort, wenn sie weg soll.");

    // History window
    public static string HistoryTitle => Loc.T("Offthekeys — History", "Offthekeys – Verlauf");
    public static string ColWhen => Loc.T("When", "Wann");
    public static string ColText => Loc.T("Text", "Text");
    public static string ColLang => Loc.T("Lang", "Sprache");
    public static string ColDur => Loc.T("Dur", "Dauer");
    public static string ColModel => Loc.T("Model", "Modell");
    public static string ColAudio => Loc.T("Audio", "Audio");
    public static string BtnCopy => Loc.T("Copy", "Kopieren");
    public static string BtnPlay => Loc.T("Play", "Abspielen");
    public static string BtnStop => Loc.T("Stop", "Stopp");
    public static string BtnDelete => Loc.T("Delete", "Löschen");
    public static string BtnRefresh => Loc.T("Refresh", "Aktualisieren");
    public static string BtnExport => Loc.T("Export…", "Exportieren…");
    public static string ExportTitle => Loc.T("Export history", "Verlauf exportieren");
    public static string ExportFilters => Loc.T(
        "Markdown (*.md)|*.md|CSV (*.csv)|*.csv|JSON (*.json)|*.json",
        "Markdown (*.md)|*.md|CSV (*.csv)|*.csv|JSON (*.json)|*.json");
    public static string ExportDoneFmt => Loc.T("Exported {0} record(s).", "Exportierte Einträge: {0}.");
    public static string ExportFailedFmt => Loc.T("Export failed: {0}", "Export fehlgeschlagen: {0}");
    public static string HistEmpty => Loc.T("No transcriptions yet.", "Noch keine Diktate.");
    public static string HistCountFmt => Loc.T("{0} transcription(s).", "Einträge: {0}.");

    // Search over the history (spec §7). An empty history and an empty result are different
    // states and must not share a message.
    public static string HistSearch => Loc.T("Search text", "Text durchsuchen");
    public static string HistSearchNone => Loc.T("Nothing found", "Nichts gefunden");
    public static string HistSearchMatchesFmt => Loc.T("matches: {0}", "Treffer: {0}");
    public static string HistSearchInRaw => Loc.T("found in the original text", "im Originaltext gefunden");
    public static string HistSearchRawPrefix => Loc.T("Original, before fixing:", "Original, vor der Korrektur:");
    public static string HistCopied => Loc.T("Copied to clipboard.", "In die Zwischenablage kopiert.");
    public static string HistNoAudio => Loc.T("No audio for this record.", "Zu diesem Eintrag gibt es kein Audio.");
    public static string HistPlaying => Loc.T("Playing…", "Wird abgespielt…");
    public static string HistPlayFailFmt => Loc.T("Playback failed: {0}", "Abspielen fehlgeschlagen: {0}");
    public static string HistDeleteConfirm => Loc.T("Delete this transcription (and its audio)?", "Diesen Eintrag (samt Audio) löschen?");
    public static string HistDeleteManyConfirmFmt => Loc.T(
        "Delete {0} transcriptions (and their audio)?",
        "{0} Einträge (samt Audio) löschen?");
    public static string HistDeleted => Loc.T("Deleted.", "Gelöscht.");
    public static string HistDeletedManyFmt => Loc.T("Deleted {0} record(s).", "Gelöschte Einträge: {0}.");
    public static string HistSelectedFmt => Loc.T("{0} selected.", "Ausgewählt: {0}.");

    // Result window
    public static string ResultCopied => Loc.T("Copied", "Kopiert");

    // Delete-data dialog
    public static string DeleteDataTitle => Loc.T("Offthekeys — Delete all data", "Offthekeys – Alle Daten löschen");
    public static string DeleteDataWarning => Loc.T(
        "This permanently deletes ALL transcriptions, audio recordings, your saved API key, and settings — and resets everything to defaults. This cannot be undone.",
        "Das löscht endgültig ALLE Diktate, Audioaufnahmen, deinen gespeicherten API-Key und die Einstellungen und setzt alles auf Standard zurück. Das lässt sich nicht rückgängig machen.");
    public static string DeleteDataConfirmFmt => Loc.T("To confirm, type {0} below:", "Zum Bestätigen tippe unten {0} ein:");
    public static string BtnDeleteEverything => Loc.T("Delete everything", "Alles löschen");
    public static string BtnCancel => Loc.T("Cancel", "Abbrechen");

    // Hotkey capture dialog
    public static string CaptureTitle => Loc.T("Offthekeys — Set hotkey", "Offthekeys – Hotkey festlegen");
    public static string CaptureInstr => Loc.T(
        "Press the keys you want, e.g. Ctrl+Win (hold, like Wispr Flow), Win+Space or Ctrl+Shift+Space, or a single key such as Right Ctrl. Release to confirm a pure modifier combination. Esc cancels.",
        "Drück die gewünschten Tasten, z. B. Strg+Win (halten, wie Wispr Flow), Win+Leertaste oder Strg+Umschalt+Leertaste, oder eine einzelne Taste wie die rechte Strg. Reine Modifier-Kombinationen bestätigst du durch Loslassen. Esc bricht ab.");
    public static string CaptureHintMainKey => Loc.T(
        "…now press the main key, or release to use these keys alone.",
        "…jetzt die Haupttaste drücken oder loslassen, um nur diese Tasten zu nehmen.");
    public static string CaptureHintNeedSecondKey => Loc.T(
        "This key alone is not possible. Hold a second key with it (e.g. Ctrl+Win).",
        "Diese Taste allein geht nicht. Halte eine zweite dazu (z. B. Strg+Win).");
    public static string CaptureHintNeedModifier => Loc.T(
        "That key needs a modifier (Ctrl/Alt/Shift/Win), or pick a dedicated key.",
        "Diese Taste braucht eine Zusatztaste (Strg/Alt/Umschalt/Win). Oder wähle eine Taste, die allein funktioniert.");

    // About window
    public static string AboutTitle => Loc.T("About Offthekeys", "Über Offthekeys");
    public static string AboutOrigin => Loc.T(
        "Based on Voica by Ivan Ushakov (MIT). Transcription and silence detection derived from Dictate Keyboard by DevEmperor (Apache-2.0).",
        "Basiert auf Voica von Ivan Ushakov (MIT). Transkription und Stille-Erkennung abgeleitet von Dictate Keyboard von DevEmperor (Apache-2.0).");
    public static string ChkAutostart => Loc.T("Start with Windows", "Mit Windows starten");
    public static string AboutTagline => Loc.T(
        "Voice dictation with punctuation — Groq Whisper in the cloud.",
        "Sprachdiktat mit Satzzeichen, per Groq Whisper in der Cloud.");
    public static string AboutPrivacy => Loc.T(
        "Privacy: no backend, no telemetry. Network is used only for Groq (transcription and AI smoothing) and sejerlaenner.tech (update check).",
        "Datenschutz: kein eigener Server, keine Telemetrie. Ins Netz geht die App nur zu Groq (Spracherkennung und KI-Glätten) und zu sejerlaenner.tech (Update-Prüfung).");
    public static string AboutVersionFmt => Loc.T("Version {0}", "Version {0}");
}
