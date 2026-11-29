# Poise

A Windows desktop utility for preparing a clean screen, managing distractions and restoring your settings afterward. **0.6.0 preview, Windows 11 x64 and ARM64.**

## Install or run

Run **Poise-Setup-x64.exe** (or **Poise-Setup-arm64.exe** on Windows on ARM) from `artifacts/release`. It installs for the current user under `%LOCALAPPDATA%\Programs\Poise`, creates a Start menu shortcut, registers local automation links and adds an entry to Windows Installed apps. Administrator access and an installed .NET runtime are not required. The installer and app are unsigned; Windows may display its unknown-publisher prompt. Only run the executable from this build or a source you trust.

Alternatively run **artifacts/Poise/Poise.exe** or extract **artifacts/Poise-Windows-x64.zip**. The executable includes .NET and extracts its native runtime components automatically. Keep the included runtime notices with redistributed copies.

Click the icon in the notification area to open the flyout. Alt-click starts or stops the scene picked in the flyout. Defaults: Ctrl+Alt+L opens the flyout; Ctrl+Alt+R starts/stops the Record scene. Right-click the icon (or use its menu from the keyboard) for Open Poise, Start or Stop the scene, Restore everything, Settings and Quit Poise. Use **Quit Poise** there, or Settings → General → Quit Poise, to restore changes and exit. Closing Settings or dismissing the flyout leaves the tray host running.

Use **Restore Everything** to undo changes owned by Poise. A restoration journal is written before mutation. Changes are also restored when you sign out or shut down. Interrupted changes are checked again on next launch. A change whose target no longer exists (for example the desktop icon window after Explorer restarts, or a closed window) needs no restoration and is cleared. A change Poise cannot restore by itself, such as a muted microphone that has been unplugged, is shown on screen as a card with **Retry now** and **Details** if the flyout is closed, at the top of the flyout with **Retry** and **Forget change**, and under Settings → General → Waiting to be restored, which lists every pending change with who turned it on, when, when it ends, and what can be done: Try again, Forget, Restore now, the page in Windows Settings where there is one, and the switch's options. Forgetting drops Poise's record without changing anything. Quit before updating or uninstalling. Updates keep one backup of the previous installation in a sibling ZIP; an interrupted install can simply be run again. Uninstall preserves settings/journal and unknown or modified files, and removes the backup ZIP.

## New in 0.6.0

- **Links ask first.** When a `poise://` link would change something, Poise shows what it wants in plain words — for a scene, its name and what it turns on — with **Allow once**, **Don't allow** and **Always allow this action**. The card never takes focus, has no default button, and Allow is only available after a moment, so nothing you were typing can answer it. Unanswered, it goes away after 30 seconds as a no. One question at a time; a page that opens many links is cut off after five in ten seconds. Settings → Links and automation: ask (the default, also for existing installations), allow without asking, or turn links off, and the list of what you always allow. Links that only show something (`status`, `list`, `scenes`, `show`, `settings`) never ask. A link still can never unmute the microphone, lock or unlock the keyboard, quit or forget, in any mode; a scene started by a link leaves Lock Keyboard out and says so.
- **Policy for administrators.** `HKLM` or `HKCU\Software\Policies\Poise` can turn links off or force their mode, turn off Lock Keyboard (also inside scenes), command-line automation and resolution changes, lock settings, and turn off the update check. Managed controls are shown disabled with the reason. A Group Policy template is included. See [docs/POLICY.md](docs/POLICY.md).
- **A new installer.** It wears Poise's theme (dark, light, high contrast), shows real progress, and shows a failure with its reason and Try again. If Poise is running it offers to close it — Poise puts everything back first and is started again afterwards; it is never ended. Silent switches for deployment: `--quiet --close-app`. See [docs/INSTALLER.md](docs/INSTALLER.md).
- **ARM64.** A native build for Windows 11 on ARM, app and installer, tested in CI on an ARM runner.
- **Supply chain.** Every build comes with an SBOM (CycloneDX), `SHA256SUMS.txt` and a build provenance attestation; an unsigned build says so in its name and in `UNSIGNED-NOTICE.txt` ([docs/SIGNING.md](docs/SIGNING.md)). A winget manifest is generated from each build; nothing is submitted.
- **Ready for translation.** Every sentence is in a string file, read by key; adding a language is adding a file ([docs/LOCALIZATION.md](docs/LOCALIZATION.md)). English is unchanged and is the only language so far.
- Settings and journals from every version since 0.1.2 load as they are.

## New in 0.5.0

