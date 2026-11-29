# Phase 2 capability inventory

Everything the 0.3.0 user interface exposes, written down from `MainPanel.cs`, `SettingsWindow.cs`, `KeyboardLock.cs` and the tray code in `App.cs` at `077df83`, before any of it was replaced. Each line is ticked when the 0.4.0 shell offers the same thing, with where it is now. Lines marked **moved**, **renamed** or **changed** are intentional differences.

## Flyout: home view

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| F1 | Open from the tray icon (click), from the "Open dropdown" shortcut, from `--command show`, from the tray notification | |
| F2 | Close with the × button, Esc, a click away, or a second click on the tray icon | |
| F3 | Stays open under a dialog it opened itself | |
| F4 | Opens at the bottom right of the pointer's monitor, sized for that monitor | |
| F5 | Notice line: newest message, goes away by itself, click to dismiss | |
| F6 | Recording Mode card: Start / Stop | |
| F7 | Recording Mode card: countdown, "Click Start again to cancel" | |
| F8 | Recording Mode card: caption ("N things, one click", "N min left", "On until you stop it") | |
| F9 | Recording Mode card: › opens Settings on Recording Mode | |
| F10 | Count of switches on and off | |
| F11 | One row per switch: icon, name, state caption, toggle, options button | |
| F12 | Row caption states: On, Off in N min, Needs restoration, the reason a switch is unavailable | |
| F13 | An unavailable switch: toggle disabled, reason as caption, reason on the keyboard-reachable options button (tooltip and help text) | |
| F14 | Order of rows: custom order, or by use when "Order by what you reach for" is on | |
| F15 | Shelves: Shown / Under Show all / Hidden, and the "Show all switches" / "Show less" button | |
| F16 | Shelf of a row changed from its right-click menu | |
| F17 | Layouts: List, Compact, Tiles | |
| F18 | Footer: Restore (everything) | |
| F19 | Footer: Settings… | |
| F20 | Footer: Quit | |
| F21 | Rows for Tray Icons, Night light, Adaptive Color, Do Not Disturb, Headphones (never available; reason shown; options page links to Windows Settings) | |
| F22 | Row for Screen Saver (never available as a switch; options page has "Start screen saver") | |

## Flyout: a switch's options (detail view)

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| D1 | Back button ("‹ Poise") and Esc return to the home view | |
| D2 | Icon, name, description, toggle, state caption | |
| D3 | A change Poise could not restore: the problem, "Try again", "Forget this change" with a confirmation | |
| D4 | An unavailable switch: its reason in full | |
| D5 | "Open Windows Settings" for tray icons, night light, adaptive colour, Do Not Disturb, headphones, microphone and alert sounds when unavailable | |
| D6 | Screen Saver: "Start screen saver" | |
| D7 | Backdrop: look (Color, Gradient, Mesh, Picture, Wallpaper) | |
| D8 | Backdrop: 14 colour swatches | |
| D9 | Backdrop: first and second colour typed as text, "Set", with "Enter colors such as #5145AC." | |
| D10 | Backdrop: "Choose picture…" | |
| D11 | Backdrop: Direction slider, Picture blur slider | |
| D12 | Backdrop: a note when the chosen picture cannot be shown | |
| D13 | Backdrop changes apply to a backdrop that is on | |
| D14 | Spotlight: shape (Circle, Square, Rectangle, Band), Size slider, Dim slider | |
| D15 | Timer presets: No end, 5m, 15m, 30m, 1h, 2h, 4h (sets the usual duration and the current change's end) | |
| D16 | "Until midnight", "Tomorrow morning", a custom time of day (apply to the current change, or once to the next turn-on) | |
| D17 | Extend the current change: +15m, +60m, +240m | |
| D18 | Keep Awake only: "Timer" (2 h), "Until" (tomorrow 09:00), "No end" buttons and a large clock showing the usual duration | |
| D19 | "In Recording Mode" checkbox | |

## Settings

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| S1 | Opens inside the work area; Esc closes; navigation: General, Shortcuts, Switches, Taskbar & Tray, Recording Mode, About | |
| S2 | Welcome page on first run, "Get started" | |
| S3 | General: Appearance (System, Light, Dark) | |
| S4 | General: "The dropdown" layout (List, Compact, Tiles) | |
| S5 | General: "Order by what you reach for" | |
| S6 | General: "Open Poise at login", with a note when login opens a different copy, and a message when Windows refuses the change | |
| S7 | General: tip that the tray icon shows Recording Mode status | |
| S8 | General: list of changes waiting to be restored: name, owner, end time, "needs attention", the error text | |
| S9 | General: per pending change "Options" (known switches), "Try again", "Forget" with confirmation; works for entries that are not switches | |
| S10 | General: "Restore Everything" with the outcome shown | |
| S11 | General: "Start Learning Again" (clears use counts) | |
| S12 | Shortcuts: one per action (Recording Mode, open the flyout, every switch); press the keys; Backspace or Delete clears | |
| S13 | Shortcuts: "Save shortcuts" validates, saves, registers and reports conflicts | |
| S14 | Shortcuts: global shortcuts are suspended while one is being entered | |
| S15 | Shortcuts: automation commands and link limits text | |
| S16 | Switches: shelf per switch (Shown, Under Show all, Hidden) | |
| S17 | Switches: move up / down | |
| S18 | Switches: reorder by dragging one row onto another | |
| S19 | Taskbar & Tray: explanation, "Open taskbar settings", "Hide Taskbar options" | |
| S20 | Recording Mode: which switches it turns on (all 16 listed, unavailable ones marked) | |
| S21 | Recording Mode: "Count down 3 · 2 · 1" | |
| S22 | Recording Mode: time limit in minutes (0 to 10080), "Set time limit" | |
| S23 | Recording Mode: "Start / Stop", "Fifteen more minutes" | |
| S24 | Recording Mode: resolution for the primary monitor, locked while Recording Mode is on or its display change is pending | |
| S25 | Recording Mode: apps to keep, typed one process name per line, "Save kept apps" | |
| S26 | Recording Mode: explanations (what it does, no automatic start, resolution note) | |
| S27 | About: version, description, privacy text, log location | |
| S28 | About: "Copy diagnostic report" with a note about what it contains | |
| S29 | About: "Open data folder" | |

## Outside the two windows

| # | 0.3.0 | In 0.4.0 |
|---|---|---|
| O1 | Tray menu: Open Poise, Recording Mode, Restore Everything, Settings…, Quit | |
| O2 | Tray icon: Alt-click toggles Recording Mode; tooltip shows status | |
| O3 | Tray notification for a problem raised while the flyout is closed | |
| O4 | Keyboard-lock window: "Keyboard locked", "Press Esc five times to unlock", "Unlock now" | |
| O5 | Quit asks before leaving changes that could not be restored | |
| O6 | The dialog when Poise has to close after an unexpected failure, and when it cannot start | |
| O7 | Theme follows Windows when Appearance is System | |
| O8 | Global shortcuts, command line, `poise://` links, pipe commands | |

## Smoke-walk hooks

| Hook in 0.3.0 | In 0.4.0 |
|---|---|
| `Panel.Row`, `RowCount`, `ToggleAll`, `NoticeText`, `PlacementProblem`, `PictureProblem`, `HidesWhenDeactivated`, `Modal`, `ShowDetail`, `ShowHome`, `ShowAtTray`, `Capture` | |
| `Settings.HasButton`, `PlacementProblem`, `ShowPage`, `Capture` | |
| `app.LastToast`, `ForegroundHooks` | |
