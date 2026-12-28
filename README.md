<div align="center">
  <img src="docs/branding/quickmenu.svg" width="112" height="112" alt="QuickMenu app icon">
  <h1>QuickMenu</h1>
  <p><strong>Everyday Windows controls, one key away.</strong></p>
  <p>Press <kbd>Menu</kbd> to switch headphones, mute your mic, take a screenshot or see which apps are using the most memory.</p>
  <p>Windows 11 x64 &nbsp;·&nbsp; Portable &nbsp;·&nbsp; Source available</p>
  <p><a href="#download"><strong>Download QuickMenu</strong></a> · <a href="#quick-start">Quick start</a> · <a href="#preview-gallery">Screenshots</a> · <a href="#whats-in-the-menu">Features</a> · <a href="#build-from-source">Build from source</a></p>
</div>

## Download

**QuickMenu 2.4.5** · Windows 11 x64 · [Release notes](https://github.com/reycarrorg/QuickMenu/releases/tag/v2.4.5)

### Download the app

- **[Download ZIP](https://github.com/reycarrorg/QuickMenu/releases/download/v2.4.5/QuickMenu-v2.4.5-win-x64.zip)** (recommended) includes the app, the optional FPS helper, setup instructions and notices.
- **[Download EXE](https://github.com/reycarrorg/QuickMenu/releases/download/v2.4.5/QuickMenu.exe)** runs on its own if you don’t need the FPS meter.

> [!IMPORTANT]
> This portable build is **unsigned**. Check the [SHA-256 checksums](https://github.com/reycarrorg/QuickMenu/releases/download/v2.4.5/SHA256SUMS.txt) before opening it. A matching checksum verifies the file contents but cannot identify the publisher. If Windows or your organization blocks the app, keep those protections in place.

[Setup instructions](https://github.com/reycarrorg/QuickMenu/releases/download/v2.4.5/START-HERE.txt) · [Known limitations and test results](docs/RELEASE.md)

### Download the source

[Browse the 2.4.5 source](https://github.com/reycarrorg/QuickMenu/tree/v2.4.5) · [Download source ZIP](https://github.com/reycarrorg/QuickMenu/archive/refs/tags/v2.4.5.zip)

GitHub’s source archives contain the code and tests. Choose the app ZIP above if you want to start using QuickMenu right away.

## Preview gallery

[![QuickMenu tour showing Sound, the app mixer, screen capture, displays and pinned performance meters](docs/screenshots/showcase.gif)](docs/screenshots/)

| Sound and quick actions | Light mode |
| --- | --- |
| [![Sound and the four default actions in dark mode](docs/screenshots/home-dark.png)](docs/screenshots/home-dark.png) | [![The same controls in light mode](docs/screenshots/home-light.png)](docs/screenshots/home-light.png) |

[View the complete gallery](docs/screenshots/) · [See the pinned meters](docs/screenshots/metrics.png)

*These are renders from the Windows app with sample devices, usage and battery readings. The slideshow uses still images.*

## Quick start

### System requirements

- Windows 11 on an x64 PC with .NET Framework 4.8 or later.
- A standard Windows account. No installer or developer tools are needed to run the app.
- For FPS only, a compatible NVIDIA FrameView runtime and the companion EXE from the ZIP.

### Get started

1. Extract the ZIP into a folder you want to keep. Leave the files together.
2. Open `QuickMenu.exe`. Look for the blue four-square icon in the system tray.
3. Choose **Speakers** or **Headphones** in Sound, then open the mixer beside the volume slider to adjust a single app.

| Shortcut | Action |
| --- | --- |
| <kbd>Menu</kbd> or click the tray icon | Open QuickMenu. Press Menu again to hide it. |
| <kbd>P</kbd> or click the ring beside the title | Keep the panel open or resume its countdown |
| <kbd>Esc</kbd> | Back out of a picker or dismiss the panel |
| <kbd>Shift</kbd> + <kbd>F10</kbd> | Open the usual Windows context menu |

**No Menu key?** Click the tray icon. This also works if another app has claimed the shortcut. Use the gear at the bottom left to open Preferences.

**Updating?** Turn off **Start with Windows** in your old copy. Right-click its tray icon and choose **Exit and release Menu**. Extract the new version into a separate folder, then open it and re-enable startup if desired. Keep your previous folder until you’re happy with the update.

**Removing QuickMenu?** Turn off startup, exit from the tray and delete the app folder. Your settings stay in `%LOCALAPPDATA%\QuickMenu`.

## What’s in the menu

| Section | What you can do |
| --- | --- |
| **System** | Switch playback devices, adjust master volume and mix individual apps. |
| **Quick actions** | Start with Display, Mic, Screenshot and Task Manager. Expand More actions and drag your favorites into place. |
| **Performance** | Compare CPU, RAM and GPU use. Pin the meters so you can watch them while you work. |
| **Shortcuts** | Pin up to five apps. Open **Pin an app** to see suggestions ranked by the resource you selected in Performance. |
| **Preferences** | Choose Windows 11, Legacy or macOS styling. Set the timer dot color, accent and panel opacity. |

**Read the percentages.** If Windows is using 50% of installed RAM and an app accounts for 10% of that usage, it occupies 5% of installed RAM. Switch between the share in use and total capacity to see the difference. If usage data is unavailable, the picker falls back to your app order.

**Capture a screenshot.** Choose an area, window, display or all screens. Use the Save, Copy and Folder icons above the choices to select where the image goes. The defaults are the clipboard and a PNG in `Pictures\Screenshots`.

> [!WARNING]
> **Master Alt+F4** is off on a new profile. Enabling it can force-close apps without giving you a chance to save your work.

## Why I build these apps

I built QuickMenu because I kept opening different Windows settings just to switch headphones, change my main display or find out what was using memory. I wanted the things I reach for every day in one place, with enough room to make the menu my own.

I publish the source so you can inspect what runs on your PC. QuickMenu reads local device and process information for its controls and meters. It saves preferences, pinned paths and website shortcuts locally. If Logitech G HUB is running, it can read battery levels through G HUB’s local connection. Website shortcuts open in your browser.

## Build from source

On Windows 11 x64, run the following from the repository root in PowerShell with the .NET Framework 4.x compiler available.

```powershell
.\Build.ps1 -Test
```

The build creates `source\QuickMenu.exe` and writes test results under `source\TestResults`. For the optional native FPS helper, see [build requirements and verification](docs/RELEASE.md).

## Feedback and contributions

- [Report a bug or suggest an improvement](https://github.com/reycarrorg/QuickMenu/issues). Include the app version, Windows build, screen scaling and steps to reproduce. Remove private paths and notifications from screenshots.
- For code changes, open a focused pull request with the checks you ran. Include light and dark screenshots for visual changes.
- See [known limitations](docs/RELEASE.md#known-limitations) before reporting a problem with monitors, hotkeys or GPU readings.

## License and credits

Copyright 2026 reycarrorg. QuickMenu’s source is available for review. This repository does not currently include an open-source license.

The optional FPS helper uses NVIDIA FrameView. The app ZIP includes its separate terms and notices for PresentMon and MinHook. See [third-party notices](docs/THIRD_PARTY_NOTICES.txt). Product names and logos belong to their respective owners.
