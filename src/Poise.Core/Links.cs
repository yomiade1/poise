namespace Poise;

// What happens when a poise:// link is opened (S2). Any web page or document can open one, so by default Poise
// asks first, naming what the link would do. Everything here is decisions and words, with no window and no
// clock of its own, so that it can be tested: what needs asking, what was allowed for good, how long a
// question waits, and how many links are listened to.
//
// Nothing here can widen what a link may do. What S1 forbids is refused before a link gets this far
// (Commands.FromUri) and again where the change is made (Coordinator, fromLink), in every mode.
public static class LinkModes
{
    public const string Ask = "Ask", Allow = "Allow", Off = "Off";
    public static readonly string[] All = [Ask, Allow, Off];
    // Any spelling of a mode, or null when it is not one.
    public static string? Parse(string? text) => All.FirstOrDefault(m => m.Equals(text?.Trim(), StringComparison.OrdinalIgnoreCase));
}

// A question to put to the user. Key names the action for "Always allow this action"; Args is exactly what
// runs if the answer is yes (a toggle has become on or off, so what was named is what happens).
public sealed record LinkAsk(string Key, string Title, string Detail, string[] Args);

public static class LinkConsent
{
    // Links that only show or report something never ask.
    public static readonly IReadOnlySet<string> ReadOnly = new HashSet<string> { "show", "settings", "status", "list", "scenes" };
    // What a link may never turn on, also as part of a scene. (What it may never turn off is Coordinator.LinkGuarded.)
    public static readonly IReadOnlySet<string> NeverOn = new HashSet<string> { "keyboardLock" };

    // What each switch does, as the end of "A link wants to …".
    static readonly Dictionary<string, (string On, string Off)> Words = new()
    {
        ["desktopIcons"] = ("hide the desktop icons", "show the desktop icons"),
        ["backdrop"] = ("put a backdrop behind your window", "remove the backdrop"),
        ["otherApps"] = ("hide other apps", "bring back the apps Poise hid"),
        ["taskbar"] = ("hide the taskbar", "show the taskbar"),
        ["darkMode"] = ("switch Windows to dark mode", "switch Windows out of dark mode"),
        ["keepAwake"] = ("keep this PC awake", "let this PC sleep again"),
        ["alertSounds"] = ("mute alert sounds", "unmute alert sounds"),
        ["microphone"] = ("mute the microphone", "unmute the microphone"),
        ["spotlight"] = ("turn on the pointer spotlight", "turn off the pointer spotlight"),
    };
    public static string Action(string id, bool on) =>
        Words.TryGetValue(id, out var w) ? on ? w.On : w.Off : LinkText.TurnSwitch(Catalog.Find(id)?.Name ?? id, on);

    // The name an allowance is remembered under. A scene's includes what it turns on, so an allowance given for
    // a scene does not carry over to whatever the scene is changed into later.
    public static string SceneKey(Scene scene) => $"scene-start/{scene.Id}={string.Join("+", scene.Switches.Distinct().Order(StringComparer.Ordinal))};{scene.Resolution}";

