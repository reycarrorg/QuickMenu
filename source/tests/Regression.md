# QuickMenu regression checks

Use a clean checkout on Windows x64 with Windows PowerShell 5.1 and .NET Framework 4.8. From the repository root run the following in PowerShell.

```powershell
git rev-parse HEAD
.\source\tests\CheckRegression.ps1
```

The script compiles the production C# files and the named test sources with the regression entry point. It runs four test suites in separate child processes with their own temporary folders. A nonzero exit or timeout fails the check. The temporary executable and profiles are removed on exit.

| Suite | What to verify |
| --- | --- |
| logic | Retired launcher removed without resetting valid pins or order. Duplicate app labels lose ambiguous readings. Mixer updates defer while typing. FPS samples expire and cannot follow focus to another app. Stale appearance saves are refused. |
| shots | Folder changes preserve clipboard-only mode across reload. The image checks use generated pixels. |
| preferences | The same tests as `CheckPreferences.ps1` use an isolated profile and a hidden WPF test palette. Check interrupted writes, failed saves, recoverable locks, stale retries and accessible recovery guidance. |
| catalog | Restored, removed, unreadable or reordered shortcut files survive stale writes. A competing lock is preserved. A restore or deletion during staging is respected. Reload enables fresh edits. |

This harness never starts the tray app, registers global keys or changes devices. It does not test the first visible preferences frame, focus and dismissal during folding, delayed Menu messages, live mixer reordering, or the FPS helper. Check those separately on the target desktop before merging. Record the tested commit and any unobserved behavior. Global hotkey registration error 5 is outside this change.
