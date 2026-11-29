# Data fixtures

Files in the shape each released version wrote to `%LOCALAPPDATA%\Poise`, used by the migration checks in
`Program.cs`. They are hand-built from the `Preferences`, `Journal` and `JournalEntry` classes at each release
(`90a7063` for 0.1.2, `564ca23` for 0.2.0, `09ef0a6` for 0.2.1), not copied from a real PC.

- 0.1.2: journal entries have no `Created`; the microphone identity is one endpoint ID with a one-character value.
- 0.2.0: `Created` added; the microphone identity can be several endpoint IDs joined with `|`, one bit each.
- 0.2.1: same shape as 0.2.0; a failed `recordingResolution` change and an identifier from another version can be pending.
- 0.3.0: written by 0.3.0's own `FileStore.Save` (`077df83`): settings `Version` 2, journal `Identifiers` 2, the renamed identifiers, a shelf, a shortcut that 0.4.0's stricter rule refuses (`Alt+T`), and two pending changes.

The first three use the identifiers `dock`, `menuBar`, `nightShift`, `trueTone` and `airPods`, which 0.3.0 renames.
Do not edit these files: they stand for data already on users' disks.