    // The question for a link that has been parsed into a command (Commands.FromUri), or null when there is
    // nothing to ask: the link changes nothing, or it is about to be refused or fail without changing anything.
    public static LinkAsk? Describe(string[] args, Coordinator coordinator)
    {
        int at = Array.IndexOf(args, "--command"); if (at < 0 || at + 1 >= args.Length) return null;
        string command = args[at + 1]; string? named = at + 2 < args.Length && !args[at + 2].StartsWith("--") ? args[at + 2] : null;
        int m = Array.IndexOf(args, "--minutes"); int? minutes = m >= 0 && m + 1 < args.Length && int.TryParse(args[m + 1], out int n) && n >= 0 && n <= Commands.MaxMinutes ? n : null;
        if (m >= 0 && minutes == null) return null;
        var journal = coordinator.Journal; var preferences = coordinator.Preferences;
        string kept = journal.Entries.Any(e => Coordinator.LinkGuarded.Contains(e.Switch)) ? " " + LinkText.GuardedStay : "";
        switch (command)
        {
            case "on" or "off" or "toggle":
                if (Commands.ResolveSwitch(named) is not string id) return null;
                var state = coordinator.Read(id); if (!state.Ok) return null;
                bool on = command == "toggle" ? !state.Value!.On : command == "on";
                // Turning off something that is off and that Poise holds nothing for changes nothing.
                if (!on && !state.Value!.On && !coordinator.Owns(id)) return null;
                string[] run = minutes is int span && on ? ["--command", "on", id, "--minutes", span.ToString()] : ["--command", on ? "on" : "off", id];
                return new($"{(on ? "on" : "off")}/{id}", LinkText.Wants(Action(id, on)), on ? LinkText.SwitchOn(minutes ?? 0) : LinkText.SwitchOff, run);
            case "scene-start" or "recording-start":
                var scene = command == "recording-start" ? preferences.Record : preferences.FindScene(named);
                if (scene == null || journal.RunningScene != null) return null;
                var names = scene.Switches.Distinct().Where(s => !NeverOn.Contains(s) && coordinator.Read(s).Ok).Select(s => Catalog.Find(s)?.Name.ToLowerInvariant()).OfType<string>().ToList();
                bool lockLeftOut = scene.Switches.Any(NeverOn.Contains);
                return new(SceneKey(scene), LinkText.Wants(LinkText.StartScene(scene.Name)), LinkText.SceneDetail(names, scene.Resolution != "As it is" && !coordinator.Policy.DisableResolutionChange ? scene.Resolution : null, minutes ?? scene.Minutes, lockLeftOut), args);
            case "scene-stop" or "recording-stop":
                // Nothing running and nothing a scene left behind: stopping changes nothing. Record's own stop
                // while another scene runs is refused by name without being asked about.
                if (journal.RunningScene == null && !journal.Entries.Any(e => Scene.IsOwner(e.Owner))) return null;
                if (command == "recording-stop" && journal.RunningScene is string other && other != Scene.RecordId) return null;
                return new("scene-stop", LinkText.Wants(LinkText.StopScene(coordinator.RunningSceneName)), LinkText.StopDetail + kept, args);
            case "restore":
                int held = journal.Entries.Select(e => e.Switch).Distinct().Count(s => !Coordinator.LinkGuarded.Contains(s));
                if (held == 0 && !journal.Recording) return null;
                return new("restore", LinkText.Wants(LinkText.RestoreAll), LinkText.RestoreDetail(held, coordinator.RunningSceneName) + kept, args);
            default: return null;
        }
    }
}

// The words of the question. English for now, in one place.
public static class LinkText
{
    public const string CardName = "A link is asking";
    public const string Source = "Opened by a poise:// link from a web page, a document or another app.";
    public const string AllowOnce = "Allow once", Refuse = "Don't allow", Always = "Always allow this action";
    public const string GuardedStay = "A muted microphone or a locked keyboard stays as it is.";
    public const string SwitchOff = "You can turn it on again in Poise.";
    public const string RestoreAll = "restore everything Poise changed", StopDetail = "Everything the scene changed is put back.";
    public const string TurnedOff = "poise:// links are turned off in Settings.", TurnedOffByPolicy = "poise:// links are turned off by your organization.";
    public const string TooMany = "Too many links were opened at once. Wait a few seconds and try again.";
    public const string Busy = "Another link is waiting for your answer.";
    public const string Unanswered = "Nobody answered, so it was not allowed.", Refused = "You chose not to allow it.";
    public const string Nobody = "Nobody is there to ask, so it was not allowed.";
    public const string Asked = "Poise is asking on screen whether to allow it.";
    public static string Keys(string shortcut) => $"To answer from the keyboard, press {shortcut}.";
    public static string Wants(string action) => $"A link wants to {action}";
    public static string TurnSwitch(string name, bool on) => on ? $"turn {name} on" : $"turn {name} off";
    public static string StartScene(string name) => $"start the {name} scene";
    public static string StopScene(string? name) => name == null ? "put back what a scene changed" : $"stop the {name} scene";
    public static string SwitchOn(int minutes) => (minutes > 0 ? $"It turns off by itself after {SwitchCaption.Span(TimeSpan.FromMinutes(minutes))}. " : "") + "You can undo it with Restore in Poise.";
    public static string SceneDetail(IReadOnlyList<string> names, string? resolution, int minutes, bool lockLeftOut) =>
        (names.Count == 0 ? "The scene turns nothing on at the moment." : $"It turns on {Sentence(names)}.")
        + (resolution != null ? $" It sets the display to {resolution}." : "")
        + (minutes > 0 ? $" It stops by itself after {SwitchCaption.Span(TimeSpan.FromMinutes(minutes))}." : "")
        + (lockLeftOut ? " Lock Keyboard is left out: a link can never lock the keyboard." : "");
    public static string RestoreDetail(int changes, string? scene) =>
        (scene != null ? $"The {scene} scene stops. " : "") + (changes == 0 ? "Nothing else is waiting to be put back." : changes == 1 ? "1 change is put back." : $"{changes} changes are put back.");
    // What a remembered allowance is called in Settings, from its key.
    public static string Remembered(string key, Preferences preferences)
    {
        int slash = key.IndexOf('/'); string verb = slash < 0 ? key : key[..slash], rest = slash < 0 ? "" : key[(slash + 1)..];
        return verb switch
        {
            "on" => Sentence(LinkConsent.Action(rest, true)),
            "off" => Sentence(LinkConsent.Action(rest, false)),
            "scene-start" => Sentence(StartScene(preferences.AllScenes().FirstOrDefault(s => s.Id == rest.Split('=')[0])?.Name ?? rest.Split('=')[0])),
            "scene-stop" => "Stop the scene that is running",
            "restore" => Sentence(RestoreAll),
            _ => key,
        };
    }
    static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    // "a", "a and b", "a, b and c".
    public static string Sentence(IReadOnlyList<string> items) => items.Count switch { 0 => "", 1 => items[0], _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1] };
}

