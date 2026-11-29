# Implementation status

0.2.1 preview, 2026-11-28. Windows desktop utility. Source and artifacts are under `poise-windows`.

| Product area | Status |
|---|---|
| Tray, compact flyout, detail navigation, settings | Implemented |
| List / Compact / Tiles, shelves, custom/use order, reorder | Implemented |
| Themes, login preference, hotkeys, kept-app preferences | Implemented |
| Journaling, reverse restoration, restart and sign-out recovery, partial failure retention, timers, reconciliation of changes undone outside Poise, Try again and Forget for any pending change | Implemented with regression tests |
| Desktop icons, backdrop, minimize other windows, taskbar auto-hide, dark appearance | Native adapters implemented; real hardware coverage pending |
| Keep Awake, microphone mute (default and communications inputs, restored by device ID), System Sounds mute (restored on the output device it changed) | Native adapters implemented; real-provider checks recorded in VALIDATION.md |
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

## 0.2.1

Fixes B1, B2, B3, B5, B12 and S1 from `docs/REVIEW-AND-PLAN.md`. No restyling and no change to the journal or preferences formats. Built, tested and smoke-walked on GitHub Actions `windows-latest`; B1 was reproduced there and shown fixed. It has not been run by hand on a Windows machine: see `VALIDATION.md` for what is proved and what is still only reasoned. Run `tests/Verify-Release.ps1` on a Windows 11 machine before releasing.

Known limits left for later phases: a microphone mute whose default device has since changed still answers "A previous change needs restoration first" when turned on (use Restore Everything; decision 6 schedules the fix for Phase 1); a link can still start Recording Mode, including a keyboard lock if the user added it to Recording Mode (S2); `forget` on the CLI and Try again / Forget in Settings are the only way to clear a pending change that is not a switch.