- **Scenes.** Recording Mode is now one of several scenes: Record, Present and Focus come with Poise, and you can make your own. Each scene has its own switches, countdown, time limit, display resolution and shortcut. Pick a scene in the flyout and press Start; Settings → Scenes edits them. A built-in scene can be changed and reset but not renamed or deleted; your own can be renamed and deleted.
- **One scene at a time.** Starting a second scene while one is running is refused, with a message that names both. Poise never stops the first one for you.
- **Your Recording Mode settings are the Record scene.** Its switches, countdown, time limit, resolution and shortcut are exactly what they were, and `recording-start`, `recording-stop` and the `recording` field still mean it. Settings and journals from 0.1.2 to 0.4.0 are read as they are, without being rewritten; a Recording Mode session that was interrupted under an earlier version is restored as before.
- **On-screen feedback, with the flyout closed.** A brief confirmation when a shortcut, a timer, a link or a scene changes something ("Microphone muted · Ctrl+Alt+M to unmute"); the countdown before a scene starts, with Cancel; a card that stays for a change that could not be restored, with Retry now and Details. None of these ever takes focus, and each is on the display the pointer is on. Confirmations can be turned off in Settings → General; problems are always shown. Screen readers are told the same things.
- **The keyboard-lock window shows your progress**: one dot for each of the five presses of Esc, and "Unlock with mouse".
- **The tray icon shows state**: plain, a scene running, the microphone muted by Poise, or a change that needs restoring. It is drawn for light and dark taskbars at the size Windows uses. Its tooltip always says the same in words. Its menu is themed, shows how long the scene has run or has left and how many changes Restore everything would put back, and works from the keyboard. Settings → General can keep the icon plain.
- **Apps to keep** are listed by the name you know them by, with their icon ("OBS Studio", not "obs64"). Poise still stores the process name, and a typed process name still works.
- **Backdrop and Pointer Spotlight can be aimed at a display**: all displays, the primary one, the one the pointer is on, or one you choose. If the chosen display is not connected, the primary one is used and Poise says so.
- **Plain sentences for failures.** A switch that cannot be used says why ("No audio output device is available"), never a system error such as "Element not found. (0x80070490)". What Windows reported is on the switch's options page under Details, and in the log.
- The toggle's knob slides, unless Windows' animation effects are turned off.
- **The Tiles layout is gone.** The flyout has List and Compact. If you had chosen Tiles, you get List; nothing else in your settings changes.
- The order of switches is unchanged: fixed groups, with your own order inside each.
- Each switch's options page lists every scene ("Include in scenes") in place of the single Recording Mode check box.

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

Working controls: desktop icon visibility, backdrop (color/gradient/mesh/picture/wallpaper), minimize other apps with exceptions, taskbar auto-hide, dark appearance, Keep Awake, default microphone mute, Windows System Sounds session mute, keyboard lock with five-Esc or mouse unlock, and pointer spotlight (circle/square/rectangle/band). Screen Saver is a one-time action. Includes scenes (Record, Present, Focus and your own), countdown, on-screen feedback, reverse restoration, timer presets and extensions, choosing where each switch is listed, reordering within groups, use-based sorting, List/Compact layouts, dark, light and high-contrast themes, and configurable global shortcuts.

A scene starts only when you start it. Tray icon visibility, Night light, adaptive display color, Do Not Disturb and headphone connections are managed in Windows Settings; the flyout's "Managed by Windows" row opens those pages. Microphone mute controls the default recording input and the default communications input (used by call apps) when they differ, not every microphone. It always restores the devices it muted, even if the default changes in between. If the default changes while a mute is on and you mute again, the new default is muted as well; turning the switch off, a timer or Restore then unmutes all of them together. A mute request never unmutes anything. Hide Other Apps minimizes other windows. A scene can optionally switch the primary monitor to a supported resolution and restore it afterward; this needs hardware acceptance. Backdrop and Pointer Spotlight can cover all displays, the primary one, the one the pointer is on, or one you choose; a scene's resolution always applies to the primary display. Monitor captures can include overlays; individual-window capture generally does not include other windows. Multi-monitor, DPI, HDR and external-recorder coverage still require hardware acceptance.

The application makes no network requests and uses no analytics (there is no update check; see [docs/RELEASE-CHECKLIST.md](docs/RELEASE-CHECKLIST.md) for the open decision). Backdrop pictures load only from local drives. Problems are logged to `%LOCALAPPDATA%\Poise\logs`, which never leaves the PC. No account or activation key is required. Install updates manually.

## Automation

```powershell
.\Poise.exe --command status --output status.json
.\Poise.exe --command on keepAwake --minutes 60 --output result.json
.\Poise.exe --command toggle microphone --output result.json
.\Poise.exe --command scenes --output scenes.json
.\Poise.exe --command scene-start present --minutes 45 --output result.json
.\Poise.exe --command scene-stop --output result.json
.\Poise.exe --command recording-start --output result.json
.\Poise.exe --command recording-stop --output result.json
.\Poise.exe --command restore --output result.json
.\Poise.exe --command forget microphone
```

Commands: `show`, `settings`, `list`, `status`, `on ID`, `off ID`, `toggle ID`, `scenes`, `scene-start NAME`, `scene-stop`, `recording-start`, `recording-stop`, `restore`, `forget ID`, `quit`. Output JSON reports `ok`, errors, current switch observations and pending changes.

