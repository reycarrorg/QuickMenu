# FramePicker replay on hidden WinForms handles

The test extracts the original and proposed FramePicker class bodies from source/Capture.cs. It creates two hidden forms and exercises their real pointer movement, invalidation and both paint handlers. Generated 24-bit patterns stand in for the frozen image. A 32-bit memory bitmap receives each paint. The old form always produces a full reference. The new form updates only the requested area, including independent exposure rectangles. Testing the event path in addition to pure geometry catches shifted sampling, missed invalidations, stale pixels and darkening.

From this branch with a checkout of 97b23c5 available, run the following in PowerShell.

```powershell
./bench/CheckOverlay.ps1 -Baseline ../original -Candidate .
./bench/CheckOverlay.ps1 -Baseline ../original -Candidate . -Time
```

44 scenarios yielded 924 full-frame RGB comparisons and zero differences. 660 invalidations included 198 area drag events. Another 132 unchanged moves skipped painting. Cases cover window and area modes, negative virtual origins, reversed and clipped selections, Escape, right click, independent exposure, mismatched image and client sizes, and matching and unequal image/target resolutions at 96, 120, 144 and 192 dpi. Drag fields are set directly to avoid capturing the physical mouse. Input and GDI surfaces are synthetic. No desktop content or clipboard data is read.

| 3840 × 2160 raster | Before p50 / p95 ms | After p50 / p95 ms |
|---|---:|---:|
| Hover step | 235.34 / 245.10 | 4.58 / 5.04 |
| Corner jump | 233.76 / 242.17 | 29.36 / 30.24 |
| Active area drag | 243.11 / 250.98 | 41.70 / 43.49 |

See [timings](evidence/OverlayCheck.csv) for the 1080p and UHD fixtures. Each case uses 3 warmups and 21 measured calls. The timings include handler dispatch and offscreen painting in the fixture. They exclude desktop composition, screen readback and file encoding. The test does not move windows between physical monitors, test Windows DPI transitions, call ShowDialog or send actual input. Confirm real pointer tracking, capture, cancellation and scaling changes in desktop QA.
