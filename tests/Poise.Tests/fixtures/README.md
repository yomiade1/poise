# Data fixtures

Files in the shape each released version wrote to `%LOCALAPPDATA%\Poise`, used by the migration checks in
`Program.cs`. They are hand-built from the `Preferences`, `Journal` and `JournalEntry` classes at each release
(`90a7063` for 0.1.2, `564ca23` for 0.2.0, `09ef0a6` for 0.2.1), not copied from a real PC.

- 0.1.2: journal entries have no `Created`; the microphone identity is one endpoint ID with a one-character value.
- 0.2.0: `Created` added; the microphone identity can be several endpoint IDs joined with `|`, one bit each.
- 0.2.1: same shape as 0.2.0; a failed `recordingResolution` change and an identifier from another version can be pending.
- 0.3.0: written by 0.3.0's own `FileStore.Save` (`077df83`): settings `Version` 2, journal `Identifiers` 2, the renamed identifiers, a shelf, a shortcut that 0.4.0's stricter rule refuses (`Alt+T`), and two pending changes.
- 0.4.0: written by 0.4.0's own code (`981edf1`): its `Preferences`, saved by its `FileStore.Save`, and a journal left by its `Coordinator` after the user turned Dark Mode on for 90 minutes and then started Recording Mode (five switches, a time limit, a resolution, a changed shortcut) and the session was interrupted. The format is the same as 0.3.0's. 0.5.0 reads these as the Record scene.
- 0.4.0-tiles: settings saved by 0.4.0's own `FileStore.Save` with the Tiles layout chosen, which 0.5.0 no longer has and loads as List.

The first three use the identifiers `dock`, `menuBar`, `nightShift`, `trueTone` and `airPods`, which 0.3.0 renames.
Do not edit these files: they stand for data already on users' disks.
