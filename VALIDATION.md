# Validation

## Poise 0.6.0 verification

Written on Linux 2026-11-29; built, tested and smoke-walked on GitHub Actions `windows-latest` and `windows-11-arm`. Run <https://github.com/yomiade1/poise/actions/runs/46266075931> on `1aaf287`: core-tests, windows, arm64 and provenance all passed. Nobody has yet run 0.6.0 by hand. The runners' limits from 0.5.0 still apply, and neither has a browser opening `poise://` links, Group Policy, or winget.

### Proved on Windows (GitHub Actions, x64 and ARM64)

- Screenshots looked at: the consent card (three themes, waiting and ready), the installer in every stage, Links and automation with and without policy, locked Settings and options pages, and the pseudo-locale and RTL passes of the flyout, options, Settings at 480, the feedback windows and the tray menu.
- Everything the 0.5.0 walk proved, unchanged (its English text expectations are as they were).
- Link consent: a link that would change something changes nothing until allowed; the card in three themes takes no focus, stays on top on the pointer's display, has no default or cancel button and no keyboard focus, and Allow is disabled until the delay has passed (an early Allow is ignored); a second link is refused while one waits; Allow once, Always allow (saved, used, listed, removable), Don't allow, the timeout; a scene named with what it turns on, started without the keyboard lock; the three modes saved; off ignores links silently and the command line still works; a flood is cut off after five; the keyboard reaches the card only through the open-Poise shortcut, landing on Don't allow, and Esc refuses.
- Policy, applied through the same seam as at startup: DisableKeyboardLock (row, command line, coordinator, scene, Scenes page), DisableResolutionChange, DisableAutomation (refused with the reason; `show` still works), DisableLinks, forced LinkMode (no "always allow" offered), LockSettings (banner, every setting disabled on every page and on options pages, in three themes, switches still work), and back to none.
- Installer: every earlier installer assertion; quiet install refuses while Poise runs; `--close-app` asks Poise to quit, Poise restores its change and exits by itself with code 0, the upgrade keeps one backup, Poise is started again; `--no-launch`; uninstall with `--close-app`; user data kept; the window in every stage, install and uninstall, three themes, through the view checks.
- ARM64: the core suite native; the smoke walk as an Arm64 process with 64-bit structure sizes; the installer checks with the ARM64 installer.
- Locale walk: every view of the flyout, Settings (900 and 480 wide, and managed), the feedback windows, the consent card, the keyboard-lock window and the tray menu, pseudo-localized and right to left, with no text outside the string files and nothing cut off; the installer's window the same way.
- Release files: SBOM, `SHA256SUMS.txt` (checked by `sha256sum -c` in the provenance job), `UNSIGNED-NOTICE.txt`, provenance attestation recorded.

### Proved by running the core suite

491 checks (371 unchanged). New: 0.5.0 data, link consent and the gate, policy, string keys and plural rules, pseudo-localization, the update-check rules.

### Reasoned from source only

- The registry policy reader against a real `HKLM\Software\Policies\Poise`; the ADMX template in the Group Policy editor.
- winget manifests (not run through `winget validate`).
- Signing (no certificate).

### Not run, needs a real Windows 11 machine

See `docs/RELEASE-CHECKLIST.md`, which collects this list for all versions in the order to do it.

## Poise 0.5.0 verification

Written on Linux 2026-11-29; built, tested and smoke-walked on GitHub Actions `windows-latest` the same day. Nobody has yet run 0.5.0 by hand on a Windows machine. The hosted runner has one display at 100%, no microphone and no audio output, runs everything elevated, shows no notification area to anyone, and is not in a high-contrast theme. Those facts limit what CI could show below.

### Proved on Windows (GitHub Actions, hosted runner)

