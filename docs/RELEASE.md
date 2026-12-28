# QuickMenu 2.4.5 for Windows 11 x64

[Download the portable app](https://github.com/reycarrorg/QuickMenu/releases/tag/v2.4.5) · [Quick start](../README.md#quick-start) · [Gallery](screenshots/)

The desktop app identifies itself as `2.4.5+Live.117`. This release contains the Windows application. The developer preview and its separate debug layout are excluded.

## What changed

- Sound now shares the home screen with Display, Mic, Screenshot and Task Manager. Expand More actions to rearrange the tiles. An outside click folds the extra rows.
- The screenshot toolbar groups Save, Copy and Folder above the capture choices.
- Select CPU, RAM or GPU in Performance. The pin picker holds a recent sample while you choose, so the order stays still under the pointer. Equal readings preserve your app order.
- Preferences offers Windows 11, Legacy and macOS styles, plus a separate dot color. If an appearance save fails, the previous complete file stays in place and the app offers Retry.
- On upgrade the desktop can read the old layout. It saves the new layout separately in `layout-245.txt`. An older layout containing the retired Screenshots folder tile may reset built-in tile order. Custom launchers are retained.

## Check your download

In the folder containing your downloaded ZIP, run this in PowerShell and compare the full value against [SHA256SUMS.txt](https://github.com/reycarrorg/QuickMenu/releases/download/v2.4.5/SHA256SUMS.txt).

```powershell
Get-FileHash .\QuickMenu-v2.4.5-win-x64.zip -Algorithm SHA256
```

| File | SHA-256 |
| --- | --- |
| App ZIP | `c29d0d930b7129d6247f681dfd728b240a355b5d0a12dbcba853690a9c9535c2` |
| QuickMenu.exe | `451e1a52338cca1ecb5cca69ad569ee29712837261f3e164a31f2688125d743a` |
| QuickMenu-FPS.exe inside the ZIP | `cad3dbab1ca7d1fcdf5380790d797d16f0c536fc31237561e6dd054f285e5b21` |

The two Windows executables are unsigned. The standalone EXE and the one inside the ZIP are byte-identical.

## Known limitations

- **Stacked monitors.** When opening Preferences from the tray near a lower edge, the initial window bounds can extend past the work area. In three isolated runs on a stacked display arrangement, the first position overshot by 306 pixels each time. All 12 settled positions were inside their work areas. Whether the first frame is visible on other desktops remains unverified.
- **Keyboard shortcut.** The test environment denied global Menu-key registration (Win32 error 5). The tray fallback worked. Physical key delivery and interaction with keyboard utilities still need desktop testing.
- **Devices.** Per-app GPU usage and FPS depend on compatible local counters and software. Live microphone changes, audio switching, real game FPS and mixed-DPI screen capture have not been verified across hardware configurations.
- **Startup.** The optional Start with Windows setting refers to an executable path. Disable it before moving or deleting that copy. Some actions change Windows settings that persist when the menu closes.

## Verification

The executable extracted from the release ZIP passed the built-in tests and rendered 33 sample images. A separate build from the published runtime sources passed the same suite. Checks used isolated profiles or sample data.

| Coverage | Result |
| --- | --- |
| Appearance and recovery | 32 source checks and 17 additional checks against the packaged executable |
| Compact widgets and standard tray behavior | 39 widget checks and 13 tray checks, including simulated Menu messages |
| App ordering and storage | 46 priority checks, 62 action store checks and 15 catalog checks |
| Accessibility and scaling | 2,376 automated checks and 150 simulated scale cases |
| Audio, battery and screenshots | 10 audio, 26 battery and 14 screenshot checks |
| Extra tray placement test | Reproduced the initial placement issue above |

## Build and test

Use PowerShell on Windows 11 x64 with the .NET Framework 4.x compiler. From the repository root, run the commands below in separate PowerShell sessions if you are repeating tests that load types in memory.

```powershell
.\Build.ps1 -Test
.\source\tests\CheckPreferences.ps1
.\source\tests\CheckWidgets.ps1
.\source\tests\CheckScale.ps1
```

The tray checks use an isolated profile and attempt to register the Menu key. Run them on a test desktop with other copies closed. The second command also checks initial and settled window positions.

```powershell
.\source\tests\CheckTray.ps1
.\source\tests\CheckTray.ps1 -CheckPlacement
```

### Optional FPS helper

The default build produces the main app only. To also build `source\QuickMenu-FPS.exe`, use `.\Build.ps1 -WithFrameRate`. The [native build script](../source/BuildFrameRate.ps1) expects Visual Studio 18 Build Tools with x64 C++ tools, a Windows 10 or 11 SDK in Windows Kits 10, and NVIDIA’s FrameView SDK with the public x64 library and header. The SDK and runtime DLL are separate from this repository.

[Third-party notices](THIRD_PARTY_NOTICES.txt) · [Report an issue](https://github.com/reycarrorg/QuickMenu/issues)
