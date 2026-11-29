# Implementation status

0.3.0 preview, 2026-11-29. Windows desktop utility. Source and artifacts are under `poise-windows`.

| Product area | Status |
|---|---|
| Tray, compact flyout, detail navigation, settings | Implemented |
| List / Compact / Tiles, shelves, custom/use order, reorder | Implemented |
| Themes, login preference, hotkeys (Ctrl, Alt or Win required; letters, digits, F1 to F24; conflicts reported at startup and on save), kept-app preferences | Implemented |
| Journaling, reverse restoration, restart and sign-out recovery, partial failure retention, timers, reconciliation of changes undone outside Poise, Try again and Forget for any pending change, until times that apply to the current change only | Implemented with regression tests |
| Data files: version check, validation and repair on load, migration of the five renamed identifiers with the original files kept, fixtures from 0.1.2, 0.2.0 and 0.2.1 | Implemented with regression tests |
| Notices: kinds and lifetimes; problems raised while the flyout is closed shown from the tray icon | Implemented with regression tests; tray notification exercised on Windows CI |
| Switch states for display read by a background pass into a cache | Implemented with regression tests; exercised on Windows CI |
| Restart after a crash; one-time start at the next sign-in while changes are pending | Implemented; the Windows calls are exercised on CI, the crash and sign-in paths are not |
| Desktop icons, backdrop, minimize other windows, taskbar auto-hide, dark appearance | Native adapters implemented; real hardware coverage pending |
| Keep Awake, microphone mute (default and communications inputs, restored by device ID; a changed default is muted as well on the next request and all are restored together), System Sounds mute (restored on the output device it changed) | Native adapters implemented; real-provider checks recorded in VALIDATION.md |
| Keyboard lock, pointer spotlight | Implemented; keyboard secure desktop remains OS-controlled |
| Screen saver | One-time command implemented |
| Recording Mode | Manual start, countdown, plan, stop, timer, extensions and optional primary-monitor resolution implemented |
| Automation | Current-user IPC; CLI commands print JSON and return exit codes; installed URI handler limited to safe actions, and unable to unmute the microphone or unlock the keyboard by any route (regression tests) |
| Failure handling | Unhandled exceptions are logged; known-harmless ones are reported, anything else restores every change, tells the user and exits |
| Distribution | Self-contained x64 app and per-user EXE installer; signing supported by Build.ps1 but no certificate yet; GitHub Actions build |
| Windows-managed controls | Settings links and actionable availability messages |
| Product copy | Standalone onboarding, About, Taskbar & Tray and feature descriptions |

Not implemented: automatic recording detection, direct tray icon management, Night light/adaptive color/DND control, headphone connection and battery controls, screen eyedropper and automatic updates. Timers offer relative presets, midnight, tomorrow 09:00 and a custom time of day. No licensing backend is required.

Full UI Automation/screen-reader acceptance, the Windows 11 build matrix, ARM64, multi-monitor mixed DPI/HDR, third-party screen-share output, headphone hardware and code signing remain unverified. This preview is not a production-readiness or universal-compatibility claim.

## 0.3.0

Phase 1 of `docs/REVIEW-AND-PLAN.md`: R1, R2, R4, R5, R6, B4, B6, B7, B8, B9, B10, B11, B13, and decisions 4 and 6. No restyling. Built, tested and smoke-walked on GitHub Actions `windows-latest`; not run by hand on a Windows machine. `VALIDATION.md` says, item by item, what CI proved, what is reasoned from source, and what needs a person.

Data format. `preferences.json` is now `Version` 2. `journal.json` keeps `Version` 1 (its structure, which 0.2.1 requires) and gains `Identifiers` 2. Five identifiers are renamed on disk: `dock` to `taskbar`, `menuBar` to `trayIcons`, `nightShift` to `nightLight`, `trueTone` to `adaptiveColor`, `airPods` to `headphones`. The old names remain aliases on the command line and in links. The files as they were are kept as `*.v1-DATE` before being rewritten.

Done in part, with the rest left for later:

- R1: the six slow switches are read off the UI thread into a cache used for display and for `status`. Still polled once a second while the flyout is open; change notifications (`IMMNotificationClient`, `IAudioEndpointVolumeCallback`, registry notify) are not implemented. Reads made while changing something (the toggle's direction, the Coordinator's own checks) are still live on the UI thread, by design.
- R2: windows that run as administrator, and windows that are not responding, are detected and left out with a note, so the one-second wait is no longer the normal case. The short wait for the remaining windows still runs on the UI thread; moving it off needs an asynchronous `Coordinator.Set`.
- R4: notices are typed and timed and problems are shown from the tray icon. The designed on-screen feedback is Phase 3.
- B6: Settings opens inside the work area and its minimum height is lower. It does not reflow below 680 units of width; that is part of the new shell.
- B8: Alt with a letter is still accepted, as the plan's fix states (Ctrl, Alt or Win).

Not started (not in this phase): R3 (spotlight rendering), S2 to S4, the new shell.

## 0.2.1

Fixes B1, B2, B3, B5, B12 and S1 from `docs/REVIEW-AND-PLAN.md`. No restyling and no change to the journal or preferences formats. Built, tested and smoke-walked on GitHub Actions `windows-latest`; B1 was reproduced there and shown fixed. It has not been run by hand on a Windows machine: see `VALIDATION.md` for what is proved and what is still only reasoned. Run `tests/Verify-Release.ps1` on a Windows 11 machine before releasing.

Known limits left for later phases (the changed-default-microphone case listed here in 0.2.1 is fixed in 0.3.0): a link can still start Recording Mode, including a keyboard lock if the user added it to Recording Mode (S2); `forget` on the CLI and Try again / Forget in Settings are the only way to clear a pending change that is not a switch.