- Runs, both jobs green: <https://github.com/yomiade1/poise/actions/runs/46222285742> (`1edcda4`, scenes in the core under the 0.4.0 interface), <https://github.com/yomiade1/poise/actions/runs/46223908730> (`a0075f1`, everything in this release), <https://github.com/yomiade1/poise/actions/runs/46224316378> (`d247979`, the two fixes made from the screenshots), and <https://github.com/yomiade1/poise/actions/runs/46224462545> (`540ebf2`, the last code commit: the Tiles layout removed). The run for `d140348` failed in the smoke walk because a test hook read a stale list from an automation peer; nothing in the app was wrong (see below).
- `Build.ps1 -Test -Publish` succeeded: build, 371 core checks, self-contained app and installer published.
- `tests/Smoke.ps1` passed on the published `Poise.exe`. Everything the 0.4.0 walk did still passes through the same hooks. New in this walk:
  - **Scenes in the flyout.** The picker listed Record, Present and Focus in one row. Present was picked through its segment's UI Automation selection pattern; the card followed and the choice was read back from `preferences.json`. Record was started: the card said "Record scene is on" with "Stop · 0:00", Keep Awake's row said "On · Record scene", and the picker was held.
  - **One at a time.** With Record running, `StartScene("focus")` and `--command scene-start Focus` were both refused with a message naming both scenes; the reply still said `scene: record`, `recording: true`; Keep Awake stayed on. `scenes` listed the three with Record running and its shortcut. `recording-stop` stopped it; `recording-start --minutes 5` started it again with an end time; `poise://scene-stop` stopped it.
  - **Per-scene list.** Pointer Spotlight's options page listed Record (off), Present (on), Focus (off); ticking and unticking through the toggle pattern changed the scene and the file, for Record as for the others.
  - **Scenes page.** Opened by its old name ("Recording Mode") on Record, with Reset and no Delete. New scene added "New scene", selected and saved it. Renaming to "record" was refused with the reason; "Smoke walk" was accepted and read back. Keep Awake and a 30-minute limit were saved as chosen. The scene appeared in the flyout's picker with "Turns on keep awake." Started from its page: Keep Awake on, owned by the scene, end time set, the row "On · Smoke walk scene", the tray tooltip and icon showing a scene. Starting Record from its page was refused there. Deleting the running scene was refused. Fifteen more minutes moved the end. Stop restored. Its shortcut row was on the Shortcuts page by name, and Record's was still Ctrl+Alt+R. Delete asked first, Keep it kept it, Delete it removed the scene and its shortcut and returned the page and the picker to Record. Nine scenes wrapped onto three rows inside the picker with nothing sticking out. Focus was changed, then Reset (after asking) put it back, in the file too.
  - **Countdown.** With the flyout closed and the scene's countdown on, the countdown card showed "3", "Smoke walk scene starts", "1 change will be applied. Ctrl+Alt+9 cancels.", without taking focus, and was announced. Cancel on the card stopped it with nothing changed; so did the scene's shortcut pressed again. Left alone it ran out, the scene started and "Smoke walk scene started · 1 change applied." was confirmed; stopping was confirmed too.
  - **Confirmations.** A shortcut turning Keep Awake on showed "Keep Awake on · Ctrl+Alt+K to turn it off" in a window with the click-through and no-activate styles, topmost, centred near the bottom of the pointer's display, with the foreground window unchanged, and the same words announced. Turning it off replaced it. A link showed "Requested by a link." A one-second timer ending was confirmed as "Keep Awake off · Its timer ended." With confirmations off, the shortcut worked and nothing was shown.
  - **Problem card.** A problem raised with the flyout closed appeared as a card in the corner of the pointer's display, without focus, announced; "Open Poise" opened the flyout and closed the card. A failed restore appeared as "retiredSwitch could not be restored" with Retry now and Details; Retry now tried again and the card stayed when it still failed; Details opened Settings on General with Try again offered; once the change was forgotten the card went away by itself.
  - **Keyboard lock.** On the real lock: the window had no focus and said "Press Esc 5 times to unlock"; two presses passed to the hook's own counting filled two dots and were announced; another key emptied them and it stayed locked; `poise://restore`, `recording-stop`, `scene-stop`, `off` and `toggle` each left it locked; five presses unlocked it and closed the window.
  - **Tray.** 40 drawings (idle, scene, muted, attention; dark and light taskbar; 16, 20, 24, 32 and 48 pixels) each had a mark on a clear ground and made an icon of its size; at 16 and 32 pixels every pair of states differed in shape, and the dark-taskbar set was light and the light-taskbar set dark. The icon shown went from idle to attention when a failed change was added, stayed idle with "Show status on the tray icon" off while the tooltip still said it, and to scene while a scene ran. The menu: UI Automation saw a menu named Poise with "Open Poise", "Start Record scene", "Restore everything, 1 change", "Settings", "Quit Poise", each enabled, focusable and invocable; the Down arrow moved to the second line (the log says "tray menu keyboard: exercised"); invoking Settings closed the menu and opened Settings; the request Windows Forms makes on right-click opened the themed menu and its own never showed; with a scene running the menu said "Stop Focus scene" with "0:0…" and the count of changes; Stop and Restore everything worked from it.
  - **Recovery list.** A failed display change owned by Record read "Record scene · Changed 5 min ago · Needs restoring" with Try again, Forget and Windows Settings; a healthy Keep Awake read "Turned on by you · Changed just now · Ends in 30 min" with Restore now and Options and no Forget; an unknown identifier was listed with Try again and Forget. Restore now restored the one change; Forget, confirmed, dropped the record.
  - **Kept apps.** The one app with a window on the runner (process `WindowsTerminal`) was offered as "Windows Terminal Host" with its icon, added, kept under its process name with its shown name saved, and removed again.
  - **Displays.** The backdrop's options offered all displays, the primary one and the pointer's; choosing the primary was saved and the backdrop covered that display only; pointer covered one; all covered every display (one, on the runner). A chosen display that does not exist fell back to the primary display with a note saying so, and the options page showed the missing choice and kept it. The spotlight's choice was separate.
  - **Error sentences.** No unavailable switch's reason read like a system error. Mute Alert Sounds said "No audio output device is available." and its options page showed "Element not found. (0x80070490)" under Details; the log has the same line once.
  - **Knob.** Off at the left, on 18 units to the right; with motion forced on, a slide sampled part-way was between the two and ended at rest.
  - **View checks.** The confirmation (on and off), the countdown, both kinds of problem card, the keyboard-lock window, the tray menu, the display list, the Scenes page and the recovery list went through the same checks as every other view in dark, light and high contrast (no default templates, only token colours, text of at least 12, keyboard reach and focus rings, a name on everything UI Automation can act on). 1,568 interactive elements were looked at in the run for `a0075f1`, and 1,463 in the run for `540ebf2`, which no longer shows the Tiles layout.
  - **Layouts (decision 8).** The walk asserts that the layouts offered are List and Compact and that a setting of Tiles loads as List; it no longer shows or captures Tiles.
- 250 screenshots are in the `poise-smoke` artifact of the last run (256 before Tiles was removed).

### What I looked at in the screenshots, and what it changed

Downloaded from the runs for `d140348`, `a0075f1`, `d247979` and `540ebf2` and viewed (from the last two: the redrawn tray icons at 16 and 48 pixels on dark and light, the backdrop options, Settings General with two layouts, and the Compact flyout in light): the flyout with Record running; the flyout home view in dark, light and high contrast with the scene card; the picker with nine scenes; the backdrop options with the display choice (dark, full length); Mute Alert Sounds' options with the Details card; the confirmation (on and off), the countdown, the waiting problem card, the notice card, the keyboard-lock window with two dots and the tray menu, each in three themes; all 40 tray drawings enlarged, and the 16-pixel set at its real proportions on dark and light; Settings General with the recovery list in three themes, and without anything waiting; the Scenes page for a new scene (dark, full length), for Record (dark, full length), with the delete question, with a kept app added, and at 480 wide; General at 480 wide.

Fixed because of them:

- **The tray icons with a badge broke the mark up.** The patch cleared for the badge cut the bar in half and left the ring as a broken arc, so "muted" and "attention" no longer read as Poise's icon. The mark is now drawn slightly smaller towards the top left when there is a badge, the badge is smaller with a thinner clear edge, and it sits below the bar and only crosses the ring.
- **"A display that is not connected (the primary display is used)" was cut off** by the arrow of its drop-down in the flyout. It now says "Not connected (primary is used)".

