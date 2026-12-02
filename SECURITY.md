# Security and privacy

Please report security vulnerabilities privately through [GitHub security advisories](https://github.com/igoingtodevx/offthekeys-windows/security/advisories/new). Do not include real API keys, recordings, transcripts or unredacted logs. Ordinary bugs can be reported as issues.

## Data flow

- Audio and optional vocabulary are sent directly to the configured Groq API endpoints over HTTPS. Optional text cleanup sends the transcript to Groq as well. Groq's privacy settings apply.
- The optional daily update check reads version metadata from sejerlaenner.tech. It does not install updates. A user-configured system proxy may participate in network requests.
- Local settings, optional history/audio and the DPAPI-protected API key live under `%APPDATA%\Offthekeys`. A development environment variable can supply a key.
- App history and recording storage are disabled by default; failed audio is retained for retry and removed on a later launch if older than a day. Interrupted recordings are also cleaned up on launch.
- Windows clipboard history may retain transcripts and can be disabled for dictations. The application receiving the text and the operating system have their own data handling.
- The app's diagnostic log is local; review it before sharing. ONNX Runtime telemetry is explicitly disabled on startup. A failure to disable it is logged.
- Releases are currently unsigned. Prefer official downloads and compare checksums.

Only the latest release is maintained. This project has not undergone an independent security audit.
