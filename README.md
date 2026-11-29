# Poise

A Windows desktop utility for preparing a clean screen, managing distractions and restoring your settings afterward. **0.4.0 preview, Windows 11 x64.**

## Install or run

Run **artifacts/Poise-installer/Poise-Setup.exe**. It installs for the current user under `%LOCALAPPDATA%\Programs\Poise`, creates a Start menu shortcut, registers local automation links and adds an entry to Windows Installed apps. Administrator access and an installed .NET runtime are not required. The installer and app are unsigned; Windows may display its unknown-publisher prompt. Only run the executable from this build or a source you trust.

Alternatively run **artifacts/Poise/Poise.exe** or extract **artifacts/Poise-Windows-x64.zip**. The executable includes .NET and extracts its native runtime components automatically. Keep the included runtime notices with redistributed copies.

Click the icon in the notification area to open the flyout. Alt-click toggles Recording Mode. Defaults: Ctrl+Alt+L opens the flyout; Ctrl+Alt+R starts/stops Recording Mode. Use **Quit** in the tray menu, or Settings → General → Quit Poise, to restore changes and exit. Closing Settings or dismissing the flyout leaves the tray host running.

Use **Restore Everything** to undo changes owned by Poise. A restoration journal is written before mutation. Changes are also restored when you sign out or shut down. Interrupted changes are checked again on next launch. A change whose target no longer exists (for example the desktop icon window after Explorer restarts, or a closed window) needs no restoration and is cleared. A change Poise cannot restore by itself, such as a muted microphone that has been unplugged, is shown at the top of the flyout with **Retry** and **Forget change**, and stays listed under Settings → General and in the switch's options. Forgetting drops Poise's record without changing anything. Quit before updating or uninstalling. Updates keep one backup of the previous installation in a sibling ZIP; an interrupted install can simply be run again. Uninstall preserves settings/journal and unknown or modified files, and removes the backup ZIP.

## New in 0.4.0

- A new flyout and a new Settings window, in dark, light and high contrast. High contrast follows Windows and always wins over the Appearance setting.
- The flyout groups switches under Screen, Pointer and keyboard, Sound and Power. A switch that is on fills its icon and its track, and its caption says who turned it on or when it ends ("On · Recording Mode", "On · off in 2 h").
- Tray icons, Night light, Adaptive Color, Do Not Disturb and Headphones were switches that could never be turned on. They are now a "Managed by Windows" row of shortcuts into Windows Settings. Screen Saver is an action with a Start button.
- A change that needs restoring appears at the top of the flyout with Retry and Forget change. Restore shows how many things it would put back.
- Quit is no longer in the flyout. It is in the tray menu and in Settings → General.
- Options pages have one timer control: the usual duration, an end time for the change that is on, and more time.
- Settings saves every change at once and says so; there are no Save buttons and no message boxes. It stays usable down to a 480-unit-wide window.
- A shortcut is set by choosing it and pressing the keys. It must include Ctrl or Win, or Alt together with another modifier: Alt with a single key (menus) and Shift with a single key (typing) are refused. A shortcut saved by an earlier version that no longer qualifies is kept in your settings and reported, with its action's name, until you change it.
- Apps to keep are chosen from a list of running apps, or typed, and removed one by one.
- The order of switches is set within each group, with buttons or by dragging a handle.
- Wording: the flyout is called the flyout everywhere. "Start Learning Again" is "Reset usage order"; "Under Show all" is "Under More switches"; "Show all switches" is "More switches".
- Accessibility: every control has a name and a visible keyboard focus ring, messages are announced, headings are marked, and no text is smaller than 12.

Settings and journal files from 0.3.0 are read as they are; nothing in them is renamed or rewritten by 0.4.0.

## New in 0.3.0

- Messages in the flyout go away by themselves. A problem that happens while the flyout is closed (a timer that could not restore, a refused link, a shortcut another app already uses) is also shown as a notification from the tray icon.
- "Until midnight", "Tomorrow morning" and a custom time end the change that is on now. They no longer become the switch's usual duration.
- Global shortcuts must include Ctrl, Alt or Win (tightened in 0.4.0, above), and can use F1 to F24. A shortcut that could not be registered is reported when Poise starts.
- Hide Other Apps leaves windows that run as administrator (which Windows does not let Poise minimize) and windows that are not responding, and says how many.
- The backdrop no longer lets clicks through to hidden windows, and follows the focused window without delay. A picture that cannot be shown is reported on the backdrop's options page.
- The flyout is sized for the monitor it opens on. Settings opens inside the screen on small or scaled displays.
- If Poise crashes, Windows starts it again; if changes are still pending at the next sign-in, Poise starts once to restore them, even when "Open Poise at login" is off.
- Switch states are read in the background, so a slow audio service no longer freezes the flyout.

## Features and availability

Working controls: desktop icon visibility, backdrop (color/gradient/mesh/picture/wallpaper), minimize other apps with exceptions, taskbar auto-hide, dark appearance, Keep Awake, default microphone mute, Windows System Sounds session mute, keyboard lock with five-Esc or mouse unlock, and pointer spotlight (circle/square/rectangle/band). Screen Saver is a one-time action. Includes Recording Mode, countdown, reverse restoration, timer presets and extensions, choosing where each switch is listed, reordering within groups, use-based sorting, List/Compact/Tiles, dark, light and high-contrast themes, and configurable global shortcuts.

