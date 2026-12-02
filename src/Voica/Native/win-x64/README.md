# Native sherpa-onnx dependency

The Windows x64 release replaces the stock NuGet C API DLL, which contains unused
eSpeak NG TTS code, with the official upstream no-TTS build of the same version.
The managed binding, speech detection settings, Silero model and ONNX Runtime
are unchanged. No TTS functionality is used by Offthekeys.

Upstream: https://github.com/k2-fsa/sherpa-onnx/releases/tag/v1.13.3

Archive: sherpa-onnx-v1.13.3-win-x64-shared-MT-Release-no-tts-lib.tar.bz2
SHA-256: ea7def7f3058ae8761311e02c236e5f1625f773389b35b16ac2482d8104c8f18

Extract lib/sherpa-onnx-c-api.dll from that archive.
SHA-256: f59c9bd62354daf198f9a464d3447e63940b88d75bb18547e37cc7638781533f

The onnxruntime.dll in that archive is byte-identical to the existing NuGet
runtime (SHA-256 756c938b0f2d14c45c7ad469c6429041d7e905ee6c6ad6049aa67ce937567e97).

The C API DLL is distributed unmodified under the upstream Apache-2.0
licence; see LICENSES/Sherpa.txt and upstream source and dependency notices.
The original DLL exports espeak_Initialize; the replacement does not.
The project verifies the pinned DLL at build and bundle time. The Windows
self-tests verify the actually loaded libraries after the speech fixtures.
