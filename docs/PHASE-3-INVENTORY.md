# Phase 3 capability inventory

Everything Recording Mode can do in 0.4.0, and the other parts of 0.4.0 that phase 3 replaces (the tray menu, the tray notification, the keyboard-lock window, the list of changes waiting to be restored, kept apps), written down from the source at `981edf1` before any of it was changed. It continues `docs/PHASE-2-INVENTORY.md`, whose 78 lines still apply to everything not listed here. Each line is ticked when 0.5.0 offers the same thing, with where it is now. Lines marked **renamed**, **moved** or **changed** are intentional differences.

**Result, 0.5.0:** see the end of this file.

## Recording Mode: settings and data

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R1 | Which switches it turns on (`Recording` in `preferences.json`; default desktop icons, backdrop, keep awake, alert sounds). Identifiers of things that are not switches stay in the file and are skipped. | |
| R2 | Count down 3, 2, 1 before starting (`Countdown`, default on). Applies when started from the flyout, Settings, the tray icon or the shortcut; the command line and links start at once. | |
| R3 | Time limit in minutes, 0 to 10080 (`RecordingMinutes`); typed, saved as typed, explained when it is not a number. | |
| R4 | Display resolution for the primary monitor while on (`RecordingResolution`, default "As it is"); only modes the display offers; locked while Recording Mode is on or its display change is pending. | |
| R5 | A shortcut (`Hotkeys["recording"]`, default Ctrl+Alt+R) that starts and stops it, and cancels the countdown. | |
| R6 | Apps Hide Other Apps keeps visible, on the Recording Mode page. | |

## Recording Mode: flyout

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R7 | A card with one button: Start, Cancel (while counting down), Stop. Title "Recording Mode", "Starting in 3…", "Recording Mode is on". | |
| R8 | The card's sentence: what it turns on, and the resolution it sets; "Nothing is included yet…" when empty; while on, "Stop to put everything back as it was" and the time left. | |
| R9 | › on the card opens Settings on the Recording Mode page. | |
| R10 | Header chip says "Recording Mode" while it is on and holds nothing; Restore is enabled while it is on. | |
| R11 | A switch it turned on says "On · Recording Mode". | |
| R12 | Each switch's options page: "Turn on with Recording Mode". | |
| R13 | The message line counts down ("Get ready… 3 · Choose Cancel to stop") and says "Recording Mode cancelled. Nothing was changed." | |

## Recording Mode: Settings

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R14 | "Start Recording Mode" / "Stop Recording Mode" / "Cancel the countdown" button. | |
| R15 | "Fifteen more minutes", enabled while it is on. | |
| R16 | Explanations: what it does, that it never starts by itself, the resolution note. | |
| R17 | General › Waiting to be restored names the owner ("Recording Mode" or "Turned on by you"). | |
| R18 | Shortcuts: "Start or stop Recording Mode"; a shortcut already taken by it is refused by name. | |
| R19 | Welcome and General mention Alt-click and the tray tooltip. | |

## Recording Mode: tray, command line, links

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R20 | Alt-click on the tray icon starts or stops it (with the countdown). | |
| R21 | Tray tooltip: "● Recording Mode", minutes left, or the number of changes. | |
| R22 | Tray menu item "Recording Mode" starts or stops it. | |
| R23 | `--command recording-start [--minutes N]`: immediate, no countdown; N replaces the time limit for this run. | |
| R24 | `--command recording-stop`. | |
| R25 | `--command recording-status` is accepted and answers like `status`. | |
| R26 | Every reply carries `recording` (true or false) and `end`. | |
| R27 | Links: `poise://recording-start`, `?minutes=N`, `poise://recording-stop`. A link's stop leaves a muted microphone and a locked keyboard as they are, turns their records into the user's own, and says so. | |
| R28 | The diagnostic report says whether it is on. | |

## Recording Mode: behaviour

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R29 | Starting it while it is on changes nothing. | |
| R30 | It owns what it turned on (`Owner: "recording"`); a setting that was already on is left alone and not owned. | |
| R31 | A switch the user then sets themselves leaves Recording Mode's hands and survives its stop. | |
| R32 | Stop restores in reverse order; what cannot be restored stays pending with its error. | |
| R33 | A time limit ends it and restores (checked once a second); more time can be added while it runs. | |
| R34 | Failures on start are reported per switch by name; notes (windows left out) are passed on. | |
| R35 | A session interrupted by a crash or power loss is restored at the next start; `Recording: true` with nothing pending still counts as something to recover (sign-in entry). | |
| R36 | Changes left behind by an interrupted or failed stop block the next start until they are restored or forgotten. | |
| R37 | Quit, sign-out and an unexpected failure cancel a countdown and restore everything. | |
| R38 | Importing settings from the previous product is refused while its journal says Recording. | |
| R39 | Two microphones: Recording Mode joins a manual mute without taking it over; its own two devices are unmuted together (decision 6). | |

## Other 0.4.0 parts this phase replaces

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| T1 | Tray menu (Windows' default look): Open Poise, Recording Mode, Restore Everything, Settings…, Quit. Opened by right-click or the keyboard. | |
| T2 | Tray icon: left click opens or closes the flyout; the application icon, never changing. | |
| T3 | A problem raised while the flyout is closed is shown as a notification from the tray icon; clicking it opens the flyout; `app.LastToast` for the smoke walk. The same text is not repeated within ten minutes, and no two within five seconds. | |
| T4 | The problem is still in the flyout's message line when it is next opened. | |
| T5 | Keyboard-lock window: "Keyboard locked", "Press Esc five times to unlock, or use the mouse", "Unlock now"; closing the window unlocks. | |
| T6 | General › Waiting to be restored: every pending change with name, owner, end time, error; Try again, Forget (with confirmation), Options; Restore everything. Works for entries that are not switches. | |
| T7 | Attention card at the top of the flyout and on the options page: Retry, Forget change. | |
| T8 | Kept apps: chips with a remove button; add from a list of running apps (process names) or by typing a process name; `.exe` is dropped; duplicates refused. | |
| T9 | Backdrop and spotlight cover every display. | |
| T10 | A switch that cannot be read shows what Windows said as its caption. | |

## Smoke-walk hooks

| Hook in 0.4.0 | In 0.5.0 |
|---|---|
| `Flyout.RecordCard`, `Row`, `RowCount`, `Status`, `RestoreLabel`, `PressToggle`, `HasButton`, `ShelfMenu`, `Shortcut`, `NoticeText`, `PictureProblem`, `PlacementProblem`, `HidesWhenDeactivated`, `Modal`, `Arrive`, `Leave`, `ContentOpacity`, `Capture`, `CaptureAll` | |
| `Settings.View`, `HasButton`, `ShowPage`, `PlacementProblem`, `PressKey`, `FocusMove`, `FocusedMove`, `ShowDrop`, `DropInto`, `DropMark`, `RowMiddle`, `EndDrop`, `Narrow`, `PageArea`, `ResolutionCombo`, `Capture`, `CaptureAll` | |
| `app.LastToast`, `ForegroundHooks`, `ThemeOverride`, `HotkeyProblems` | |
