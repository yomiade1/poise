# Implementation status

0.6.0 preview, 2026-11-29. Windows desktop utility. Source and artifacts are under `poise-windows`.

| Product area | Status |
|---|---|
| Tray, flyout, options pages, Settings (XAML views bound to view-models; dark, light and high-contrast themes from one set of tokens; full control templates) | Implemented; exercised on Windows CI in every theme, not yet used by a person |
| Scenes: Record (what Recording Mode was), Present, Focus and user-made ones; one at a time; each with its switches, countdown, time limit, resolution and shortcut; picker in the flyout, Scenes page in Settings | Implemented with regression tests; exercised on Windows CI |
| On-screen feedback with the flyout closed: confirmation, countdown with Cancel, keyboard-lock progress, a card that waits for a failed restore; never takes focus; announced to assistive technology; can be turned off (confirmations only) | Implemented; wording has regression tests; windows exercised on Windows CI, not yet seen by a person or heard with a screen reader |
| Tray icon drawn per state (idle, scene, microphone muted, needs attention), taskbar colour and size; themed, keyboard-operable tray menu | Implemented; drawings and the menu's automation tree exercised on Windows CI; not yet seen in a real notification area |
| Recovery list (Settings › General): every pending change with who, when, error; Try again, Forget, Restore now, Windows Settings, Options | Implemented; lines have regression tests; exercised on Windows CI |
| Backdrop and spotlight on all displays, the primary one, the pointer's, or a chosen one, with fallback to the primary | Implemented; the choice has regression tests; exercised on Windows CI with one display only |
| List / Compact (Tiles was removed in 0.5.0 and loads as List); where each switch is listed (always, under More switches, hidden); order within groups by buttons or dragging, or by use | Implemented |
| Appearance, start with Windows, shortcuts (Ctrl or Win, or Alt with another modifier; letters, digits, F1 to F24; entered by pressing them; conflicts reported on the row and at startup), kept apps shown by app name and icon with a picker of running apps | Implemented; the shortcut rule has regression tests |
| Journaling, reverse restoration, restart and sign-out recovery, partial failure retention, timers, reconciliation of changes undone outside Poise, Try again and Forget for any pending change, until times that apply to the current change only | Implemented with regression tests |
| Data files: version check, validation and repair on load, migration of the five renamed identifiers with the original files kept, scenes added without changing either file's version, fixtures from 0.1.2, 0.2.0, 0.2.1, 0.3.0 and 0.4.0 | Implemented with regression tests |
| Notices: kinds and lifetimes; problems raised while the flyout is closed shown on screen as a card | Implemented with regression tests; exercised on Windows CI |
| Switch states for display read by a background pass into a cache | Implemented with regression tests; exercised on Windows CI |
| Restart after a crash; one-time start at the next sign-in while changes are pending | Implemented; the Windows calls are exercised on CI, the crash and sign-in paths are not |
| Desktop icons, backdrop, minimize other windows, taskbar auto-hide, dark appearance | Native adapters implemented; real hardware coverage pending |
| Keep Awake, microphone mute (default and communications inputs, restored by device ID; a changed default is muted as well on the next request and all are restored together), System Sounds mute (restored on the output device it changed) | Native adapters implemented; real-provider checks recorded in VALIDATION.md |
| Keyboard lock, pointer spotlight | Implemented; keyboard secure desktop remains OS-controlled |
| Screen saver | One-time command implemented |
| Recording Mode | Now the Record scene; `recording-start`, `recording-stop` and the `recording` field are kept. Manual start, countdown, plan, stop, timer, extensions and optional primary-monitor resolution, per scene |
| Automation | Current-user IPC; CLI commands print JSON and return exit codes; `scenes`, `scene-start NAME`, `scene-stop`; installed URI handler limited to safe actions, and unable to unmute the microphone or unlock the keyboard by any route (regression tests) |
| Failure handling | Unhandled exceptions are logged; known-harmless ones are reported, anything else restores every change, tells the user and exits |
| Distribution | Self-contained x64 and ARM64 apps and per-user installers that offer to close a running Poise (through its pipe) and start it again, with progress, in the app's theme, with documented silent switches; SBOM, SHA256SUMS, provenance attestation; winget manifests generated, not submitted; signing supported by Build.ps1 but no certificate yet (builds say "unsigned") | Implemented; installer close, relaunch and window exercised on Windows CI (x64 and ARM64) |
| Link consent (S2): ask (default) / allow / off, Allow once, Don't allow, Always allow this action, timeout, rate limit, one question at a time | Implemented with regression tests; the card exercised on Windows CI in three themes; not yet tried from a real browser |
| Enterprise policy (S4) from HKLM/HKCU Software\Policies\Poise; ADMX/ADML template | Implemented; each policy has regression tests through a fake source and is applied in the smoke walk; the registry reader and the template were not tried on a real PC |
| Localization readiness: every user-visible string by key in Strings/en*.json, plural forms, pseudo-locale, right-to-left | Implemented; key coverage checked by the core suite; the locale walk checks every view on Windows CI. No translation yet |
| Update check | Scaffolding only: interface, rules and tests; off, hidden, no network code shipped |
| Windows-managed controls | A row of shortcuts into Windows Settings, each carrying its reason |
| Accessibility | Names, help text, headings, live regions, focus rings and keyboard reach on every control, checked on CI through the automation peers; contrast checked from the token values. Not yet tried with Narrator or NVDA |
| Product copy | Standalone onboarding, About, Taskbar & Tray and feature descriptions |

