# Quick Menu 2.2 for Windows

<img src="docs/branding/quick-menu-retro.svg" width="170" alt="Quick Menu keyboard-key logo">

Press the **Menu** key to switch speakers, adjust individual apps, change the main display, or capture a window. Pin just the apps or performance meters when you want to keep an eye on them.

[Download Quick Menu 2.2 for Windows x64](https://github.com/reycarrorg/QuickMenu/releases/download/v2.2.0/QuickMenu-v2.2.0-win-x64.zip) · [Release notes and checksum](https://github.com/reycarrorg/QuickMenu/releases/tag/v2.2.0) · [Build from source](#build-and-tests)

![Quick Menu with an audio mixer shortcut, display controls, screenshot options and a breakdown of memory use](docs/QuickMenu.png)

*Iris theme with sample readings. Hardware controls depend on the devices and companion apps installed on your PC.*


## Development checkpoint — 2026-12-25

The download above remains the documented v2.2.0 package; no new release has been published by this documentation update. [Issue #1 — preserve preferences across interrupted writes](https://github.com/reycarrorg/QuickMenu/issues/1) records a reproducible partial-settings failure and an isolated atomic-save candidate. Synthetic checks covered first save, overwrite, malformed settings, clamping and preservation of the previous complete values after an injected failure.

The candidate is not a merged change or a fresh installer. Live persistent settings, full OS interactions and release verification remain pending.

[Issues](https://github.com/reycarrorg/QuickMenu/issues) · [Pull requests](https://github.com/reycarrorg/QuickMenu/pulls)

## Goal

Put frequently used Windows audio, display and desktop controls in a portable menu available from the Menu key.

## Use cases

- Switch playback devices or adjust an individual application's volume in the mixer.
- Change the main display or capture an area, window or screen.
- Launch frequently used apps and keep CPU, RAM or GPU meters visible in a compact panel.

## Get started

1. Extract the ZIP to a permanent folder on a 64-bit Windows PC with .NET Framework 4.8. If upgrading, exit Quick Menu from Preferences first.
2. Run `QuickMenu.exe`. The app is portable and unsigned. It runs with your normal Windows permissions.
3. Press the **Menu** key or click the four-square tray icon. Use the sliders in the upper right to choose your theme, manage apps or enable startup at sign-in.

**Master Alt-F4** is optional and starts off on a fresh install. When enabled, it can force close an app without a save prompt. Leave it off if you prefer normal Windows behavior.

## Using the menu

Press **Menu** beside the right Ctrl key, then click an action. Use Tab or arrows to navigate, Enter to select, and Esc or Menu to close. Number keys have no menu shortcuts. Click outside to dismiss. Shift + F10 still opens the standard Windows context menu.

## Pin, move and adjust the menu

Double-click the title or dotted grip, click the pushpin, or press **P** to pin or unpin. The highlighted pin and outline show when the menu stays on top. Click another app to work in it while the menu stays visible. Menu, Esc and the close button still hide the panel. While pinned, opening the panel again restores its position for this session.

Drag the title or dotted grip to move the menu between monitors, pinned or unpinned. An unpinned panel follows the pointer at the next opening. Open the sliders at the top right for **Preferences**. Choose Arc, Mint, Iris, Ember or Steel. **Panel** adjusts the tinted backdrop from 50% to 100% opacity. **Buttons** controls button surfaces between 15% and 100%. Text and icons stay opaque, and hover highlights remain visible. Each has its own reset. **Ctrl + mouse wheel** adjusts the panel backdrop. The two percentages and style selection are saved in `%LOCALAPPDATA%\QuickMenu\opacity.txt`.

Choose **Pin metrics** or **Pin apps** on the Apps line to keep just that strip on top. Drag the compact title to position it. Tap Menu to use the full dashboard alongside the strip. Use the pin on the strip to return to the full menu or the X to put the strip away. One section can stay pinned at a time.

## Automatic dismissal

The countdown runs for **10 seconds** without input, including after an action. A shrinking outline shows the time left and changes color for the last two seconds. Moving the pointer within the menu, clicking, scrolling or pressing a key resets the countdown. A held volume slider pauses it until release. The tray app stays ready for your next press.

An unanswered quit prompt simply closes without confirming. Preferences, My apps and device checks stay open for reading. A pending monitor change uses its separate 15-second rollback. Screenshot hides the menu immediately to keep it out of the capture.

## Volume and mixer

Use the slider under Audio output to adjust the current playback device. Press anywhere along a track and drag horizontally. The control keeps following your pointer outside the track until you release it. Click the speaker icon to mute or unmute without losing the level. Select **Mixer** or press **V** to adjust individual apps. Click an output inside the mixer to inspect its apps. This leaves playback and voice chat routing alone. The first slider controls that output, and each app has its own slider and mute button. Pin the mixer to keep it open while you listen.

Windows exposes audio sessions per device. If an app is missing, start playback and check the output it uses. Multiple streams from the same executable are grouped where possible. The slider shows the highest level in the group and changing it sets all its streams to that level. **Windows mixer** opens the Windows controls if you need to change routing.

## Screenshots

Choose a mode on the main menu. Quick Menu hides itself and its compact strip before the capture. A pinned panel returns afterward.

- **Area** freezes the desktop while you drag a rectangle.
- **Window** lets you click a window to crop its visible bounds. Move obstructions away first. Overlapping windows can appear in the image.
- **Display** captures the monitor containing Quick Menu.
- **All screens** combines your displays into a single image.

Esc or right-click cancels an area or window selection. Protected content and some games may appear black.

**Save** writes a date-stamped PNG to your Windows Pictures folder under Screenshots. **Copy** puts the image on the clipboard, replacing the current clipboard contents. Both start enabled. Turn off either to use only the other destination. **Folder…** chooses a different destination and enables Save. The folder icon opens that location. These choices apply only to Quick Menu and are saved in `%LOCALAPPDATA%\QuickMenu\screenshots.txt`. Captures use Windows screen pixels locally on request.

## Apps and gauges

Click **+ Add** by Apps or choose **Preferences > My apps**. Pick a suggestion or browse to a desktop app’s main .exe file. Add up to 24 shortcuts in addition to Ubisoft Connect, ChatGPT, Discord and Steam. Arrows appear above the icons when you have more than six apps. Removing a shortcut keeps the app installed. Added paths are stored in `%LOCALAPPDATA%\QuickMenu\apps.txt`. If an update moves an executable, remove the old shortcut and add it again.

**Open** below an icon means the app is closed. A colored dot means it is running. Hover to see its name and the available action. Quick Menu rechecks the current state when you click.

Click a running icon to review quitting. The confirmation sits over the menu with the **Quit** button at the pointer. A quick double-click cannot accept the prompt. Click **Cancel**, click outside the prompt, press Esc or let the prompt expire to leave the app alone. If quitting leaves the app running, a separate **End task** confirmation appears at the same spot. This can discard unsaved work. ChatGPT tasks and Discord calls can be interrupted.

Select **CPU**, **RAM** or **GPU** to change the breakdown. The three gauges show how much of the machine’s capacity is in use. The colored bar treats the selected resource’s current usage as 100%. Match each segment to the dot and percentage below its icon. If the RAM gauge reads 46% and one tile reads 10%, that app accounts for about 4.6% of installed RAM.

**Other** includes Windows, apps outside the visible page, shared memory and usage that could not be attributed. Hover over Other for the largest measured contributors. Fractions are estimates and rounded for display. CPU uses busy processor time across cores. RAM uses each app’s private resident memory divided by all physical memory in use. GPU follows the busiest Windows GPU engine. If only the NVIDIA total is available, the individual shares are unavailable. A dash means a reading is pending or unavailable. Sampling stops when both panels are hidden.

## Mouse and headset

When Logitech G HUB supplies valid readings, mouse and headset percentages appear in the title bar. A bolt indicates charging. The badges hide when readings are unavailable. Keep G HUB running and wake a sleeping device to refresh. Quick Menu reads only the local G HUB device list and battery states at `ws://127.0.0.1:9010/`. It does not change G HUB profiles or device settings. This local interface may change with G HUB updates.

## Shortcuts

| Key | Action |
| --- | --- |
| Menu | Show or hide the panel |
| P | Pin or unpin |
| V | Switch between the main page and the mixer |
| T | Open Tools from the main page |
| F5 | Refresh the main page |
| Backspace | Return to the main page or cancel a quit prompt |
| Esc | Cancel a quit prompt or dismiss the panel |
| Ctrl + wheel | Adjust panel opacity |

The check mark shows the active output or main display. **All outputs** includes HDMI and DisplayPort audio. Disconnected devices are dimmed.

## How the actions work

- **Master Alt-F4** runs inside Quick Menu. It uses the original utility’s Alt+F4 keyboard hook only while enabled. Other keys pass through without being stored. The switch is saved in `%LOCALAPPDATA%\QuickMenu\master.txt`. When on, Alt+F4 force closes the foreground desktop app without a confirmation. Unsaved work can be lost. Up to four distinct presses spaced at most 1.5 seconds apart act on separate visible apps in the initial window order. Holding the keys does not repeat. The desktop, protected system processes and Quick Menu itself are excluded. With Quick Menu focused, Alt+F4 dismisses its panel or cancels the quit prompt. An ordinary user process may be unable to close elevated apps. Turn the switch off to restore normal Alt+F4. Exiting Quick Menu releases both hotkeys.
- **Tools** opens Task Manager, the screenshot folder, My apps, PushFPS, the volume mixer and Windows controls for sound, display, night light, Bluetooth and network connections. PushFPS may connect automatically depending on your settings.
- **Huntsman Local** shows the companion’s running state, saved profile and brightness. The values come from the saved settings and do not confirm the physical lighting. **Open controls** opens the companion using its own startup preferences. **Start saved lighting** starts it in the tray with its saved profile. Confirming **Exit Huntsman Local** stops its lighting playback, macros and remaps. Quick Menu leaves your saved keyboard profiles alone.
- **Pinned updates** refresh app availability and device selections every three seconds while the main page is open.

- **Playback** changes the Windows console and multimedia outputs. Quick Menu preserves the default communications output and leaves microphone settings untouched. Apps set to a specific output keep their own routing. A voice app set to the ordinary default may follow the switch. For voice chat that should always use the PRO X, select that headset explicitly in the voice app.
- **Main display** shifts the origin of the extended desktop and retains the existing display modes and relative positions. Windows validates the new layout first. Choose **Keep changes** within 15 seconds, or the app requests the prior layout. Esc reverts immediately. Avoid disconnecting a display while a change is pending. For recovery, use Windows Settings > System > Display.
- **Hide taskbar** enables Windows auto-hide. Move the pointer to the edge to reveal it. Choose **Show taskbar** to keep it visible again. Windows retains the setting after Quick Menu exits.
- **Quit** requests a normal close first. Steam is asked to shut down. Discord can minimize to the tray. **End task** can stop all matching processes for the chosen app in the current session, including multiple windows. Added shortcuts use the full executable path. Save your work first.

## Startup, recovery and removal

If you previously ran the separate Master Alt-F4 utility, leave its scheduled task disabled and exit the old helper before enabling the integrated switch. Quick Menu checks that task’s status without editing it. Quick Menu uses one tray icon and starts at the current user’s normal access level.

Quick Menu keeps one local status snapshot in the same folder as its opacity preference. It records the app version, Menu key registration, Master Alt-F4 registration, startup state and availability of audio sessions, gauges and battery readings. The next status change replaces it. It contains no app usage history, volume levels or input history.

Run **QuickMenu.exe** from a permanent local folder. In **Preferences**, turn **Start with Windows** on to launch quietly at sign-in. Only the current Windows user is affected. To inspect the setup, choose **Check controls**. The checks do not switch outputs, apply a display mode, or close apps. To stop the tray app for an update, choose **Exit Quick Menu** in Preferences.

To get the original key back for this session, turn **Menu key** off under Preferences or right-click the four-square tray icon and choose **Exit and release Menu**. To remove it permanently, turn off **Start with Windows**, exit, then remove the app folder. To move the program, turn startup off and exit first, then launch it from its new folder and enable startup again. A second launch of the same app reopens the existing menu.

Quick Menu uses a Windows hotkey registration for the unmodified Apps key. This includes other attached keyboards that send the same key. It does not record keys, contact an external service, or modify Huntsman Local, RGB profiles, firmware or drivers. Leave Menu unassigned in other keyboard software. Some exclusive fullscreen games can suppress Windows shortcuts.

## Build and tests

The standalone unsigned x64 app uses Windows .NET Framework 4.8 with WPF. It has no downloads or external package dependencies. Close the running copy before recompiling. From the project directory in PowerShell, run `.\Build.ps1 -Test`. This rebuilds the program, renders the interface and checks the layout calculations, key assignments and process filters. Tests use a disposable test process to verify force close, never one of your apps. The tests exercise the ten-second timer, compact panels, meter attribution, app paging, slider mapping and screenshot output using a synthetic image. The rendered examples use simulated performance, volume and battery readings.

The startup option stores the executable path with the `--tray` argument under HKCU\Software\Microsoft\Windows\CurrentVersion\Run in the ReyQuickMenu value. Audio switching uses the Windows PolicyConfig interface, which can change in future Windows releases. The app checks the active endpoints again after a switch.

## Windows references

- [Hotkey registration](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
- [Desktop layout and primary origin](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/desktop-layout)
- [Display configuration and validation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setdisplayconfig)
- [Taskbar auto-hide](https://learn.microsoft.com/en-us/windows/win32/shell/abm-setstate)
- [Audio endpoint collection](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immdevicecollection)
- [Windows audio sessions](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nn-audiopolicy-iaudiosessionmanager2)
- [Windows performance counters](https://learn.microsoft.com/en-us/windows/win32/perfctrs/using-the-pdh-functions-to-consume-counter-data)
