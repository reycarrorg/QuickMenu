# Quick Menu 2.4.3 performance review

**Recommendation — advance to isolated desktop regression testing.** Keep 2.4.2 installed until interactive QA closes. No release, merge, startup change or deployment is part of this review.

The largest confirmed gains are in periodic work. They do not establish a percentage improvement in whole-app performance. On the same Windows x64 host, totals-only sampling went from 0.1530 to 0.01095 ms, steady master audio reads from 0.9930 to 0.8495 ms and sparse GPU replay from 1.556 to 0.907 ms. The sparse replay allocated 17,536 bytes per batch compared with 1,019,225 before. All six paired trials favored the candidate on those operations.

A Settings-to-Home round trip improved by 3.7% at the median. The Meters-to-Home cycle took **2.1% longer** at the median, though the p95 fell from 19.20 to 18.58 ms. Hidden process startup was **1.0% slower** at the median and full sampling was **0.3% slower**. Changed-sample raster p95 rose about 2.6%. Treat these small differences as mixed. The primary remaining cost in the sampled UI is constructing and laying out controls. Each Meters-to-Home cycle still allocates about 3.3 MB.

## Scope and evidence

The checkpoint is [7109f35](https://github.com/reycarrorg/QuickMenu/tree/7109f35fbdfb85cddcb23c2f426c5da00d5754f6), based on the atomic-preferences work from [PR 2](https://github.com/reycarrorg/QuickMenu/pull/2). The original 2.4.2 desktop files and preview sources matched the archived build inputs. The native and design harnesses used the same candidate source bytes as the delivered build.

The [reproduction guide](bench/README.md) describes the six alternating pairs, raw [paired trials](bench/evidence/pairs.json), [hidden idle trials](bench/evidence/idle.json) and optional C++ experiment. Runs used x64 .NET Framework, optimized compilation, one machine and separate processes. Render tests used offscreen software rendering and synthetic content. The collector had a restricted process view. Actual app count, driver conditions, desktop composition, power plan and user load may affect results. Tests used read-only audio queries and isolated temporary profiles or in-memory fixtures. No user app was closed.

- Each pair covers both builds. Ordering alternates by pair. Each run contains 24 Home and 24 Settings cycles, 96 changed and 96 unchanged layout updates, 24 software rasters, 24 meter cycles, 28 samples per collection mode and 35 read-only audio trials. GPU trials use 64 replays per mode of eight synthetic counters for each of 512 process IDs.
- Startup uses a new process with a hidden test palette. No cold-boot, tray registration, physical input or first on-screen frame was timed. Render timings cover synchronous work. Dispatcher drainage and sleep time are excluded. CPU values reflect OS accounting resolution. Allocations are AppDomain counter deltas. Very small batches can read zero.
- The table reports medians of within-run percentiles and signed time changes. Pair counts make run-to-run variation visible. These are descriptive samples, not confidence intervals. The test does not measure power draw, heat, game FPS accuracy or end-to-end input latency.

## Paired observations

Each cell gives baseline / candidate. Times are in ms. Percentiles are medians of six run percentiles per build. Wins count pairs with a lower candidate p50. Single observations per run omit p95.

| Work | p50 | Change | Wins | p95 | Allocated B/op | Timing |
|---|---:|---:|---:|---:|---:|---|
| Process to hidden ready | 237.9 / 240.2 | +1.0% | 4/6 | - | - | mixed or small |
| Managed startup | 193.9 / 195.1 | +0.6% | 4/6 | - | - | mixed or small |
| first wpf layout | 206.9 / 209 | +1.0% | 3/6 | - | 5,747,680 / 5,723,104 | mixed or small |
| home layout | 8.105 / 7.953 | -1.9% | 5/6 | 10.44 / 10.44 | 1,703,055 / 1,678,223 | mixed or small |
| settings home roundtrip | 14.66 / 14.12 | -3.7% | 5/6 | 16.61 / 16.02 | 2,871,751 / 2,826,161 | mixed or small |
| changed sample layout | 0.4947 / 0.4998 | +1.0% | 2/6 | 0.6542 / 0.6162 | 74,070 / 74,070 | mixed or small |
| unchanged sample layout | 0.03485 / 0.0192 | -44.9% | 6/6 | 0.05285 / 0.0217 | 14,762 / 10,752 | faster |
| changed sample raster | 2.86 / 2.855 | -0.2% | 3/6 | 3.298 / 3.383 | 90,453 / 90,453 | mixed or small |
| meters home cycle | 16.5 / 16.86 | +2.1% | 2/6 | 19.2 / 18.58 | 3,343,671 / 3,304,227 | mixed or small |
| full metrics | 0.1649 / 0.1654 | +0.3% | 3/6 | 0.276 / 0.2925 | 31,578 / 31,578 | mixed or small |
| totals only | 0.153 / 0.01095 | -92.8% | 6/6 | 0.242 / 0.01525 | 31,598 / 0 | faster |
| system accent 100 | 0.0623 / 0.00125 | -98.0% | 6/6 | 0.0957 / 0.0013 | 101,827 / 0 | faster |
| audio read | 0.993 / 0.8495 | -14.5% | 6/6 | 1.173 / 0.9978 | 702 / 0 | faster |
| GPU sparse | 1.556 / 0.907 | -41.7% | 6/6 | 1.723 / 0.9391 | 1,019,225 / 17,536 | faster |
| GPU idle | 1.555 / 0.8995 | -42.2% | 6/6 | 1.699 / 0.9345 | 1,019,225 / 10,240 | faster |
| GPU dense | 1.555 / 0.999 | -35.7% | 6/6 | 1.708 / 1.116 | 1,019,225 / 395,255 | faster |

The timing labels require at least five matching pairs and a change of at least 5% in median p50. This descriptive rule does not establish significance. Zero recorded allocations or CPU time can reflect counter resolution. All three GPU replay digests matched across builds.

## Hidden idle trials

| Build | Elapsed ms | CPU ms | Handles start / end | Private bytes start / end | Working set bytes start / end |
|---|---:|---:|---:|---:|---:|
| baseline | 12008.0 | 0.00 | 444 / 444 | 99,803,136 / 74,387,456 | 77,475,840 / 70,725,632 |
| candidate | 11998.8 | 0.00 | 444 / 444 | 99,721,216 / 74,551,296 | 77,561,856 / 70,684,672 |
| candidate | 12003.9 | 0.00 | 444 / 444 | 100,360,192 / 75,059,200 | 77,602,816 / 70,791,168 |
| baseline | 12000.4 | 0.00 | 444 / 444 | 102,912,000 / 75,010,048 | 77,516,800 / 70,651,904 |

## Sustained work and idle cost

Each build also ran a separate [baseline](bench/evidence/long-baseline.csv) and [candidate](bench/evidence/long-candidate.csv) stress pass with 120 iterations per navigation scenario and 480 each for changed and unchanged data. In that run the meter cycle was 17.17 versus 17.11 ms and the Settings round trip was 14.87 versus 14.35 ms. The changed-sample heap returned to the same measured level across each block. Software rasterization remained about 2.8 ms. This bounds the observed regression in these trials without proving long-term stability.

An additional minute of hidden idle per build recorded 0 ms of CPU at the counter's resolution. Handles fell from 445 to 439 for both. Private bytes at the end were 76,271,616 and 74,633,216 respectively. Both released their HWND on exit. These are short probes, and garbage collection, working set trimming and test scaffolding influence the readings. No long-term leak or battery conclusion follows.

## Engineering decisions

**Sampling and UI scheduling.** A totals-only view skips process enumeration, target lookup and per-app aggregation. The full path stays active when the app bar needs individual shares. Catalog changes refresh the watched paths. A canceled worker loses ownership before the replacement starts. Each sampler awaits its dispatcher update before queuing another, and asynchronous delays release the worker between readings. During the first interval after switching modes, only the prior machine totals can remain on the gauges. Per-app attribution waits for fresh data. Hiding the app row or closing a pane stops unnecessary refresh work. Cosmetic widget changes no longer restart the FPS helper.

**Rendering and integration.** Gauges reuse their last geometry when the value is unchanged. The palette paints one completed section layout, and the system accent calculation is cached by actual accent and light/dark state. The current validated client mask is reused on refresh. The plain Sound view retains the read-only endpoint binding, rechecks the default ID, and rebinds after failed reads. Pickers, session lists and edit validation keep their original rules. Endpoint refresh remained measurable at under 1 ms. A broader COM event subscription would require explicit invalidation, unsubscription, session ownership and dispatcher handling. The trial did not justify that extra lifecycle work. No driver, overlay or system-wide hook was added.

**Startup and recovery.** Task Scheduler inspection is diagnostic only. Deferring it until dispatcher idle removes a blocking call from synchronous initialization. Eight first-use STA probes returned unavailable at a median 62.52 ms. Eight worker probes returned unavailable at 62.93 ms. The cost was shifted and not eliminated. Successful scheduler access and actual first-launch gains require desktop verification. Existing opt-in and legacy controls still use their synchronous guards. The manifest now matches the assembly version, with a build-time check. Existing atomic preference writes, retry behavior and profile format remain unchanged.

**Window placement.** The baseline QA checkpoint reported overflow onto a second display. A single pre-animation measurement cannot guard later growth. The candidate clamps at open and after coalesced size changes using the selected monitor work area in pixels. It keeps the original anchor and caps height for scrolling. There is no redesign. The 723 simulated cases test the placement calculation. Actual mixed-DPI transitions, monitor changes and post-animation behavior still need live verification.

## Architecture decision

Keep C# and WPF with Windows APIs for the main interface, Core Audio and performance counters, plus the existing optional C++ FPS reader. This keeps the established rendering, accessibility, profile and distribution behavior. The main x64 executable grew from 392,704 to 398,336 bytes, an increase of 5,632 bytes or 1.43%. The 182,272-byte FPS helper has identical source, build flags and import set. No additional runtime package ships.

| Option | Evidence and tradeoff | Decision |
| --- | --- | --- |
| Existing .NET Framework and WPF | Repeated sampling and color lookup improved without UI replacement. Physical UI timing remains unmeasured. | Keep and profile the remaining layout cost on a real desktop. |
| Native C++ counter parser | Three 64-iteration trials produced median p50s of 0.1711 ms sparse, 0.1664 ms idle and 0.3729 ms dense. The prototype handles canonical UTF-16 fixtures and numeric group IDs, excluding collection, conversions and the interop boundary. | Keep as a benchmark. Its sparse advantage over optimized C# is about 0.736 ms per 1.3 s, roughly 0.057% of one core under this workload before integration costs. |
| Rust with Windows bindings | Suitable for an isolated component. New ABI, toolchain, deployment and UI parity work would be required. No Rust speed measurement was made. | Revisit only if native work dominates a foreground trace or a safety-critical component warrants migration. |
| New native Win32 UI or WinUI front end | Would require new control, accessibility, drag, layout, focus, theme and animation validation. No end-to-end performance advantage has been demonstrated. | Defer. |
| Modern .NET and Native AOT | Existing WPF reflection and COM use require explicit compatibility work. Trimming is unsuitable as a drop-in size optimization for this build. | Do not change the deployment model for this candidate. |

The [native prototype](bench/GpuNative.cpp) validates expected group shares. The managed sparse, dense and idle outputs matched the baseline digests. Additional frozen-brush, font and geometry cache prototypes saved roughly 1% or less of UI allocations with inconsistent speed changes. They were left out. Converting the UI, changing the sampling cadence, or adding a process-wide service would need stronger evidence.

## Verification and open gates

- Native x64 self-tests passed. The 100 offscreen preview PNGs matched 2.4.2 byte for byte and decoded pixels matched. All 33 native PNGs matched a same-session rerun of the archived 2.4.2 executable in isolated test mode. The historical mixer image differed in its second device row, so pairing both builds under the same conditions mattered.
- Passed 10,376 preview interaction checks plus layout and restart persistence, 2,316 accessibility checks, 150 simulated scale/viewport cases, 14 screenshot checks and 723 pure placement cases. Read-only audio and microphone, stored preferences, battery fixtures, app catalog, actions and app priority checks passed.
- A private dispatcher stalled for 850 ms accumulated only one pending sample. The replacement survived stale cancellation. All 96 rapid start/stop owners disposed, and hidden updates were suppressed. The continuity test confirmed that retained gauge values did not carry over app attribution.
- All 32 retained audio endpoint reads agreed with freshly opened endpoints. Recovery from a simulated partial read failed safely and rebinding worked. Optional real mixer session enumeration was denied in the restricted session. No real device was switched.
- The existing QA checkpoint reported Menu key registration and tray recovery. It did not establish physical key delivery. To preserve the live run, interactive tray, widget, real foreground FPS, physical hotkeys and on-screen tests were deferred. Device loss, a working Task Scheduler service, longer user sessions, real frame pacing and power remain open. Do not infer release readiness from a static render.

## Rollback

Keep the candidate extracted separately. Never launch it while another copy is running. The shared instance signal can activate that copy. After QA closure, use a disposable profile for the candidate. Exit only the test instance and verify helper exit. Restore the original session by using the untouched 2.4.2 folder, original profile and shortcut. The source checkpoint is the parent of the performance commit. No installer, user configuration migration, rollback script, merge or release is required.

## Engineering references

- Microsoft on [WPF object lifetimes and frozen resources](https://learn.microsoft.com/en-us/dotnet/framework/wpf/advanced/optimizing-performance-object-behavior), [dispatcher scheduling](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/threading-model) and [startup timing](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/application-startup-time).
- Microsoft on [Core Audio endpoint notifications](https://learn.microsoft.com/en-us/windows/win32/coreaudio/endpointvolume-api), [performance counter arrays](https://learn.microsoft.com/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw), [trimming constraints](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities) and [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/).
- Open-source comparisons included [PowerToys runner](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/runner.md), [EarTrumpet](https://github.com/File-New-Project/EarTrumpet) and [Rust for Windows](https://github.com/microsoft/windows-rs/). No external implementation or new dependency was incorporated.