Not implemented: automatic scene start (when an app starts or a display is duplicated), a scene resolution on a display other than the primary one, direct tray icon management, Night light/adaptive color/DND control, headphone connection and battery controls, screen eyedropper and automatic updates. Timers offer relative presets, midnight, tomorrow 09:00 and a custom time of day. No licensing backend is required.

Screen-reader acceptance with Narrator and NVDA, real high-contrast themes, the Windows 11 build matrix, ARM64, multi-monitor mixed DPI/HDR, third-party screen-share output, headphone hardware and code signing remain unverified. This preview is not a production-readiness or universal-compatibility claim.

## 0.6.0

- Link consent, policy, the new installer, ARM64, SBOM/checksums/provenance, winget manifests, string resources and the locale walk, update-check scaffolding. See README "New in 0.6.0", `docs/PHASE-4-INVENTORY.md` and `docs/REVIEW-AND-PLAN.md` (Phase 4).
- Core suite: 371 → 491 checks; none of the 371 was edited.
- Not done: R1 event subscriptions, R3 spotlight cost, a scene's resolution on a non-primary display (all optional, carried over).

## 0.5.0

Phase 3 of `docs/REVIEW-AND-PLAN.md`: scenes and feedback. Built, tested and smoke-walked on GitHub Actions `windows-latest`; not run by hand, and not used with a screen reader, a second display or a real notification area. `VALIDATION.md` says what CI proved, which screenshots were looked at, and what needs a person. `docs/PHASE-3-INVENTORY.md` lists everything Recording Mode and the replaced parts of 0.4.0 offered and where each thing is now.

Data format. Neither file's version changed, and nothing is rewritten when 0.5.0 first opens files from 0.3.0 or 0.4.0. The Record scene is stored in the members Recording Mode used (`Recording`, `Countdown`, `RecordingMinutes`, `RecordingResolution`, `Hotkeys["recording"]`), so there is nothing to migrate and an earlier version still finds its Recording Mode. New members, all ignored by earlier versions: in settings, `Scenes` (every scene but Record), `CurrentScene`, `Confirmations`, `TrayStatus`, `BackdropDisplay`, `BackdropDisplayName`, `SpotlightDisplay`, `SpotlightDisplayName`, `AppNames`; in the journal, `Scene` (the running scene's identifier; `Recording` is still true while any scene runs). Record's journal owner is still `recording`; other scenes own as `scene:` and their identifier. An earlier version that opens such a journal restores everything at startup, as it does for any interrupted session; if it saves settings, the scenes other than Record are dropped from the file.

