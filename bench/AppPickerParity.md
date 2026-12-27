# App picker window eligibility

The first index stored only a set of process IDs. A synthetic test changed a window's process between enumeration and listing applications. The indexed picker returned an app with no matching window. The baseline rejected it.

The revised implementation stores one representative window handle per process for the duration of one refresh. It validates the current process, visibility and owner before inspecting executable metadata. A stale handle triggers a fresh main-window search for that process, which also handles a second eligible window. A failed desktop enumeration retains the original full fallback. New windows opened after the snapshot can appear on the next refresh.

## Verification

- Run `./bench/CheckSuggestions.ps1 -Root <checkout>` from the patched branch with the baseline and candidate. The deterministic harness exercises recycled, hidden and newly owned windows, an eligible second window, access denial, 120 randomized tables with fallback on and off, and disposal. See `bench/evidence/WindowChurn.csv`.
- Run `./bench/CheckWindowOnly.ps1 -Root .` from a Windows interactive session. It compiles the production window index and revalidation helpers, reads Win32 window metadata, and compares the result with a per-process owner and visibility walk. Only aggregate counts and timing leave the probe. See `bench/evidence/WindowOnly.csv`.

In 48 alternating live desktop comparisons, the two eligibility sets agreed 48 times. There were 354–359 native windows and 56–57 process groups, including one minimized and one owned visible window. One group changed between surrounding snapshots. The per-group Win32 reference walk took 2,042.9 µs median and 4,169.4 µs p95. The index took 65.75 µs median and 175.2 µs p95. The timed interval excludes the process list, executable metadata, icon lookup and rendering.

A separate full-source test matched ordered suggestions in 20 pairs. Its process table was isolated with only three processes and no visible main windows, so this did not verify the complete app picker on a user's desktop. Repeat with actual open desktop applications before release.

## Synthetic process and path replay

Median of five alternating trial p50 values. OS calls are replaced by fixtures.

|Fixture|Original µs|Revalidated µs|
|---|---:|---:|
|15 processes, 9 windows|9.3|9.5|
|300 processes, 250 windows|125.3|49.7|
|1,200 processes, 1,000 windows|1,431.0|107.9|
|4,000 processes, 2,000 hidden windows|8,376.8|33.0|
|300 processes, distinct paths|787.9|754.0|

The small fixture regressed 0.2 µs. The desktop fixture allocated 42,521 bytes versus 40,332 originally. Additional memory exists for the duration of a refresh only. No other session, saved app, executable or launch checks are changed.