Scenes. `scenes` lists every scene with its identifier, name, switches, countdown, time limit, resolution, shortcut and whether it is running. `scene-start NAME` takes a scene's name or identifier in any letter case (`record`, `present`, `focus`, or the name of one you made; quote a name with spaces) and, with `--minutes N`, a time limit for this run. `scene-stop` stops whichever scene is running. Only one scene runs at a time: `scene-start` for another scene while one is running reports an error naming both and changes nothing; for the scene that is already running it succeeds and changes nothing. Every reply carries `scene` (the running scene's identifier, or null), `sceneName` and `sceneEnd`. `recording-start` and `recording-stop` are the Record scene, and `recording` and `end` in every reply are about the Record scene only, as before; `recording-stop` while a different scene is running reports an error and leaves that scene alone. Starting from the command line or a link is immediate (the countdown is for the flyout, Settings, the tray icon and shortcuts). It is printed to the console or pipe and, with `--output`, written to a file. The exit code is 0 on success, 2 when the command ran but reported an error, and 1 when Poise could not start. `forget` also accepts any identifier listed as pending, such as `recordingResolution` or a switch from another version. Five identifiers were renamed in 0.3.0: `taskbar`, `trayIcons`, `nightLight`, `adaptiveColor` and `headphones`. Their old names (`dock`, `menuBar`, `nightShift`, `trueTone`, `airPods`) are still accepted on the command line and in links. When a switch had to leave something out, such as windows that run as administrator, the reply carries a `note`; that is not an error and `ok` stays true. An already-running host receives commands over a current-user-only named pipe. Local commands have the same system effects as UI actions. `--once` exits after a command and restores its changes; use it for status inspection, not persistent actions.

Installed protocol examples: `poise://on/keepAwake?minutes=60`, `poise://off/keepAwake`, `poise://scene-start/present?minutes=45`, `poise://scene-stop`, `poise://scenes`, `poise://recording-start`. Any web page or document can open these links, so by default Poise asks before one changes anything (Settings → Links and automation), and they are limited: they cannot unmute the microphone (only mute it), lock or unlock the keyboard, forget changes or quit. This holds for every route: a link's `restore`, `scene-stop` or `recording-stop` leaves a muted microphone and a locked keyboard as they are, turns their records into your own changes and says so, and a link cannot change the timer of an existing mute, whoever owns it. A link that changes something is confirmed on screen as "Requested by a link." Also, a link launch that carries any other command-line option is refused. In the flyout, Esc goes back and then closes, Tab moves between controls, and the arrow keys move within lists and segmented controls.

State lives in `%LOCALAPPDATA%\Poise`. The Record scene is saved in the settings Recording Mode used (`Recording`, `Countdown`, `RecordingMinutes`, `RecordingResolution`, and the `recording` shortcut), the other scenes under `Scenes`, and the running scene's identifier in the journal as `Scene` beside `Recording: true`; neither file's version changed. An earlier version can open both: it sees the Record scene as its Recording Mode, restores everything pending when it starts, and, if it then saves settings, drops the other scenes (Present and Focus return as they come; scenes you made are gone). Files from 0.1.2, 0.2.0 and 0.2.1 are brought up to date the first time 0.3.0 or later opens them (the five renamed identifiers, in settings and in pending changes). The files as they were are kept beside them as `preferences.json.v1-DATE` and `journal.json.v1-DATE`. An earlier version can still open the files afterwards; it will not recognise a pending change recorded under a new name and will say so rather than drop it. For testing use `--data-dir ABSOLUTE_DIRECTORY` to isolate both state and the host instance. Never remove a journal while it has unresolved changes.

When updating from an earlier preview, first choose Restore Everything and quit the previous installation. On its first launch, Poise imports existing preferences into its own data directory if that directory does not already exist. Previous data is kept unchanged. Pending or unreadable restoration journals must be resolved before importing. The previous installation is preserved; it can be removed through Windows Installed apps after checking the imported settings.

## Build

Use the SDK pinned in `global.json` (.NET 10.0.403): `dotnet` on `PATH`, a repository-local `.dotnet`, or `Build.ps1 -Sdk PATH_TO_DOTNET`. No third-party NuGet packages are used. The official .NET runtime packs needed for self-contained publishing are restored from nuget.org into `.packages` on first build, so later builds work offline. Set `POISE_SIGN_CERT_THUMBPRINT` (and have `signtool.exe` on `PATH`) to sign both executables; without it the build warns that they are unsigned. GitHub Actions builds, tests and publishes every push (`.github/workflows/build.yml`).

```powershell
powershell -File Build.ps1 -Test
powershell -File Build.ps1 -Publish            # win-x64 and win-arm64, SBOM, checksums, winget manifests → artifacts/release
powershell -File Build.ps1 -Publish -Pseudo    # pseudo-localized strings, for testing only
powershell -File tests/Verify-Release.ps1
powershell -File tests/Smoke.ps1 -Locale       # the UI smoke walk, the installer window and the locale walk
```

Before a 1.0 release, see [docs/RELEASE-CHECKLIST.md](docs/RELEASE-CHECKLIST.md).

See [implementation status](IMPLEMENTATION-STATUS.md) and [validation](VALIDATION.md) for verification and pending acceptance.
