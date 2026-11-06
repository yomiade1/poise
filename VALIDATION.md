# Validation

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
