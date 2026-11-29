# Phase 2 capability inventory

Everything the 0.3.0 user interface exposes, written down from `MainPanel.cs`, `SettingsWindow.cs`, `KeyboardLock.cs` and the tray code in `App.cs` at `077df83`, before any of it was replaced. Each line is ticked when the 0.4.0 shell offers the same thing, with where it is now. Lines marked **moved**, **renamed**, **changed** or **removed as a duplicate** are intentional differences.

**Result, 0.4.0:** all 78 lines are ticked. Nothing was dropped. One control was removed as a duplicate of another (D18).

## Flyout: home view

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| F1 | Open from the tray icon (click), from the "Open dropdown" shortcut, from `--command show`, from the tray notification | ✔ Unchanged routes. The shortcut is now called "Open the flyout". |
| F2 | Close with the × button, Esc, a click away, or a second click on the tray icon | ✔ Esc, a click away, the tray icon. **Changed:** there is no × button (the prototype has none). A second click on the tray icon now really closes it: before, the click reopened what the loss of focus had just closed. |
| F3 | Stays open under a dialog it opened itself | ✔ `Flyout.Modal`, `HidesWhenDeactivated` (the picture dialog). The Forget confirmation is no longer a dialog. |
| F4 | Opens at the bottom right of the pointer's monitor, sized for that monitor | ✔ Same `Placement.Flyout` sequence; the flyout is 400 units wide (was 430). |
| F5 | Notice line: newest message, goes away by itself, click to dismiss | ✔ **Moved** to the footer, as a live region. Dismissed with its own × button, which the keyboard reaches (was: click the text). |
| F6 | Recording Mode card: Start / Stop | ✔ One primary button on the Recording Mode card: Start / Stop. |
| F7 | Recording Mode card: countdown, "Click Start again to cancel" | ✔ The card says "Starting in 3…" and the button says Cancel; the message line still counts. |
| F8 | Recording Mode card: caption ("N things, one click", "N min left", "On until you stop it") | ✔ **Changed wording:** a sentence naming what it turns on; while on, "Stop to put everything back as it was" and the time left. |
| F9 | Recording Mode card: › opens Settings on Recording Mode | ✔ The › button on the card ("Recording Mode options"). |
| F10 | Count of switches on and off | ✔ **Changed:** the header chip ("All clear", "3 active") and Restore's count show how many things Poise is holding, instead of on/off totals. |
| F11 | One row per switch: icon, name, state caption, toggle, options button | ✔ Same parts, in groups: Screen, Pointer and keyboard, Sound, Power. |
| F12 | Row caption states: On, Off in N min, Needs restoration, the reason a switch is unavailable | ✔ **Changed wording:** "On", "On · Recording Mode", "On · off in 2 h", "Needs restoring", the reason; when off, what the switch does (not in Compact). |
| F13 | An unavailable switch: toggle disabled, reason as caption, reason on the keyboard-reachable options button (tooltip and help text) | ✔ Same three places, for any switch whose state cannot be read (microphone with no device, for example). |
| F14 | Order of rows: custom order, or by use when "Order by what you reach for" is on | ✔ **Changed:** order applies within each group; groups are in a fixed order. |
| F15 | Shelves: Shown / Under Show all / Hidden, and the "Show all switches" / "Show less" button | ✔ **Renamed** on screen: Always shown / Under More switches / Hidden, and "More switches" / "Fewer switches". The stored names are unchanged. |
| F16 | Shelf of a row changed from its right-click menu | ✔ Same right-click menu, themed, with the current place ticked. Also on each options page as radio buttons, which the keyboard reaches. |
| F17 | Layouts: List, Compact, Tiles | ✔ All three. |
| F18 | Footer: Restore (everything) | ✔ "Restore" / "Restore 3"; disabled when there is nothing to restore. |
| F19 | Footer: Settings… | ✔ **Moved** to the header (gear button, "Open settings"). |
| F20 | Footer: Quit | ✔ **Moved** out of the flyout: Settings › General › Quit Poise, and the tray menu. |
| F21 | Rows for Tray Icons, Night light, Adaptive Color, Do Not Disturb, Headphones (never available; reason shown; options page links to Windows Settings) | ✔ **Moved**: no longer switches. A "Managed by Windows" row of shortcuts opens the Windows Settings page for each; the reason is the shortcut's tooltip and help text. Their options pages still exist (reason, Open Windows Settings) and are reached from a shortcut assigned in an earlier version or from the command line. |
| F22 | Row for Screen Saver (never available as a switch; options page has "Start screen saver") | ✔ **Changed:** an action row under Power with a Start button, and "Start screen saver" on its options page. It can also be given a shortcut, which now starts it. |

