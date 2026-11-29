# Phase 4 inventory — links, commands and the installer as they are in 0.5.0

Written before Phase 4 changed anything (from `38be61e`), so that nothing is lost on the way to 0.6.0. Each line
is something 0.5.0 does. The box is ticked once the same thing has been found in 0.6.0; a note says where it
changed. Lines are numbered so the status table at the end can refer to them.

## A. `poise://` links

Parsed by `Commands.FromUri`, run by `DesktopApp.Execute` with `fromLink`.

- [ ] A1. A link launch is `Poise.exe --uri "<link>"` and nothing else; any other argument beside it is refused before anything is read or written (`Commands.IsUriLaunch`).
- [ ] A2. A link never writes a file or prints to a console (`Output`).
- [ ] A3. `poise://show` opens the flyout.
- [ ] A4. `poise://settings` opens Settings.
- [ ] A5. `poise://status` and `poise://list` change nothing.
- [ ] A6. `poise://scenes` changes nothing.
- [ ] A7. `poise://on/ID`, `poise://off/ID`, `poise://toggle/ID` for a switch, by current identifier or pre-0.3.0 alias, in any letter case.
- [ ] A8. `?minutes=N` (0 to 10080) on `on`, `toggle`, `scene-start`, `recording-start`; refused elsewhere or out of range.
- [ ] A9. `poise://scene-start/NAME` by name or identifier; a name starting with a dash, containing a slash or too long is refused.
- [ ] A10. `poise://scene-stop` stops whichever scene runs.
- [ ] A11. `poise://recording-start` and `poise://recording-stop` mean the Record scene; `recording-stop` while another scene runs is an error.
- [ ] A12. `poise://restore` restores everything a link may restore.
- [ ] A13. Never: `off/microphone`, `toggle/microphone` (S1).
- [ ] A14. Never: `on`/`off`/`toggle` of `keyboardLock` (S1).
- [ ] A15. Never: `quit`, `forget`, or any command not on the list ("Links cannot run …").
- [ ] A16. A link's `restore`, `scene-stop` and `recording-stop` leave a muted microphone muted and a locked keyboard locked, turn those records into the user's own, and say so (S1).
- [ ] A17. A link cannot add, shorten or clear the timer of an existing microphone mute, nor take it over from a scene (S1).
- [ ] A18. A path on a command that takes none is refused ("unexpected path").
- [ ] A19. A refused link is logged and reported ("A poise:// link was refused: …"); a link whose command fails is reported ("A poise:// link: …").
- [ ] A20. A change a link made is confirmed on screen with "Requested by a link."

## B. Command line and the pipe

`Poise.exe --command NAME [ID] [--minutes N] [--output FILE] [--data-dir DIR] [--once]`. A second process forwards
to the running one over a current-user-only named pipe with bounded frames; with none running, a background host
is started first.

- [ ] B1. `show`, `settings`.
- [ ] B2. `list`, `status` (and the undocumented `recording-status`): the full JSON reply, changing nothing.
- [ ] B3. `on ID`, `off ID`, `toggle ID`, with `--minutes`.
- [ ] B4. `scenes`: every scene with `Id`, `Name`, `builtIn`, `switches`, `countdown`, `minutes`, `resolution`, `shortcut`, `running`.
- [ ] B5. `scene-start NAME [--minutes N]`, `scene-stop`.
- [ ] B6. `recording-start [--minutes N]`, `recording-stop`.
- [ ] B7. `restore`.
- [ ] B8. `forget ID` for any identifier in the journal.
- [ ] B9. `quit` restores, then exits.
- [ ] B10. An unknown command answers with the list of commands (`Commands.Known`).
- [ ] B11. Reply members: `ok`, `error`, `note`, `recording`, `end`, `scene`, `sceneName`, `sceneEnd`, `scenes`, `switches` (`Id`, `Name`, `state`), `pending`. Keys and identifiers are English and do not change with the display language.
- [ ] B12. Exit code 0 on success, 2 when the command ran and reported an error, 1 when startup failed, 3 after an unexpected failure.
- [ ] B13. `--output FILE` writes the reply; the reply is also printed to the calling console.
- [ ] B14. `--data-dir DIR` uses another data folder (and so another instance and pipe).
- [ ] B15. `--once` runs one command without leaving a host behind.
- [ ] B16. `--background` starts without showing the flyout; `--ready-file FILE` is written once the host is up.
- [ ] B17. `--smoke DIR` runs the UI smoke walk.
- [ ] B18. No arguments: opens the flyout (in the running instance if there is one); Welcome on first run.
- [ ] B19. While Poise is restoring and quitting, commands are refused.
- [ ] B20. The pipe: current user only, one frame of at most 8192 bytes in, five seconds to complete.

## C. Installer (`Poise-Setup.exe`)

- [ ] C1. Per user, no administrator rights; default target `%LOCALAPPDATA%\Programs\Poise`; `--target DIR` chooses another.
- [ ] C2. Refuses Windows before build 22000 and 32-bit Windows.
- [ ] C3. Refuses a drive root and any path through a symbolic link or junction.
- [ ] C4. Refuses a destination that has files and no Poise marker ("not a recognized Poise installation").
- [ ] C5. Refuses an unreadable or unrecognized marker, and marker file names that are not plain names.
- [ ] C6. Refuses to run while Poise from that folder is running, or when it cannot tell. **Changes in 0.6.0: offers to close it.**
- [ ] C7. Refuses while the restoration journal has entries, or cannot be read.
- [ ] C8. Validates and hashes the whole payload before touching the destination; refuses unexpected payload names.
- [ ] C9. Refuses when an unowned file occupies a payload name.
- [ ] C10. Without `--isolated`: refuses when the `poise` protocol, the uninstall entry or the Start menu shortcut belongs to something else.
- [ ] C11. On upgrade: backs the previous installation up to `<target>.backup-<time>.zip` and keeps only the newest backup it recognizes as its own.
- [ ] C12. Marker first: `poise-install.json` lists every file (and, while installing, the previous version's as `Pending`), so an interrupted install can be retried or uninstalled.
- [ ] C13. Each file is written to a temporary name, verified against its hash, then moved into place.
- [ ] C14. Removes files the previous version installed and this one does not ship, unless the user changed them.
- [ ] C15. Copies itself into the target as the uninstaller.
- [ ] C16. Without `--isolated`: Start menu shortcut, uninstall entry (with `QuietUninstallString`), `poise://` protocol registration with `PoiseOwner`.
- [ ] C17. `--isolated`: files only, no shortcut, registry or protocol (kept if the previous install had them).
- [ ] C18. `--uninstall`: removes owned files whose hash still matches; modified files and files it does not own are preserved and reported; removes its own backups, the marker, and the folder if empty.
- [ ] C19. Uninstall removes the shortcut, uninstall entry, protocol and the start-with-Windows value only when they still point at this installation.
- [ ] C20. Uninstall from inside the target re-runs from a temporary copy; stale temporary copies are removed later.
- [ ] C21. `--quiet`: no window. `--error-file FILE`: the failure is written there. Exit code 0 or 1.
- [ ] C22. The window: product, version, target, one Install/Uninstall button, a status line, failures in a message box; starts Poise after installing. **Changes in 0.6.0: themed window with progress.**
- [ ] C23. User data (`%LOCALAPPDATA%\Poise`) is never touched by install or uninstall.
- [ ] C24. Every installer assertion in `tests/Verify-Release.ps1` (extracts, runs independently, reinstall keeps one backup, uninstall removes owned and preserves unowned files).
