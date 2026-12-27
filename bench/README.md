# Quick Menu performance trials

Use a fresh checkout of the candidate branch and **64-bit PowerShell** on Windows with .NET Framework 4.8 and Python 3.8+. Use a separate worktree for the checkpoint. Tests run from checkout files, so do not run untrusted copies.

```powershell
git worktree add --detach ..\qm-242 7109f35fbdfb85cddcb23c2f426c5da00d5754f6
.\bench\BuildProbes.ps1 -Root ..\qm-242
.\bench\BuildProbes.ps1 -Root . -Optimized
.\bench\out\candidate\SamplerTests.exe
.\bench\out\candidate\BoundsTests.exe
.\bench\out\candidate\AudioRefreshTests.exe
python -B .\bench\compare.py
python -B .\bench\summarize.py
```

Keep the same machine, power plan, audio endpoint, system theme, workload, display scale and animation settings throughout. Save results elsewhere before repeating. The scripts replace only the generated files under `bench/out`. To recheck the reference data, run `python -B .\bench\summarize.py .\bench\evidence`.

The paired runner warms the two executables and switches the order for each new pair. It records six pairs, then four separate hidden-idle runs in ABBA order. Process-to-ready includes process launch. Use the 12-second measurements for idle comparisons, not startup. The test-mode WPF window has an HWND, no registration and no visible surface. It excludes the real account, hotkey, tray and scheduler access. Both startup metrics stop at a dispatcher marker.

RenderBench measures synchronous layout, offscreen software rendering and managed allocations. It excludes waits while draining deferred dispatcher work. The sample fixture uses four visible vector icons, synthetic usage, and a fixed color theme. Collectors measures whole-machine totals and app enumeration in the process namespace visible to the test, plus a read-only default audio endpoint. Use a stable endpoint. No audio measurements are made without one. GPU replay measures parsing and grouping fixed PDH keys, excluding collection. A digest mismatch fails the run.

## Optional investigations

```powershell
.\bench\BuildGpuNative.ps1
foreach ($mode in 'sparse','idle','dense') {
    .\bench\out\native\GpuNative.exe 64 512 $mode
    .\bench\out\candidate\GpuReplay.exe 64 512 $mode
}
foreach ($build in 'baseline','candidate') {
    & ".\bench\out\$build\RenderBench.exe" 120
    & ".\bench\out\$build\Lifecycle.exe" 60
    & ".\bench\out\$build\LegacyProbe.exe"
    & ".\bench\out\$build\LegacyProbe.exe" --worker
}
```

The C++17 prototype needs the Visual Studio 18 x64 Build Tools and Windows SDK. It reads synthetic canonical keys and validates its computed shares, with no OS or FFI boundary. The legacy probe only reads the existing scheduled task diagnostic. Use separate processes for first-use timing. The worker option waits for the result solely to time it.

Run `.\Build.ps1 -WithFrameRate -Test` and `.\BuildPreview.ps1 -Test` for binary and preview coverage. The FPS build requires NVIDIA's public SDK. Run additional checks in `source/tests` in a test environment. In particular, tray and widget tests can show windows and attempt hotkey registration. Keep them away from an ongoing interactive campaign.
