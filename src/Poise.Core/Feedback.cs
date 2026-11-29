using System.Text.RegularExpressions;

namespace Poise;

// What Poise says on screen when something changes while the flyout is closed, what the tray icon shows, and
// which displays an overlay covers. All of it is words and choices, kept free of any window so it can be tested.

// A brief confirmation: what happened, and one line under it (how to undo it, or why it happened).
public sealed record Confirmation(string Title, string Detail, string Switch = "", bool On = true);
public static class Confirmations
{
    // What each switch is called once it has been turned on or off, and what pressing its shortcut again does.
    static readonly Dictionary<string, (string On, string Off, string UndoOn, string UndoOff)> Words = new()
    {
        ["microphone"] = ("Microphone muted", "Microphone unmuted", "unmute", "mute"),
        ["alertSounds"] = ("Alert sounds muted", "Alert sounds unmuted", "unmute", "mute"),
        ["keyboardLock"] = ("Keyboard locked", "Keyboard unlocked", "unlock", "lock"),
        ["desktopIcons"] = ("Desktop icons hidden", "Desktop icons shown", "show them", "hide them"),
        ["otherApps"] = ("Other apps hidden", "Other apps brought back", "bring them back", "hide them"),
        ["taskbar"] = ("Taskbar hidden", "Taskbar shown", "show it", "hide it"),
    };
    public static string Title(string id, bool on)
    {
        if (Words.TryGetValue(id, out var w)) return on ? w.On : w.Off;
        return (Catalog.Find(id)?.Name ?? id) + (on ? " on" : " off");
    }
    // by says where the change came from when it was not a shortcut ("Requested by a link.").
    public static Confirmation Switch(string id, bool on, string? shortcut = null, string? by = null)
    {
        string undo = Words.TryGetValue(id, out var w) ? on ? w.UndoOn : w.UndoOff : on ? "turn it off" : "turn it on";
        return new(Title(id, on), !string.IsNullOrWhiteSpace(shortcut) ? $"{shortcut} to {undo}" : by ?? "", id, on);
    }
    // One or more changes whose timers ended and were put back.
    public static Confirmation? TimerEnded(IReadOnlyList<string> ids)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count switch
        {
            0 => null,
            1 => new(Title(distinct[0], false), "Its timer ended.", distinct[0], false),
            _ => new($"{distinct.Count} changes put back", "Their timers ended."),
        };
    }
    public static Confirmation SceneStarted(string name, int changes, string? by = null) =>
        new($"{name} scene started", (changes == 1 ? "1 change applied." : $"{changes} changes applied.") + (by == null ? "" : " " + by));
    public static Confirmation SceneStopped(string name, bool timeLimit = false, string? by = null) =>
        new($"{name} scene stopped", (timeLimit ? "Its time limit ended. " : "") + "Everything it changed is back as it was." + (by == null ? "" : " " + by), "", false);
    public static Confirmation Restored(int changes) => new("Everything restored", changes == 1 ? "1 change put back." : $"{changes} changes put back.", "", false);
    // The countdown before a scene starts.
    public static string CountdownTitle(string name) => $"{name} scene starts";
    public static string CountdownDetail(int changes, string? shortcut) =>
        (changes == 1 ? "1 change will be applied." : $"{changes} changes will be applied.") + (string.IsNullOrWhiteSpace(shortcut) ? "" : $" {shortcut} cancels.");
    // The keyboard lock: how far the five presses of Esc have got.
    public const int EscPresses = 5;
    public static string EscProgress(int pressed)
    {
        int left = Math.Clamp(EscPresses - pressed, 0, EscPresses);
        return left == EscPresses ? "Press Esc 5 times to unlock" : left == 0 ? "Unlocking…" : left == 1 ? "Press Esc 1 more time" : $"Press Esc {left} more times";
    }
    public static string EscProgressName(int pressed) => $"{Math.Clamp(pressed, 0, EscPresses)} of {EscPresses} Esc presses";
    // How long a scene has run, or has left: "12:40", and "1:05:09" from an hour up.
    public static string Clock(TimeSpan span)
    {
        long seconds = (long)Math.Max(0, Math.Floor(span.TotalSeconds));
        return seconds >= 3600 ? $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}";
    }
    // Remaining time when the scene has an end, otherwise the time since it started.
    public static string SceneClock(Journal journal, DateTimeOffset now) =>
        !journal.Recording ? "" : journal.RecordingEnd is DateTimeOffset end ? Clock(end - now) + " left" : journal.RecordingStart is DateTimeOffset start ? Clock(now - start) : "";
}

