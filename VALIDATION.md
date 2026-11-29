# Validation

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
