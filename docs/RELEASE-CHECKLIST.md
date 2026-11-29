# Before 1.0: what still needs a person, and what the owner must supply

Everything in Poise up to 0.6.0 was written on Linux and proved on GitHub's hosted Windows runners (x64 and
ARM64): the core suite, the UI smoke walk, the locale walk, the installer checks. **Nobody has yet run any
version by hand on a Windows 11 PC.** The hosted runners have one display at 100%, no microphone, no audio
output, run everything elevated, show their notification area to nobody, and are never in a high-contrast
theme. This list collects, in the order to do them, every "not run, needs a real Windows 11 machine" item
from `VALIDATION.md` for all five phases. Tick each on real hardware before a 1.0 release.

## A. What the owner must supply or decide

1. **A code-signing certificate**, and where signing runs (`docs/SIGNING.md`). Until then every build is
   unsigned and says so.
2. **The first language** to translate into (`docs/LOCALIZATION.md`), and a speaker of it to review.
3. **The update check**: whether Poise should ever offer one. It is scaffolding only, off and hidden, and no
   code that touches the network is shipped (`src/Poise.Core/UpdateCheck.cs`). Enabling it needs a manifest
   URL, a signing key for the manifest, and a change to the "no network requests" promise in the README.
4. **winget**: the package identifier, publisher name and license in `packaging/winget/` (and so a `LICENSE`
   file for the repository), then whether to submit (`packaging/winget/README.md`).
5. Decisions made on the owner's behalf during the phases and listed in `docs/REVIEW-AND-PLAN.md` under each
   phase's notes; the Phase 4 ones are at the end of that file.

## B. On one ordinary Windows 11 PC (x64), first

1. Build and run the release script: `./Build.ps1 -Test -Publish`, then `./tests/Verify-Release.ps1` (all of
   it, not `-InstallerOnly`), then `./tests/Smoke.ps1`. Look at the screenshots it writes.
2. Install with `Poise-Setup-x64.exe` from a browser download, by double-click. Note what SmartScreen and the
   antivirus say (unsigned today). Check the Start menu shortcut, the entry in Settings > Apps, and that
   `poise://show` typed in the Run box opens the flyout.
3. **Upgrade with Poise running**: turn something on, run the installer, choose "Close Poise and continue".
   The change must be restored, the progress must move, and Poise must be back in the notification area.
   Repeat with a restore that cannot succeed (see C5) and read what setup says.
4. Uninstall from Settings > Apps with Poise running. Settings and the journal must still be in
   `%LOCALAPPDATA%\Poise`.
5. Upgrade over a real data folder from an earlier version (0.2.1 or later) with something pending; then start
   the earlier version again on the same folder.
6. The flyout and every Settings page by keyboard alone: Tab order, arrow keys, Esc and the back button from an
   options page, the row context menu, drag reorder with a mouse and with touch, shortcut entry with real key
   presses including Win and Alt.
7. Scenes: pick each, start it, try to start another from the flyout, a shortcut, the tray menu and a link, and
   read the refusal; make, rename and delete a scene; Alt-click the tray icon; watch a countdown with the
   flyout closed and cancel it both ways; let a scene reach its time limit.
8. The tray icon in each state on a dark and a light taskbar; its menu with the mouse and with the keyboard
   (Win+B, Enter, Shift+F10, arrow keys); the icon in the overflow area.
9. On-screen feedback over a bright window and a dark one: is the confirmation readable, is 2.8 seconds
   enough, does the countdown or the problem card get in the way. Click Cancel, Retry now and "Unlock with
   mouse" with a real mouse while another app has focus, and check focus stays with that app.
10. Mute the microphone with a shortcut while typing in another app: typing must not be interrupted. Lock the
    keyboard; unlock with Esc five times and with the mouse.
11. Kill `Poise.exe` after a minute with the microphone muted and watch Windows start it again; sign out and
    in with a change pending and "Start with Windows" off; force an unexpected exception to see the dialog.