Seen and left: the confirmation's screenshots have square corners in the theme's background colour around the pill. That is the capture (it paints a background first); the window itself is transparent there.

Fixed because the walk failed (`d140348`): the hook that picks a scene through UI Automation asked the list's peer for its children and got the three it had listed before the fourth scene was added. It now asks afresh. The first half of that run had already passed the scene card, the refusal of a second scene, the commands, the keyboard-lock progress, the problem cards and the confirmations.

Not looked at: most options pages and Settings pages other than those listed, which passed the automated checks only and are unchanged apart from the per-scene list; the Scenes page in light and high contrast; the tray drawings at 20 pixels on their own.

### Proved by running the core suite

- **371 checks pass** (the 272 from 0.4.0 plus 99 new), on Linux locally and in the `core-tests` job, and on Windows inside `Build.ps1 -Test`.
- **Three more existing checks were edited for decision 8** (Tiles removed): each loaded a file saying `Layout: "Tiles"` and expected Tiles; each now expects List. They are the 0.1.2 fixture's unchanged-settings check, the no-version settings check, and the 0.3.0 fixture's every-value check. Nothing else in them changed.
- **Three of the 272 existing checks were edited for scenes**, all because Recording Mode is now called the Record scene: "shortcut messages name the action" expects `HotkeyAction("recording")` to be "Record scene" (was "Recording Mode"); "a switch that is on says who turned it on, or when it ends" and "and its pending changes read correctly in the new captions" expect "On · Record scene" (was "On · Recording Mode"). None was removed or otherwise weakened. The suite's closing summary line names more topics.
- Eight fixes were taken out one at a time and the suite re-run. It failed for seven: allowing a second scene; a link's scene stop restoring everything; a missing chosen display giving no display; a journal that says Recording without naming a scene; changing Record's owner string; leftover scene changes not blocking; a raw system error passing as a caption. The eighth (letting an entry called `record` into the list of other scenes) passed, because a second rule already drops it.
- New coverage:
  - **Migration (26).** A data folder written by 0.4.0's own `Preferences`, `Coordinator.StartRecording` and `FileStore.Save` (`tests/Poise.Tests/fixtures/0.4.0`: a manual change with a timer, then Recording Mode with five switches, a time limit, a resolution and a changed shortcut, interrupted): settings load byte-for-byte untouched and not backed up; the Record scene is exactly those switches, countdown, limit, resolution and shortcut; Present and Focus are as they come; the journal loads untouched as the Record scene running; the interrupted session is restored at the next start; stopping Record restores Recording Mode's five changes and leaves the user's own with its timer; the journal written back keeps `Version` 1 and `Identifiers` 2. For each of 0.1.2, 0.2.0, 0.2.1, 0.3.0 and 0.4.0: the Record scene equals the file's own members, under current names. What 0.5.0 writes: Record in the old members, the rest under `Scenes`, `Version` still 2; read back without a rewrite; a file an earlier version saved (without `Scenes`) still has Record. A damaged list of scenes is made whole.
  - **Scene rules (24).** Ownership per scene; captions that name the scene; a second scene refused with both names and the first untouched; `recording-start` and `recording-stop` as Record; the same scene twice; manual takeover surviving a stop; unknown scenes; per-scene time limit, a limit given with the command, more time, expiry; per-scene resolution; a failed restore staying under its scene and blocking the next one until dealt with; a running scene whose settings are gone; names, rename, delete, reset, the limit on how many; shortcut names.
  - **Links with scenes (9).** A link's `scene-stop` and `restore` leave the microphone muted and the keyboard locked as the user's own changes and say so; a link cannot time, take over or turn off a mute a scene owns; a second scene from any source does not stop the first; which scene links parse and which are refused.
  - **Display choice (7).** All, primary, pointer (to the last pixel), a pointer on no display, a chosen display in any letter case, a chosen display that is gone or was never chosen, no primary display, no display, an unknown target; labels.
  - **Feedback wording and placement (11).** Confirmations for switches, links, timers and scenes; the countdown; Esc progress; clocks; where feedback goes at 100% and 150%, in the corner, left of the primary display, and in a work area smaller than the window.
  - **Error sentences (4), tray (7), recovery lines (4), kept-app names (2).**
  - **Tiles removed (5), written first and seen to fail.** A settings file saved by 0.4.0's own code with Tiles chosen (`fixtures/0.4.0-tiles`) loads as List with no error or notice and every other value intact; the file is not rewritten by being opened; the next save writes List; Compact is kept.

### Reasoned from source only

- **Nobody has seen any of it.** The feedback windows were rendered and checked; whether the confirmation is readable over a bright window, whether 2.8 seconds is long enough, and whether the countdown or the problem card gets in the way where it sits, are for a person.
- **Focus.** CI checked the window styles and that the foreground window did not change. Clicking Cancel, Retry now or "Unlock with mouse" with a real mouse while another app has focus, and that focus stays with that app afterwards, was not done.
- **Screen readers.** Each piece of feedback raises a UI Automation notification and a live-region event; the walk checks what was passed to that call. Narrator and NVDA have not been run, so whether they speak it, and how the tray menu and the scene picker read, is unknown.
- **The real notification area.** The icon is assigned and the tooltip set; nobody has seen the icon at 100%, 150% or 200%, on a light or dark taskbar, or in the overflow area. Right-click and Shift+F10 on the real icon were not sent: the walk makes the request Windows Forms makes. Whether the menu opens beside the icon when called from the keyboard (it opens at the pointer, as the old one did) was not looked at.
- **More than one display.** Every display check ran with one display. Backdrop or spotlight on a second display, on the display the pointer is on, and unplugging the chosen one while it is covered, have not been tried.
- **A scene's resolution.** The adapter now decides whether the display is "in Poise's mode" from the journal's own record rather than from the Recording Mode setting, so that it holds for any scene and after a restart. That follows from the source and the simulated adapter; no real mode change was made.
- **The microphone on the tray icon** and "Microphone muted" confirmations: the runner has no microphone. The state logic has core checks.
- **Timers and time limits on screen.** A one-second switch timer was confirmed; a scene reaching its time limit was not staged (core check and source).
- **Motion.** The fades are skipped in the walk as in any unattended run; the knob's slide was sampled once with motion forced on.
- **Upgrade over a real 0.4.0 data folder**, and starting 0.4.0 again on a folder 0.5.0 has written. The fixture is 0.4.0's own output, but from a simulated session.

