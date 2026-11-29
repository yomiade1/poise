# Validation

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
