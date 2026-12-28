# QuickMenu regression checks

Use a clean checkout on Windows x64 with Windows PowerShell 5.1 and .NET Framework 4.8. From the repository root run the following in PowerShell.

```powershell
git rev-parse HEAD
.\source\tests\CheckRegression.ps1
```

The script compiles the production C# files and five named test sources with the regression entry point. It runs three child processes in separate temporary folders. A nonzero exit or timeout fails the check. The temporary executable and profiles are removed on exit.

| Suite | What to verify |
| --- | --- |
| logic | Retired launcher removed without resetting valid pins or order. Duplicate app labels lose ambiguous readings. Activity changes update the mixer pair. Stale appearance saves are refused. |
| shots | Folder changes preserve clipboard-only mode across reload. The image checks use generated pixels. |
| catalog | Restored, removed, unreadable or reordered shortcut files survive stale writes. A competing lock is preserved. Reload enables fresh edits. |

This harness never starts the tray app, registers global keys or changes devices. It does not test the first visible preferences frame, focus and dismissal during folding, delayed Menu messages, live mixer reordering, or the FPS helper. Check those separately on the target desktop before merging. Record the tested commit and any unobserved behavior. Global hotkey registration error 5 is outside this change.
