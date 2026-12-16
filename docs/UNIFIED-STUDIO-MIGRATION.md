# ViVoice Unified Studio — migration contract (2026-12-16)

## Product contract
ViVoice is one Windows desktop product combining the licensed functionality of CIT Voice Studio, the official VieNeu-TTS v3 Turbo backend, and optional verified CVNSS4.0 adapters. It MUST NOT depend on a separately installed/running CIT Voice Studio, an existing CIT localhost HTTP server, or a LAN IP. The current v0.1.1 implementation does not meet this contract.

## Existing implementation inventory
- `src/ViVoice.Core/CitClient.cs` hardcodes `http://127.0.0.1:8001/` and CIT-specific API endpoints.
- `src/ViVoice.WinForms/Program.cs` starts an installed CIT process and redirects PDF, clone enrollment, dictionary management, and advanced editing to its UI.
- `CvnssFrontEnd.cs` needs an external local B27-G2P checkout.
- No VieNeu v3 Turbo weights, native inference runtime, codec, or independent CIT workflow implementation is bundled.
- Existing tests and CI validate a thin client, not a standalone full studio.

## Required architecture
```
ViVoice.WinForms (single-window studio)
  -> ViVoice.Application (commands, projects, jobs, cancellation)
     -> ViVoice.Speech.ISpeechEngine
        -> VieNeuTurboLocalEngine (in-process or private child process owned by ViVoice)
     -> ViVoice.Language (CQN/CVNSS4.0/phoneme adapters; verified source)
     -> ViVoice.Media (WAV/MP3, SRT, mixing, timeline, PDF/doc extraction)
     -> ViVoice.Voices (consented enrollment, presets, deletion)
     -> ViVoice.Persistence (projects, dictionary, history, settings)
```
No CIT HTTP client in production execution path. An optional migration importer may read local CIT exports, but must not start CIT or connect to CIT's API. A private subprocess, if required by the official inference implementation, uses stdin/stdout or named pipes with restricted ACLs and is shipped/managed by ViVoice.

## Functional parity checklist (each requires real end-to-end tests)
1. Text TTS, voice selection, emotion/pause markup, speed and pronunciation dictionary.
2. Multi-speaker conversations and per-line voice selection.
3. WAV/MP3 exports, SRT generation, subtitle-aligned dubbing and streaming playback.
4. TXT/DOCX/PDF import, batch jobs, per-sentence edit/retry and cancel.
5. Consent-based voice enrollment from microphone and audio file; voice library, delete/export.
6. Project save/open, history, settings, error recovery and offline diagnostics.
7. CVNSS4.0 reversible conversion only for validated canonical mappings; explicit ambiguity; original CQN preserved.
8. Official VieNeu v3 Turbo 48 kHz parity, measured on a real Windows machine with CPU/GPU paths.
9. Clean Windows machine: install/run without CIT; no calls to 127.0.0.1:8001 or LAN.
10. Rights/attribution, weight licenses, checksums and deterministic release manifest.

## Size policy
- Target <10 MiB **incremental application shell**, excluding separately licensed weights, official runtime dependencies and .NET Desktop Runtime.
- Offline-full release must declare and include all required model/runtime assets; do not label a thin shell 'offline complete'.
- Reuse local VieNeu files only after hash, version and licensing verification; never silently download, modify or delete a user's model files.
- Publish two clearly named variants if needed: `ViVoice-Light` (requires verified existing model/runtime, but not CIT) and `ViVoice-Offline-Full` (all redistributable dependencies included).
- Never claim model compression or quality parity without benchmarks.

## Migration phases
A. Freeze upstream CIT functionality inventory and licenses; write golden tests.
B. Introduce ISpeechEngine and local VieNeu backend; remove CitClient from UI startup and build.
C. Port missing CIT workflows natively; replace all 'Open CIT' actions.
D. Embed licensed CVNSS4.0 data/adapters with checksum and explicit ambiguity.
E. Publish self-contained installer + portable ZIP; run clean-VM acceptance and audio benchmarks.

## Release gates
Build x64 on Windows 10/11; fresh VM with no CIT installation; launch and generate genuine Turbo speech; import PDF, clone with consent, edit, batch, export; no CIT process/HTTP dependency; verify 48kHz audio and parity; document total installed size; sign binaries when possible. A green mock CI is insufficient for release approval.

**Status:** This document is a migration contract, not a claim that the standalone engine or full CIT parity has been implemented.
