# Contributing

Use a separate branch and keep changes focused. Explain the problem and how you tested the fix. For a privacy or security issue, see [SECURITY.md](SECURITY.md) instead of opening a public issue.

The Windows implementation uses .NET 8 and WPF. Run the build and platform-neutral checks documented in [README.md](README.md), and run the Windows self-tests in an isolated test account or CI. Please add regression checks for changes to transcription, storage, hotkeys or network handling.

The historical Voica spec in docs/CORE-SPEC.md is retained for reference to existing code comments; Offthekeys behaviour differs in several places. Do not treat it as the current product contract.
