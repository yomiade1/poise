# Validation

## Poise 0.2.1 verification

Written 2026-11-28 on Linux. **The 0.2.1 app has not been built or run on Windows.** Read this section as three separate lists.

### Proved by running

- Core regression suite (`tests/Poise.Tests`), run on Linux with the pinned 10.0.403 SDK and `-p:EnableWindowsTargeting=true`: **110 checks passed** (62 existing, unchanged, plus 48 new). It was run after each fix commit and at the branch head; every commit builds with 0 warnings and passes.
- Each fix was taken out in turn and the suite re-run: the new checks for B2 (reconcile), S1 (timer takeover) and S1 (restore and recording-stop) fail without their fix.
- New coverage. B2: a change undone outside Poise can be turned on again; a value changed outside becomes the new baseline; an externally chosen "on" is left alone; a failed attempt that changed nothing can be retried; an intact change is not rewritten; ambiguous interrupted changes, unexplained identity changes and partly undone window sets still block. B3: `forget` resolves `recordingResolution` and identifiers from other versions in any letter case, still resolves aliases, refuses unknown names; Try again restores only the named change; a stuck resolution blocks recording until forgotten and recording works afterwards. B5: an unavailable switch's caption is its reason; all other captions are unchanged. B12: which failures are treated as harmless, and that a journal write failure never is. S1: a link's `restore` and `recording-stop` leave the microphone muted and the keyboard locked; a link cannot add, shorten or clear the timer of an existing mute; the user's own restore, stop, off and timer change still work; a link can still mute, with or without a timer, and manage other switches.

### Reasoned from source or compiled only

- `src/Poise.Desktop` compiles on Linux with `-p:EnableWindowsTargeting=true`, 0 warnings. It cannot start there.
- B1. The cause (three elements reused across `ShowHome` calls) and the fix (they are created with the view) were established by reading. The exception was never observed.
- B3 and B5 in the UI: the Settings pending list with Try again and Forget, the row caption, and the options button's help text and tooltip.
- B12: the handler, the dialog, the restore-then-exit path and exit code 3.
- S1: the three places `App.Execute` passes "this came from a link" to the core.
- `Poise.Setup` was not touched and not built.

### Not run, needs Windows

- **GitHub Actions.** The workflow now triggers on `phase/**` and its actions are pinned to commit SHAs, but no job has ever started for this repository: every run so far (four on `main` from 2026-11-18 and each push to `phase/0-stabilize`) ends within about four seconds of creation with no runner, no steps and no log, for both the `windows-latest` job and the new `ubuntu-latest` job. That points at the account's or repository's Actions settings (for a private repository, usually billing or a spending limit) rather than the workflow. Example: <https://github.com/yomiade1/poise/actions/runs/46172436066>.
- `Build.ps1 -Test -Publish` on Windows.
- `tests/Smoke.ps1` (new). It runs the extended `--smoke` walk: home, a detail view, home, Show all, Show less, every switch's options twice, each layout twice, every settings page twice. It checks that an unavailable switch shows its reason in a row and on a keyboard-reachable control, that an unknown pending change is offered Try again and Forget and can be forgotten from the command path, and that `poise://restore`, `recording-stop`, `off` and `toggle` leave the real keyboard lock on. Any unhandled exception ends the process with a non-zero exit code and no `smoke-result.json`. It has never run.
- `tests/Verify-Release.ps1` (one new assertion for the smoke result) and the hardware list from 0.2.0 below.
- By hand: Esc and the back button from a detail view; the shelf context menu; Narrator reading an unavailable row; a real `poise://restore` from a browser with the microphone muted.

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
