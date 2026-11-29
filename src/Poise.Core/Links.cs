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

    // What a link wants, as a whole sentence, and the same thing as an entry in the list of what is always
    // allowed. Each switch has its own words where it has them (Link.Wants.On.taskbar); the rest are named.
    public static string Wants(string id, bool on)
    {
        string own = $"Link.Wants.{(on ? "On" : "Off")}.{id}";
        return T.Has(own) ? T.S(own) : T.F(on ? "Link.Wants.On" : "Link.Wants.Off", Catalog.Title(id));
    }
    public static string Remembered(string id, bool on)
    {
        string own = $"Link.Remembered.{(on ? "On" : "Off")}.{id}";
        return T.Has(own) ? T.S(own) : T.F(on ? "Link.Remembered.On" : "Link.Remembered.Off", Catalog.Title(id));
    }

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
        string kept = journal.Entries.Any(e => Coordinator.LinkGuarded.Contains(e.Switch)) ? LinkText.GuardedStay : "";
        switch (command)
        {
            case "on" or "off" or "toggle":
                if (Commands.ResolveSwitch(named) is not string id) return null;
                var state = coordinator.Read(id); if (!state.Ok) return null;
                bool on = command == "toggle" ? !state.Value!.On : command == "on";
                // Turning off something that is off and that Poise holds nothing for changes nothing.
                if (!on && !state.Value!.On && !coordinator.Owns(id)) return null;
                string[] run = minutes is int span && on ? ["--command", "on", id, "--minutes", span.ToString()] : ["--command", on ? "on" : "off", id];
                return new($"{(on ? "on" : "off")}/{id}", Wants(id, on), on ? LinkText.SwitchOn(minutes ?? 0) : LinkText.SwitchOff, run);
            case "scene-start" or "recording-start":
                var scene = command == "recording-start" ? preferences.Record : preferences.FindScene(named);
                if (scene == null || journal.RunningScene != null) return null;
                var names = scene.Switches.Distinct().Where(s => !NeverOn.Contains(s) && coordinator.Read(s).Ok).Where(s => Catalog.Find(s) != null).Select(Catalog.Phrase).ToList();
                bool lockLeftOut = scene.Switches.Any(NeverOn.Contains);
                return new(SceneKey(scene), LinkText.WantsStart(scene.Name), LinkText.SceneDetail(names, scene.Resolution != "As it is" && !coordinator.Policy.DisableResolutionChange ? scene.Resolution : null, minutes ?? scene.Minutes, lockLeftOut), args);
            case "scene-stop" or "recording-stop":
                // Nothing running and nothing a scene left behind: stopping changes nothing. Record's own stop
                // while another scene runs is refused by name without being asked about.
                if (journal.RunningScene == null && !journal.Entries.Any(e => Scene.IsOwner(e.Owner))) return null;
                if (command == "recording-stop" && journal.RunningScene is string other && other != Scene.RecordId) return null;
                return new("scene-stop", LinkText.WantsStop(coordinator.RunningSceneName), LinkText.Sentences(LinkText.StopDetail, kept), args);
            case "restore":
                int held = journal.Entries.Select(e => e.Switch).Distinct().Count(s => !Coordinator.LinkGuarded.Contains(s));
                if (held == 0 && !journal.Recording) return null;
                return new("restore", LinkText.WantsRestore, LinkText.Sentences(LinkText.RestoreDetail(held, coordinator.RunningSceneName), kept), args);
            default: return null;
        }
    }
}

// The words of the question.
public static class LinkText
{
    public static string CardName => T.S("Link.CardName");
    public static string Source => T.S("Link.Source");
    public static string AllowOnce => T.S("Link.AllowOnce");
    public static string Refuse => T.S("Link.Refuse");
    public static string Always => T.S("Link.Always");
    public static string GuardedStay => T.S("Link.GuardedStay");
    public static string SwitchOff => T.S("Link.SwitchOff");
    public static string StopDetail => T.S("Link.StopDetail");
    public static string TurnedOff => T.S("Link.TurnedOff");
    public static string TurnedOffByPolicy => T.S("Link.TurnedOffByPolicy");
    public static string TooMany => T.S("Link.TooMany");
    public static string Busy => T.S("Link.Busy");
    public static string Unanswered => T.S("Link.Unanswered");
    public static string Refused => T.S("Link.Refused");
    public static string Nobody => T.S("Link.Nobody");
    public static string Asked => T.S("Link.Asked");
    public static string Keys(string shortcut) => T.F("Link.Keys", shortcut);
    public static string WantsStart(string scene) => T.F("Link.Wants.SceneStart", scene);
    public static string WantsStop(string? scene) => scene == null ? T.S("Link.Wants.SceneCleanup") : T.F("Link.Wants.SceneStop", scene);
    public static string WantsRestore => T.S("Link.Wants.Restore");
    public static string SwitchOn(int minutes) => minutes > 0 ? T.F("Link.SwitchOnTimed", SwitchCaption.Span(TimeSpan.FromMinutes(minutes))) : T.S("Link.SwitchOn");
    // Whole sentences, one after another.
    public static string SceneDetail(IReadOnlyList<string> names, string? resolution, int minutes, bool lockLeftOut) => Sentences(
        names.Count == 0 ? T.S("Link.Scene.Nothing") : T.F("Link.Scene.TurnsOn", T.List(names)),
        resolution != null ? T.F("Link.Scene.Resolution", resolution) : "",
        minutes > 0 ? T.F("Link.Scene.Limit", SwitchCaption.Span(TimeSpan.FromMinutes(minutes))) : "",
        lockLeftOut ? T.S("Link.Scene.LockLeftOut") : "");
    public static string RestoreDetail(int changes, string? scene) => Sentences(
        scene != null ? T.F("Link.Restore.SceneStops", scene) : "",
        changes == 0 ? T.S("Link.Restore.NothingElse") : T.N("Link.Restore.PutBack", changes));
    public static string Sentences(params string[] sentences) => string.Join(T.S("List.Sentences"), sentences.Where(x => x.Length > 0));
    // What a remembered allowance is called in Settings, from its key.
    public static string Remembered(string key, Preferences preferences)
    {
        int slash = key.IndexOf('/'); string verb = slash < 0 ? key : key[..slash], rest = slash < 0 ? "" : key[(slash + 1)..];
        return verb switch
        {
            "on" => LinkConsent.Remembered(rest, true),
            "off" => LinkConsent.Remembered(rest, false),
            "scene-start" => T.F("Link.Remembered.SceneStart", preferences.AllScenes().FirstOrDefault(s => s.Id == rest.Split('=')[0])?.Name ?? rest.Split('=')[0]),
            "scene-stop" => T.S("Link.Remembered.SceneStop"),
            "restore" => T.S("Link.Remembered.Restore"),
            _ => key,
        };
    }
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