// What Windows said when something failed, turned into a sentence. A raw system message such as
// "Element not found. (0x80070490)" is never shown as a caption: it goes under Details and into the log.
public static partial class SystemErrors
{
    [GeneratedRegex(@"0x[0-9A-Fa-f]{8}|HRESULT|\(Exception from")] private static partial Regex Raw();
    static bool Audio(string id) => id is "microphone" or "alertSounds";
    public static bool LooksRaw(string? message) => message != null && Raw().IsMatch(message);
    // code is the HRESULT when the failure carried one. Returns the sentence to show and, when it differs from
    // what Windows said, the original as detail.
    public static (string Message, string? Detail) Plain(string id, int? code, string? message)
    {
        message = string.IsNullOrWhiteSpace(message) ? "Windows gave no reason." : message.Trim();
        string? known = (uint?)code switch
        {
            0x80070490 => id == "microphone" ? "No microphone is available." : id == "alertSounds" ? "No audio output device is available." : "Windows could not find what this switch changes.",
            0x88890004 => "The audio device was disconnected.",
            0x80070005 => "Windows did not allow this change.",
            0x800706BA or 0x80070422 or 0x800706BE when Audio(id) => "The Windows audio service is not running.",
            0x80004002 when Audio(id) => "This audio device does not offer a mute control.",
            0x8007000E => "Windows is out of memory.",
            _ => null,
        };
        if (known != null) return (known, Detail(code, message));
        // Anything else that still reads like a system error gets a plain sentence too; what Windows said is kept.
        if (LooksRaw(message)) return (Audio(id) ? "Windows reported a problem with the audio device." : "Windows reported a problem with this setting.", Detail(code, message));
        return (message, null);
    }
    static string Detail(int? code, string message) => code is int c && !message.Contains($"0x{c:X8}", StringComparison.OrdinalIgnoreCase) ? $"{message} (0x{c:X8})" : message;
}

// What the tray icon shows. One thing at a time, the most pressing first.
public enum TrayKind { Idle, Scene, Muted, Attention }
public static class TrayState
{
    public static TrayKind Of(Journal journal, bool showStatus = true)
    {
        if (!showStatus) return TrayKind.Idle;
        if (journal.Entries.Any(e => e.Error != null)) return TrayKind.Attention;
        if (journal.Entries.Any(e => e.Switch == "microphone" && e.Phase == "applied" && e.After.On)) return TrayKind.Muted;
        return journal.Recording ? TrayKind.Scene : TrayKind.Idle;
    }
    // The tooltip. It always says everything, whatever the icon shows; Windows allows 127 characters.
    public static string Text(Journal journal, string? sceneName, DateTimeOffset now)
    {
        var parts = new List<string>();
        int needing = journal.Entries.Where(e => e.Error != null).Select(e => e.Switch).Distinct().Count();
        if (needing > 0) parts.Add(needing == 1 ? "1 change needs restoring" : $"{needing} changes need restoring");
        if (journal.Recording) { string clock = Confirmations.SceneClock(journal, now); parts.Add($"{sceneName ?? "A"} scene is on" + (clock.Length > 0 ? ", " + clock : "")); }
        if (journal.Entries.Any(e => e.Switch == "microphone" && e.Phase == "applied" && e.After.On)) parts.Add("Microphone muted");
        int held = journal.Entries.Select(e => e.Switch).Distinct().Count();
        if (parts.Count == 0 && held > 0) parts.Add(held == 1 ? "1 change active" : $"{held} changes active");
        string text = parts.Count == 0 ? "Poise" : "Poise · " + string.Join(" · ", parts);
        return text.Length > 127 ? text[..126] + "…" : text;
    }
    // The tray menu, top to bottom: what each line says and the note at its right edge.
    public static IReadOnlyList<(string Id, string Text, string Note, bool Enabled)> Menu(Journal journal, string? runningName, string selectedName, bool counting, DateTimeOffset now)
    {
        int held = journal.Entries.Select(e => e.Switch).Distinct().Count();
        var scene = counting ? ("scene", $"Cancel starting {selectedName}", "", true)
            : journal.Recording ? ("scene", $"Stop {runningName ?? "the"} scene", Confirmations.SceneClock(journal, now), true)
            : ("scene", $"Start {selectedName} scene", "", true);
        return
        [
            ("open", "Open Poise", "", true),
            scene,
            ("restore", "Restore everything", held == 0 ? "" : held == 1 ? "1 change" : $"{held} changes", held > 0 || journal.Recording),
            ("settings", "Settings", "", true),
            ("quit", "Quit Poise", "", true),
        ];
    }
}

