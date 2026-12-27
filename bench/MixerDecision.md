# Plain Sound and mixer session discovery

## Decision

Plain Sound renders a single master level. Open a master-only bank for this page and discover sessions on explicit mixer requests. Keep fresh per-stream process lookups. This changes a diagnostic detail. On a fresh start, the health file says the mixer is waiting until discovery actually runs. The pointer and keyboard mixer paths still request sessions, and failure still tries the master-only fallback.

The alternative in #8 reused a resolved executable within one enumeration when a PID and a session identifier repeated. Its high-repeat benchmark looked promising. A synthetic differential test then changed access or process state between stream reads. The cache diverged from the original grouping in six of fifteen cases, including a process exit after a failed volume read. No production path should assume these transitions are impossible. Churn tests are deterministic simulations, and their frequency on live systems is unknown.

## Results

Windows x64, .NET Framework optimized probes. The local session allowed master endpoint reads and denied app-session access. All four endpoints returned matching master values, with four session censuses and all eight full-bank requests denied. No live session names or device IDs are written to output. The session denial means duplicate-pair prevalence and active stream behavior remain unverified.

Median of six alternating batches per variant. Each batch uses 40 fresh binds after two warmups. These timings cover the extracted production BindAudio body, default playback endpoint and bank construction. They exclude disposal, WPF rendering, file writes and app startup. The explicit Mixer here exercises the access-denied fallback. CPU-time totals include warmup and disposal and are too coarsely quantized for an efficiency claim.

| Binding | Before p50 / p95 ms | Deferred p50 / p95 ms |
|---|---:|---:|
| Plain Sound | 0.360 / 0.439 | 0.132 / 0.162 |
| Explicit Mixer | 0.370 / 0.472 | 0.362 / 0.409 |

The measured improvement applies to first plain binds or previous session failures. Previously, a plain bind after a successful session probe could already skip discovery.

## Replay

Use PowerShell from the root of this change. Set $old to the root of 97b23c5 or fe99470. The synthetic check compiles managed doubles for no-device, first bind, denial, successful explicit discovery, endpoint switch and recovery. A regular run performs read-only playback endpoint queries. The opt-in parity check fails if it cannot inspect the actual endpoint sessions.

```powershell
./bench/CheckSoundBind.ps1 -Root $old -Synthetic
./bench/CheckSoundBind.ps1 -Root . -Synthetic -Deferred
./bench/CheckSoundBind.ps1 -Root $old -Iterations 40
./bench/CheckSoundBind.ps1 -Root . -Iterations 40 -Deferred
./bench/CheckMixerChurn.ps1 -Baseline $old -Candidate .
./bench/CheckMixerParity.ps1 -Baseline $old -Candidate .
```

CheckMixerChurn.ps1 uses the fixture definitions from bench/MixerScale.cs on the candidate branch. It replaces process reads with anonymous synthetic states before compiling. Against the rejected lookup cache it intentionally exits with a failure code. The deferred version preserves the original LoadSessions behavior and matches all fifteen cases. For a live validation pass, check the full and inline mixer on a machine with visible audio sessions, then switch output and restart one source. Confirm row identity, fallback and meter updates without changing the user's volumes.