### Not run, needs a real Windows 11 machine

- `tests/Verify-Release.ps1`.
- By hand: pick each scene, start it, try to start another from the flyout, a shortcut, the tray menu and a link, and read the refusal; make, rename and delete a scene; Alt-click the tray icon; watch a countdown with the flyout closed and cancel it both ways.
- Look at the tray icon in each state on a dark and a light taskbar at 100%, 150% and 200%; open its menu with the mouse and with the keyboard (Win+B, Enter, Shift+F10) and use the arrow keys.
- Mute the microphone with a shortcut while typing in another app and check that typing is not interrupted by the confirmation; lock the keyboard and unlock with Esc and with the mouse.
- Make a restore fail (mute, unplug the microphone, restore) and use the card's Retry now and Details.
- Narrator and NVDA: a confirmation, the countdown, the problem card, the keyboard lock, the tray menu, the scene picker, the Scenes page.
- Two displays: backdrop and spotlight on each choice; unplug the chosen display; a scene with a resolution.
- Each built-in high-contrast theme with the feedback windows and the tray icon.
- Everything listed under 0.4.0 and 0.3.0 below that is still open.

## Poise 0.4.0 verification

Written on Linux 2026-11-29; built, tested and smoke-walked on GitHub Actions `windows-latest` the same day. Nobody has yet run 0.4.0 by hand on a Windows machine, and no person or screen reader has used the new shell. The hosted runner has one display at 100%, no microphone, runs everything elevated, and is not in a high-contrast theme.

### Proved on Windows (GitHub Actions, hosted runner)

- Run for the last code commit, both jobs green: <https://github.com/yomiade1/poise/actions/runs/46220765040> (commit `6eab0c6`). The runs for `86324bd` (tokens and templates, old views) and `15c796c` (flyout and Settings) are green too. The run for `c732eeb` failed in the smoke walk's accessible-name pass and was fixed by `d6b1c91`; see "What the screenshots and failures changed".
- `Build.ps1 -Test -Publish` succeeded: build, 272 core checks, self-contained app and installer published.
- `tests/Smoke.ps1` passed on the published `Poise.exe`. Everything the 0.3.0 walk did still passes through the same hooks (`app.Flyout` was `app.Panel`): placement, the picture problem, both overlays' click-through, the foreground hooks, the modal guard, notices and the tray notification, restart and sign-in registration, the state cache, the link guard on the real keyboard lock, the unknown pending change in Settings and through `forget`. New in this walk:
  - **Rows.** 11 rows (ten switches and the screen saver action). A switch kept under More and a hidden one leave the list; More switches and Fewer switches list and unlist the first and never the second. In each layout, twice: a switch whose state cannot be read (on the runner, Mute Microphone and Mute Alert Sounds) has its reason as its caption, a disabled toggle, and the reason as help text on its keyboard-reachable options button; a switch that can be used has an enabled toggle; the five Windows-managed items have no row and a shortcut that is keyboard-reachable and carries the reason as help text and tooltip.
  - **State through the real controls.** Keep Awake's toggle was pressed through its UI Automation toggle pattern: the switch turned on, the row said "On · off in 2 h", the header "1 active", Restore "Restore 1"; pressed again, all went back. Recording Mode was started: the card said "Recording Mode is on" with Stop, and Keep Awake's row said "On · Recording Mode"; stopping restored everything.
  - **Attention.** A pending change this version does not know was offered Retry and Forget at the top of the flyout as well as in Settings.
  - **Chrome.** The flyout is not a layered window. Windows granted "rounded corners, border, system backdrop" (logged and in `smoke-result.json`); the solid fallback was then selected for the screenshots. The open and close transitions were run to their end and left the flyout fully shown, then hidden, then back in place.
  - **Themes and views.** In dark, light and high contrast (forced; on the runner its colours are the ordinary system colours): the flyout in three layouts, with a change to restore, and all 16 options pages; all eight Settings pages; the keyboard-lock window; a combo box's list, a row's menu and a tooltip. Each view fails the walk on: a control whose style did not come from `Theme.xaml`; a border, panel, shape or text colour that is not one of the theme's 13 tokens (backdrop swatches and preview excepted); text under 12; a button, toggle, text box, combo box, slider or list item that cannot take keyboard focus or has no focus ring; an element UI Automation can act on that has no name; a list with no name; an icon glyph exposed as text. 1,427 interactive elements were looked at across the views.
  - **Contrast.** The live colours of all three themes passed the 23 pairs in `Poise.Contrast` (4.5:1 for text, 3:1 for control boundaries, state fills and focus rings).
  - **Settings.** The navigation's selected page follows the page shown. A changed layout, a typed time limit, a kept app, a shortcut and an order change were each read back from `preferences.json` through `Schema.LoadPreferences`. A time limit that is not a number was explained and not saved. Shortcut entry: listening suspends Poise's shortcuts; Alt+A, Shift+A, Ctrl+Home and Ctrl+Alt+R (taken by Recording Mode) were each refused with their reason while still listening; Ctrl+Shift+F9 was saved and registered with Windows; Esc cancelled without closing Settings; Clear removed it. Move down and Move up changed the order within the group, saved it, kept every identifier in the saved order, and left focus on the button used (or on its neighbour at the top). The drop line was placed below the last row and between the second and third rows, and a drop moved the switch one place.
  - **480 wide.** With Settings 480 units wide, the narrow layout was in use and on none of the eight pages did any element extend past the page area or the window; the view checks above passed there too.
- 150 screenshots are in the `poise-smoke` artifact: per theme, every flyout view (window, and full length where it scrolls) and every Settings page; Settings at 480 wide; the keyboard-lock window; Recording Mode on; the attention card; the drop line.

