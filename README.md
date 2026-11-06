# Poise

A Windows desktop utility for preparing a clean screen, managing distractions and restoring your settings afterward. **0.1.2 preview, Windows 11 x64.**

## Install or run

Run **artifacts/Poise-installer/Poise-Setup.exe**. It installs for the current user under `%LOCALAPPDATA%\Programs\Poise`, creates a Start menu shortcut, registers local automation links and adds an entry to Windows Installed apps. Administrator access and an installed .NET runtime are not required. The installer and app are unsigned; Windows may display its unknown-publisher prompt. Only run the executable from this build or a source you trust.

Alternatively run **artifacts/Poise/Poise.exe** or extract **artifacts/Poise-Windows-x64.zip**. The executable includes .NET and extracts its native runtime components automatically. Keep the included runtime notices with redistributed copies.

Click the icon in the notification area to open the panel. Alt-click toggles Recording Mode. Defaults: Ctrl+Alt+L opens the panel; Ctrl+Alt+R starts/stops Recording Mode. Use the tray **Quit** action to restore changes and exit. Closing settings or dismissing the panel leaves the tray host running.

Use **Restore Everything** to undo changes owned by Poise. A restoration journal is written before mutation. Interrupted changes are checked again on next launch; unresolved targets remain in the journal. Quit before updating or uninstalling. Updates back up the recognized previous installation into a sibling ZIP. Uninstall preserves settings/journal and unknown or modified files. Temporary uninstaller copies in the user temp directory can be removed after uninstall completes.

## Features and availability

Working controls: desktop icon visibility, backdrop (color/gradient/mesh/picture/wallpaper), minimize other apps with exceptions, taskbar auto-hide, dark appearance, Keep Awake, default microphone mute, Windows System Sounds session mute, keyboard lock with five-Esc or mouse unlock, and pointer spotlight (circle/square/rectangle/band). Screen Saver is a one-time action. Includes Recording Mode, countdown, reverse restoration, timer presets and extensions, shelves/reordering/use-based sorting, List/Compact/Tiles, theme preferences and configurable global hotkeys.

Recording Mode starts manually. Tray icon visibility, Night light, adaptive display color, Do Not Disturb and headphone connections are managed in Windows Settings; the app provides links to those controls. Microphone mute controls the default recording endpoint, not every microphone. Hide Other Apps minimizes other windows. Recording Mode can optionally switch the primary monitor to a supported resolution and restore it afterward; this needs hardware acceptance. Monitor captures can include overlays; individual-window capture generally does not include other windows. Multi-monitor, DPI, HDR and external-recorder coverage still require hardware acceptance.

The application makes no background network calls and uses no analytics. No account or activation key is required. Install updates manually.

## Automation

```powershell
.\Poise.exe --command status --output status.json
.\Poise.exe --command on keepAwake --minutes 60 --output result.json
.\Poise.exe --command toggle microphone --output result.json
.\Poise.exe --command recording-start --output result.json
.\Poise.exe --command recording-stop --output result.json
.\Poise.exe --command restore --output result.json
```

Commands: `show`, `settings`, `list`, `status`, `on ID`, `off ID`, `toggle ID`, `recording-start`, `recording-stop`, `restore`, `quit`. Output JSON reports `ok`, errors, current switch observations and pending changes. An already-running host receives commands over a current-user-only named pipe. Local commands have the same system effects as UI actions; recording-start is immediate (the interactive countdown is UI-only). `--once` exits after a command and restores its changes; use it for status inspection, not persistent actions.

Installed protocol examples: `poise://on/keepAwake`, `poise://off/keepAwake`, `poise://recording-start`. URI duration arguments are not supported; use the command-line `--minutes` option. Panel-local navigation supports Escape and standard focus navigation.

State lives in `%LOCALAPPDATA%\Poise`. For testing use `--data-dir ABSOLUTE_DIRECTORY` to isolate both state and the host instance. Never remove a journal while it has unresolved changes.

When updating from an earlier preview, first choose Restore Everything and quit the previous installation. On its first launch, Poise imports existing preferences into its own data directory if that directory does not already exist. Previous data is kept unchanged. Pending or unreadable restoration journals must be resolved before importing. The previous installation is preserved; it can be removed through Windows Installed apps after checking the imported settings.

## Build

Use the SDK pinned in `global.json` (.NET 10.0.403). `Build.ps1 -Sdk PATH_TO_DOTNET` accepts an existing SDK; this workspace also finds the already-downloaded sibling SDK without modifying that project. No third-party NuGet package dependencies are used. Self-contained publishing requires official .NET runtime packs in the NuGet cache. The build does not download or install software automatically; if packs are missing, restore them from the official NuGet source before publishing.

```powershell
powershell -File Build.ps1 -Test
powershell -File Build.ps1 -Publish
powershell -File tests/Verify-Release.ps1
```

See [implementation status](IMPLEMENTATION-STATUS.md) and [validation](VALIDATION.md) for verification and pending acceptance.