public enum LinkVerdict { Run, Ask, Refuse }
public enum LinkAnswer { Nothing, TooSoon, Allowed, Refused }

// Listens to links one at a time. Owned by the UI thread; the caller supplies the time.
public sealed class LinkGate
{
    // More links than this within Window are refused without being looked at, so a page cannot flood the user
    // with questions or keep the flyout popping open. A refused link counts too: a flood stays refused while it lasts.
    public const int MaxInWindow = 5;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
    // A question nobody answers is a no.
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    // Allow cannot be pressed until the question has been on screen this long, so a click or key press that
    // was already on its way when the card appeared cannot accept it.
    public static readonly TimeSpan AllowDelay = TimeSpan.FromMilliseconds(1500);
    readonly Queue<DateTimeOffset> recent = new();
    DateTimeOffset asked;
    public LinkAsk? Pending { get; private set; }

    // Every link is counted here before anything else is done with it. False: refuse it.
    public bool Count(DateTimeOffset now)
    {
        while (recent.Count > 0 && now - recent.Peek() >= Window) recent.Dequeue();
        recent.Enqueue(now);
        // The queue never needs to hold more than one over the limit to know the limit is passed.
        while (recent.Count > MaxInWindow + 1) recent.Dequeue();
        return recent.Count <= MaxInWindow;
    }
    // What to do with a link that has been counted and parsed. mode is the mode in force (policy included); ask
    // is LinkConsent.Describe's question, or null; allowed are the keys the user chose to always allow;
    // canAsk says whether anybody is there to answer.
    public (LinkVerdict Verdict, string? Reason) Admit(string mode, LinkAsk? ask, IEnumerable<string> allowed, DateTimeOffset now, bool canAsk = true, bool offByPolicy = false)
    {
        if (mode == LinkModes.Off) return (LinkVerdict.Refuse, offByPolicy ? LinkText.TurnedOffByPolicy : LinkText.TurnedOff);
        if (ask == null || mode == LinkModes.Allow || allowed.Contains(ask.Key)) return (LinkVerdict.Run, null);
        Expire(now);
        if (Pending != null) return (LinkVerdict.Refuse, LinkText.Busy);
        if (!canAsk) return (LinkVerdict.Refuse, LinkText.Nobody);
        Pending = ask; asked = now;
        return (LinkVerdict.Ask, null);
    }
    public bool CanAllow(DateTimeOffset now) => Pending != null && now - asked >= AllowDelay;
    // The question that timed out just now, if one did. It is no longer pending.
    public LinkAsk? Expire(DateTimeOffset now)
    {
        if (Pending == null || now - asked < Timeout) return null;
        var expired = Pending; Pending = null; return expired;
    }
    // The user's answer. A yes that comes too soon is ignored and the question stays; a no is always taken.
    public LinkAnswer Answer(bool allow, DateTimeOffset now, out LinkAsk? ask)
    {
        ask = null;
        if (Expire(now) != null || Pending == null) return LinkAnswer.Nothing;
        if (allow && !CanAllow(now)) return LinkAnswer.TooSoon;
        ask = Pending; Pending = null;
        return allow ? LinkAnswer.Allowed : LinkAnswer.Refused;
    }
}