## Flyout: a switch's options (detail view)

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| D1 | Back button ("‹ Poise") and Esc return to the home view | ✔ "‹ All switches" and Esc. Focus returns to the row's options button. |
| D2 | Icon, name, description, toggle, state caption | ✔ |
| D3 | A change Poise could not restore: the problem, "Try again", "Forget this change" with a confirmation | ✔ The confirmation is in the card ("Forget it" / "Keep it"), not a message box. The same card is also at the top of the home view, with Retry and Forget. |
| D4 | An unavailable switch: its reason in full | ✔ |
| D5 | "Open Windows Settings" for tray icons, night light, adaptive colour, Do Not Disturb, headphones, microphone and alert sounds when unavailable | ✔ Same pages. Night light now opens `ms-settings:nightlight`. |
| D6 | Screen Saver: "Start screen saver" | ✔ |
| D7 | Backdrop: look (Color, Gradient, Mesh, Picture, Wallpaper) | ✔ A segmented control. |
| D8 | Backdrop: 14 colour swatches | ✔ The same 14, named for screen readers, with the chosen one marked. |
| D9 | Backdrop: first and second colour typed as text, "Set", with "Enter colors such as #5145AC." | ✔ **Changed:** no Set button. The two boxes are saved as soon as both are colours; until then the same message is shown under them. |
| D10 | Backdrop: "Choose picture…" | ✔ The chosen file's name is shown beside it. |
| D11 | Backdrop: Direction slider, Picture blur slider | ✔ |
| D12 | Backdrop: a note when the chosen picture cannot be shown | ✔ `Flyout.PictureProblem`. |
| D13 | Backdrop changes apply to a backdrop that is on | ✔ |
| D14 | Spotlight: shape (Circle, Square, Rectangle, Band), Size slider, Dim slider | ✔ |
| D15 | Timer presets: No end, 5m, 15m, 30m, 1h, 2h, 4h (sets the usual duration and the current change's end) | ✔ A segmented control: No end, 5 min, 15 min, 30 min, 1 h, 2 h, 4 h. |
| D16 | "Until midnight", "Tomorrow morning", a custom time of day (apply to the current change, or once to the next turn-on) | ✔ In the same card: a time box with Set, Midnight, Tomorrow 9:00. Through `app.Until`, as before. |
| D17 | Extend the current change: +15m, +60m, +240m | ✔ +15 min, +1 h, +4 h, shown while the change has an end. |
| D18 | Keep Awake only: "Timer" (2 h), "Until" (tomorrow 09:00), "No end" buttons and a large clock showing the usual duration | ✔ **Removed as a duplicate:** Keep Awake uses the same single timer card as every switch. "Timer" is the 2 h preset, "Until" is Tomorrow 9:00, "No end" is the No end preset; the hint line says the duration the clock showed. |
| D19 | "In Recording Mode" checkbox | ✔ "Turn on with Recording Mode". |

## Settings

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| S1 | Opens inside the work area; Esc closes; navigation: General, Shortcuts, Switches, Taskbar & Tray, Recording Mode, About | ✔ Navigation is a list with a selected state. **Added** a "Links and automation" page. Reflows down to 480 wide. |
| S2 | Welcome page on first run, "Get started" | ✔ |
| S3 | General: Appearance (System, Light, Dark) | ✔ A segmented control. High contrast overrides it. |
| S4 | General: "The dropdown" layout (List, Compact, Tiles) | ✔ **Renamed** "Flyout layout". |
| S5 | General: "Order by what you reach for" | ✔ **Renamed** "Order by what you use most". |
| S6 | General: "Open Poise at login", with a note when login opens a different copy, and a message when Windows refuses the change | ✔ **Renamed** "Start with Windows". The refusal is shown in the message line instead of a message box. |
| S7 | General: tip that the tray icon shows Recording Mode status | ✔ In the hint under Start with Windows. |
| S8 | General: list of changes waiting to be restored: name, owner, end time, "needs attention", the error text | ✔ "Waiting to be restored". |
| S9 | General: per pending change "Options" (known switches), "Try again", "Forget" with confirmation; works for entries that are not switches | ✔ Same three buttons and the same accessible names; the confirmation is in the row. |
| S10 | General: "Restore Everything" with the outcome shown | ✔ "Restore everything"; the outcome is in the message line instead of a message box. |
| S11 | General: "Start Learning Again" (clears use counts) | ✔ **Renamed** "Reset usage order", with a sentence saying what it does. |
| S12 | Shortcuts: one per action (Recording Mode, open the flyout, every switch); press the keys; Backspace or Delete clears | ✔ Recording Mode, the flyout, every switch and the screen saver. A Windows-managed item is listed only if it already has a shortcut, so it can be cleared. Backspace clears, and so does a Clear button. |
| S13 | Shortcuts: "Save shortcuts" validates, saves, registers and reports conflicts | ✔ **Changed:** no Save button. A shortcut is saved when it is pressed; a refusal or a conflict is shown on its row. |
| S14 | Shortcuts: global shortcuts are suspended while one is being entered | ✔ |
| S15 | Shortcuts: automation commands and link limits text | ✔ **Moved** to "Links and automation". |
| S16 | Switches: shelf per switch (Shown, Under Show all, Hidden) | ✔ **Renamed** choices: Always shown / Under More switches / Hidden. |
| S17 | Switches: move up / down | ✔ Within the switch's group; keyboard focus stays on the button. |
| S18 | Switches: reorder by dragging one row onto another | ✔ **Changed:** dragged by a handle, after a threshold, with a line showing where it will land; Esc cancels. |
| S19 | Taskbar & Tray: explanation, "Open taskbar settings", "Hide Taskbar options" | ✔ |
| S20 | Recording Mode: which switches it turns on (all 16 listed, unavailable ones marked) | ✔ **Changed:** the ten switches are listed (unavailable ones with their reason). The five Windows-managed items and the screen saver are not; if an older settings file includes them they stay in the file and are skipped as before. |
| S21 | Recording Mode: "Count down 3 · 2 · 1" | ✔ "Count down before starting". |
| S22 | Recording Mode: time limit in minutes (0 to 10080), "Set time limit" | ✔ Saved as it is typed; anything else shows the same message under the box. |
| S23 | Recording Mode: "Start / Stop", "Fifteen more minutes" | ✔ "Start Recording Mode" / "Stop Recording Mode", "Fifteen more minutes" (enabled while it is on). |
| S24 | Recording Mode: resolution for the primary monitor, locked while Recording Mode is on or its display change is pending | ✔ The reason it is locked is under the box. |
| S25 | Recording Mode: apps to keep, typed one process name per line, "Save kept apps" | ✔ **Changed:** chips with a remove button each; add from a list of running apps, or by typing a process name. |
| S26 | Recording Mode: explanations (what it does, no automatic start, resolution note) | ✔ |
| S27 | About: version, description, privacy text, log location | ✔ |
| S28 | About: "Copy diagnostic report" with a note about what it contains | ✔ The note is in the message line and on the page. |
| S29 | About: "Open data folder" | ✔ |

## Outside the two windows

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| O1 | Tray menu: Open Poise, Recording Mode, Restore Everything, Settings…, Quit | ✔ Unchanged (themed tray menu is Phase 3). |
| O2 | Tray icon: Alt-click toggles Recording Mode; tooltip shows status | ✔ Unchanged. |
| O3 | Tray notification for a problem raised while the flyout is closed | ✔ Unchanged (`Toast`, `LastToast`). |
| O4 | Keyboard-lock window: "Keyboard locked", "Press Esc five times to unlock", "Unlock now" | ✔ Same window and wording, on the theme. |
| O5 | Quit asks before leaving changes that could not be restored | ✔ Still a dialog: it is a decision that blocks quitting. |
| O6 | The dialog when Poise has to close after an unexpected failure, and when it cannot start | ✔ Still dialogs. |
| O7 | Theme follows Windows when Appearance is System | ✔ And follows high contrast whenever Windows has it on. |
| O8 | Global shortcuts, command line, `poise://` links, pipe commands | ✔ Unchanged, except that a shortcut must now include Ctrl or Win, or Alt with another modifier. |

## Smoke-walk hooks

| Hook in 0.3.0 | In 0.4.0 |
|---|---|
| `Panel.Row`, `RowCount`, `ToggleAll`, `NoticeText`, `PlacementProblem`, `PictureProblem`, `HidesWhenDeactivated`, `Modal`, `ShowDetail`, `ShowHome`, `ShowAtTray`, `Capture` | ✔ The same members on `app.Flyout` (the property was `Panel`). `Row` reads the row's real controls. A Windows-managed item has no row; `Flyout.Shortcut(id)` gives the same facts about its shortcut. |
| `Settings.HasButton`, `PlacementProblem`, `ShowPage`, `Capture` | ✔ Unchanged names. |
| `app.LastToast`, `ForegroundHooks` | ✔ Unchanged. |
