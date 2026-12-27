# Quick Menu 2.4.4 · Windows x64 regression handoff

This is a performance candidate. The last independent 2.4.2 report was **HOLD**. Its Preferences page crossed a stacked monitor boundary twice. This build corrects that path. Only an independent desktop rerun can clear the hold.

## What changed

The [original interaction review](INTERACTION-LATENCY.md) describes the previous experiment. The following results supersede the draft queue for this build. Times measure the named operation in milliseconds. The workloads differ, so ratios cannot be combined.

|Area|Decision and evidence|Remaining limit|
|---|---|---|
|#15 Preferences|Recalculate the scroll container and its parents before placement. Of 320 hidden WPF page cases, initial boundary violations fell from 122 to zero and stale heights from 170 to zero. 202 pages needed scrolling.|Real pointer and wheel on a visible stacked desktop.|
|#16 Usage view|Apply the choice to both views immediately and coalesce checked writes. Median click through layout fell from 2.984 to 0.709 on disk and from 47.304 to 0.859 with a 40 ms stall. Six rapid reversals used two writes instead of six. See [paired runs](bench/UsageLatency.md).|Layout excludes presentation. A crash can lose a pending choice. Normal exit flushes it.|
|#6 My apps|Walk visible windows once, recheck identity and fall back after churn. 48 real window comparisons matched. Window-only median fell from 2.043 to 0.066.|Process enumeration was restricted. End-to-end icon and path resolution need desktop coverage.|
|#8 Sound|Defer session enumeration until a mixer needs it. A rejected identifier cache mismatched six of 15 churn cases. The replacement passed all 15 and matched four endpoint master readings.|Session access was denied. First-bind timing of 0.360 to 0.132 is for that failure path only.|
|#9 Section moves|Reuse the existing group. 518 interaction checks and 16 restore checks passed.|Confirm visible focus, scrolling and active faders on desktop.|
|#11 Action moves|Keep same-grid moves local and scroll the keyboard target into view. All 22 targets visible after the correction. 784 interaction and 24 restore checks passed. Cross-grid p95 was 10.876 to 10.337 in the repeat.|The earlier cross-grid slowdown did not recur. Retain the fallback and verify physical drag.|
|#7 GPU counters|Excluded. Synthetic output matched on 2,048 frames. Windows did not return live PDH counters.|Compare per-process totals on a working counter source.|
|#10 Screenshot dragging|Excluded. Hidden surface checks passed 924 RGB comparisons across 198 drags.|Visible mixed-DPI presentation, trailing pixels and rapid corner changes remain unverified.|

## Reproduction and independent QA

Build as described in [README](README.md). The display test finds the real primary in the returned list and checks every destination in memory. It also tests a lower screen enumerated first. No monitor configuration is applied. The same test correction was used for the 2.4.3 comparison. All 33 native test images and 100 preview images matched their respective references. The tray harness passed 13 simulated checks with physical key registration denied. 723 simulated bounds cases and 39 widget checks passed.

Use a disposable Windows profile for interactive QA. Keep the previous report and executable intact. Confirm 2.4.4.0 and the executable hash. Exit any previous Quick Menu tray instance normally before launching this one. Record each input as physical, injected or simulated. Do not change real display settings, force-close unrelated apps, or test destructive actions on user data.

1. **QM01 and QM07** Open and close Preferences repeatedly near the lower edge of the upper monitor. Expand content, wheel to the last control, return and reopen. Record window and work-area bounds, DPI and screenshots of both edges. Exercise physical Menu, Escape, tray fallback, pin, timeout and focus recovery.
2. **QM02 and QM03** Combine all sections, hide and restore the bar, reorder groups, close the last tab and restart. Rank six disposable apps, pin one, close and reopen, then unpin. Check the five visible positions. The [profile replay](bench/CheckProfileReplay.ps1) passed 268 checks in four isolated processes with controlled app discovery.
3. **QM04** Compare both percentages against one sample, then reverse during animation. Confirm the left edge and reduced-motion behavior in both windows. 142 ordinary and 558 controlled WPF assertions passed. Check actual frame presentation independently.
4. **QM05 and QM06** Test keyboard and mouse moves within and across the four-column grids, hide and restore a test action, then reopen. Use two disposable audio streams, check individual mute and mixer refresh after stream changes. Use a blank test desktop for screenshot return.
5. **QM08** Check for no reader before pinning, a dash without fresh frames, a live value against an independent game counter, the Shortcuts switch, Back and reader exit. Record unavailable hardware as blocked.

Run the following in a separate Windows checkout. Keep temporary test profiles out of the original user's settings.

~~~powershell
.\bench\CheckProfileReplay.ps1 -Root .
.\bench\CheckPagePlacement.ps1 -Root .
.\bench\CheckUsageSamples.ps1 -Root .
.\bench\CheckUsageLatency.ps1 -Root . -Count 12
~~~

Write new evidence to a fresh timestamped folder under `Skydive-QA/2.4.4/` outside the checkout. Include STATUS.md, 02-Tests.csv, Screenshots, Logs and 04-Garrett-Handoff.md. Record hashes, inputs, expected and actual results, failures and restoration. Keep personal data out of GitHub.

For rollback, exit the tray normally, then open the preserved previous executable from its own directory. Both versions share preferences and the single-instance signal. If startup was explicitly moved, disable it in the owner build before enabling it in the previous copy. No profile migration is required.