### What I looked at in the screenshots, and what it changed

Downloaded and viewed from the runs for `86324bd`, `c732eeb`, `15c796c` and `6eab0c6`: the flyout home view in List, Compact and Tiles (dark; Tiles also in high contrast; List in light); with Recording Mode on; with the attention card (dark and high contrast); the options pages for Backdrop (dark and light, full length), Keep Awake (dark, high contrast), Mute Microphone with a change to restore, Screen Saver and Do Not Disturb; Settings General (dark, high contrast, and 480 wide), Recording Mode (dark full length, 480 wide), Switches (dark, high contrast, 480 wide, and with the drop line), Shortcuts (dark, light, 480 wide), Taskbar & Tray (high contrast), Links and automation (dark), About and Welcome (light); the keyboard-lock window.

Fixed because of them:

- The combo box arrow was drawn in the middle of the box, over the text. Every icon inside a template was also 16 high whatever the template said. Cause: `Icon` set size and alignment in its constructor, which outranks a template's own values (`6eab0c6`).
- "Links and automation" was cut at the right edge of the navigation pane when selected (bold). The pane is wider (`6eab0c6`).
- The flyout could open scrolled part-way down, hiding the top of the Recording Mode card or an attention card. It opens at the top (`d6b1c91`).
- Settings screenshots had an empty band at the bottom, the height of the title bar. A capture artifact, fixed in the capture (`6eab0c6`).

Fixed because the walk failed (`c732eeb`): a plain `ItemsControl` gives UI Automation one "data item" per entry, named after its class. A screen reader would have read those. The lists are now a `Repeater` that adds nothing to the automation tree (`d6b1c91`).

Not looked at: most options pages in light and high contrast, Settings pages other than those listed in each theme, and the 480-wide pages for Taskbar & Tray, Links, About and Welcome. They passed the automated checks only.

### Proved by running the core suite

- **272 checks pass** (the 250 from 0.3.0 plus 22 new), on Linux locally and in the `core-tests` job, and on Windows inside `Build.ps1 -Test`.
- **Three of the 250 existing checks were edited**, all because item 9 reverses what they asserted. "F1 to F24 map to their virtual keys with any accepted modifier" used `Alt+F4` and now uses `Alt+Shift+F4`. "letter and digit shortcuts, including the defaults, parse as before" used `Alt+7` (modifiers 1) and now uses `Alt+Shift+7` (modifiers 5). "a refused shortcut says what is wrong with it" expected the text for `Shift+A` to contain "Ctrl, Alt or Win" and now expects "Ctrl or Win". None was removed or otherwise weakened. The suite's closing summary line names two more topics.
- New coverage:
  - **B8 tightened (4), written first and seen to fail.** Alt with one key is refused (letter, digit, function key, any letter case); Alt with another modifier is accepted; Ctrl or Win alone is enough; plain Alt and plain Shift each give their own reason.
  - **Captions (5).** Reason first, then "Needs restoring"; "On"; what the switch does when off; "On · Recording Mode"; "On · off in 2 h", "1 h 35 min", never rounded down to nothing; spans of time.
  - **Contrast (6).** The WCAG formula against known values; a passing and a failing set of colours; a missing and an unknown token; and `Tokens.Dark.xaml` and `Tokens.Light.xaml` themselves, read from the source tree: every token defined once, opaque, every pair passing.
  - **0.3.0 files (7).** A fixture written by 0.3.0's own `FileStore` (`tests/Poise.Tests/fixtures/0.3.0`): settings and journal load with every value, are not rewritten and not backed up; shelves keep their stored names; a shortcut the new rule refuses (`Alt+T`) stays in the file and is reported by its action's name; pending changes read correctly in the new captions.

### Reasoned from source only

- **High contrast for real.** The mapping from Windows system colours is exercised with the runner's ordinary colours. No real high-contrast theme was on, so nothing shows that the result is legible in Aquatic, Desert, Dusk or Night sky, or that switching the theme while Poise runs re-themes it.
- **Screen readers.** The names, help text, headings and live regions are what UI Automation is given, read in-process from the automation peers. Narrator and NVDA have not been run. Whether the message area is actually announced, and how the grouped rows read, is unknown.
- **The system backdrop.** Windows accepted the attribute on the runner. Nobody has seen it, on any hardware; the tint over it (85% of the background colour) has not been checked for legibility over a busy desktop.
- **The transitions.** They ran; nobody has seen them, and that they are skipped when Windows' animation setting is off follows from the source.
- **B7 on mixed DPI.** The placement sequence is unchanged and passed at one scale on one display. The window is now an ordinary (not layered) window; whether WPF renders it at the right scale after the move to another monitor has still not been seen.
- **Dragging with a mouse.** The threshold, capture, Esc and lost-capture paths were not driven; only the drop line's placement and the drop.
- **Keyboard focus as seen.** Focus rings are WPF focus visuals on every control; that they are visible in each theme is from the token contrast, not from a picture (WPF draws them only for real keyboard focus).
- **Shortcut entry from the keyboard.** The walk calls the same method the window's key handler calls. Real key presses, including the Win key and Alt, were not sent.
- **The picker of running apps.** It listed one app on the runner. Its contents on a real desktop were not looked at.
- **Start with Windows** was turned on and off on the runner; the refusal path (a policy) was not staged.

### Not run, needs a real Windows 11 machine

- `tests/Verify-Release.ps1`.
- Narrator and NVDA through the flyout and every Settings page.
- Each built-in high-contrast theme, turned on while Poise is running and before it starts.
- Two monitors at different scales, and 100/150/200%: the flyout on each; Settings at 480 wide on each.
- The flyout over a busy desktop with transparency effects on and off; Windows 11 before 22H2 and Windows 10 for the solid fallback.
- Tab order and arrow keys by hand through the flyout and Settings; drag reorder with a mouse and with touch.
- Everything listed under 0.3.0 below that is still open.

## Poise 0.3.0 verification