## C. Link consent and policy (new in 0.6.0)

1. From a browser, open `poise://on/keepAwake?minutes=5`. The browser's own prompt, then Poise's card: it must
   not take focus (keep typing in the address bar or a password field while it appears — nothing typed may
   answer it), Allow must be unavailable for a moment, and it must go away by itself after 30 seconds.
2. Press the open-Poise shortcut while the card is up: the keyboard must land on "Don't allow"; Esc refuses.
3. "Always allow this action", then the same link again (no card), then remove it in Settings > Links and
   automation and try again (card).
4. `poise://scene-start/present` for a scene that includes Lock Keyboard: the card must say it is left out,
   and the keyboard must not lock. With the microphone muted: `poise://restore` and `poise://scene-stop` must
   leave it muted.
5. A page that opens twenty links in a loop: at most five are listened to, one card at a time.
6. Policy: set each value in `docs/POLICY.md` under `HKLM\Software\Policies\Poise` (and once under `HKCU`),
   restart Poise, and check the control is disabled with its reason and the thing itself is refused. Load
   `packaging/policy/Poise.admx` into the Group Policy editor and check the seven settings appear and write
   the documented values. "Start with Windows" refused by policy was never staged either.
7. Narrator and NVDA on the consent card and on a managed (locked) Settings page.

## D. Hardware the runners do not have

1. **A microphone and speakers**: mute, restore, timers. Two microphones: mute, change the default in Sound
   settings, mute again, then off; separately with a timer; unplug the first while muted. Make a restore fail
   (mute, unplug, restore) and use the card's Retry now and Details. Switch the output device while alert
   sounds are muted.
2. **Two displays, at different scales** (and 100/150/200% on one): the flyout on each in turn; Settings at 480
   wide on the smaller; a 1366×768 display at 125%; backdrop and spotlight on each display choice; unplug the
   chosen display; a scene with a resolution (it changes the primary display only); undock during a scene.
3. **A PC that is not elevated** with an elevated window open (Task Manager) while turning on Hide Other Apps.
4. **Windows 11 on ARM**: install `Poise-Setup-arm64.exe` and repeat B2–B4 and B8. (CI runs the core suite,
   both walks and the installer checks on an ARM64 runner; nobody has looked at it on an ARM PC.)
5. The flyout over a busy desktop with transparency effects on and off; Windows 11 before 22H2 for the solid
   fallback; an Explorer restart while desktop icons or the taskbar are hidden; a WebP picture without the
   codec; HDR; Remote Desktop; virtual desktops.
6. Measure the pointer spotlight's CPU use on a 4K display (R3 is not done).

## E. Accessibility

1. Narrator and NVDA through the flyout, every Settings page, a confirmation, the countdown, the problem card,
   the consent card, the keyboard-lock window, the tray menu, the scene picker and the installer.
2. Each built-in high-contrast theme, turned on while Poise is running and before it starts: flyout, Settings,
   feedback windows, tray icon, installer.
3. Text at 200% scale and with Windows' text size raised; animation effects turned off in Windows.

## F. Localization, when a language is added

1. On a PC set to that display language: every view, with a speaker of the language (`docs/LOCALIZATION.md`).
2. One right-to-left language end to end, or at least `Poise.exe --rtl`, looked at by a person: mirrored
   layouts were pictured and checked for fit, never judged.
3. A regional format different from the language (for example English text with German dates and numbers).

## G. Release mechanics

1. Signed build made on the signing machine; `Get-AuthenticodeSignature` valid for both installers and for
   `Poise.exe` inside both zips; `SHA256SUMS.txt`, the SBOM and the provenance attestation published with them
   (`gh attestation verify`).
2. `winget validate` on the generated manifests, and a local `winget install --manifest` on a clean PC, before
   any submission.
3. Merge `phase/4-trust` to `main` (the phases are stacked; nothing has been merged or tagged), tag, and
   create the release — all by the owner.
