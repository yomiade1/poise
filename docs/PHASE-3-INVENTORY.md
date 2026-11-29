# Phase 3 capability inventory

Everything Recording Mode can do in 0.4.0, and the other parts of 0.4.0 that phase 3 replaces (the tray menu, the tray notification, the keyboard-lock window, the list of changes waiting to be restored, kept apps), written down from the source at `981edf1` before any of it was changed. It continues `docs/PHASE-2-INVENTORY.md`, whose 78 lines still apply to everything not listed here. Each line is ticked when 0.5.0 offers the same thing, with where it is now. Lines marked **renamed**, **moved** or **changed** are intentional differences.

**Result, 0.5.0:** all 49 lines are ticked. One thing from the phase 2 inventory was removed on the owner's decision (decision 8, 2026-11-29): the **Tiles** layout (F17, S4 there). List and Compact remain; settings that chose Tiles load as List with everything else unchanged (fixture and checks). Nothing else was dropped. Two behaviours changed on purpose and are worth a look: `recording-stop` no longer stops a scene that is not Record (R24), and Alt-click starts the scene picked in the flyout rather than always Record (R20).

## Recording Mode: settings and data

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R1 | Which switches it turns on (`Recording` in `preferences.json`; default desktop icons, backdrop, keep awake, alert sounds). Identifiers of things that are not switches stay in the file and are skipped. | ✔ The Record scene's switches: Settings › Scenes › Record. Still saved in `Recording`. The other scenes have their own lists. |
| R2 | Count down 3, 2, 1 before starting (`Countdown`, default on). Applies when started from the flyout, Settings, the tray icon or the shortcut; the command line and links start at once. | ✔ "Count down before starting", per scene; Record's is still `Countdown`. **Changed:** the countdown is also shown on screen when the flyout is closed. The command line and links still start at once. |
| R3 | Time limit in minutes, 0 to 10080 (`RecordingMinutes`); typed, saved as typed, explained when it is not a number. | ✔ "Stop automatically after", per scene; Record's is still `RecordingMinutes`. |
| R4 | Display resolution for the primary monitor while on (`RecordingResolution`, default "As it is"); only modes the display offers; locked while Recording Mode is on or its display change is pending. | ✔ "Display resolution while on", per scene; Record's is still `RecordingResolution`. Locked while any scene is running or a display change is pending. |
| R5 | A shortcut (`Hotkeys["recording"]`, default Ctrl+Alt+R) that starts and stops it, and cancels the countdown. | ✔ Unchanged for Record (`Hotkeys["recording"]`, default Ctrl+Alt+R). Every scene can have one; another scene's shortcut while one runs is refused with a message. |
| R6 | Apps Hide Other Apps keeps visible, on the Recording Mode page. | ✔ On the Scenes page, with the note that the list is the same for every scene. **Changed:** shown by app name with icon (T8). |