Recording Mode starts manually. Tray icon visibility, Night light, adaptive display color, Do Not Disturb and headphone connections are managed in Windows Settings; the flyout's "Managed by Windows" row opens those pages. Microphone mute controls the default recording input and the default communications input (used by call apps) when they differ, not every microphone. It always restores the devices it muted, even if the default changes in between. If the default changes while a mute is on and you mute again, the new default is muted as well; turning the switch off, a timer or Restore then unmutes all of them together. A mute request never unmutes anything. Hide Other Apps minimizes other windows. Recording Mode can optionally switch the primary monitor to a supported resolution and restore it afterward; this needs hardware acceptance. Monitor captures can include overlays; individual-window capture generally does not include other windows. Multi-monitor, DPI, HDR and external-recorder coverage still require hardware acceptance.

The application makes no background network calls and uses no analytics. Backdrop pictures load only from local drives. Problems are logged to `%LOCALAPPDATA%\Poise\logs`, which never leaves the PC. No account or activation key is required. Install updates manually.

## Automation

```powershell
.\Poise.exe --command status --output status.json
.\Poise.exe --command on keepAwake --minutes 60 --output result.json
.\Poise.exe --command toggle microphone --output result.json
.\Poise.exe --command recording-start --output result.json
.\Poise.exe --command recording-stop --output result.json
.\Poise.exe --command restore --output result.json
.\Poise.exe --command forget microphone
```

Commands: `show`, `settings`, `list`, `status`, `on ID`, `off ID`, `toggle ID`, `recording-start`, `recording-stop`, `restore`, `forget ID`, `quit`. Output JSON reports `ok`, errors, current switch observations and pending changes. It is printed to the console or pipe and, with `--output`, written to a file. The exit code is 0 on success, 2 when the command ran but reported an error, and 1 when Poise could not start. `forget` also accepts any identifier listed as pending, such as `recordingResolution` or a switch from another version. Five identifiers were renamed in 0.3.0: `taskbar`, `trayIcons`, `nightLight`, `adaptiveColor` and `headphones`. Their old names (`dock`, `menuBar`, `nightShift`, `trueTone`, `airPods`) are still accepted on the command line and in links. When a switch had to leave something out, such as windows that run as administrator, the reply carries a `note`; that is not an error and `ok` stays true. An already-running host receives commands over a current-user-only named pipe. Local commands have the same system effects as UI actions; recording-start is immediate (the interactive countdown is UI-only). `--once` exits after a command and restores its changes; use it for status inspection, not persistent actions.

Installed protocol examples: `poise://on/keepAwake?minutes=60`, `poise://off/keepAwake`, `poise://recording-start`. Any web page or document can open these links, so they are limited: they cannot unmute the microphone (only mute it), lock or unlock the keyboard, forget changes or quit. This holds for every route: a link's `restore` or `recording-stop` leaves a muted microphone and a locked keyboard as they are and says so in the flyout, and a link cannot change the timer of an existing mute. Also, a link launch that carries any other command-line option is refused. In the flyout, Esc goes back and then closes, Tab moves between controls, and the arrow keys move within lists and segmented controls.

State lives in `%LOCALAPPDATA%\Poise`. Files from 0.1.2, 0.2.0 and 0.2.1 are brought up to date the first time 0.3.0 opens them (the five renamed identifiers, in settings and in pending changes). The files as they were are kept beside them as `preferences.json.v1-DATE` and `journal.json.v1-DATE`. An earlier version can still open the files afterwards; it will not recognise a pending change recorded under a new name and will say so rather than drop it. For testing use `--data-dir ABSOLUTE_DIRECTORY` to isolate both state and the host instance. Never remove a journal while it has unresolved changes.

When updating from an earlier preview, first choose Restore Everything and quit the previous installation. On its first launch, Poise imports existing preferences into its own data directory if that directory does not already exist. Previous data is kept unchanged. Pending or unreadable restoration journals must be resolved before importing. The previous installation is preserved; it can be removed through Windows Installed apps after checking the imported settings.

## Build

Use the SDK pinned in `global.json` (.NET 10.0.403): `dotnet` on `PATH`, a repository-local `.dotnet`, or `Build.ps1 -Sdk PATH_TO_DOTNET`. No third-party NuGet packages are used. The official .NET runtime packs needed for self-contained publishing are restored from nuget.org into `.packages` on first build, so later builds work offline. Set `POISE_SIGN_CERT_THUMBPRINT` (and have `signtool.exe` on `PATH`) to sign both executables; without it the build warns that they are unsigned. GitHub Actions builds, tests and publishes every push (`.github/workflows/build.yml`).

```powershell
powershell -File Build.ps1 -Test
powershell -File Build.ps1 -Publish
powershell -File tests/Verify-Release.ps1
```

See [implementation status](IMPLEMENTATION-STATUS.md) and [validation](VALIDATION.md) for verification and pending acceptance.
