# Poise for Windows — review and plan

Reviewed 2026-11-28 against `main` at `c5cae30` (0.2.0 preview). Scope: `src/Poise.Core`, `src/Poise.Desktop`, `src/Poise.Setup`, tests, build and CI. The marketing site was not reviewed.

**How this was checked.** Every source file was read in full. Nothing was built or run: this review was done on Linux, and the app is WPF. Each finding below is a conclusion from the code, with the path that leads to it. Findings marked *confirm on Windows* are the ones where runtime behaviour should be reproduced before the fix is written.

**Prototype.** The proposed UI is at <https://claude.ai/artifact/9By5REX1bKW4woRkEj4HBK> (flyout, settings window, on-screen feedback).

## Summary

The restoration core is the strongest part of the codebase: intent is journaled before mutation, restoration is identity-checked, and the failure cases are tested. The weak parts are the layer above it.

- The flyout breaks on its most common navigation path (back from a switch's options, and "Show all switches").
- A toggle refuses to work after the user reverts a change outside Poise.
- `poise://` links can unmute the microphone through three routes the link filter does not cover.
- A failed resolution or unknown journal entry cannot be cleared from the UI or the CLI, and then blocks scenes, upgrades and uninstall.
- All 16 switches are polled synchronously on the UI thread once a second while the flyout is open.
- The UI is unstyled in most controls, has no feedback outside the flyout, and shows six permanently disabled switches.

## 1. Bugs

### P0 — breaks a main flow

| # | Finding | Where | Why it happens | Fix |
|---|---|---|---|---|
| B1 | **Fixed in 0.2.1 (`133ff69`); reproduced and confirmed fixed on Windows CI.** Returning to the home view throws and leaves the flyout empty. Affects the back button, Esc from a detail view, "Show all switches", changing layout or order in Settings, and the shelf context menu. *Confirm on Windows.* | `MainPanel.cs:64` (`ShowHome`) | `recordCaption`, `recordButton` and `counts` are created once and re-added to a new parent on every `ShowHome`. `body.Children.Clear()` detaches the old card but the old `StackPanel`/`DockPanel` still own those elements, so WPF throws "already the logical child of another element". The handler at `App.cs:133` swallows it and shows the text as a notice. The smoke test never calls `ShowHome` twice, so it passes. | Build views once and switch visibility, or create these elements inside `ShowHome`. Add a smoke step that goes home → detail → home → show all. |
| B2 | **Fixed in 0.2.1 (`6502ffc`), except the changed-default-microphone case, which is fixed in 0.3.0 (`602fe73`, decision 6).** A switch cannot be turned on again after the user undoes Poise's change elsewhere. Example: Hide Other Apps on, alt-tab the windows back, click the toggle → "A previous change needs restoration first". Same for dark mode changed in Windows Settings, a microphone unmuted in Sound settings, or a changed default microphone. | `Coordinator.cs:38-39` | `Set` only reconciles a stale entry when turning off. When turning on with an entry whose `After` no longer matches, it falls through to the error. | In `Set`, run the existing entries through the same reconciliation as `RestoreEntries` first (current == Before → drop; changed externally from a known state → drop), then continue. Add tests for each case. |
| B3 | **Fixed in 0.2.1 (`00b7f60`).** A journal entry for `recordingResolution`, or for a switch this version does not know, can never be forgotten. It then blocks every future scene ("Restore the interrupted recording…"), and the installer refuses to upgrade or uninstall. Reachable by undocking or changing the primary monitor during a recording. | `Commands.cs:13`, `App.cs:283`, `MainPanel.cs` `ShowDetail` → `Catalog.Get` throws | `forget` resolves only catalog IDs; the UI path to Forget goes through `Catalog.Get(id)`, which throws for anything else. | Let `forget` accept any ID present in the journal. List pending entries with Retry / Forget in one place that does not depend on the catalog. |

### P1 — wrong behaviour

| # | Finding | Where | Fix |
|---|---|---|---|
| B4 | **Fixed in 0.3.0 (`592076d`).** "Until midnight / tomorrow / custom time" is stored as the switch's permanent default duration. Choosing "tomorrow 09:00" once makes every later toggle run for that many minutes. | `MainPanel.cs:198` (`SetUntil` writes `Preferences.Minutes`) | Apply an absolute deadline to the current entry only; keep relative presets as the default. |
| B5 | **Fixed in 0.2.1 (`7eb1d38`).** The reason a switch is disabled is never shown: the tooltip is set on a disabled control, which WPF does not display, and the control cannot take keyboard focus. | `MainPanel.cs:122` | Show the reason as the row caption; keep the row focusable. |
| B6 | **Fixed in 0.3.0 (`a16c517`); the reflow was added in 0.4.0 (`15c796c`): Settings works down to 480 wide.** Settings opens 840×700 and centres. On a 1366×768 display at 125% (1093×614 effective) the window is taller than the screen and its title bar can be off-screen. | `SettingsWindow.cs:20` | Clamp to the work area on open; lower the minimum size; make the layout reflow (see prototype). |
| B7 | **Changed in 0.3.0 (`a16c517`, `cd9f3f5`); checked at one scale on CI, not yet on a mixed-DPI setup.** The flyout is positioned with the DPI transform of the monitor it was last on, not the one it is moving to. On mixed-DPI setups it lands in the wrong place or at the wrong size. *Confirm on Windows.* | `MainPanel.cs` `ShowAtTray` | Use `GetDpiForMonitor` for the target monitor; position with `SetWindowPos` in pixels. |
| B8 | **Fixed in 0.3.0 (`e9ffddb`); tightened in 0.4.0 (`cf3eb23`): Ctrl or Win, or Alt with another modifier.** Hotkey registration failures at startup are discarded, so a conflicting shortcut silently does nothing. `Shift+A` or `Alt+A` is accepted as a global hotkey and would swallow ordinary typing. Function keys are rejected. | `App.cs:121`, `Commands.cs:73` | Surface conflicts; require Ctrl, Alt or Win; allow F1–F24. |
| B9 | **Fixed in 0.3.0 (`26ea94f`).** The backdrop is click-through. Clicking what looks like empty backdrop activates a hidden window underneath, which then jumps in front. | `Overlays.cs:66` (`WS_EX_TRANSPARENT` applied to both overlays) | Keep click-through for the spotlight only. |
| B10 | **Fixed in 0.3.0 (`89a4740`).** The backdrop follows focus with up to 1.25 s lag, because it polls `LastForeground`, which the app updates once a second. | `Overlays.cs:30`, `App.cs:122` | `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`. |
| B11 | **Fixed in 0.3.0 (`8742e34`).** Choosing a picture closes the flyout while the file dialog is open (the dialog is not a WPF owned window, so `Deactivated` hides the panel). The `MessageBox` in "Forget this change" has the same effect. | `MainPanel.cs:46` | Suppress auto-hide while a modal is open. |
| B12 | **Fixed in 0.2.1 (`4dcbb92`, `8c82439`).** `DispatcherUnhandledException` marks every exception handled and continues. This is what hides B1, and it would also hide a failed journal write. | `App.cs:133` | Log, tell the user, and for anything not known to be benign, restore and exit. |
| B13 | **Fixed in 0.3.0 (`fca5a07`).** A picture that fails to decode (WebP without the codec, a corrupt file) silently falls back to a gradient. | `Overlays.cs` `OnRender` | Report the failure on the backdrop options page. |

### P2 — reliability and performance

| # | Finding | Fix |
|---|---|---|
| R1 | **Partly done in 0.3.0 (`0dbf386`): reads moved to a background pass with a cached snapshot; still polled, no change notifications.** While the flyout is visible, every switch is read once a second on the UI thread: two Core Audio enumerations, `EnumWindows`, `EnumDisplayDevices`, and a `Process.GetProcessById` per tracked window. A slow audio service freezes the panel. `status` over the pipe does the same. | Move reads to a background worker with a cached snapshot. Subscribe to changes instead of polling (`IMMNotificationClient`, `IAudioEndpointVolumeCallback`, WinEvent hooks, registry notify). |
| R2 | **Partly done in 0.3.0 (`9cf70f2`): elevated and unresponsive windows are skipped with a note; the remaining short wait is still on the UI thread.** Hide Other Apps sleeps on the UI thread for up to 1 s waiting for windows to settle. Elevated windows cannot be minimized by a non-elevated process, so they always hit the full wait and then report "Windows did not confirm". | Run off the UI thread; detect elevated windows and skip them with a clear note. |
| R3 | The spotlight redraws a full-screen layered WPF window per monitor at 60 Hz. Layered WPF windows are composed in software; expect high CPU at 4K. *Measure on Windows.* | Move a small window or a region with the pointer, or render with DirectComposition. |
| R4 | **Done in 0.3.0 (`193c6b7`); the designed on-screen feedback replaced the tray notification in 0.5.0.** A notice is one string that stays until something overwrites it ("Everything restored." stays for hours). Errors raised while the flyout is closed (timer restore failures, refused links) are never seen. | Replace with typed, timed messages plus toasts for anything that needs attention. |
| R5 | **Fixed in 0.3.0 (`12edfa2`).** Preferences have a `Version` field that is never checked. A null `Before`/`After` in a hand-edited journal entry crashes startup. | Validate and migrate on load. |
| R6 | **Done in 0.3.0 (`5c97ec8`); the crash and sign-in paths themselves have not been observed.** A crash leaves the microphone muted, taskbar hidden and theme changed until Poise is started again. | Register a restart with `RegisterApplicationRestart`, and offer recovery at next sign-in even when "start with Windows" is off. |

## 2. Security

No remote attack surface was found: there is no network code, the pipe is current-user only with bounded frames, the installer validates paths, names and hashes, and link launches refuse extra arguments. The findings are about the `poise://` handler, which any web page or document can trigger.

| # | Severity | Finding | Fix |
|---|---|---|---|
| S1 | High | **Fixed in 0.2.1 (`af8de83`).** **Links can unmute the microphone.** The filter blocks `off/microphone` and `toggle/microphone`, but `poise://restore` and `poise://recording-stop` both restore a muted microphone, and `poise://on/microphone?minutes=1` on an already-muted microphone takes the "manual takeover" branch and replaces the deadline, so it unmutes a minute later. The README and the in-app copy state this cannot happen. (`Commands.cs:20`, `Coordinator.cs` takeover branch.) | When a command comes from a link: skip microphone and keyboard-lock entries during restore and scene stop, and never shorten or clear an existing deadline. Add tests for all three routes. |
| S2 | Medium | Links act with no consent. A page can minimize every window, cover the screen, change the display resolution (`recording-start`), switch theme, or cancel a keep-awake timer. Browsers prompt before opening a protocol link, but that prompt does not say what will happen. | Ask before a link changes anything, naming the action (see prototype); offer "allow without asking" and "off". Rate-limit. |
| S3 | Low | Unsigned binaries, manual updates, and CI actions pinned by tag. | Sign both executables, pin actions by commit SHA, publish checksums and an SBOM, add a signed update check that is off by default for managed installs. |
| S4 | Low | No way for an administrator to restrict the app. | Read policy from `HKLM\Software\Policies\Poise`: disable links, disable keyboard lock, disable automation, lock settings. |
| S5 | Info | The diagnostic report and log can include device and file names. The copy already says so; keep it. | — |

## 3. Functionality and feature gaps

**Half-present today**

- Six of sixteen switches are placeholders that can never be turned on (Tray Icons, Night light, Adaptive Color, Do Not Disturb, Headphones, Screen Saver). They are listed as switches, counted as "off", and offered as Recording Mode checkboxes. Identifiers and aliases still carry the Mac names (`dock`, `menuBar`, `airPods`, `nightShift`, `trueTone`). *Renamed on disk in 0.3.0 (`12edfa2`); the old names remain aliases.*
- One preset only. Recording, presenting and focus need different sets. *Done in 0.5.0: scenes.*
- No feedback when a hotkey fires, a timer ends, or a countdown runs with the flyout closed. *Done in 0.5.0.*
- Nothing outside the flyout shows that the microphone is muted or a scene is on. The tray icon never changes. *Done in 0.5.0.*
- Kept apps are typed as process names in a text box. *A picker in 0.4.0; app names and icons in 0.5.0.*
- Backdrop, spotlight and resolution cannot be aimed at a chosen display. *Backdrop and spotlight done in 0.5.0; a scene's resolution is still the primary display's.*
- Upgrading requires quitting Poise by hand first.
- English only; every string is inline in code.

**Recommended additions, in priority order**

1. Scenes: several named presets, each with its own switches, shortcut, countdown and time limit. Recording Mode becomes the first scene.
2. On-screen confirmation and countdown; a tray icon that reflects state.
3. A recovery centre: every pending change, with Retry and Forget, independent of the catalog.
4. Running-app picker for kept apps; per-display targeting.
5. Link consent and enterprise policy (S2, S4).
6. Signed installer that closes and relaunches Poise, a winget manifest, and an ARM64 build.
7. Localization: move strings to resources; test with pseudo-localization and RTL.
8. Opt-in triggers: start a scene when a chosen app starts or a display is duplicated. Always shown, always cancellable.

Not recommended: driving Night light or Do Not Disturb through undocumented registry blobs or WNF state. These break between Windows builds. Offer them as shortcuts into Windows Settings.

## 4. UI and UX

**What is wrong today**

- *It does not look like a finished Windows app.* Only buttons, switches and combo boxes are styled. Scrollbars, sliders, checkboxes, text boxes, context menus, tooltips, message boxes, the tray menu, the keyboard-lock window and the installer all use defaults, several of them light controls on a dark surface. Icons are Unicode characters (▦ ☕ ♩) that depend on font fallback. The logo is the letter "P".
- *Hierarchy.* Sixteen identical rows in one flat list, six of them dead. Quit sits beside Restore at the same weight. Keep Awake's options show three overlapping timer controls.
- *Wording.* The flyout is called the panel, the dropdown and the flyout in different places. "Start Learning Again" and "Under Show all" do not explain themselves.
- *Saving.* Some settings apply at once and others need "Save shortcuts", "Save kept apps" or "Set time limit". Confirmations are message boxes.
- *Settings navigation* is a column of buttons with no selected state.
- *No motion, depth or material.* The flyout is a transparent layered window: no shadow, no system backdrop, no open or close transition.

**Accessibility**

- Light theme: the lime accent used for focus rings and the selected state has about 1.4:1 contrast on white. The switch track, panel border and keyboard-lock window are hard-coded dark values.
- High contrast themes are ignored.
- Caption text is 10–11 px.
- Errors are not announced (no live region). There are no headings, no selected state in navigation, and sliders and color fields have no accessible names.
- The shelf menu is right-click only. Reordering by drag starts on any mouse movement and shows no drop target.
- Decorative glyphs are exposed to screen readers.

**Direction: a new one, on the same foundations**

Keep the model (switches, scenes, journaled restore). Replace the presentation with a Windows 11–native flyout rather than polishing a port of a Mac menu-bar panel.

- *One accent, used for state.* A switch that is on fills its icon tile and its track. Off is quiet. Colour stops being decoration and starts answering "what is Poise changing right now?".
- *Scenes first.* A scene picker and one primary Start/Stop button at the top, with a plain sentence saying what will change.
- *Grouped switches* (Screen, Pointer and keyboard, Sound, Power) with a caption that carries state: "On · Record scene", "On · off in 2 h", "Needs restoring".
- *Windows-managed items leave the list* and become a row of shortcuts.
- *Status in the header, Restore in the footer* with a count. Quit moves to the tray menu.
- *Problems appear where you are*, with Retry and Forget attached.
- *Feedback off-panel:* confirmation pill, countdown, keyboard-lock progress, link consent, themed tray menu.
- *Settings:* navigation with a selected state that collapses to a wrapped bar when narrow; every setting saves on change; shortcuts are captured by pressing them; kept apps are chips with a running-app picker.
- *Themes:* dark, light and high contrast from one token set. All text is at least 4.5:1, control boundaries at least 3:1, focus always visible, targets at least 44 px in the flyout.

Implementation notes for WPF: Segoe Fluent Icons for glyphs; `DwmSetWindowAttribute` for rounded corners, shadow and the Mica/Acrylic system backdrop instead of `AllowsTransparency`; one resource dictionary of tokens swapped per theme; `SystemParameters.HighContrast` mapped to system colors; full control templates for scrollbar, slider, checkbox, radio, text box, menu and tooltip; XAML views with view-models in place of code-built trees, so views are built once (this also removes B1 by construction).

## 5. Plan

Each phase ships on its own and leaves the app releasable. Nothing in a later phase is needed to make an earlier one safe.

**Regression guard (applies to every phase)**

- Before changing behaviour, add a test that pins the current correct behaviour next to the one being fixed.
- Extend the core suite for B2, B3, B4, S1. These need no Windows APIs.
- Add a UI smoke walk that visits every view twice and fails on any unhandled exception (catches B1-class bugs). Capture screenshots per theme and at 100/150/200% and diff them in CI.
- Add UI Automation checks: every interactive element has a name and role, tab order is complete, no element is keyboard-unreachable.
- Journal and preference formats stay readable by the previous version until 1.0; add a version check and migration tests with fixture files from 0.1.2 and 0.2.0.
- Keep `Verify-Release.ps1` green on a real Windows 11 machine for each release, and run the hardware list in `VALIDATION.md` once per phase.

**Phase 0 — stop the bleeding (0.2.1, about a week)**
B1, B2, B3, B5, B12, S1. No visual change. Tests first for each.

*Status, 2026-11-29: complete on `phase/0-stabilize`; green on Windows CI (<https://github.com/yomiade1/poise/actions/runs/46214692787>). Not yet run by hand.*

| Finding | Commit | How it was checked |
|---|---|---|
| B1 | `133ff69` | Reproduced on Windows CI by putting the defect back (`5ba6a5c`, run 46214669883: "already the logical child of another element" in `ShowHome`); the smoke walk passes with the fix. |
| B2 | `6502ffc` | 13 new core checks. Not tried against real Windows state. |
| B3 | `00b7f60` | 11 new core checks; the Settings list and the `forget` command path pass in the Windows smoke walk. |
| B5 | `7eb1d38` | 3 new core checks; row caption and keyboard-reachable reason pass in the Windows smoke walk, in all three layouts. |
| B12 | `4dcbb92`, `8c82439` | 4 new core checks; on Windows CI the handler turned the B1 exception into exit code 3 with no result file. The dialog and the harmless list were not exercised in the running app. |
| S1 | `af8de83` | 17 new core checks covering all three routes; on Windows CI four link commands left the real keyboard lock on. No real microphone was involved. |

- The core suite went from 62 to 110 checks. The B2 and S1 fixes were each removed in turn to confirm their checks fail without them; the B3, B5 and B12 checks call code that did not exist before.
- GitHub Actions started no jobs while the repository was private (every run ended within about four seconds with no runner). It works since the repository was made public; no pipeline fix was needed.
- B2 does not cover a microphone whose default device changed after Poise muted it. The old device is still muted and still owned, so the record is not stale. Turning the switch on for the new device would mean either unmuting the old one as a side effect of a mute request, or tracking two devices under one switch, whose records can then be restored separately by timers and leave one muted. It still answers "A previous change needs restoration first"; Restore Everything clears it. Needs a decision before it is changed.
- B12 now ends the app on any unexpected exception after restoring. Failures that are known to be harmless (a cancelled wait, a settings file that cannot be saved, a busy clipboard, a program or Settings page that will not open) are still only reported. This is a behaviour change users will notice if anything else throws; the smoke walk is the guard and must be run on Windows before release.
- S1 keeps a muted microphone or locked keyboard that a link asked to restore, turns its record into an ordinary manual change, and reports it in the flyout. A link can still start Recording Mode, which locks the keyboard if the user put Lock Keyboard in Recording Mode; that belongs to S2 (consent).

**Phase 1 — reliability (0.3)**
R1, R2, R4, R5, R6; B4, B6, B7, B8, B9, B10, B11, B13. Background state snapshot and event subscriptions; typed notifications; DPI-correct placement.

*Status, 2026-11-29: complete on `phase/1-reliability` as far as the list below says; green on Windows CI (<https://github.com/yomiade1/poise/actions/runs/46217272863>, commit `cd9f3f5`). Not yet run by hand.*

| Item | Commit | State | How it was checked |
|---|---|---|---|
| R5, decision 4 | `12edfa2` | Done | 61 core checks, including fixture files in the shape 0.1.2, 0.2.0 and 0.2.1 wrote, each with pending entries under old identifiers. The smoke walk runs on the renamed catalog. No file from a real PC was used. |
| Decision 6 | `602fe73` | Done | 23 core checks with a simulated set of three microphones. No real microphone. |
| B4 | `592076d` | Done | 8 core checks. The flyout's Until buttons were not clicked. |
| B8 | `e9ffddb` | Done | 6 core checks; one existing check edited (see below). A real conflict at startup was not staged. |
| R4 | `193c6b7` | Done, current look | 12 core checks; on Windows CI a problem raised with the flyout closed went to the tray notification call and was waiting in the flyout. Nobody looked at the notification. |
| R1 | `0dbf386` | Safe core | 10 core checks; on Windows CI the background pass cached all six slow switches and each matched a live read. Event subscriptions not done. |
| R2 | `9cf70f2` | Safe core | 6 core checks for the note. Elevated-window detection is source only: on the CI runner everything runs elevated, so nothing is skipped. |
| B6, B7 | `a16c517`, `cd9f3f5` | Done, no reflow; B7 unconfirmed on mixed DPI | 7 core checks on the geometry; on Windows CI both windows were where the geometry puts them, at one scale on one display. |
| B9 | `26ea94f` | Done | On Windows CI the real backdrop window was not click-through and the real spotlight was. No click was sent. |
| B10 | `89a4740` | Done | On Windows CI both event hooks were installed. No focus change was staged. |
| B11 | `8742e34` | Done | On Windows CI the flyout reported it would not hide while its own dialog was open. No dialog was opened. |
| B13 | `fca5a07` | Done | On Windows CI a file that is not a picture, a missing file and a real PNG were each reported correctly on the backdrop page. |
| R6 | `5c97ec8` | Done | 7 core checks for when the sign-in entry is written and removed; on Windows CI the restart registration and a scratch sign-in entry were accepted and removed. No crash or sign-in was staged. |

- The core suite went from 110 to 250 checks. Six of the fixes were removed in turn (decision 6, the rename, the cache's newer-value rule, journal validation, the shortcut modifier rule, the note for a change that left everything out) and the suite failed each time.
- **Existing checks edited: three.** Two changed only the identifier they expect because of the rename: `poise://on/taskbar` now resolves to `"taskbar"` (was `"dock"`), in the alias check and in the `forget` alias check. One changed because B8 reverses what it asserted: the hotkey parsing check asserted that `Ctrl+F1` is refused and now asserts that it parses to `VK_F1`. No check was removed or weakened otherwise.
- **Journal version.** Decision 4 asks for a versioned migration, and the regression guard asks that files stay readable by the previous version. 0.2.1 refuses to start on any journal whose `Version` is not 1, even an empty one. So the journal keeps `Version` 1 for its structure, which has not changed, and records the identifier scheme in a new `Identifiers` member that older versions ignore. The rename is idempotent and runs on every load, because an older version writes the files back without the marker. Preferences use `Version` 2, which no earlier version checks.
- **Decision 6, details that were not spelled out.** Each device is recorded once. The user's own mute request sets one owner and one timer for all held devices. A link or Recording Mode adding the new default joins the owner and timer already there, so a link still cannot bring the end of a mute forward. An unplugged first microphone does not stop the new default from being muted. An interrupted change still blocks.
- **B4, a choice.** An until time chosen while the switch is off is kept in memory and used once by the next turn-on, so the buttons still do something when the switch is off; it is not saved.
- **R2, a choice.** Windows that are not responding are skipped as well as elevated ones, since they are the other way to reach the full one-second wait.
- **R6, a limit.** The one-time sign-in entry is used only with the normal data folder, so a copy run with `--data-dir` (the release script, the smoke walk) never leaves a start-up entry behind.

**Phase 2 — new UI shell (0.4)**
Token-based theme (dark, light, high contrast), full control templates, XAML views, system backdrop and corners, Fluent icons. Flyout and settings rebuilt to the prototype. Reclassify Windows-managed items. Auto-save everywhere. Accessibility pass against WCAG 2.2 AA with Narrator and NVDA.

*Status, 2026-11-29: complete on `phase/2-shell`; green on Windows CI (<https://github.com/yomiade1/poise/actions/runs/46220765040>, commit `6eab0c6`). Not yet run by hand, and not yet used with a screen reader or a real high-contrast theme.*

| Item | Commit | How it was checked |
|---|---|---|
| Inventory of the 0.3.0 interface | `a522e8c`, ticked in `6eab0c6` | `docs/PHASE-2-INVENTORY.md`: 78 lines, all present in 0.4.0; moved, renamed and changed ones are marked. |
| Shortcut rule (owner's clarification of B8) | `cf3eb23` | 4 core checks written first; 3 existing checks edited. Entered through Settings on Windows CI. |
| Tokens, three themes, control templates, keyboard-lock window | `86324bd` | 6 core checks on the token files; on Windows CI the live colours of all three themes, and no default-styled control in any view. |
| Flyout: structure, captions, chrome, transitions, view-model | `c732eeb`, `d6b1c91` | 5 core checks on captions; on Windows CI rows, state through a UI Automation toggle, Recording Mode, the attention card, DWM attributes accepted, transitions run. |
| Settings: navigation, reflow, save on change, shortcut entry, kept apps, reorder | `15c796c` | On Windows CI: each read back from the settings file; nothing sticks out at 480 wide; focus after a move; the drop line. |
| Accessibility | `c732eeb`, `d6b1c91`, `15c796c` | On Windows CI, in every view and theme: names, list names, no glyph as text, keyboard reach, focus rings, text of at least 12; contrast from the tokens. No screen reader was run. |
| Icons, wording | `86324bd`, `c732eeb`, `15c796c` | Seen in the CI screenshots. |
| 0.3.0 files load unchanged | `6eab0c6` | 7 core checks on a fixture written by 0.3.0's own code. |

- The core suite went from 250 to 272 checks.
- Reclassified: Tray Icons, Night light, Adaptive Color, Do Not Disturb and Headphones are shortcuts into Windows Settings; Screen Saver is an action. Their identifiers, CLI behaviour and place in saved settings are unchanged.
- The order of switches now applies within each group. The saved `Order` list still holds every identifier.
- Phase 3 should know: `FlyoutViewModel` has one Recording Mode card with a marked place for the scene picker; `Attention` and `PendingChange` already work for any journal entry and are the start of the recovery centre; `DesktopApp.Toast` and the WinForms tray menu are untouched placeholders; `Skin.Apply` re-themes every open window, so a HUD or a themed tray menu only needs to use the tokens; `Chrome.Refresh` gives any window corners, border and (with `Chrome.Backdrop`) the system backdrop; `Inspect` holds the view checks to run on any new window; `DesktopApp.CountdownLeft` is what a countdown HUD would show.

**Phase 3 — scenes and feedback (0.5)**
Multiple scenes with migration from Recording Mode; on-screen confirmation, countdown and keyboard-lock progress; state-aware tray icon and themed tray menu; recovery centre; running-app picker; per-display targeting.

*Status, 2026-11-29: complete on `phase/3-scenes` except one part of per-display targeting (a scene's resolution on a display other than the primary one); green on Windows CI (<https://github.com/yomiade1/poise/actions/runs/46224462545>, commit `540ebf2`, the last code commit; later commits on the branch change documents only). Not yet run by hand, and not yet seen in a real notification area, on a second display, or heard with a screen reader.*

| Item | Commit | State | How it was checked |
|---|---|---|---|
| Inventory of Recording Mode and the replaced parts of 0.4.0 | `1edcda4`, ticked in `a0075f1` | Done | `docs/PHASE-3-INVENTORY.md`: 49 lines, all present in 0.5.0; renamed, moved and changed ones are marked. |
| Scenes in the core, migration, commands and links (decision 2) | `1edcda4` | Done | 59 core checks written with the code (migration 26, rules 24, links 9), including a fixture written by 0.4.0's own `Coordinator` and `FileStore` with Recording Mode interrupted; eight of the fixes were removed in turn and the suite failed for seven (the eighth turned out to be guarded twice). On Windows CI: start, refusal of a second scene, `scenes`, `scene-start`, `scene-stop`, `recording-start`, `recording-stop`, and a link's `scene-stop` on the real keyboard lock. |
| Scene picker, Scenes page, per-scene list on options pages | `d140348` | Done | On Windows CI: pick through the selection pattern, create, rename (and a refused name), fill, start, refuse a second, extend, stop, delete (refused while running, then confirmed), reset a built-in scene, nine scenes wrapping in the picker, each read back from `preferences.json`. |
| On-screen feedback: confirmation, countdown, keyboard-lock progress, problem card | `d140348` | Done | 11 core checks on the wording and placement; on Windows CI each window in three themes through the view checks, with no-activate and topmost styles, the foreground window unchanged, position on the pointer's display, click-through for the confirmation, and what was announced. Confirmations from a shortcut, a link, a timer and a scene; none with the setting off. |
| Tray icon and menu | `d140348` | Done | 7 core checks on state, tooltip and menu lines; on Windows CI 40 drawings (4 states, 2 taskbar colours, 5 sizes) compared pairwise, the menu's automation tree, Invoke on a line, the Windows Forms request path, and the menu while a scene runs. |
| Recovery list | `d140348` | Done | 4 core checks on the lines; on Windows CI a failed display change, a healthy change and an unknown identifier listed with their buttons; Restore now and Forget. |
| Kept apps by name and icon | `d140348` | Done | 2 core checks; on Windows CI the one app with a window on the runner was added by name, kept by process name, and removed. |
| Per-display targeting | `d140348` | Backdrop and spotlight done; scene resolution not | 7 core checks on the choice and its fallback; on Windows CI primary, pointer, all, and a chosen display that does not exist, on a runner with one display. |
| Tray icons with a badge redrawn; a clipped display label shortened | `d247979` | Done | Found in the screenshots of `a0075f1`; the redrawn icons were looked at in the screenshots of `d247979`. |
| Plain error sentences; sliding knob | `d140348` | Done | 4 core checks; on Windows CI no unavailable switch's caption reads like a system error and the detail is on its options page; the knob's position, and a slide sampled part-way. |

| Decision 8: Tiles removed | `540ebf2` | Done | 5 core checks written first and seen to fail, on a settings file saved by 0.4.0's own code with Tiles chosen (`fixtures/0.4.0-tiles`); the smoke walk no longer shows Tiles and asserts the two layouts. |

- The core suite went from 272 to 371 checks.
- **Existing checks edited for decision 8: three**, each of which loaded a file saying `Layout: "Tiles"` and expected Tiles back; each now expects List, which is the migration. They are the 0.1.2 fixture's "settings that were not renamed are unchanged" (its expected layout), "a settings file with no version is treated as the first scheme…", and the 0.3.0 fixture's "settings load with every value". The check that recovers a malformed file from its backup reads the backup raw and still sees Tiles; it is unchanged. Smoke steps changed: the two loops over layouts no longer include Tiles (so no `flyout-tiles` screenshots), and one step asserts that the layouts are List and Compact and that Tiles loads as List.
- **Existing checks edited for scenes: three**, all because Recording Mode is now called the Record scene. `Commands.HotkeyAction("recording")` is expected to be "Record scene" (was "Recording Mode"). The caption of a switch owned by `recording` is expected to be "On · Record scene" (was "On · Recording Mode"), in the caption check and in the 0.3.0 fixture's caption check. No other existing check was touched, none was removed, and the 0.3.0 check that nothing is rewritten or backed up still passes as it was.
- **Where the Record scene is stored (a decision).** The brief asked for a tested migration that turns Recording Mode's settings into the Record scene, with a backup before rewriting. There is no rewrite: the Record scene *is* those settings, still in the same members of `preferences.json`, and the other scenes are in a new member. A file from 0.1.2 to 0.4.0 therefore loads as the Record scene exactly, byte-for-byte untouched if it was already current (0.3.0, 0.4.0), and an earlier version that opens a 0.5.0 file sees its Recording Mode unchanged. The cost: an earlier version that *saves* settings drops Present, Focus and user scenes without a warning (a version bump would have made 0.3.0 and 0.4.0 keep a copy and warn; it would also have rewritten every user's file on first start). The owner may prefer the bump.
- **Record's journal owner is still `recording`** (a decision). Other scenes own as `scene:` and their identifier. This keeps every existing check and every earlier version reading a Record session as its own; ownership is per scene either way.
- **`recording-stop` while another scene runs** reports an error and leaves that scene alone, rather than stopping whatever is running. `scene-stop` stops any scene.
- **Alt-click and the tray menu start the scene picked in the flyout**, which is Record until the user picks another.
- **Esc does not cancel the countdown.** Registering Esc as a hotkey for three seconds would take it from every other app. Cancel is the button on the countdown, or the scene's shortcut pressed again (the countdown says which).
- **Problems that are not failed restores** (a refused link, a shortcut conflict at startup) use the same card without Retry and go away after 45 seconds, since they need no decision.
- Phase 4 should know: links can start and stop scenes (`poise://scene-start/NAME`, `poise://scene-stop`), so consent must name the scene and what it turns on; a link's change is already confirmed on screen as "Requested by a link."; `Hud` is where a consent card belongs (it has the no-focus window, placement and announcement); policy "disable keyboard lock" has to cover scenes that include it; every new string is still inline (`Confirmations`, `TrayState`, `PendingText` and `SystemErrors` hold most of this phase's); the installer is untouched; the tray icon is drawn at run time, so there is no new icon asset to sign or package.

**Phase 4 — trust and distribution (0.6 → 1.0)**
Link consent and policy keys (S2, S4); code signing, pinned CI actions, SBOM, checksums; installer that closes and relaunches Poise, with progress; winget manifest; ARM64; optional signed update check; string resources and first localization.

*Status, 2026-11-29: done on `phase/4-trust` as 0.6.0, items 1–8 of the brief; item 9 (carried-over R1, R3, a scene's resolution on another display) not done. Green on Windows CI, x64 and ARM64 (<https://github.com/yomiade1/poise/actions/runs/46266075931>, commit `1aaf287`, the last code commit; later commits change documents only). Not yet run by hand.*

| Item | Commits | How it was checked |
|---|---|---|
| Inventory of links, commands and installer behaviours; 0.5.0 data fixture | first Phase 4 commit; ticked at the end | `docs/PHASE-4-INVENTORY.md`: 64 lines, all present; changed ones marked. Fixture written by 0.5.0's own `Coordinator` and `FileStore` with a user scene interrupted. |
| S2 link consent | `feat(links)` | Core: what needs asking, the words, remembered allowances (keyed by what a scene turns on), one question at a time, Allow delay, 30 s timeout, rate limit, S1 in every mode. Smoke walk: the card in three themes, no focus, no default, delay, allow once/always/refuse, timeout, modes saved, keyboard on Don't allow only when sent there. |
| S4 policy | `feat(policy)` | Core: each of the seven values from either hive, machine over user, wrong types restrict. Smoke walk: each applied through `ApplyPolicy` and seen in the UI. ADMX/ADML and `docs/POLICY.md` kept in step by a check. The registry itself was not written on the runner. |
| S3 supply chain | `build:` | Actions pinned by SHA (incl. new ones), `permissions: {}` with per-job grants, SBOM (CycloneDX 1.5), `SHA256SUMS.txt`, `UNSIGNED-NOTICE.txt` and `-unsigned` artifact name, provenance attestation in its own job. |
| Installer | `feat(setup)` | `Verify-Release.ps1 -InstallerOnly` on CI keeps every earlier assertion and adds close, relaunch, `--no-launch`, uninstall with close; window stages in three themes via `--smoke`. |
| ARM64 | `build(ci)` | `windows-11-arm` job: core suite native, smoke walk (asserts an Arm64 process and 64-bit struct sizes), installer checks. |
| winget | `build:` | Manifests filled from the build into `artifacts/release/winget`; not validated with `winget` (no winget on the runner); not submitted. |
| Localization | `i18n…`, `test(locale)`, `fix(locale)`, `fix(rtl)` | Every string by key (five areas moved in parallel, English unchanged); the core checks keys both ways; the locale walk (pseudo + RTL, 96 views) on x64 and ARM64, and the installer's window. Its first run found 39 problems: list labels the check misread (fixed in the check, with the reason), a button sticking out at 480 wide (stacked rows now wrap), a cut picture line, and a rounding artefact. In the pictures I also found mirrored hex codes in RTL and the product name cut in Settings; both fixed, and the check now catches the second kind. |
| Update check | `feat(update)` | Scaffolding only; 9 checks including "no network API in any source file". |

- The core suite went from 371 to 491 checks. **No existing check was edited.** The string move kept every English sentence identical, so the literal comparisons in the core suite and the smoke walk pass as they were. Smoke steps added before consent existed now run with links set to "allow without asking" (the walk says so) and the new consent steps run in the default "ask" mode; the walk resets the link rate limit between groups of links, since it opens more in a few seconds than a person would.
- **Decisions the owner may want to review:**
  1. A link-started scene **leaves Lock Keyboard out** rather than refusing the whole scene (S1 forbade a link locking the keyboard; before 0.6.0 a link could start a scene that did).
  2. Consent timeout 30 s, Allow delay 1.5 s, rate limit 5 links per 10 s (refused ones count too), one question at a time.
  3. "Always allow" for a scene is tied to what the scene turns on; changing the scene's switches or resolution asks again.
  4. With links off, links are ignored **silently** (logged only), so a page cannot make Poise say anything.
  5. `DisableAutomation` still allows `show`, `settings` and `quit` (the installer needs `quit`).
  6. A policy value of the wrong type counts as set (restricts); an unreadable `LinkMode` counts as `Off`.
  7. A quiet install without `--close-app` still refuses while Poise runs, as before; winget's manifest uses `--quiet --close-app`.
  8. The installer starts Poise again after an upgrade only if it closed it.
  9. Built-in scene names (Record, Present, Focus) stay English in every language, since scripts and links name them. The default name of a new user scene ("New scene") does follow the language.
  10. The x64 job builds both architectures; the ARM job tests the ARM64 binaries it built (cross-compiled), not a build made on ARM.
- **Not done:** R1 event subscriptions, R3 spotlight cost, a scene's resolution on a non-primary display. Each was optional and was skipped rather than rushed.

**Decisions (made 2026-11-28)**

1. Direction: adopt the prototype's new shell.
2. Recording Mode becomes one of several scenes (Record, Present, Focus, plus user-created). Existing settings and CLI commands keep working.
3. `poise://` links ask before changing anything by default; settings offer "allow without asking" and "off".
4. Rename the Mac-era identifiers on disk (`dock`, `menuBar`, `airPods`, `nightShift`, `trueTone`) with a tested migration. Old names stay accepted as aliases on the CLI and in links. Journals and preferences from 0.1.2 and 0.2.0 must still load. Scheduled for Phase 1 alongside the preference/journal version checks (R5). **Done in 0.3.0 (`12edfa2`): `taskbar`, `trayIcons`, `headphones`, `nightLight`, `adaptiveColor`.**
5. Delivery: stacked branches, no pull requests. Each phase is pushed to `phase/N-name`, branched from the previous phase's branch. CI runs on `phase/**` pushes so every phase is built and tested on Windows. Everything is merged to `main` at the end, on the owner's say-so.
6. Decided 2026-11-28, scheduled for Phase 1: when the default microphone changes after Poise muted one, a later mute request mutes the new default as well and Poise remembers both devices. Turning the switch off, a timer ending, or Restore unmutes both together. A mute request never unmutes any device. This closes the case B2 left open in 0.2.1; until then that case still answers "A previous change needs restoration first". **Done in 0.3.0 (`602fe73`).**
7. Decided 2026-11-29: the order of switches stays as it is: fixed groups (Screen, Pointer and keyboard, Sound, Power), with the user's own order inside each group. No change.
8. Decided 2026-11-29: the flyout keeps the List and Compact layouts; Tiles is dropped. A saved `Layout: "Tiles"` from any earlier version loads as List, without an error and without losing other settings. **Done in 0.5.0.**