// How a change that is waiting to be restored is described in the recovery centre: what, who turned it on, and
// when. Works for anything in the journal, including things this version does not know.
public static class PendingText
{
    public static string Name(string id) => id == "recordingResolution" ? "Display resolution" : Catalog.Find(id)?.Name ?? id;
    public static string Owner(JournalEntry entry, Preferences preferences) =>
        Scene.IsOwner(entry.Owner) ? (preferences.SceneName(entry.Owner) ?? "A deleted") + " scene" : entry.Owner is "manual" or "" or null ? "Turned on by you" : entry.Owner;
    public static string When(JournalEntry entry, DateTimeOffset now)
    {
        if (entry.Created is not DateTimeOffset created) return "Changed by an earlier version";
        var ago = now - created;
        return ago < TimeSpan.FromMinutes(1) ? "Changed just now" : ago < TimeSpan.FromDays(1) ? $"Changed {SwitchCaption.Span(ago)} ago" : $"Changed on {created.ToLocalTime():d MMM}";
    }
    public static string Ends(JournalEntry entry, DateTimeOffset now) =>
        entry.Deadline is not DateTimeOffset end ? "" : end <= now ? "Its timer has ended" : $"Ends in {SwitchCaption.Span(end - now)}";
    // Everything on one line, for the list and for screen readers.
    public static string Line(JournalEntry entry, Preferences preferences, DateTimeOffset now) =>
        string.Join(" · ", new[] { Owner(entry, preferences), When(entry, now), Ends(entry, now), entry.Error != null ? "Needs restoring" : "" }.Where(part => part.Length > 0));
}

// One display as Windows describes it: its device name (\\.\DISPLAY1), whether it is the primary one, and
// where it is on the desktop, in pixels.
public sealed record DisplayInfo(string Name, bool Primary, PixelRect Bounds);
public static class Displays
{
    // The displays an overlay covers. target is one of Preferences.DisplayTargets. Always falls back to
    // something that exists: a chosen display that has been unplugged, or a pointer that is on no display,
    // gives the primary display, and with no primary display the first one. fellBack says when that happened.
    public static IReadOnlyList<DisplayInfo> Choose(string? target, string? chosen, IReadOnlyList<DisplayInfo> all, int pointerX, int pointerY, out bool fellBack)
    {
        fellBack = false;
        if (all.Count == 0) return [];
        var primary = all.FirstOrDefault(d => d.Primary) ?? all[0];
        switch (target)
        {
            case "Primary": return [primary];
            case "Pointer":
                var under = all.FirstOrDefault(d => pointerX >= d.Bounds.Left && pointerX < d.Bounds.Right && pointerY >= d.Bounds.Top && pointerY < d.Bounds.Bottom);
                if (under == null) fellBack = true;
                return [under ?? primary];
            case "Chosen":
                var named = all.FirstOrDefault(d => string.Equals(d.Name, chosen, StringComparison.OrdinalIgnoreCase));
                if (named == null) fellBack = true;
                return [named ?? primary];
            default: return all; // "All", and anything this version does not know.
        }
    }
    // "Display 2 (1920 × 1080)", numbered left to right, top to bottom, with the primary one marked.
    public static string Label(DisplayInfo display, IReadOnlyList<DisplayInfo> all)
    {
        int number = all.OrderBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top).ToList().IndexOf(display) + 1;
        return $"Display {number} ({display.Bounds.Width} × {display.Bounds.Height}{(display.Primary ? ", primary" : "")})";
    }
}
