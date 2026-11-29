# Managing Poise with policy

An administrator can restrict Poise for a PC or for a user. Poise reads the values below once, when it starts,
and never writes them. Policy always wins over what the user chose, and each restricted control is shown
disabled with the reason ("Managed by your organization.").

- Computer: `HKEY_LOCAL_MACHINE\Software\Policies\Poise`
- User: `HKEY_CURRENT_USER\Software\Policies\Poise`

A value set for the computer wins over the same value set for the user. Poise is a 64-bit program and reads the
64-bit view of the registry. Restart Poise after changing a value.

A Group Policy template is in `packaging/policy`: copy `Poise.admx` to `%SystemRoot%\PolicyDefinitions` (or your
domain's central store) and `en-US\Poise.adml` to its `en-US` folder. The settings then appear under
*Administrative Templates > Poise*, for both Computer and User Configuration.

| Value | Type | Effect when set |
|---|---|---|
| `DisableLinks` | `REG_DWORD` | `1`: every `poise://` link is ignored, whatever the user chose. Wins over `LinkMode`. |
| `LinkMode` | `REG_SZ` | `Ask`, `Allow` or `Off` (any letter case): forces what happens when a `poise://` link is opened, and the user cannot change it. `Ask` shows what the link wants and waits; `Allow` runs links without asking; `Off` ignores them. A value Poise cannot read counts as `Off`. |
| `DisableKeyboardLock` | `REG_DWORD` | `1`: Lock Keyboard cannot be turned on, from the flyout, a shortcut, the command line or a scene. A scene that includes it starts without it and says so. A keyboard that is already locked can still be unlocked. |
| `DisableAutomation` | `REG_DWORD` | `1`: `Poise.exe --command …` and the named pipe refuse every command except `show`, `settings` and `quit`. (Those three only do what the tray icon offers; the installer uses `quit` to close Poise before an upgrade.) Links are governed by the two values above. |
| `DisableResolutionChange` | `REG_DWORD` | `1`: a scene never changes the display resolution. A scene that asks for one starts without it and says so. |
| `LockSettings` | `REG_DWORD` | `1`: settings are shown but cannot be changed, in the Settings window and on each switch's options page. Switches and scenes can still be used. |
| `DisableUpdateCheck` | `REG_DWORD` | `1`: Poise never checks for a newer version and does not offer the setting. (The check is off by default in any case.) |

Notes

- For the `REG_DWORD` values, `0` or absent means not restricted. A value of the wrong type that is present and
  not empty counts as set, so a mistyped restriction restricts instead of silently doing nothing.
- No policy can widen what a link may do. In every mode a link can never unmute the microphone, lock or unlock
  the keyboard, quit Poise, forget a pending change, or carry command-line options.
- What is in force is written to Poise's log at startup and included in the diagnostic report (Settings, About).

Example (computer-wide, from an elevated prompt):

```
reg add HKLM\Software\Policies\Poise /v LinkMode /t REG_SZ /d Ask /f
reg add HKLM\Software\Policies\Poise /v DisableKeyboardLock /t REG_DWORD /d 1 /f
```
