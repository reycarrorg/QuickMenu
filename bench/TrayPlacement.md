# Tray placement regression

Use Windows x64 and a separate test desktop. Run the existing tray host with the optional placement check.

~~~powershell
.\source\tests\CheckTray.ps1 -Executable .\source\QuickMenu.exe -CheckPlacement
~~~

The host uses a temporary profile and a unique instance event. It invokes its own tray callbacks and sends messages only to its own window. It may briefly take focus. It sets the internal parked position near the lower right of each work area, opens Home followed by Preferences twice per screen and queries the real HWND with GetWindowRect. Each opening is checked after layout and at dispatcher idle. Initial and settled violations can describe the same opening. No pointer movement, global input, display changes or user profile changes are needed.

The Windows run used two vertically stacked work areas. On the first open 2.4.2 extended 203 physical pixels beyond the upper work area, both initially and at idle. The three later opens fit. With 2.4.4 all eight rectangles fit, each ending 10 pixels above its respective boundary. The 2.4.3 comparison also fit in this specific run. The hidden placement stress test separately exercises stale first measurements on more page shapes.

The ordinary 13 simulated tray checks passed for 2.4.4. The optional route passed 17 checks. Menu-key registration was denied and the fallback ran. Confirmation with a physical keyboard and mouse, display scaling changes and independent QA is still needed.
