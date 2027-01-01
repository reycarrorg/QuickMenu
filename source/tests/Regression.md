# QuickMenu regression checks

Use a clean checkout on Windows x64 with Windows PowerShell 5.1 and .NET Framework 4.8. From the repository root run the following in PowerShell.

```powershell
git rev-parse HEAD
.\source\tests\CheckRegression.ps1
```

The script compiles the production C# files and the named test sources with the regression entry point. It runs five test suites in separate child processes with their own temporary folders. A nonzero exit or timeout fails the check. The temporary executable and profiles are removed on exit.

| Suite | What to verify |
| --- | --- |
| logic | Retired launcher removed without resetting valid pins or order. Duplicate app labels lose ambiguous readings. Mixer updates defer while typing. FPS samples expire and cannot follow focus to another app. Stale appearance saves are refused. |
| shots | Folder changes preserve clipboard-only mode across reload. The image checks use generated pixels. |
| preferences | The same tests as `CheckPreferences.ps1` use an isolated profile and a hidden WPF test palette. Check interrupted writes, failed saves, recoverable locks, stale retries and accessible recovery guidance. |
| catalog | Restored, removed, unreadable or reordered shortcut files survive stale writes. A competing lock is preserved. A restore or deletion during staging is respected. Reload enables fresh edits. |
| placement | Without showing a window, check fresh dashboard and appearance defaults, then open Preferences with the gear and use Back in Windows 11, Legacy and macOS styles. Compare the first measurement with final layout in stacked and short simulated work areas at 100–200% scale. Check the narrow color swatches, scroll to the final setting, retain the Section bar row after changing it and refit the page when the work area or scale changes. |

The placement suite also checks logical focus with a hidden, inactive palette. It queues Back and reopen before layout, restores focus after rebuilding a setting, and reflows an already scrolled Preferences page with the final action focused.

This harness never starts the tray app, registers global keys or changes devices. Check the first visible frame, native mixed-scale placement and keyboard focus on the target desktop before merging. Open Preferences from the dashboard gear near the seam and from the tray on each available screen. Confirm the whole window stays inside the work area, the final setting scrolls into view, and Back returns focus to the dashboard gear. Where display changes can be tested, leave Preferences pinned open and confirm it stays usable after disconnecting a screen or resizing its work area. Record the tested commit and any unobserved behavior. Focus and dismissal during folding, delayed Menu messages, live mixer reordering, the FPS helper and global hotkey registration error 5 also need separate checks.
