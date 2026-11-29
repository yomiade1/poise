using System.Text.RegularExpressions;

namespace Poise;

// What Poise says on screen when something changes while the flyout is closed, what the tray icon shows, and
// which displays an overlay covers. All of it is words and choices, kept free of any window so it can be tested.

// A brief confirmation: what happened, and one line under it (how to undo it, or why it happened).
public sealed record Confirmation(string Title, string Detail, string Switch = "", bool On = true);
public static class Confirmations
{
    // What each switch is called once it has been turned on or off, and what pressing its shortcut again does
    // (a whole sentence with a place for the shortcut): the keys of the strings.
    static readonly Dictionary<string, (string On, string Off, string UndoOn, string UndoOff)> Words = new()
    {
        ["microphone"] = ("Confirm.microphone.On", "Confirm.microphone.Off", "Confirm.microphone.UndoOn", "Confirm.microphone.UndoOff"),
        ["alertSounds"] = ("Confirm.alertSounds.On", "Confirm.alertSounds.Off", "Confirm.alertSounds.UndoOn", "Confirm.alertSounds.UndoOff"),
        ["keyboardLock"] = ("Confirm.keyboardLock.On", "Confirm.keyboardLock.Off", "Confirm.keyboardLock.UndoOn", "Confirm.keyboardLock.UndoOff"),
        ["desktopIcons"] = ("Confirm.desktopIcons.On", "Confirm.desktopIcons.Off", "Confirm.desktopIcons.UndoOn", "Confirm.desktopIcons.UndoOff"),
        ["otherApps"] = ("Confirm.otherApps.On", "Confirm.otherApps.Off", "Confirm.otherApps.UndoOn", "Confirm.otherApps.UndoOff"),
        ["taskbar"] = ("Confirm.taskbar.On", "Confirm.taskbar.Off", "Confirm.taskbar.UndoOn", "Confirm.taskbar.UndoOff"),
    };
    public static string Title(string id, bool on)
    {
        if (Words.TryGetValue(id, out var w)) return T.S(on ? w.On : w.Off);
        return T.F(on ? "Confirm.Other.On" : "Confirm.Other.Off", Catalog.Title(id));
    }
    // A confirmation's second line: what it says, and then where the change came from when something else asked for it.
    static string Then(string detail, string? by) => by == null ? detail : string.Join(T.S("List.Sentences"), detail, by);
    // by says where the change came from when it was not a shortcut ("Requested by a link.").
    public static Confirmation Switch(string id, bool on, string? shortcut = null, string? by = null)
    {
        string undo = Words.TryGetValue(id, out var w) ? on ? w.UndoOn : w.UndoOff : on ? "Confirm.Other.UndoOn" : "Confirm.Other.UndoOff";
        return new(Title(id, on), !string.IsNullOrWhiteSpace(shortcut) ? T.F(undo, shortcut) : by ?? "", id, on);
    }
    // One or more changes whose timers ended and were put back.
    public static Confirmation? TimerEnded(IReadOnlyList<string> ids)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count switch
        {
            0 => null,
            1 => new(Title(distinct[0], false), T.S("Confirm.TimerEnded"), distinct[0], false),
            _ => new(T.N("Confirm.TimersEnded.Title", distinct.Count), T.S("Confirm.TimersEnded.Detail")),
        };
    }
    public static Confirmation SceneStarted(string name, int changes, string? by = null) =>
        new(T.F("Confirm.SceneStarted", name), Then(T.N("Confirm.ChangesApplied", changes), by));
    public static Confirmation SceneStopped(string name, bool timeLimit = false, string? by = null) =>
        new(T.F("Confirm.SceneStopped", name), Then(LinkText.Sentences(timeLimit ? T.S("Confirm.TimeLimitEnded") : "", T.S("Confirm.BackAsItWas")), by), "", false);
    public static Confirmation Restored(int changes) => new(T.S("Confirm.Restored"), T.N("Confirm.PutBack", changes), "", false);
    // The countdown before a scene starts.
    public static string CountdownTitle(string name) => T.F("Confirm.Countdown.Title", name);
    public static string CountdownDetail(int changes, string? shortcut) =>
        LinkText.Sentences(T.N("Confirm.Countdown.WillApply", changes), string.IsNullOrWhiteSpace(shortcut) ? "" : T.F("Confirm.Countdown.Cancels", shortcut));
    // The keyboard lock: how far the five presses of Esc have got.
    public const int EscPresses = 5;
    public static string EscProgress(int pressed)
    {
        int left = Math.Clamp(EscPresses - pressed, 0, EscPresses);
        return left == EscPresses ? T.N("Confirm.Esc.Start", EscPresses) : left == 0 ? T.S("Confirm.Esc.Unlocking") : T.N("Confirm.Esc.More", left);
    }
    public static string EscProgressName(int pressed) => T.F("Confirm.Esc.Name", Math.Clamp(pressed, 0, EscPresses), EscPresses);
    // How long a scene has run, or has left: "12:40", and "1:05:09" from an hour up.
    public static string Clock(TimeSpan span)
    {
        long seconds = (long)Math.Max(0, Math.Floor(span.TotalSeconds));
        return seconds >= 3600 ? string.Create(T.Culture, $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}") : string.Create(T.Culture, $"{seconds / 60}:{seconds % 60:00}");
    }
    // Remaining time when the scene has an end, otherwise the time since it started.
    public static string SceneClock(Journal journal, DateTimeOffset now) =>
        !journal.Recording ? "" : journal.RecordingEnd is DateTimeOffset end ? T.F("Tray.Clock.Left", Clock(end - now)) : journal.RecordingStart is DateTimeOffset start ? Clock(now - start) : "";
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
        message = string.IsNullOrWhiteSpace(message) ? T.S("Error.Windows.NoReason") : message.Trim();
        string? known = (uint?)code switch
        {
            0x80070490 => id == "microphone" ? T.S("Error.Windows.NoMicrophone") : id == "alertSounds" ? T.S("Error.Windows.NoAudioOutput") : T.S("Error.Windows.NotFound"),
            0x88890004 => T.S("Error.Windows.AudioDisconnected"),
            0x80070005 => T.S("Error.Windows.NotAllowed"),
            0x800706BA or 0x80070422 or 0x800706BE when Audio(id) => T.S("Error.Windows.AudioService"),
            0x80004002 when Audio(id) => T.S("Error.Windows.NoMuteControl"),
            0x8007000E => T.S("Error.Windows.OutOfMemory"),
            _ => null,
        };
        if (known != null) return (known, Detail(code, message));
        // Anything else that still reads like a system error gets a plain sentence too; what Windows said is kept.
        if (LooksRaw(message)) return (Audio(id) ? T.S("Error.Windows.AudioProblem") : T.S("Error.Windows.SettingProblem"), Detail(code, message));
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
        if (needing > 0) parts.Add(T.N("Tray.NeedRestoring", needing));
        if (journal.Recording) { string clock = Confirmations.SceneClock(journal, now); parts.Add(sceneName != null ? clock.Length > 0 ? T.F("Tray.Scene.OnClock", sceneName, clock) : T.F("Tray.Scene.On", sceneName) : clock.Length > 0 ? T.F("Tray.Scene.UnnamedClock", clock) : T.S("Tray.Scene.Unnamed")); }
        if (journal.Entries.Any(e => e.Switch == "microphone" && e.Phase == "applied" && e.After.On)) parts.Add(T.S("Tray.MicrophoneMuted"));
        int held = journal.Entries.Select(e => e.Switch).Distinct().Count();
        if (parts.Count == 0 && held > 0) parts.Add(T.N("Tray.Active", held));
        string text = string.Join(T.S("Tray.Separator"), ["Poise", .. parts]);
        return text.Length > 127 ? text[..126] + "…" : text;
    }
    // The tray menu, top to bottom: what each line says and the note at its right edge.
    public static IReadOnlyList<(string Id, string Text, string Note, bool Enabled)> Menu(Journal journal, string? runningName, string selectedName, bool counting, DateTimeOffset now)
    {
        int held = journal.Entries.Select(e => e.Switch).Distinct().Count();
        var scene = counting ? ("scene", T.F("Tray.Menu.CancelStart", selectedName), "", true)
            : journal.Recording ? ("scene", runningName != null ? T.F("Tray.Menu.Stop", runningName) : T.S("Tray.Menu.StopUnnamed"), Confirmations.SceneClock(journal, now), true)
            : ("scene", T.F("Tray.Menu.Start", selectedName), "", true);
        return
        [
            ("open", T.S("Tray.Menu.Open"), "", true),
            scene,
            ("restore", T.S("Tray.Menu.Restore"), held == 0 ? "" : T.N("Tray.Menu.Changes", held), held > 0 || journal.Recording),
            ("settings", T.S("Tray.Menu.Settings"), "", true),
            ("quit", T.S("Tray.Menu.Quit"), "", true),
        ];
    }
}

