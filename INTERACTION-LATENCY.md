# Quick Menu interaction latency review

**2.4.4 update** This historical review covers the initial experiments. See the [new results and decisions](QA-2.4.4.md) for the revised Sound implementation, included changes and remaining hardware checks.

**Baseline** [97b23c5](https://github.com/reycarrorg/QuickMenu/commit/97b23c5) · **Tested integration** [fe99470](https://github.com/reycarrorg/QuickMenu/commit/fe99470) · Windows x64, .NET Framework, optimized builds

Four changes are in the integration build. The six draft PRs below were tested separately and together in an additional engineering build. They are excluded from fe99470. None requires a profile migration. The QA checkpoint and the release candidate are separate branches.

## Where time went

The most useful pattern was to remove an entire pass. A section move rebuilt devices, audio controls, shortcut rows and the footer. A second launch constructed WPF solely to send a signal. The app picker searched the same windows for each process. Even when individual calls look small, their cost compounds on a loaded menu.

These tables rank changes by likely user impact within each risk tier. Each row measures a different operation. Do not add the times or use the largest ratio as an app-wide claim. Times are medians in milliseconds unless marked otherwise.

### Included in the portable integration build

|Priority|PR and scope|Before → after|Risk and limits|
|---|---|---:|---|
|1|[#12](https://github.com/reycarrorg/QuickMenu/pull/12) Second-launch signal|47.67 → 23.04|Low. Warm start to receipt of a unique test event. Existing instance only.|
|2|[#13](https://github.com/reycarrorg/QuickMenu/pull/13) Screenshot return with notice|23.44 → 10.96|Low. Two sections and picker. Four plus More and picker fell from 42.84 to 21.71. Hidden WPF page work only.|
|3|[#4](https://github.com/reycarrorg/QuickMenu/pull/4) Match running apps|0.0592 → 0.0247|Low. Synthetic 300 processes, eight custom shortcuts. 2,000 processes and 24 paths sharing one name fell from 3.092 to 0.092. OS enumeration excluded.|
|4|[#5](https://github.com/reycarrorg/QuickMenu/pull/5) Usage explanation|0.0293 → 0.0140|Low. 400-row paint. 10,000-row paint including layout fell from 0.668 to 0.398.|

The short 150-row series in #5 had a noisy layout p95 regression from 0.436 to 0.465 ms. Four longer alternating pairs of 1,600 ticks brought median p95 from 0.553 to 0.474 ms, though one candidate run reached 0.789 ms. See [the repeat](bench/evidence/ShareLayoutRepeat.csv). Use the #5 harness with just 150 rows, count 1600 and the two ascending stress calls omitted. The duplicate-launch test deliberately blocks the first-owner route. A smaller first-owner model measured 47.04 → 47.18 ms to WPF initialization. Cold startup still needs a real sign-in trace.

### Review queue

|Priority|Independent draft|Before → after|Risk and gate|
|---|---|---:|---|
|1|[#10](https://github.com/reycarrorg/QuickMenu/pull/10) Screenshot chip, 4K step|231.45 → 5.26|Medium. Offscreen memory-surface rendering. Verify actual paints, trails, corner jumps, mixed DPI and area drags.|
|2|[#11](https://github.com/reycarrorg/QuickMenu/pull/11) Reorder in the same grid|8.49 → 0.42|Medium. Four sections and 20 custom actions fell from 24.86 to 0.45. Cross-grid fallback p95 rose 12.10 → 13.73. Measure real drags and keyboard traversal.|
|3|[#9](https://github.com/reycarrorg/QuickMenu/pull/9) Move an existing section|17.97 → 1.84|Medium. Four sections plus More. Verify live focus, scroll, slider continuity, timeout and saved order.|
|4|[#6](https://github.com/reycarrorg/QuickMenu/pull/6) App picker window walk|1.446 → 0.108|Medium. Simulated 1,200 processes and 1,000 windows. The all-hidden extreme gave 298×. The tiny case rose 9.45 → 9.55 µs. Check window churn and minimized, owned and inaccessible windows.|
|5|[#7](https://github.com/reycarrorg/QuickMenu/pull/7) GPU counter decode|1.592 → 0.009|Medium. Idle 4,096-row replay. Sparse 1.603 → 0.042 and dense 1.716 → 1.243. Verify PDH, attribution and driver fallback on hardware.|
|6|[#8](https://github.com/reycarrorg/QuickMenu/pull/8) Mixer session lookup|1.912 → 0.569|Medium. Six streams with two repeated PID and identifier pairs. Distinct identifiers saw little benefit. Verify duplicate frequency and PID churn before adopting.|

The two 100× results depend on input shape. The picker replay eliminates repeated visits to hidden windows. The GPU replay skips almost all name conversion for zero counters. Driver acquisition, Win32 callbacks, frame presentation and user input are outside those loops. A full-frame bitmap clone was effectively free in a separate probe, so the capture ownership model was left alone.

## Interaction inventory

This is a source-level walk of the shipping interaction paths, including keyboard, pointer, tray and compact variants. The PRs identify the measured portions. Other entries are engineering findings and proposed experiments. Physical input, hardware changes, destructive actions and a live desktop QA pass remain separate. No speculative operation should read screen contents, launch a program, change a device, or write settings on hover.

### Open, navigate and arrange

|Interaction|What waits today|What should happen first and what can wait|
|---|---|---|
|First start, start with Windows, tray open, Menu key, duplicate launch|Owner creates a palette, loads preferences and builds Home before showing it. A second process used to construct WPF.|#12 signals immediately. For the owner, reserve the event and hotkey first. Measure just-in-time construction of offscreen pages. Defer health-file output and read-only diagnostics.|
|Open on another monitor, move by title, pin dot, double click, P, unpin|Theme, anchor and bounds can require layout. Movement and timer use local state.|Keep visual pin feedback immediate. Coalesce bounds work after size changes, persist the final anchor only. Retain system contrast, accent, DPI and working-area checks.|
|Hover, move, timeout, blur, Escape, close, reopen and exit|Countdown uses a 40 ms tick while active. Close saves state, removes timers and releases devices.|Keep motion pause, red-zone recovery, Escape order and dismissal semantics. Avoid hidden work. Any delayed save must drain on exit and never override newer edits.|
|Section tabs, + picker, remove last section, reopen, hide/restore bar, context menu|Most changes call BuildHome and SaveLayout. The + picker itself uses visibility.|Apply selection, focus and expansion locally. Create the added group only. Keep the last nonempty layout and stable hidden positions. Ctrl+Tab and arrows should remain local focus moves.|
|Drag tabs, section handles or blank space, Ctrl+Up/Down|Cross-group moves recreate the menu. Reordering whole tabs can regroup several cards.|#9 moves one existing group and divider. Preserve the full rebuild when mixed card boundaries change. Keep actual child order aligned with automation order.|
|Action drag, Alt+Left/Right, drawer transfer, right-click pin, unpin, hide|Pointer movement updates a visual and edge scrolling. The final drop often rebuilds every section.|#11 handles same-grid movement locally. For transfers build only the two affected grids. Preserve hidden slots, editor state, focus and pin ordering.|
|Promote, add, pair, replace, remove card, close picker, More/Fewer, Back, F5|RefreshActionView disposes the audio bank, resets the page and redraws unrelated groups. Animated close precedes replacement.|Retain unrelated groups and create the requested subtree on demand. Prepare inexpensive labels while a transition runs. Preserve reduced motion, single-click semantics and F5 as a deliberate fresh read.|
|Manage actions, create website/folder/app, Browse, edit fields, confirm delete, cancel and restore hidden actions|Full list construction, file checks, validation and an atomic save can run synchronously.|Keep input, selection, local validation and confirmation immediate. Resolve paths off-thread. Show a pending row while saving and report conflicts. Keep the owned editor isolated from menu hotkeys.|

### Devices and system actions

|Interaction|What waits today|What should happen first and what can wait|
|---|---|---|
|Sound card, Sound picker, choose speaker/headset, all outputs and native settings|Opening can query output metadata, default roles and audio sessions, even for a plain slider. Switching verifies each role.|Draw stable endpoint labels from a recent snapshot. Resolve sessions when expanding Mixer or after first paint. Mark selection pending until verified. Preserve communications-device and rollback checks.|
|Master slider, mute, app-icon mute, per-app levels, mixer button, V and mixer pages|Captured writes coalesce at 22 ms. A 1.2 s tick can enumerate endpoints and sessions. The first bind also probes mixer health.|Keep local thumb feedback. Flush the final edit, reject stale endpoints and reconcile values from Core Audio. #8 reuses successful metadata during one pass only. Keep COM ownership explicit.|
|Mic picker, full input card, gain, mute, settings link|Default input, level and metadata refresh on open and at 1.2 s. Captured edits coalesce at 40 ms.|Paint the last confirmed state, disable writes until bound and verify the current input before editing. Preserve disconnect recovery and readback.|
|Display picker, choose primary, Keep, Undo, timeout, display settings|Monitor inventory, layout test, preview and validation are synchronous.|Show the picker shell first. Recheck topology at commit. Keep the 15-second rollback window and never display a successful switch before confirmation.|
|Screenshot picker, area/window/display/full desktop, hover, drag, cancel|A 185 ms delay lets the menu disappear. The original overlay repaints a desktop on every move.|Only begin capture after an explicit command. #10 narrows hover paints. Test a compositor-ready signal before changing the hide delay. Keep full selection redraw and cancellation correct.|
|Copy/save switches, choose/open folder, PNG, clipboard retries, notification and widget return|PNG saving is already off-thread. Copy can queue behind it. Clipboard retry runs on the UI thread. Returning with a notice previously drew twice.|#13 paints the final menu once. Measure clipboard-first delivery when both destinations are enabled, preserving bitmap lifetime, explicit permissions and independent partial failure messages.|
|Hide/show taskbar, Master toggle and hotkey, startup, Menu key registration|Taskbar verification already waits 220 ms asynchronously. Registration and identity checks require actual OS state.|Use pending feedback. Do not fake confirmation or weaken process, session, ownership, burst, registration or recovery checks.|
|Task Manager, Downloads, Screenshots folder, Notepad, Game Mode, Power, Settings, PushFPS, Keyboard, custom targets|Known-folder resolution, file checks, process/window searches and shell launches may run before feedback.|Acknowledge the click, then resolve the chosen target. Recheck the actual destination at use. Do not start a tool or prefetch a website on hover.|
|Mouse/headset percentages and G HUB launch|Battery reads already run in the background with 45 s complete or 15 s partial refresh and a 2.4 s deadline. Opening the companion can inspect its version and process.|Reuse last-good icons, show stale or unavailable data honestly, and keep installation and identity checks before launch.|

### Shortcuts, metrics and preferences

|Interaction|What waits today|What should happen first and what can wait|
|---|---|---|
|Shortcuts strip, app paging, empty slots, My apps, Pin app, Browse, sort priority, right-click pin|First paint can enumerate processes synchronously. Later 1.5 s refresh uses a worker. Picker and Manage probe windows, files and icons.|#4 cuts repeated matching. #6 collects window owners once. Next, reuse the last validated display snapshot, render placeholders, and fetch missing icons after layout. Recheck identity before using a displayed app.|
|Launch pinned app, open confirmation, cancel, request close, confirm End task|Launch checks up to eight times at 200 ms. Normal close polls seven times, Steam twenty, forced close five. A custom forced-close completion can wait two seconds per target on the dispatcher.|Render progress before long work. Preserve the confirmation delay, focus-loss cancellation and identity checks. The completion-only prototype below failed a reentry test.|
|Performance, T, resource selection, app breakdown, usage/total switch and tooltips|Sampling is already asynchronous with an initial 460 ms interval and 1.3 s cadence. Usage mode can force a durable write before the first animation frame.|#5 avoids sorting every contributor. Paint the current sample locally and acknowledge persistence separately. Keep left-anchored bars, ties, accessible values and unavailable metrics.|
|Pin Metrics or Apps, hide/show shortcuts in Metrics, FPS, move, dismiss and return|Switching compact windows can create another palette and repeat discovery. FPS watches the foreground on a worker only while needed.|Share immutable samples and validated app snapshots. Preserve the FPS-only-in-Metrics rule. Cancel stale reads on target changes and remove the helper on dismissal.|
|Preferences, style, theme, opacity, button tint, section bar, retry, Check controls and Back|Appearance preview is local and opacity saving already debounces for 350 ms. Preferences reads startup and audio state. Diagnostics can query devices and write status.|Navigate immediately with local values. Fill read-only status asynchronously with cancellation. Never let a late result overwrite the active page, theme or a newer preference.|
|Developer preview, fixture selection, debug controls and live edit|The separate preview host checks source timestamps every 280 ms with a settle delay. Compilation already runs in the background.|Use file change notifications with debouncing and a recovery rescan only if developer traces justify it. This path is absent from the shipping tray.|

## Rejected experiment and next architecture step

A mock dispatcher with a two-second completion timeout delayed a queued callback by 2,006.81 ms. An asynchronous wait reduced that delay to about 0.01 ms but increased total elapsed time to 2,011.33 ms. More importantly, a queued page revision ran before the next action in 10/10 async trials and 0/10 synchronous trials. The prototype is **excluded**. The harness makes no process calls. Run [CheckWait.ps1](bench/waits/CheckWait.ps1) with -Mode Sync or -Mode Async, then repeat with -Reentry. See [timings](bench/waits/WaitReplay.csv).

The main remaining limitation is coupling page navigation to acquisition, rendering and persistence. Split those responsibilities incrementally. Keep WPF objects on the dispatcher. Snapshot identifiers before background work, use one outstanding request per active view and ignore a result if its page, device or catalog revision changed. Preserve atomic writes, conflict detection and retry. A pending UI state is appropriate for an unconfirmed action. Use optimistic local updates for reversible layout changes. Avoid continuously prefetching while the menu is hidden.

No new runtime dependency is required for these wins. The evidence supports removing repeated work in the current WPF application before considering a language or framework migration.

## Verification and rollback

- The four-change build and a separate combined test of all ten changes passed native self-tests, 10,376 preview checks, 100 preview renders, 2,316 accessibility checks and 150 simulated scale cases. The catalog, priority, preference, action store, microphone, audio, power and screenshot suites passed.
- All 100 preview PNGs matched the reference. One live-device mixer image differed from the older archive. A fresh baseline run matched all 33 native PNGs byte for byte, including that mixer. The extracted four-change archive passed its own isolated self-test and matched those 33 files.
- For a desktop pass, use an independent Windows test profile after the previous QA session closes. Verify physical Menu, keyboard and pointer navigation, scaled monitor edges, pin persistence after restart, mixer hot-plug, clipboard and screenshot cancellation, and FPS on a real renderer. Record blocked cases separately. No physical-input or in-game sign-off is implied.
- Revert a single integration merge for a targeted rollback. The untouched 97b23c5 tree is the pre-optimization baseline. To return to an installed version, exit the test tray normally and reopen the preserved executable in its original folder. No settings conversion is needed.
