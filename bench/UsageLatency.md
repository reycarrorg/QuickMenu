# Usage toggle latency

The full menu owns the total versus share preference for both the main window and pinned Metrics. The candidate updates both on the dispatcher while one background task performs the existing snapshot-checked atomic save. Reversals received during a write collapse to the latest value. On an unsuccessful final write both visible captions report "View not saved". The next edit retries. On quit, the owner waits for the in-flight file task and saves the last choice if needed. Preview writes stay synchronous.

## Replay

Use Windows x64 and PowerShell in a checkout of this PR. Keep the source under test in a separate worktree. Use the unmodified fe99470 tree as the baseline.

~~~powershell
.\bench\CheckUsageLatency.ps1 -Root ..\baseline -Baseline -Count 12
.\bench\CheckUsageLatency.ps1 -Root . -Count 12
~~~

The probe compiles a hidden WPF palette against the actual application sources, uses deterministic sample data, and redirects files to a separate temporary folder. The baseline saves to the preview usage filename because its test flag also selects that filename. The candidate exercises the production persistence path in the temporary folder. Both call the same checked writer. No companion apps, real UI input, or desktop presentation are involved.

Each row measures one toggle or a deliberately compressed burst of six reversals without yielding to the dispatcher. Click time ends after synchronous WPF layout. Durable time includes the writer and dispatcher completion. Both start at the first click. The zero-delay case uses ordinary real file I/O. The 8 and 40 ms cases inject a sleep immediately before each write. Windows scheduling can extend the actual delay. The reported p95 of a short batch is effectively its maximum. Do not extrapolate the six-click batch to ordinary pointer input.

A separate held-writer test exercises continued dispatcher input and shared widget state. Other checks cover a changed file, retry, page rebuild, pending reversal on exit and file reload. Writes still share the preference lock with other settings, so unrelated synchronous saves can wait. A process crash can lose the last uncommitted choice. No attempt is made to delay shutdown for UI continuations.

## Four paired runs

Median of the four per-run measurements, with alternating order. Times are milliseconds. Writes are counts per burst.

|Injected delay|Clicks|Build|Click p50|Click p95|Durable p50|Durable p95|Writes|
|---:|---:|---|---:|---:|---:|---:|---:|
|0|1|before|2.984|7.327|3.028|7.378|1.0|
|0|1|after|0.709|5.339|2.428|6.546|1.0|
|0|6|before|14.237|15.364|14.307|15.424|6.0|
|0|6|after|0.660|0.823|4.575|5.370|2.0|
|8|1|before|15.604|24.156|15.675|24.217|1.0|
|8|1|after|0.828|0.921|15.528|20.947|1.0|
|8|6|before|105.612|109.470|105.764|109.533|6.0|
|8|6|after|0.794|0.852|31.511|43.419|2.0|
|40|1|before|47.304|61.570|47.364|61.625|1.0|
|40|1|after|0.859|4.588|47.200|57.840|1.0|
|40|6|before|296.195|312.240|296.255|312.301|6.0|
|40|6|after|0.772|0.893|95.692|114.730|2.0|