// How a change that is waiting to be restored is described in the recovery centre: what, who turned it on, and
// when. Works for anything in the journal, including things this version does not know.
public static class PendingText
{
    public static string Name(string id) => id == "recordingResolution" ? T.S("Pending.Resolution") : Catalog.Title(id);
    public static string Owner(JournalEntry entry, Preferences preferences) =>
        Scene.IsOwner(entry.Owner) ? preferences.SceneName(entry.Owner) is string scene ? T.F("Pending.Owner.Scene", scene) : T.S("Pending.Owner.DeletedScene") : entry.Owner is "manual" or "" or null ? T.S("Pending.Owner.You") : entry.Owner;
    public static string When(JournalEntry entry, DateTimeOffset now)
    {
        if (entry.Created is not DateTimeOffset created) return T.S("Pending.When.Earlier");
        var ago = now - created;
        return ago < TimeSpan.FromMinutes(1) ? T.S("Pending.When.JustNow") : ago < TimeSpan.FromDays(1) ? T.F("Pending.When.Ago", SwitchCaption.Span(ago)) : T.F("Pending.When.On", created.ToLocalTime());
    }
    public static string Ends(JournalEntry entry, DateTimeOffset now) =>
        entry.Deadline is not DateTimeOffset end ? "" : end <= now ? T.S("Pending.Ends.Ended") : T.F("Pending.Ends.In", SwitchCaption.Span(end - now));
    // Everything on one line, for the list and for screen readers.
    public static string Line(JournalEntry entry, Preferences preferences, DateTimeOffset now) =>
        string.Join(T.S("Pending.Separator"), new[] { Owner(entry, preferences), When(entry, now), Ends(entry, now), entry.Error != null ? T.S("Pending.NeedsRestoring") : "" }.Where(part => part.Length > 0));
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
        return T.F(display.Primary ? "Display.LabelPrimary" : "Display.Label", number, display.Bounds.Width, display.Bounds.Height);
    }
}
