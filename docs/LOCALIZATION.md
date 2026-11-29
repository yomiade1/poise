# Localization

Poise ships in English. Everything it shows or says comes from one file of strings, read by key, so adding a
language is adding one file. No translation has been added yet: the owner chooses the first language.

## Where the text is

- `src/Poise.Core/Strings/en.json` — every sentence, label, tooltip, accessible name and message of the app,
  the core and the installer, as `"Key": "English text"`. Keys are stable: they do not change when the English
  is reworded.
- Code asks by key: `T.S("Key")`, `T.F("Key", value…)` for a sentence with places for values (`{0}`, `{1}`),
  `T.N("Key", count)` for a sentence that depends on a number. XAML asks with `Text="{p:Str Key}"`.
  (`src/Poise.Core/Text.cs`.)
- A core check fails the build's test run if the code asks for a key the English file does not have, or the
  file has a key nothing uses.

What is **not** translated, on purpose: the keys and identifiers in command replies (`--command status` prints
the same JSON in every language), command names, switch and scene identifiers, the names of the built-in
scenes (Record, Present, Focus — scripts and links start scenes by name), the command-line examples, the
switch `Name` in command replies, and the log.

## Adding a language

1. Copy `src/Poise.Core/Strings/en.json` to `src/Poise.Core/Strings/<language>.json`, named for the language
   as Windows names it: `fr.json`, `de.json`, `pt-BR.json`, `ar.json`. (A regional file such as `pt-BR` is used
   for that region; `pt` would be used for every Portuguese.)
2. Translate the values. Leave the keys alone. Keep every `{0}`, `{1:t}` place; they may move within the
   sentence. A string that is left out falls back to English.
3. Plural forms: a counted sentence has one key per form, `Key.one` and `Key.other` in English. Add the forms
   the language needs (`.zero`, `.two`, `.few`, `.many`) and Poise picks by the number, following the CLDR
   rules for the language (`T.Plural` in `Text.cs` knows the common ones; add the rule there if the language
   is not listed and is not like English). A language with one form needs only `.other`.
4. Build. The file is embedded automatically (`Strings/*.json`), and Poise uses it whenever Windows' display
   language is that language. Nothing else has to be registered.
5. Run the core suite: it checks that the new file has no keys English lacks and that every string kept its
   places for values. Then run the locale walk below and look at its pictures.

Dates, times and numbers follow the user's regional format in Windows (`T.Culture`), independently of the
language of the text. A language written right to left (Arabic, Hebrew) lays every window out right to left
automatically (`T.RightToLeft`, taken from the language).

## Testing without a translation

- **Pseudo-locale.** `Poise.exe --pseudo` (or a whole build made with `./Build.ps1 -Pseudo`) replaces every
  string from the file with an accented, bracketed version about a third longer: `[Ŕéšţöŕé ~~~]`. Anything
  on screen that is still plain English did not come from the file; anything cut off will not fit a real
  translation either.
- **Right to left.** `Poise.exe --rtl` lays everything out right to left with the English text.
- **The locale walk.** `Poise.exe --data-dir <scratch> --smoke-locale <folder>` (run by `tests/Smoke.ps1`, and
  so by CI on x64 and ARM64) opens every view of the flyout, Settings, the on-screen feedback, the keyboard-lock
  window and the tray menu with the pseudo-locale on, then again right to left. It fails on any visible text
  or accessible name that is not from the string file (names the user chose, key names and the product name
  excepted), and on any text that is cut off or sticks out of its area, and writes every finding to
  `locale-problems.txt`. Pictures go to `pseudo/` and `rtl/`. The installer has the same pass:
  `Poise-Setup.exe --smoke <folder> --pseudo`.

## What still needs a person

The checks find text that is not in the file and text that does not fit. They cannot judge a translation, the
order of words around a value, or whether mirrored layouts read naturally. Before shipping a language, a
speaker of it should go through the flyout, Settings, the installer and the on-screen feedback, on a PC set to
that display language, with a screen reader for at least the flyout (docs/RELEASE-CHECKLIST.md).
