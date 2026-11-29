# Phase 4 inventory — links, commands and the installer as they are in 0.5.0

Written before Phase 4 changed anything (`docs: inventory…`, the first Phase 4 commit) (from `38be61e`), so that nothing is lost on the way to 0.6.0. Each line
is something 0.5.0 does. The box is ticked once the same thing has been found in 0.6.0; a note says where it
changed. Lines are numbered so the status table at the end can refer to them.

## A. `poise://` links

Parsed by `Commands.FromUri`, run by `DesktopApp.Execute` with `fromLink`.

- [x] A1. A link launch is `Poise.exe --uri "<link>"` and nothing else; any other argument beside it is refused before anything is read or written (`Commands.IsUriLaunch`). — unchanged.
- [x] A2. A link never writes a file or prints to a console (`Output`).
- [x] A3. `poise://show` opens the flyout. Read-only: never asks.
- [x] A4. `poise://settings` opens Settings. Read-only: never asks.
- [x] A5. `poise://status` and `poise://list` change nothing. Read-only: never asks.
- [x] A6. `poise://scenes` changes nothing. Read-only: never asks.
- [x] A7. `poise://on/ID`, `poise://off/ID`, `poise://toggle/ID` for a switch, by current identifier or pre-0.3.0 alias, in any letter case. **Changed in 0.6.0: asks first by default** (Settings → Links and automation: ask / allow / off); a toggle is asked about as what it would do and runs exactly that.
- [x] A8. `?minutes=N` (0 to 10080) on `on`, `toggle`, `scene-start`, `recording-start`; refused elsewhere or out of range.
- [x] A9. `poise://scene-start/NAME` by name or identifier; a name starting with a dash, containing a slash or too long is refused. **Changed: asks first, naming the scene and what it turns on; a link-started scene leaves Lock Keyboard out.**
- [x] A10. `poise://scene-stop` stops whichever scene runs. **Changed: asks first when there is something to stop.**
- [x] A11. `poise://recording-start` and `poise://recording-stop` mean the Record scene; `recording-stop` while another scene runs is an error. **Changed: asks first, as for A9/A10.**
- [x] A12. `poise://restore` restores everything a link may restore. **Changed: asks first when something would be restored.**
- [x] A13. Never: `off/microphone`, `toggle/microphone` (S1).
- [x] A14. Never: `on`/`off`/`toggle` of `keyboardLock` (S1).
- [x] A15. Never: `quit`, `forget`, or any command not on the list ("Links cannot run …").
- [x] A16. A link's `restore`, `scene-stop` and `recording-stop` leave a muted microphone muted and a locked keyboard locked, turn those records into the user's own, and say so (S1).
- [x] A17. A link cannot add, shorten or clear the timer of an existing microphone mute, nor take it over from a scene (S1).
- [x] A18. A path on a command that takes none is refused ("unexpected path").
- [x] A19. A refused link is logged and reported ("A poise:// link was refused: …"); a link whose command fails is reported ("A poise:// link: …"). Also: links are rate-limited (5 in 10 s); with links off they are ignored without a message.
- [x] A20. A change a link made is confirmed on screen with "Requested by a link." Unchanged once allowed.

## B. Command line and the pipe

`Poise.exe --command NAME [ID] [--minutes N] [--output FILE] [--data-dir DIR] [--once]`. A second process forwards
to the running one over a current-user-only named pipe with bounded frames; with none running, a background host
is started first.

- [x] B1. `show`, `settings`. Allowed even with the DisableAutomation policy.
- [x] B2. `list`, `status` (and the undocumented `recording-status`): the full JSON reply, changing nothing.
- [x] B3. `on ID`, `off ID`, `toggle ID`, with `--minutes`.
- [x] B4. `scenes`: every scene with `Id`, `Name`, `builtIn`, `switches`, `countdown`, `minutes`, `resolution`, `shortcut`, `running`.
- [x] B5. `scene-start NAME [--minutes N]`, `scene-stop`.
- [x] B6. `recording-start [--minutes N]`, `recording-stop`.
- [x] B7. `restore`.
- [x] B8. `forget ID` for any identifier in the journal.
- [x] B9. `quit` restores, then exits. Allowed even with the DisableAutomation policy; the installer uses it to close Poise.
- [x] B10. An unknown command answers with the list of commands (`Commands.Known`). Every other command is refused when policy sets DisableAutomation.
- [x] B11. Reply members: `ok`, `error`, `note`, `recording`, `end`, `scene`, `sceneName`, `sceneEnd`, `scenes`, `switches` (`Id`, `Name`, `state`), `pending`. Keys and identifiers are English and do not change with the display language. Keys and identifiers stay English whatever the language (only `error`/`note` text comes from the string file).
- [x] B12. Exit code 0 on success, 2 when the command ran and reported an error, 1 when startup failed, 3 after an unexpected failure.
- [x] B13. `--output FILE` writes the reply; the reply is also printed to the calling console.
- [x] B14. `--data-dir DIR` uses another data folder (and so another instance and pipe).
- [x] B15. `--once` runs one command without leaving a host behind.
- [x] B16. `--background` starts without showing the flyout; `--ready-file FILE` is written once the host is up.
- [x] B17. `--smoke DIR` runs the UI smoke walk.
- [x] B18. No arguments: opens the flyout (in the running instance if there is one); Welcome on first run.
- [x] B19. While Poise is restoring and quitting, commands are refused.
- [x] B20. The pipe: current user only, one frame of at most 8192 bytes in, five seconds to complete.

