# Validation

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
