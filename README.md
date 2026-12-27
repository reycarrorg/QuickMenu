# Quick Menu 2.4.4 for Windows 11

This is a performance candidate for review. It retains the 2.4.2 design, adds conditional sampling, endpoint reuse and post-layout bounds checks. No release or installation is implied.

Start with the [2.4.4 changes and regression checklist](QA-2.4.4.md). See the earlier [measurements and decisions](PERFORMANCE.md), [reproduction instructions](bench/README.md) and [original QA checkpoint](https://github.com/reycarrorg/QuickMenu/tree/7109f35fbdfb85cddcb23c2f426c5da00d5754f6).

Use the Menu key or tray icon to open Quick Menu. Combine System, Quick actions, Performance and Shortcuts with a single click. Choose **Pin metrics** to add a foreground FPS readout. The pinned Shortcuts switch controls the app row and usage bar. Click the bar to switch between shares of current use and percentages of total capacity.

## Build

Use x64 Windows with .NET Framework 4.8. Run these commands from the checkout in PowerShell.

```powershell
.\Build.ps1 -Test
.\BuildPreview.ps1 -Test
```

The desktop executable is `source\QuickMenu.exe`. The design preview is `QuickMenu-Tabs.exe`. Keep the preview's source and assets together. See [preview controls](START-HERE.txt). Preview values are examples.

For the optional FPS reader, use `.\Build.ps1 -WithFrameRate` with the Visual Studio 18 x64 C++ Build Tools, Windows SDK and NVIDIA FrameView public SDK installed. Keep `source\QuickMenu-FPS.exe` next to the desktop executable. A dash means no current frame data. No NVIDIA binaries are included in the source tree.

## Testing and safety

Desktop tests use temporary data. Run the individual scripts in [source/tests](source/tests) only in an appropriate test environment. Some exercise real Windows interfaces or create windows. A second production launch can signal the running instance. Exit the previous instance from its tray menu before switching builds.

The live app can change devices and Windows settings. Master Alt+F4 force-closes applications and can discard unsaved work. Keep it off when testing with real documents. The preview can open system settings and companion applications.

## Original 2.4.2 checkpoint

The SHA-256 of the original x64 executable under test was `FE3DFB60C066EE9B688C2A41FF09EB21619B1479FF350084D9F09B8FC214F3D4`. The optional helper was `D643323064790EB2D60A1B796CD31CC8DA748A069AC2F21AF8440E3941E5E8B2`. These identify the archived binaries. Local compiler timestamps can produce different hashes.

The native source and tests are under `source/` to share the same files with the preview. The root build script forwards to the native build. Earlier public releases remain in Git history.