Written on Linux 2026-11-29; built, tested and smoke-walked on GitHub Actions `windows-latest` the same day. Nobody has yet run 0.3.0 by hand on a Windows machine. The hosted runner has one display at 100%, no microphone, and runs everything elevated; those three facts limit what CI could show below.

### Proved on Windows (GitHub Actions, hosted runner)

- Run for the last code commit, both jobs green: <https://github.com/yomiade1/poise/actions/runs/46217272863> (commit `cd9f3f5`). Every push on the branch was built; the runs for `193c6b7`, `0dbf386`, `fca5a07`, `5c97ec8` and `bf58874` are green as well.
- `Build.ps1 -Test -Publish` succeeded: build, 250 core checks, self-contained app and installer published.
- `tests/Smoke.ps1` passed on the published `Poise.exe`. Everything the 0.2.1 walk did still passes on the renamed catalog (every view twice, each layout twice, unavailable rows, the unknown pending change, the link guard on the real keyboard lock; the log line is again "link guard on the real keyboard lock: exercised"). New in this walk:
  - **B7, B6.** After opening, the flyout's window rectangle was within 2 pixels of where `Placement.Flyout` puts it for the pointer's monitor, and Settings lay inside its monitor's work area.
  - **B13.** A file named `.png` that is not a picture, a missing file and a real PNG were set as the backdrop picture in turn; the backdrop page reported the first two (the log has `NotSupportedException: No imaging component suitable`) and not the third, and nothing while the backdrop was not using a picture.
  - **B9.** With the real backdrop and spotlight on, the backdrop window did not have the click-through style and the spotlight did; both closed on restore.
  - **B10.** Both foreground event hooks were installed.
  - **B11.** The flyout reported that it would not hide while one of its own dialogs is open, and would otherwise.
  - **R4.** A problem posted with the flyout closed reached the tray notification call (log: "shown from the tray: Smoke walk: a problem raised while the flyout was closed."); a confirmation posted meanwhile was shown first when the flyout opened; a problem posted with the flyout open appeared in it and not from the tray; dismissing cleared it. A refused link during the walk also went to the tray.
  - **R6.** `RegisterApplicationRestart` and its removal returned success, and a scratch value in `HKCU\...\RunOnce` was written, read back and removed.
  - **R1.** After a background pass, all six slow switches were cached and each cached state equalled a live read; the keyboard lock and Keep Awake were not cached.

### Proved by running the core suite

- **250 checks pass** (the 110 from 0.2.1 plus 140 new), on Linux locally and in the `core-tests` job, and on Windows inside `Build.ps1 -Test`.
- **Three of the 110 existing checks were edited.** Two expect `"taskbar"` where they expected `"dock"`, because of the rename. One, the hotkey parsing check, asserted that `Ctrl+F1` is refused; B8 makes function keys valid, so it now asserts `Ctrl+F1` parses to `VK_F1`. Nothing else in them changed, and none was removed.
- Six fixes were taken out one at a time and the suite re-run; it failed each time: decision 6, the identifier rename, the cache rule that a newer live read wins, journal validation, the shortcut modifier rule, and the note for a change that left everything out.
- New coverage, by item:
  - **R5 and decision 4 (61).** Fixture files in the shape 0.1.2, 0.2.0 and 0.2.1 wrote (`tests/Poise.Tests/fixtures`), each with settings and pending journal entries under old identifiers: settings load with every renamed identifier migrated and every other value unchanged; pending entries keep their tokens, order, owner, deadline, error and phase; the pending taskbar change restores to its recorded original through the renamed adapter; both files are backed up byte for byte before being rewritten; the rewritten journal still has `Version` 1; a second start migrates nothing. Also: an old name in a current journal, a journal written back by an older version, current files left untouched, a first start creating no files, aliases on the command line and in links, a settings file with no version, out-of-range values, an old and a new name together, settings from a newer version, a journal with null entries and null states (kept, marked, never written to the PC, forgettable), an unknown structure version still refused with the file untouched, and a later identifier scheme.
  - **Decision 6 (23).** With three simulated microphones: a mute request after the default changed mutes the new default and records it; nothing is unmuted on the way; off, a timer and Restore Everything unmute all held devices together; a default the user muted themselves is not taken over; an unplugged first device does not block and stays pending; a link can add the new default but not shorten the mute or unmute; Recording Mode and manual ownership in both orders; an interrupted change still blocks; a first mute the user undid is dropped, not re-applied.
  - **B4 (8).** An until time applies to the change that is on; the usual duration stays what it was and is used the next time; a past time is refused; a switch that is off is not changed; relative presets still work.
  - **B8 (6).** Shift alone or no modifier is refused; F1 to F24 with their virtual keys; unsupported keys and two keys refused; existing letter and digit shortcuts unchanged; the message says what is wrong; default shortcuts valid.
  - **R4 (12).** Lifetimes of each kind; an unseen problem waits for the flyout; when a message is also shown outside the flyout, and the limits on repeating it.
  - **R1 (10).** Only adapters marked for it are read in the background; a pass never prepares or writes; a newer live read is not overwritten by a pass in flight; a read that throws becomes a failed state; journal writes are reported separately from settings saves.
  - **R2 (6).** A note is passed on once, only on success, also when everything was left out, and from Recording Mode.
  - **B6, B7 (7).** Flyout rectangle at 100%, 150% on a monitor to the right, 200%, left of the primary monitor, 1366x768 at 125%, a work area smaller than the flyout; Settings size on small work areas; a window outside the work area brought inside.
  - **R6 (7).** The sign-in entry is written before the first change is applied, once; removed when nothing is pending; written for Recording Mode with no changes yet; retried when Windows refused; cleared at startup.

### Reasoned from source only

