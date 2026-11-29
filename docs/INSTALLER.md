# The installer

`Poise-Setup-x64.exe` and `Poise-Setup-arm64.exe` install Poise for the current user, without administrator
rights, into `%LOCALAPPDATA%\Programs\Poise`. Each contains the app and the .NET runtime for its architecture.
The x64 installer also works on Windows 11 on ARM, where the app then runs emulated; use the ARM64 one there.

## What it does

- Checks everything before changing anything: the destination, the files it is about to copy (each is hashed
  first), and that the `poise://` registration, the uninstall entry and the Start menu shortcut are not someone
  else's.
- If Poise is running from that folder, **offers to close it**. Setup never ends Poise: it asks it to quit
  through Poise's own command pipe (`Poise.exe --command quit`), Poise puts back everything it changed and exits
  by itself, and after the install it is started again in the notification area. If Poise does not close
  (it may be asking about a change it could not restore), setup stops and says so, with nothing changed.
- Refuses while Poise still has changes waiting to be restored.
- Keeps a zip of the previous version beside the installation (the newest one only).
- Writes its marker (`poise-install.json`) first, so an install that is interrupted can simply be run again,
  or uninstalled.
- Shows progress by the amount copied, and any failure in the window with the reason and a Try again button.
- Uninstalling removes only the files setup installed and has not seen change, and only the shortcut, uninstall
  entry and `poise://` registration that still point at this installation. Settings and the restoration journal
  in `%LOCALAPPDATA%\Poise` are never touched.

The window follows Windows: dark, light or a high contrast theme. Everything in it can be reached and operated
with the keyboard, and what happens is announced to screen readers.

## Command line

```
Poise-Setup-x64.exe [--quiet] [--close-app] [--no-launch] [--target FOLDER] [--uninstall] [--isolated] [--error-file FILE]
```

| Switch | Meaning |
|---|---|
| `--quiet` | No window and no questions. Exit code `0` on success, `1` on any failure. |
| `--close-app` | With `--quiet`: if Poise is running, ask it to close first (it restores everything it changed) and start it again afterwards. Without this switch a quiet run refuses while Poise is running, as earlier versions did. |
| `--no-launch` | Do not start Poise again after `--close-app`. |
| `--target FOLDER` | Install to, or remove from, this folder instead of the default. |
| `--uninstall` | Remove Poise. The uninstall entry in Windows Settings runs this. |
| `--isolated` | Files only: no Start menu shortcut, no uninstall entry, no `poise://` registration. For portable copies and tests. |
| `--error-file FILE` | Write the reason for a failure to this file. |
| `--help`, `/?` | Show this list. |

Silent install or upgrade, as winget does it: `Poise-Setup-x64.exe --quiet --close-app`.
Silent uninstall: `"%LOCALAPPDATA%\Programs\Poise\Poise-Setup.exe" --uninstall --quiet --close-app` (this is the
`QuietUninstallString` with `--close-app` added).

Two more switches exist for testing and are not meant for deployment: `--data-dir FOLDER` (the data folder of
the Poise to close, when it is not the default) and `--smoke FOLDER` (shows every stage of the window in each
theme, checks and pictures them, and installs nothing).
