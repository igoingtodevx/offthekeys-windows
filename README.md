<p align="center"><img src="docs/icon.png" width="80" alt="Offthekeys icon"></p>

# Offthekeys for Windows

**Freedom from your keyboard.**

I use voice typing on my phone a lot, especially for longer messages and prompts. Offthekeys is the Windows version I wanted: hold a key, talk, release. The transcript goes into the app you were using.

- [Latest Windows release and SHA-256 checksum](https://github.com/igoingtodevx/offthekeys-windows/releases/latest)
- [Download and screenshots](https://sejerlaenner.tech/tools/offthekeys)
- [Offthekeys for Android](https://github.com/igoingtodevx/offthekeys-android)

## Getting started

Windows 10 (1809 or later) or Windows 11, x64. No installation required.

1. Download the release ZIP and extract it, keeping the included licence files.
2. Open it and enter your own [Groq API key](https://console.groq.com/keys). Groq has a free tier; its limits and pricing apply.
3. Hold **Ctrl+Win** to record. Release to transcribe. Double-tap or press **Ctrl+Win+Space** to record hands-free; tap again to finish. You can also click the floating bubble.

The executable is unsigned. Windows may show a SmartScreen warning. Check the source, release checksum and download origin before running any unsigned program.

![Settings and recording indicator](docs/settings.webp)

## What it does

- A movable recording bubble with six styles and custom colours.
- Local voice activity detection (Silero VAD) to skip silent recordings and shorten long pauses before upload. If the detector fails, the original recording is sent.
- Whisper transcription through Groq, using the request settings and language prompts from Dictate Keyboard.
- Optional vocabulary, text cleanup and local history. Clipboard contents are restored after insertion when possible.
- A configurable shortcut. If Windows blocks insertion into an elevated application, the result stays on the clipboard.

## Privacy

Audio goes directly to Groq with your own API key. There is no Offthekeys transcription server and no analytics service. The Windows app is **not offline**. Groq's data controls and terms apply, including its Zero Data Retention setting where available.

The app's own transcript history and recording storage are off by default. Windows clipboard history is on by default and can be disabled for dictations. The latest failed recording can be retained for retry and is cleaned up on a subsequent launch if older than a day. The optional update check reads a small JSON file from sejerlaenner.tech. See [Privacy and security](SECURITY.md) for details.

## Build from source

Use the .NET 8 SDK on Windows:

```powershell
dotnet restore Voica.sln
dotnet build Voica.sln -c Release
dotnet run --project tests/LogicTests -c Release
dotnet publish src/Voica/Voica.csproj -c Release -r win-x64 -p:PublishSingleFile=true -o out
```

The solution retains the upstream internal name `Voica`. The output is `Offthekeys.exe`. To run the Windows self-tests, use the built executable with `--test-all` in a separate test account or CI. The tests do not require a Groq key.

The Windows x64 build uses the pinned official sherpa-onnx 1.13.3 no-TTS native library. See [native dependency provenance](src/Voica/Native/win-x64/README.md).

## Credits and licence

Forked from [Voica for Windows](https://github.com/Inhum/voica-win) by Ivan Ushakov (MIT), with transcription and speech detection logic adapted from [Dictate Keyboard 6.4.0](https://github.com/DevEmperor/DictateKeyboard/tree/v6.4.0) by DevEmperor (Apache-2.0). Offthekeys is an independent project, not endorsed by either upstream.

See [LICENSE](LICENSE), [NOTICE](NOTICE) and [LICENSES](LICENSES/) for copyright, licensing and third-party notices. The source includes MIT and Apache-2.0 components.
