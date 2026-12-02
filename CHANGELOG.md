# Changelog

## 1.2.2

- Fix dragging the floating bubble without taking focus away from the active application.
- Exercise all six bubble styles with real mouse input in Windows CI.
- Replace the unused TTS-enabled native sherpa library with the upstream no-TTS build of the same version; ONNX Runtime and Silero model are unchanged.

## 1.2.1 – 2026-12-02

- Update SQLite and its native library to address CVE-2025-6965.
- Reject redirect responses and untrusted update URLs.
- Keep provider response bodies and raw exception messages out of diagnostics.
- Prepare source distribution and attribution.

## Earlier releases

Alle Änderungen pro Version. Details und Begründungen stehen in den Pull Requests und Commits.

## 1.2.0 – 02.12.2026
- **Neuer Name: Offthekeys** (vorher „Dictate Desktop“), eigenes Icon („o.“; der Punkt zeigt im Tray den Zustand:
  blau bereit, rot Aufnahme, gelb Erkennung). Das bisherige Icon stammte von Dictate.
- Umzug beim ersten Start: Die alte App wird beendet, `%APPDATA%\DictateDesktop` zieht nach `%APPDATA%\Offthekeys`
  um (Key, Einstellungen bleiben; unter dem alten Namen bleibt nichts liegen), der Autostart-Eintrag wird ersetzt.
- Update-Check unter `sejerlaenner.tech/offthekeys/version.json`; Debug-Log mit `OFFTHEKEYS_DEBUG_LOG=1`.

## 1.1.1 – 02.12.2026
- **Maximale Privatsphäre als Standard:** Verlauf (Text) und Audioaufnahmen werden nicht mehr gespeichert; die App speichert standardmäßig keinen Transkriptionsverlauf und keine erfolgreichen Aufnahmen. Einschaltbar unter Einstellungen → Daten. Beim ersten Start nach dem
  Update werden die Diktate und Aufnahmen gelöscht, die ältere Versionen gespeichert haben (Datenbank mit VACUUM,
  damit der Text nicht in freien Seiten lesbar bleibt).
- **Zwischenablage-Verlauf (Win+V):** Diktate erscheinen dort wie selbst kopierter Text (Standard), nicht privater
  und nicht weniger privat als ein normales Kopieren. Abschaltbar unter Einstellungen → Diktieren; dann fordert die App Windows auf, Diktate nicht in Win+V oder der Cloud-Zwischenablage zu speichern.
- Eine fehlgeschlagene Aufnahme („Erneut senden“) wird beim nächsten Start gelöscht, wenn sie älter als ein Tag ist.
- **Log nur noch für Fehler** (auf 256 KB begrenzt). Es enthielt nie Text, aber Uhrzeit und Länge jedes Diktats;
  das schreibt es nur noch mit `DICTATE_DEBUG_LOG=1` zur Fehlersuche.
- Reste abgebrochener Diktate (App beendet, PC aus während der Aufnahme) werden beim Start gelöscht.
- „Alle Daten löschen“ löscht jetzt auch das Log und eine aufbewahrte fehlgeschlagene Aufnahme.
- **Doppeltipp nach dem Tippen:** Hatte man vorher normal getippt, wurde der erste Druck auf Strg+Win ignoriert;
  der Doppeltipp startete dann nicht freihändig, sondern nur eine kurze Aufnahme. Behoben (Test im Selbsttest).
- **Windows-Meldungen nach dem Diktat jetzt auch bei bestehenden Installationen aus:** 1.0.2 hatte nur den Standard
  geändert, wer schon eine `settings.json` von 1.0.1 hatte, behielt „an“. Einmalige Umstellung beim Start;
  wer sie will, schaltet sie unter Einstellungen wieder ein.

## 1.1.0 – 02.12.2026
- **Sechs Bubble-Stile zur Auswahl** (Einstellungen → Diktieren): Orb, Glas-Pille, Schmale Leiste, Punkt,
  Sprechblase (Dictate-Farben), Ring – mit Farbwahl und Live-Vorschau. Die Aufnahme-Animation folgt der Stimme.
- **Moderne Oberfläche:** Windows-11-Stil über WPF-UI (MIT), hell; Einstellungs-Tabs scrollen auf kleinen Bildschirmen.

## 1.0.2 – 01.12.2026
- Standard-Hotkey wie Wispr Flow: **Strg+Win halten** = sprechen, **Strg+Win+Leertaste** oder Doppeltipp = freihändig.
- Tastenkürzel-Dialog nimmt jetzt auch Kombinationen auf, die Windows selbst belegt (Win+Leertaste), und reine
  Modifier-Kombinationen (Strg+Win, per Loslassen bestätigt). Tastennamen in der Vorschau auf Deutsch.
- Kein Startmenü und keine Menüleiste mehr nach einem Hotkey mit Win oder Alt (Release wird maskiert).
- Die Bubble verdeckt keine eigenen Fenster mehr (Einstellungen, Verlauf, Dialoge).
- Windows-Meldungen nach dem Diktat („Eingefügt“, „Keine Sprache erkannt“) standardmäßig aus; Fehler werden weiter gemeldet.

## 1.0.1 – 01.12.2026
- Update-Check über `sejerlaenner.tech/dictate-desktop/version.json` (Subdomain `apk.sejerlaenner.tech` entfällt).

## 1.0.0 – 01.12.2026
- Erste Fassung: Voica-Fork mit Dictates Transkription (Groq-Felder, Stil-Satz, Wortliste, Echo-Schutz),
  Stille-Erkennung (Silero/sherpa-onnx 1.13.3), Hotkey Halten + Doppeltipp, Bubble, Zwischenablage-Rückgabe,
  KI-Glätten (aus), deutsche Oberfläche, Autostart, Aufbewahren fehlgeschlagener Aufnahmen. Nie verteilt.