- **Migration against real files.** The fixtures are built from the data classes at each release, not copied from a PC. A real `%LOCALAPPDATA%\Poise` from 0.1.2, 0.2.0 or 0.2.1 has not been opened with 0.3.0.
- **Decision 6 against real devices.** The real adapter's `PrepareAdditional` (which devices count as new) has not run; the runner has no capture device.
- **B7 on mixed DPI.** The sequence (move, let the window adopt the new monitor's scale, then set the pixel rectangle) is what the source does; whether WPF renders at the right scale after it has not been seen. This is the one fix in this phase the plan marked *confirm on Windows*, and it is still unconfirmed.
- **R2 elevated windows.** `Native.Elevated` and the skip have not been exercised: on the runner Poise itself is elevated, so nothing is skipped.
- **R6 end to end.** That Windows restarts Poise after a crash (it only does so for a process that ran for a minute), and that the `RunOnce` entry starts Poise at the next sign-in and recovery then runs.
- **R4 as seen by a person.** The notification call was made; nobody saw the balloon, its wording at 250 characters, or what clicking it does.
- **B9, B10, B11 as behaviour.** CI checked the window style, the hooks and the flag. No click was sent to the backdrop, no focus change was staged, no dialog was opened.
- **B8 at startup.** A real shortcut conflict when Poise starts has not been staged.
- **R1 under load.** That the flyout stays responsive with a slow audio service is the point of the change and has not been measured.

### Not run, needs a real Windows 11 machine

- `tests/Verify-Release.ps1` (updated to use `taskbar`).
- Two monitors at different scales: open the flyout on each in turn, and Settings on the smaller one. A 1366x768 display at 125% for Settings.
- A PC with two microphones: mute, change the default in Sound settings, mute again, then off, and separately a timer. Unplug the first while muted.
- An elevated window (Task Manager) open while turning on Hide Other Apps from a Poise that is not elevated.
- Upgrade over a real 0.2.1 data folder with something pending; then start 0.2.1 again on the same folder.
- Kill `Poise.exe` after a minute with the microphone muted and watch it come back; sign out and in with a change pending and "Open Poise at login" off.
- Choose a WebP picture on a PC without the codec.
- The smoke screenshots were uploaded as the `poise-smoke` artifact but not looked at.

## Poise 0.2.1 verification

Written on Linux 2026-11-28; built, tested and smoke-walked on GitHub Actions `windows-latest` 2026-11-28 and 2026-11-29, once the repository was made public and Actions began starting jobs. Nobody has yet run 0.2.1 by hand on a Windows machine.

### Proved on Windows (GitHub Actions, hosted runner)

- Head run, both jobs green: <https://github.com/yomiade1/poise/actions/runs/46214692787> (commit `36e33be`, same tree as `36e7d52`).
- `Build.ps1 -Test -Publish` succeeded: build, core suite, self-contained app and installer published. No pipeline fix was needed once jobs started.
- `tests/Smoke.ps1` passed on the published `Poise.exe`: home, a detail view, home, Show all, Show less, every switch's options twice, each layout twice, every settings page twice, with all eight screenshots written. In that run an unavailable switch showed its reason in its row and on a keyboard-reachable control in every layout (B5); an unknown pending change was offered Try again and Forget in Settings and was cleared by the `forget` command path (B3); and `poise://restore`, `recording-stop`, `off` and `toggle` each left the real keyboard lock on, after which the user's own off unlocked it (S1; the log line is "link guard on the real keyboard lock: exercised").
- **B1 reproduced, then shown fixed.** Commit `5ba6a5c` put the 0.2.0 defect back on purpose. Its run failed in the smoke walk at the first return to the home view with `System.InvalidOperationException: Specified element is already the logical child of another element. Disconnect it first.` at `MainPanel.ShowHome()`: <https://github.com/yomiade1/poise/actions/runs/46214669883>. The next commit restores the fix and is the green head run.
- **B12, unattended path.** In that same failing run the new handler logged the exception, the process exited with code 3 and wrote no `smoke-result.json`, and `Smoke.ps1` failed the step. Under 0.2.0's handler the exception was swallowed.

### Proved by running the core suite

- **110 checks pass** (62 existing, unchanged, plus 48 new), on Linux locally and in the `core-tests` job, and on Windows inside `Build.ps1 -Test`.
- The B2 and S1 fixes were each taken out and the suite re-run: their new checks fail without them.
- New coverage. B2: a change undone outside Poise can be turned on again; a value changed outside becomes the new baseline; an externally chosen "on" is left alone; a failed attempt that changed nothing can be retried; an intact change is not rewritten; ambiguous interrupted changes, unexplained identity changes and partly undone window sets still block. B3: `forget` resolves `recordingResolution` and identifiers from other versions in any letter case, still resolves aliases, refuses unknown names; Try again restores only the named change; a stuck resolution blocks recording until forgotten. B5: an unavailable switch's caption is its reason; all other captions are unchanged. B12: which failures are treated as harmless, and that a journal write failure never is. S1: a link's `restore` and `recording-stop` leave the microphone muted and the keyboard locked; a link cannot add, shorten or clear the timer of an existing mute; the user's own restore, stop, off and timer change still work; a link can still mute and manage other switches.

### Still reasoned from source only

- B12 for a person at the keyboard: the dialog, and "restore everything, then exit" with changes actually active. The smoke run had nothing to restore and suppresses the dialog.
- B12's harmless list in the running app (a failed settings save, a busy clipboard, a Settings page that will not open) keeping the app open.
- S1 against a real microphone. The hosted runner has no capture device; the microphone routes are covered by the core suite with a simulated adapter, and the real-device check used the keyboard lock.
- B2 against real Windows state (dark mode changed in Settings, windows alt-tabbed back).

### Not run, needs a real Windows 11 machine

- `tests/Verify-Release.ps1` (one new assertion for the smoke result) and the hardware list from 0.2.0 below.
- By hand: Esc and the back button from a detail view; the shelf context menu; Narrator reading an unavailable row; a real `poise://restore` from a browser with the microphone muted; forcing an unexpected exception to see the dialog.
- The smoke screenshots were uploaded as the `poise-smoke` artifact but not looked at.

## Poise 0.2.0 verification

Executed 2026-11-18 on this Windows 11 x64 host, using the pinned 10.0.403 SDK passed with `-Sdk`.

- `Build.ps1 -Test -Publish`: **0 warnings, 0 errors; 62 core regression assertions passed.** New coverage: a provably gone target clears instead of sticking; an unexplained identity change stays pending and blocks new changes to that switch; Forget drops only the record; an unknown switch in the journal is kept without crashing; failed timer restorations retry once a minute rather than never; timer presets keep a change's direction; extending a change with no end does not add one; malformed preferences recover from `.bak` or defaults and keep the unreadable copy; null preference members are normalized; `poise://` links refuse microphone unmute, keyboard lock, quit, forget, unknown switches, out-of-range minutes and smuggled command-line options; aliases and hotkey parsing.
- `tests/Verify-Release.ps1`: **26 release assertions passed, with no unverified or unavailable entries.** Run: `artifacts/validation/run-20261118-065534/results.txt`. The microphone, System Sounds, dark mode and taskbar auto-hide round trips applied natively and restored their original values on this host. Keyboard-lock hook creation and removal passed with the hook on its own thread. Isolated install, upgrade (one backup kept), and uninstall (unowned file preserved) passed with the new marker-first installer.
- Checked by hand against the published executable: an unknown switch returns exit code 2 with JSON `ok:false`; `--uri poise://show --output FILE` exits 1 and writes nothing; `--command status --once` prints its JSON to stdout.

Not exercised on real hardware: an Explorer restart while desktop icons are hidden, unplugging a muted microphone or switching the output device, restoration at sign-out, Hide Other Apps with `ShowWindowAsync` and cloaked-window filtering, a hung app during Hide Other Apps or theme broadcast, an interrupted install followed by retry, picture backdrops from a network path, and the GitHub Actions workflow (it has not run yet). These follow from the source and the simulated adapters, not from runtime evidence.

## Poise 0.1.2 verification

Executed 2026-11-06 on this Windows x64 host. This is an unsigned preview; these checks do not establish compatibility with every Windows PC.

The application, installer, executable, namespaces, shortcuts, storage, automation URI and icon now use the Poise identity. Product copy describes this application's own Windows features. Main, Backdrop, Recording Mode, Welcome, About and Taskbar & Tray screenshots were rendered in isolated storage. Welcome and About were visually inspected after the rename; all three settings pages were inspected during the copy review. Runtime license notices are preserved unchanged.

Settings import is tested: byte-preserving copy into a new directory, preservation of previous data, refusal to overwrite existing settings, and refusal to import pending or malformed restoration journals. Existing persistent switch identifiers are retained for compatibility.

## Executed checks

- `powershell -File Build.ps1 -Test -Publish`: Release compilation succeeded with **0 warnings and 0 errors**; **34 core regression assertions passed**. Both desktop and installer were published self-contained, single-file, `win-x64`. Cached official runtime packs were copied into this project's cache; no unrelated software was installed and the sibling Vitals source was not modified. Single-file analysis is disabled to permit offline publishing without the optional linker-analysis package; trimming is not enabled.
- `powershell -File tests/Verify-Release.ps1`: **25 release assertions passed**, plus one explicitly unverified apply and one unavailable shell capability. Final full run: `artifacts/validation/run-20261106-083140/results.txt` (directory labels use the host clock; this report uses the client date).
- Published native Keep Awake, default microphone mute and Windows System Sounds mute round trips passed. Original microphone/session values were preserved after restoration.
- Backdrop, pointer spotlight and keyboard hook creation/removal passed through the published command/IPC workflow. This verifies resource lifecycle, not captured output fidelity or five-Esc keyboard filtering.
- Manual Recording Mode start/stop and restoration passed. Terminating the owned test process with active power/spotlight changes, then restarting against the same journal, cleared the interrupted journal correctly.
- A cold command now starts a background host and returns; a startup race discovered during validation was repaired at host/client ownership and covered by the release script.
- WPF smoke mode rendered main, Backdrop and Recording Mode settings screenshots. Main and detail/settings PNGs were visually inspected; settings background and dropdown contrast defects were corrected. This is a limited visual review, not a full state/theme/DPI acceptance pass.
- EXE setup extracted a runnable self-contained app into an isolated workspace target; the installed executable ran independently; reinstall created a previous-installation ZIP; uninstall removed owned files while preserving an unowned note. User-profile data was retained. All test-host changes were restored and hosts quit.

Core coverage includes durable intent before mutation, failure to persist, already-satisfied settings, repeated off/on against an initially-on baseline, external value changes, manual takeover of a recording action, timer expiry, recording expiry, ambiguous partial application, actual readback ownership, unresolved identity retention, failed-cleanup retry, journal reload and malformed-journal preservation. These use simulated adapters and do not prove real Windows provider behavior.

## Unverified and unavailable coverage

Dark Mode registry mutation was denied by this sandbox. The failed operation left original values intact and its journal was cleared safely; successful theme switching remains unverified. This desktop session exposes no taskbar or desktop icon view, so live taskbar auto-hide and desktop-icon visibility could not be tested. No user shell was restarted or replaced.

Primary-monitor resolution enumeration/validation/application is implemented but actual mode changes were not exercised. Multi-monitor, mixed DPI, HDR, monitor removal, virtual desktops, RDP, elevated windows, screen-reader/high-contrast support, third-party recording output, actual five-Esc unlock input, screen-saver launch and real other-app minimization/restoration remain unverified. Keyboard tests created and removed the hook without injecting user input.

Installer registry, URI and Start menu integrations were source-reviewed but not written to the real user profile: packaging tests use `--isolated`. Code signing, a clean external PC/VM, ARM64, Windows 10 and older systems were not tested. The installer explicitly targets Windows 11 x64.

Deferred features and release acceptance work are listed in [IMPLEMENTATION-STATUS.md](IMPLEMENTATION-STATUS.md).

## Reproduce

```powershell
powershell -File Build.ps1 -Test -Publish
powershell -File tests/Verify-Release.ps1
```

The release script uses disposable data/install directories inside `artifacts/validation`. It briefly changes the default microphone and System Sounds mute state, restores their original values, and terminates only its owned test host for recovery testing. It never terminates user applications. Inspect `results.txt`, `native-status.json`, screenshots and journal files for details. Integrity hashes for the delivered files are in `artifacts/SHA256SUMS.txt`.