## C. Installer (`Poise-Setup.exe`)

- [x] C1. Per user, no administrator rights; default target `%LOCALAPPDATA%\Programs\Poise`; `--target DIR` chooses another.
- [x] C2. Refuses Windows before build 22000 and 32-bit Windows.
- [x] C3. Refuses a drive root and any path through a symbolic link or junction.
- [x] C4. Refuses a destination that has files and no Poise marker ("not a recognized Poise installation").
- [x] C5. Refuses an unreadable or unrecognized marker, and marker file names that are not plain names.
- [x] C6. Refuses to run while Poise from that folder is running, or when it cannot tell. **Changed: the window offers "Close Poise and continue"; quiet runs do so with `--close-app` and restart Poise afterwards (`--no-launch` to not). Without `--close-app` a quiet run still refuses.**
- [x] C7. Refuses while the restoration journal has entries, or cannot be read.
- [x] C8. Validates and hashes the whole payload before touching the destination; refuses unexpected payload names.
- [x] C9. Refuses when an unowned file occupies a payload name.
- [x] C10. Without `--isolated`: refuses when the `poise` protocol, the uninstall entry or the Start menu shortcut belongs to something else.
- [x] C11. On upgrade: backs the previous installation up to `<target>.backup-<time>.zip` and keeps only the newest backup it recognizes as its own.
- [x] C12. Marker first: `poise-install.json` lists every file (and, while installing, the previous version's as `Pending`), so an interrupted install can be retried or uninstalled.
- [x] C13. Each file is written to a temporary name, verified against its hash, then moved into place.
- [x] C14. Removes files the previous version installed and this one does not ship, unless the user changed them.
- [x] C15. Copies itself into the target as the uninstaller.
- [x] C16. Without `--isolated`: Start menu shortcut, uninstall entry (with `QuietUninstallString`), `poise://` protocol registration with `PoiseOwner`. `QuietUninstallString` now ends `--quiet --close-app`.
- [x] C17. `--isolated`: files only, no shortcut, registry or protocol (kept if the previous install had them).
- [x] C18. `--uninstall`: removes owned files whose hash still matches; modified files and files it does not own are preserved and reported; removes its own backups, the marker, and the folder if empty.
- [x] C19. Uninstall removes the shortcut, uninstall entry, protocol and the start-with-Windows value only when they still point at this installation.
- [x] C20. Uninstall from inside the target re-runs from a temporary copy; stale temporary copies are removed later.
- [x] C21. `--quiet`: no window. `--error-file FILE`: the failure is written there. Exit code 0 or 1. Plus `--close-app`, `--no-launch`, `--help` (docs/INSTALLER.md).
- [x] C22. The window: product, version, target, one Install/Uninstall button, a status line, failures in a message box; starts Poise after installing. **Changed: themed window (dark/light/high contrast), progress by bytes, failures shown in the window with Try again; checked by `--smoke` in every stage and theme.**
- [x] C23. User data (`%LOCALAPPDATA%\Poise`) is never touched by install or uninstall.
- [x] C24. Every installer assertion in `tests/Verify-Release.ps1` (extracts, runs independently, reinstall keeps one backup, uninstall removes owned and preserves unowned files). All kept; new ones added for close, relaunch, `--no-launch`, uninstall with close, user data kept, and the window.

## Result (0.6.0)

All 64 lines are present in 0.6.0: 20 links, 20 commands, 24 installer behaviours. Changed on purpose: A7, A9–A12
(links ask first by default), C6 and C22 (the installer offers to close Poise and has a themed window with
progress); extended: A19, B1, B9–B11, C16, C21, C24. Nothing was removed. Checked by the core suite (links, S1,
policy), the smoke walk (links and commands on the real app), and `Verify-Release.ps1 -InstallerOnly` on Windows
CI, x64 and ARM64.
