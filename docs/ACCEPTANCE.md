# Nghiệm thu trung thực
| Gate | Trạng thái lúc tạo source |
|---|---|
| Repo source / upstream pins | Source pin inspected |
| C# public API / WAV / SRT mock | CI must compile and pass; no local .NET SDK |
| Single portable ViVoice.exe < 10 MiB; icon and window construction | CI restriction; measure actual successful artifact |
| Windows GUI | Build in Windows CI; manual user smoke required |
| Live CIT Turbo voices/audio/48 kHz | PENDING on user PC; verify-live.ps1 |
| PDF/clone rights validation | Original CIT workflow (native handoff), manual |
| B27-G2P source registry | pinned local blob reader; no converter distributed; real checkout and dialect test pending |
| CDCABI local C scalar B27/T5/matvec | PASS: compiled inspected upstream C99 source at locked revision in temporary local scratch (numeric smoke only); binary not redistributed |
| Python arithmetic tests | PASS: 2 unit tests + syntax compile |
| Student PyTorch forward/backward | PENDING: torch not installed; synthetic smoke provided |
| Student trained checkpoint / Lite codec / clone encoder / 30–50 MiB real package | NOT IMPLEMENTED / R&D; budget estimate only |
| Model/audio quality/vocoder latency | PENDING; no MOS/CER/RTF or clone fidelity claim |
| Signed Windows installer | Not signed/not an installer; no claimed antivirus clearance |

Real evaluation: first test verified default voice + WAV/SRT on owner's PC. Compare Turbo baseline and each candidate across held-out Vietnamese regional and tonal cases (numbers, names, bilingual content, 56 ambiguity groups), manually inspect timing, RTF, peak RAM, disk, audio CER/WER with a frozen recognizer and confidence intervals, human listening/MOS, speaker similarity on consented references using independent evaluator, no speaker leakage. For 48 kHz output measure actual codec quality, not just resampling. Preserve citations and rights; require measured installed MiB including weights/runtime and assets before declaring <50 MiB. Separate incremental package and total system demand. Do not publish checkpoints trained on non-authorized recordings.