## Recording Mode: flyout

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R7 | A card with one button: Start, Cancel (while counting down), Stop. Title "Recording Mode", "Starting in 3…", "Recording Mode is on". | ✔ One button on the scene card: Start, Cancel, "Stop · 12:40". **Renamed:** "Record scene", "Starting in 3…", "Record scene is on". **Added:** the scene picker above it; held while a scene runs or counts down. |
| R8 | The card's sentence: what it turns on, and the resolution it sets; "Nothing is included yet…" when empty; while on, "Stop to put everything back as it was" and the time left. | ✔ Same sentence, for the picked scene; same "Stop to put everything back as it was" and time left. |
| R9 | › on the card opens Settings on the Recording Mode page. | ✔ › opens Settings › Scenes on the scene shown ("Record scene options"). |
| R10 | Header chip says "Recording Mode" while it is on and holds nothing; Restore is enabled while it is on. | ✔ **Renamed:** the chip says "Record scene" (the running scene's name). |
| R11 | A switch it turned on says "On · Recording Mode". | ✔ **Renamed:** "On · Record scene" (the owning scene's name). |
| R12 | Each switch's options page: "Turn on with Recording Mode". | ✔ **Changed:** "Include in scenes", one check box per scene; Record's is the old check box. |
| R13 | The message line counts down ("Get ready… 3 · Choose Cancel to stop") and says "Recording Mode cancelled. Nothing was changed." | ✔ **Renamed:** "Record scene starts in 3 · Choose Cancel to stop" and "Record scene cancelled. Nothing was changed." |

## Recording Mode: Settings

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R14 | "Start Recording Mode" / "Stop Recording Mode" / "Cancel the countdown" button. | ✔ "Start the Record scene" / "Stop the Record scene" / "Cancel the countdown", for the scene being edited. |
| R15 | "Fifteen more minutes", enabled while it is on. | ✔ Unchanged, for whichever scene is running. |
| R16 | Explanations: what it does, that it never starts by itself, the resolution note. | ✔ Same explanations on the Scenes page, worded for scenes, plus "One scene runs at a time". |
| R17 | General › Waiting to be restored names the owner ("Recording Mode" or "Turned on by you"). | ✔ **Renamed:** "Record scene" or "Turned on by you"; **added:** when it was changed (T6). |
| R18 | Shortcuts: "Start or stop Recording Mode"; a shortcut already taken by it is refused by name. | ✔ **Renamed:** "Start or stop the Record scene"; one row per scene; refused by that name. |
| R19 | Welcome and General mention Alt-click and the tray tooltip. | ✔ Reworded for scenes: Alt-click starts or stops the picked scene; the tooltip says which scene is on. |

## Recording Mode: tray, command line, links

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R20 | Alt-click on the tray icon starts or stops it (with the countdown). | ✔ **Changed:** Alt-click starts or stops the scene picked in the flyout (Record unless another was picked). |
| R21 | Tray tooltip: "● Recording Mode", minutes left, or the number of changes. | ✔ **Changed wording:** "Poise · Record scene is on, 12:40" (or "4:59 left"), changes needing restoring, "Microphone muted", or the number of changes. |
| R22 | Tray menu item "Recording Mode" starts or stops it. | ✔ **Renamed:** "Start Record scene" / "Stop Record scene" with the time at the right. |
| R23 | `--command recording-start [--minutes N]`: immediate, no countdown; N replaces the time limit for this run. | ✔ Unchanged; it is the Record scene. Refused while another scene runs, like any second scene. |
| R24 | `--command recording-stop`. | ✔ Unchanged when Record or nothing is running. **Changed:** while a different scene runs it reports an error naming that scene instead of stopping it (use `scene-stop`). |
| R25 | `--command recording-status` is accepted and answers like `status`. | ✔ Unchanged. |
| R26 | Every reply carries `recording` (true or false) and `end`. | ✔ `recording` and `end` are about the Record scene, as before. **Added:** `scene`, `sceneName`, `sceneEnd`. |
| R27 | Links: `poise://recording-start`, `?minutes=N`, `poise://recording-stop`. A link's stop leaves a muted microphone and a locked keyboard as they are, turns their records into the user's own, and says so. | ✔ Unchanged, and the same guard applies to `poise://scene-stop` (core checks and the smoke walk on the real keyboard lock). |
| R28 | The diagnostic report says whether it is on. | ✔ `recording` (Record is on) and **added** `scene`. |

## Recording Mode: behaviour

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| R29 | Starting it while it is on changes nothing. | ✔ Core check "starting the scene that is already running changes nothing". |
| R30 | It owns what it turned on (`Owner: "recording"`); a setting that was already on is left alone and not owned. | ✔ Unchanged for Record (`Owner: "recording"`); other scenes own as `scene:` and their identifier. |
| R31 | A switch the user then sets themselves leaves Recording Mode's hands and survives its stop. | ✔ Unchanged; existing checks pass unmodified, and a new one for a scene other than Record. |
| R32 | Stop restores in reverse order; what cannot be restored stays pending with its error. | ✔ Unchanged. |
| R33 | A time limit ends it and restores (checked once a second); more time can be added while it runs. | ✔ Unchanged, per scene. |
| R34 | Failures on start are reported per switch by name; notes (windows left out) are passed on. | ✔ Unchanged. |
| R35 | A session interrupted by a crash or power loss is restored at the next start; `Recording: true` with nothing pending still counts as something to recover (sign-in entry). | ✔ Unchanged; checked with a journal written by 0.4.0's own code. |
| R36 | Changes left behind by an interrupted or failed stop block the next start until they are restored or forgotten. | ✔ Unchanged; the message now names the scene the changes came from. |
| R37 | Quit, sign-out and an unexpected failure cancel a countdown and restore everything. | ✔ Unchanged; the on-screen countdown goes away with it. |
| R38 | Importing settings from the previous product is refused while its journal says Recording. | ✔ Unchanged. |
| R39 | Two microphones: Recording Mode joins a manual mute without taking it over; its own two devices are unmuted together (decision 6). | ✔ Unchanged; existing checks pass unmodified. |

## Other 0.4.0 parts this phase replaces

| # | 0.4.0 | In 0.5.0 |
|---|---|---|
| T1 | Tray menu (Windows' default look): Open Poise, Recording Mode, Restore Everything, Settings…, Quit. Opened by right-click or the keyboard. | ✔ **Changed look, renamed items:** a themed menu: Open Poise, Start/Stop the scene (with the time), Restore everything (with the count), Settings, Quit Poise. Right-click or the keyboard, as before; arrow keys, Enter and Esc inside it. |
| T2 | Tray icon: left click opens or closes the flyout; the application icon, never changing. | ✔ Left click unchanged. **Changed:** the icon is Poise's own mark, drawn per state (T-new). |
| T3 | A problem raised while the flyout is closed is shown as a notification from the tray icon; clicking it opens the flyout; `app.LastToast` for the smoke walk. The same text is not repeated within ten minutes, and no two within five seconds. | ✔ **Changed:** shown on screen as a card instead of a Windows notification; the same limits on repeating; `app.LastToast` unchanged. Its button opens the flyout (a failed restore: Details opens Settings › General). |
| T4 | The problem is still in the flyout's message line when it is next opened. | ✔ Unchanged. |
| T5 | Keyboard-lock window: "Keyboard locked", "Press Esc five times to unlock, or use the mouse", "Unlock now"; closing the window unlocks. | ✔ **Changed:** "Press Esc 5 times to unlock" with five progress dots; the button is "Unlock with mouse"; it no longer takes focus. Closing the window still unlocks. |
| T6 | General › Waiting to be restored: every pending change with name, owner, end time, error; Try again, Forget (with confirmation), Options; Restore everything. Works for entries that are not switches. | ✔ Same place and the same three buttons with the same accessible names. **Added:** when it was changed, "Restore now" for a change that is not failing, and "Windows Settings" where a page exists. |
| T7 | Attention card at the top of the flyout and on the options page: Retry, Forget change. | ✔ Unchanged. |
| T8 | Kept apps: chips with a remove button; add from a list of running apps (process names) or by typing a process name; `.exe` is dropped; duplicates refused. | ✔ **Changed:** chips and the picker show the app's own name and icon; the process name is still what is stored and is in the chip's tooltip; typing a process name, `.exe` and duplicates as before. |
| T9 | Backdrop and spotlight cover every display. | ✔ Still the default ("All displays"). **Added:** primary, the pointer's display, or a chosen one. |
| T10 | A switch that cannot be read shows what Windows said as its caption. | ✔ **Changed:** a sentence; what Windows said is under Details on the options page and in the log. |

## Smoke-walk hooks

| Hook in 0.4.0 | In 0.5.0 |
|---|---|
| `Flyout.RecordCard`, `Row`, `RowCount`, `Status`, `RestoreLabel`, `PressToggle`, `HasButton`, `ShelfMenu`, `Shortcut`, `NoticeText`, `PictureProblem`, `PlacementProblem`, `HidesWhenDeactivated`, `Modal`, `Arrive`, `Leave`, `ContentOpacity`, `Capture`, `CaptureAll` | ✔ All unchanged. `RecordCard` now reads the scene card. Added: `SceneTabs`, `PickedScene`, `CanPickScene`, `PickScene`, `SceneRows`, `SceneOverflow`, `SceneBoxes`, `PressSceneBox`, `DisplayChoices`, `DisplayChoice`, `ChooseDisplay`, `DisplayCombo`, `ReasonDetail`, `KnobOf`. |
| `Settings.View`, `HasButton`, `ShowPage`, `PlacementProblem`, `PressKey`, `FocusMove`, `FocusedMove`, `ShowDrop`, `DropInto`, `DropMark`, `RowMiddle`, `EndDrop`, `Narrow`, `PageArea`, `ResolutionCombo`, `Capture`, `CaptureAll` | ✔ All unchanged. `ShowPage("Recording Mode")` still works and opens Scenes on Record. |
| `app.LastToast`, `ForegroundHooks`, `ThemeOverride`, `HotkeyProblems` | ✔ All unchanged. Added: `Hud` (`Confirmation`, `CountdownCard`, `ProblemCard`, `ProblemWaits`, `LastAnnounced`, `PressProblem`, `PressCancel`), `LastConfirmation`, `TrayMenu`, `TrayAsk`, `TrayText`, `TrayIconShown`, `CountingScene`. |