Core additions: `Scene`, the scene methods on `Preferences` and `Coordinator` (`StartScene`, `StopScene`, `ExtendScene`, `RunningScene`; `StartRecording` and the rest remain and mean Record), `Confirmations`, `SystemErrors`, `TrayState`, `PendingText`, `Displays`, `Placement.Hud`, and `Failure.Detail`.

Done differently from the brief or the prototype, or left for later:

- A scene's display resolution still applies to the primary display only. Choosing another display for it is not implemented: it changes how the display change is recorded and restored, and there is no second display on CI to try it on. Backdrop and spotlight targeting is implemented.
- The countdown is cancelled with its Cancel button or by pressing the scene's shortcut again. Esc does not cancel it: taking Esc for the three seconds would take it away from every other app.
- The on-screen confirmation is a layered window (so that it can be pill-shaped and let clicks through); the countdown, the problem card and the keyboard-lock window are ordinary windows with corners from Windows. The tray menu is a themed WPF context menu; the icon itself is still the Windows Forms `NotifyIcon`.
- "The display with the pointer" for the backdrop and the spotlight is decided when the overlay is put up (and again when the display configuration changes), not continuously as the pointer moves.
- The recovery list is the "Waiting to be restored" card on Settings › General, extended, not a page of its own.
- Built-in scenes keep their names (scripts and links use them). Present and Focus start without a countdown; Record keeps the one Recording Mode had.
- Kept apps show an icon only while the app is running; otherwise a generic mark. The name an app was added under is remembered.
- Decisions 7 and 8 (2026-11-29): switch order stays within fixed groups; the Tiles layout is removed. `Preferences.Layouts` is `List`, `Compact`; a file that says `Tiles` loads as List and is written as List the next time settings are saved (it is not rewritten just by being opened).
- Still message boxes: Poise cannot start; Poise has to close after an unexpected failure; quitting while some changes could not be restored.
- Not in this phase: link consent, policy keys, signing, SBOM, installer changes, winget, ARM64, the update check, localization (phase 4). R3 (spotlight rendering cost) and the event subscriptions of R1 are still open.

## 0.4.0

Phase 2 of `docs/REVIEW-AND-PLAN.md`: the new shell. Built, tested and smoke-walked on GitHub Actions `windows-latest`; not run by hand, and not used with a screen reader or a real high-contrast theme. `VALIDATION.md` says what CI proved, which screenshots were looked at, and what needs a person. `docs/PHASE-2-INVENTORY.md` lists everything the 0.3.0 interface offered and where each thing is now.

No change to the data formats. Settings and journals from 0.3.0 are read as they are (fixture and checks). The shelf names on disk are still `Shown`, `Under Show all` and `Hidden`; only what the screen calls them changed. A shortcut saved by 0.3.0 that the stricter rule refuses stays in the file and is reported until it is changed.

Core changes, all additive except the shortcut rule: `Commands.HotkeyProblem` (item 9), `SwitchCaption.Describe` and `Span`, and `Contrast`.

Done differently from the prototype, or left for later:

- One mode, Recording Mode. The card has room for the scene picker; nothing that does not work is shown. The prototype's "Scenes" page is the Recording Mode page.
- The prototype's link-consent choices, "Confirm changes on screen" and "Show status on the tray icon" are later phases and are not shown.
- Layouts (List, Compact, Tiles), ordering by use, Taskbar & Tray, About and Welcome are not in the prototype; they are kept because 0.3.0 has them.
- Buttons and fields have a boundary in the control colour (3:1), where the prototype's buttons use the fainter line colour.
- The toggle's knob does not slide; it changes side.
- Keyboard focus after a move, and the drop line, are checked on CI. Dragging itself is not.
- The tray menu, the tray notification and the installer are unchanged and still use Windows' default look (Phase 3 and Phase 4).
- Still message boxes, because they block a decision or there is no window to show them in: Poise cannot start; Poise has to close after an unexpected failure; quitting while some changes could not be restored.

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
