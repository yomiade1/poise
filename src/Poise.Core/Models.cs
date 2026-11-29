using System.Text.Json;

namespace Poise;

// Gone: the exact target that was changed no longer exists, and nothing remains to restore on it.
public enum FailureKind { Unavailable, NeedsSetup, Permission, Identity, Conflict, Io, Native, Invalid, Gone }
// Message is a sentence for the user. Detail, when there is one, is what Windows itself said, with its code:
// shown under Details and written to the log, never used as a caption.
public sealed record Failure(FailureKind Kind, string Message, string? Detail = null);
public sealed record Result<T>(T? Value, Failure? Error)
{
    public bool Ok => Error is null;
    public static Result<T> Success(T value) => new(value, null);
    public static Result<T> Fail(FailureKind kind, string message, string? detail = null) => new(default, new(kind, message, detail));
}
public sealed record Snapshot(string Identity, string Value, bool On);
public sealed record Change(Snapshot Before, Snapshot After);
public interface ISwitchAdapter
{
    string Id { get; }
    Result<Snapshot> Read();
    Result<Change> Prepare(bool on);
    Result<Snapshot> Write(Snapshot target);
}
public interface ICompositeRestore
{
    Result<bool> Restore(Change change);
}
// Adapters whose current target can differ from the one originally changed (a device, a window)
// read the original target by its recorded identity instead of whatever is current now.
public interface ITargetedRead
{
    // Returns FailureKind.Gone only when the original target provably no longer exists and needs no restoration.
    Result<Snapshot> ReadTarget(Snapshot before);
}
// An adapter with something to tell the user about the change it has just prepared: what it left out, and why.
// It is passed on only when the change succeeds, and it is not an error.
public interface IChangeNote
{
    string? Note { get; }
}
// A switch whose target can change while its change is in effect (the default microphone). Asked to turn on
// again after the target has moved, it adds the new target to what Poise holds instead of refusing, and never
// touches a target Poise already holds.
public interface IMovingTarget
{
    // The change that turns on whatever the switch points at now, leaving out every target in held.
    // Before equals After when there is nothing new to change.
    Result<Change> PrepareAdditional(IReadOnlyList<Snapshot> held);
}
public sealed record SwitchDefinition(string Id, string Name, string Description, string Glyph, string Color);
public static class Catalog
{
    public static readonly SwitchDefinition[] All = [
        new("desktopIcons", "Hide Desktop Icons", "Clear the files and folders off your desktop. Your files stay where they are.", "▦", "#42C7BE"),
        new("backdrop", "Backdrop", "A color, gradient, mesh or picture behind the window you show.", "▣", "#B38AFF"),
        new("otherApps", "Hide Other Apps", "Minimize other apps. Restore only the windows Poise minimized.", "▤", "#65A8FF"),
        new("taskbar", "Hide Taskbar", "Keep the taskbar out of the way. Reveal it at the screen edge.", "▁", "#6EC9EF"),
        new("trayIcons", "Tray Icons", "Choose which icons appear in the Windows notification area.", "☰", "#A8ACEF"),
        new("darkMode", "Dark Mode", "Switch Windows and supported apps to a dark appearance.", "◐", "#B49EFF"),
        new("nightLight", "Night light", "Adjust warmer display colors in Windows Settings.", "☾", "#FFBD63"),
        new("adaptiveColor", "Adaptive Color", "Manage display color adjustments supported by your hardware.", "◉", "#FFB66C"),
        new("screenSaver", "Screen Saver", "Start your configured Windows screen saver now.", "▧", "#FF8CBD"),
        new("doNotDisturb", "Do Not Disturb", "Manage Windows notifications in Settings. One-click control is unavailable.", "☽", "#A68EFF"),
        new("keepAwake", "Keep Awake", "Keep the display and computer awake until the job is done.", "☕", "#FFAB56"),
        new("headphones", "Headphones", "Manage paired headphones in Windows Bluetooth Settings.", "♫", "#80DFBB"),
        new("alertSounds", "Mute Alert Sounds", "Mute the Windows System Sounds audio session, leaving media alone.", "♪", "#FFCD73"),
        new("microphone", "Mute Microphone", "Mute the current default recording input. Other inputs are unaffected.", "♩", "#FF898D"),
        new("keyboardLock", "Lock Keyboard", "Hold ordinary keys while cleaning. Press Esc five times to unlock.", "⌨", "#BFE963"),
        new("spotlight", "Pointer Spotlight", "Dim the screen around your pointer so viewers can follow it.", "⌖", "#FF96CA")
    ];
    // Name and Description above are the English that scripts see in command replies, and never change with the
    // language. What people are shown comes from these: the switch's name, what it does, and its name as it
    // reads inside a sentence ("hide desktop icons").
    public static string Title(string id) => T.Has($"Switch.{id}.Name") ? T.S($"Switch.{id}.Name") : Find(id)?.Name ?? id;
    public static string About(string id) => T.Has($"Switch.{id}.About") ? T.S($"Switch.{id}.About") : Find(id)?.Description ?? "";
    public static string Phrase(string id) => T.Has($"Switch.{id}.Phrase") ? T.S($"Switch.{id}.Phrase") : Title(id);
    public static SwitchDefinition Get(string id) => All.First(x => x.Id == id);
    public static SwitchDefinition? Find(string id) => All.FirstOrDefault(x => x.Id == id);
}
// The one-line status under a switch's name. An unavailable switch shows why, as text.
public static class SwitchCaption
{
    public static string For(Result<Snapshot> state, JournalEntry? pending, DateTimeOffset now) =>
        state.Error != null ? state.Error.Message
        : pending?.Error != null ? "Needs restoration"
        : pending?.Deadline is DateTimeOffset end ? $"Off in {Math.Max(0, (end - now).TotalMinutes):0} min"
        : state.Value!.On ? "On" : "";
    // The caption of the 0.4.0 flyout. It always says something: why a switch is unavailable, that a change
    // needs restoring, that it is on and who turned it on or when it ends, or, when off, what the switch does.
    // scene is the name of the scene that turned the switch on, when the caller knows it (a scene the user made
    // has a name only their settings know); the built-in scenes are named here.
    public static string Describe(Result<Snapshot> state, JournalEntry? pending, DateTimeOffset now, string hint = "", string? scene = null) =>
        state.Error != null ? state.Error.Message
        : pending?.Error != null ? "Needs restoring"
        : !state.Value!.On ? hint
        : pending?.Deadline is DateTimeOffset end ? "On · off in " + Span(end - now)
        : pending != null && Scene.IsOwner(pending.Owner) ? $"On · {scene ?? Scene.BuiltInName(Scene.IdOf(pending.Owner)) ?? "a"} scene"
        : "On";
    // "45 min", "2 h", "1 h 30 min". Rounded up to the minute, so a change with seconds left does not say 0.
    public static string Span(TimeSpan left)
    {
        int minutes = (int)Math.Ceiling(Math.Max(0, left.TotalMinutes) - 1e-9);
        if (minutes < 60) return T.F("Span.Minutes", minutes);
        return minutes % 60 == 0 ? T.F("Span.Hours", minutes / 60) : T.F("Span.HoursMinutes", minutes / 60, minutes % 60);
    }
}
public sealed class SettingsSaveException(Exception inner) : IOException("Your settings could not be saved: " + inner.Message, inner);
public static class Failures
{
    // An unhandled failure is benign only when it is known to leave Poise's state intact: a cancelled wait,
    // a settings file that could not be written, a clipboard another app is holding, or a program or
    // Settings page that would not open. Everything else ends the app after restoring.
    public static bool IsBenign(Exception ex) =>
        ex is OperationCanceledException or SettingsSaveException
        || ex is System.Runtime.InteropServices.ExternalException { ErrorCode: unchecked((int)0x800401D0) }
        || ex is System.ComponentModel.Win32Exception && ex.StackTrace?.Contains("System.Diagnostics.Process.Start") == true;
}
// Several switches turned on together and restored together. Record is what Recording Mode was; Present and
// Focus are built in beside it; the user can add their own. One scene runs at a time.
public sealed class Scene
{
    public const string RecordId = "record", RecordOwner = "recording", OwnerPrefix = "scene:";
    public const int MaxName = 24, MaxScenes = 11;
    public static readonly string[] BuiltIn = [RecordId, "present", "focus"];
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Switches { get; set; } = [];
    public bool Countdown { get; set; }
    // Stops by itself after this many minutes. 0: runs until it is stopped.
    public int Minutes { get; set; }
    public string Resolution { get; set; } = "As it is";
    [System.Text.Json.Serialization.JsonIgnore] public bool IsBuiltIn => BuiltIn.Contains(Id);
    // Who a journal entry belongs to while this scene has it turned on, and the name its shortcut is saved under.
    // Record keeps the owner Recording Mode used, so every earlier version reads a Record session as its own;
    // the others are "scene:" and their identifier, which earlier versions restore at startup like any entry.
    [System.Text.Json.Serialization.JsonIgnore] public string Owner => OwnerOf(Id);
    public static string OwnerOf(string id) => id == RecordId ? RecordOwner : OwnerPrefix + id;
    public static bool IsOwner(string? owner) => owner == RecordOwner || (owner != null && owner.StartsWith(OwnerPrefix, StringComparison.Ordinal) && owner.Length > OwnerPrefix.Length);
    public static string IdOf(string owner) => owner == RecordOwner ? RecordId : owner[OwnerPrefix.Length..];
    public static string? BuiltInName(string id) => id switch { RecordId => "Record", "present" => "Present", "focus" => "Focus", _ => null };
    public static Scene Default(string id) => id switch
    {
        RecordId => new() { Id = RecordId, Name = "Record", Switches = ["desktopIcons", "backdrop", "keepAwake", "alertSounds"], Countdown = true },
        "present" => new() { Id = "present", Name = "Present", Switches = ["desktopIcons", "spotlight", "keepAwake", "alertSounds", "microphone"] },
        "focus" => new() { Id = "focus", Name = "Focus", Switches = ["otherApps", "taskbar", "alertSounds"] },
        _ => throw new ArgumentException("Not a built-in scene: " + id),
    };
}
public sealed class Preferences
{
    // The identifier scheme this file was written with. See Schema.
    public int Version { get; set; } = Schema.Current;
    public string Layout { get; set; } = "List";
    public string Theme { get; set; } = "Dark";
    public bool UsageOrder { get; set; }
    // The Record scene is what Recording Mode was. It is still stored in the members Recording Mode used
    // (Countdown, RecordingMinutes, Recording, RecordingResolution, and the "recording" shortcut), so a settings
    // file from any earlier version is the Record scene exactly, with nothing to convert, and an earlier
    // version that opens a newer file finds its Recording Mode as the user left it.
    [System.Text.Json.Serialization.JsonIgnore] public Scene Record { get; } = Scene.Default(Scene.RecordId);
    public bool Countdown { get => Record.Countdown; set => Record.Countdown = value; }
    public int RecordingMinutes { get => Record.Minutes; set => Record.Minutes = value; }
    public List<string> Recording { get => Record.Switches; set => Record.Switches = value; }
    public List<string> Order { get; set; } = ["darkMode", "keepAwake", "desktopIcons", "doNotDisturb", "otherApps", "taskbar", "alertSounds", "microphone", "backdrop", "spotlight", "keyboardLock", "screenSaver", "headphones", "trayIcons", "nightLight", "adaptiveColor"];
    public Dictionary<string, string> Shelves { get; set; } = [];
    public Dictionary<string, int> Uses { get; set; } = [];
    public Dictionary<string, int> Minutes { get; set; } = new() { ["keepAwake"] = 120 };
    public Dictionary<string, string> Hotkeys { get; set; } = new() { ["recording"] = "Ctrl+Alt+R", ["panel"] = "Ctrl+Alt+L" };
    public List<string> KeptApps { get; set; } = ["obs64", "ms-teams", "Teams", "Zoom", "ScreenClippingHost"];
    public string Look { get; set; } = "Mesh";
    public string Color { get; set; } = "#5145AC";
    public string Color2 { get; set; } = "#1CB8A8";
    public string Picture { get; set; } = "";
    public double Blur { get; set; } = 12;
    public double Angle { get; set; } = 45;
    public string SpotlightShape { get; set; } = "Circle";
    public double SpotlightSize { get; set; } = 170;
    public double Dim { get; set; } = 0.65;
    public bool WelcomeDone { get; set; }
    public string RecordingResolution { get => Record.Resolution; set => Record.Resolution = value; }
    // Every other scene: Present and Focus, which are built in, and the ones the user made. Earlier versions
    // ignore this member. A file without it gets the two built-in scenes as they come.
    public List<Scene> Scenes { get; set; } = [Scene.Default("present"), Scene.Default("focus")];
    // The name each kept app was added under ("obs64" is "OBS Studio"), so the list reads the same when the app
    // is not running. KeptApps still holds the process names, which is what Hide Other Apps goes by.
    public Dictionary<string, string> AppNames { get; set; } = [];
    // The scene the flyout's picker is on: what Start, the tray menu and Alt-click on the tray icon start.
    public string CurrentScene { get; set; } = Scene.RecordId;
    // On-screen confirmation when a shortcut, timer, link or scene changes something while the flyout is closed.
    public bool Confirmations { get; set; } = true;
    // The tray icon changes while a scene is on, the microphone is muted by Poise, or something needs attention.
    public bool TrayStatus { get; set; } = true;
    // Which displays the backdrop and the spotlight cover: one of DisplayTargets. With "Chosen", the display's
    // device name is in the member beside it; when that display is gone, the primary one is used.
    public string BackdropDisplay { get; set; } = "All";
    public string BackdropDisplayName { get; set; } = "";
    public string SpotlightDisplay { get; set; } = "All";
    public string SpotlightDisplayName { get; set; } = "";
    // What happens when a poise:// link would change something: "Ask" (the default, also for settings saved
    // before 0.6.0, which have no such member), "Allow" without asking, or "Off". See LinkGate.
    public string LinkMode { get; set; } = LinkModes.Ask;
    // The actions the user chose "Always allow this action" for, by LinkAsk.Key.
    public List<string> LinkAllowed { get; set; } = [];
    public const int MaxLinkAllowed = 64;
    public void AllowLink(string key) { if (string.IsNullOrWhiteSpace(key) || LinkAllowed.Contains(key)) return; LinkAllowed.Add(key); if (LinkAllowed.Count > MaxLinkAllowed) LinkAllowed.RemoveRange(0, LinkAllowed.Count - MaxLinkAllowed); }
    public bool ForgetLink(string key) => LinkAllowed.Remove(key);
    // Whether Poise may look for a newer version. Off unless the user turns it on, and nothing in 0.6.0 offers
    // that yet: Poise makes no network request by default. See UpdateCheck.
    public bool UpdateCheck { get; set; }
    public static readonly string[] DisplayTargets = ["All", "Primary", "Pointer", "Chosen"];
    // "Tiles" was a third layout until 0.5.0. A file that still says it loads as List (Normalize, below).
    public static readonly string[] Layouts = ["List", "Compact"], Themes = ["System", "Light", "Dark"], Looks = ["Color", "Gradient", "Mesh", "Picture", "Wallpaper"],
        SpotlightShapes = ["Circle", "Square", "Rectangle", "Band"], ShelfNames = ["Shown", "Under Show all", "Hidden"];
    // Replaces switch names from before 0.3.0 wherever settings refer to a switch. Safe to run again.
    public bool RenameIdentifiers()
    {
        bool changed = false;
        // Members a damaged file left null stay null here; Normalize replaces them with defaults.
        List<string> Names(List<string>? list)
        {
            if (list is null) return null!;
            var renamed = list.Where(id => !string.IsNullOrEmpty(id)).Select(Schema.Id).Distinct().ToList();
            changed |= !renamed.SequenceEqual(list); return renamed;
        }
        Dictionary<string, T> Keys<T>(Dictionary<string, T>? map, Func<T, T, T> both)
        {
            if (map is null) return null!;
            var renamed = new Dictionary<string, T>();
            // Current names first, so a value saved under the new name wins over a leftover under the old one.
            foreach (var pair in map.OrderBy(p => Schema.Renamed.ContainsKey(p.Key)))
            {
                string id = Schema.Id(pair.Key); changed |= id != pair.Key;
                renamed[id] = renamed.TryGetValue(id, out var existing) ? both(existing, pair.Value) : pair.Value;
            }
            return renamed;
        }
        Recording = Names(Recording); Order = Names(Order);
        if (Scenes != null) foreach (var scene in Scenes) if (scene != null) scene.Switches = Names(scene.Switches);
        Shelves = Keys(Shelves, (kept, _) => kept); Uses = Keys(Uses, (kept, old) => kept + old); Minutes = Keys(Minutes, (kept, _) => kept); Hotkeys = Keys(Hotkeys, (kept, _) => kept);
        return changed;
    }
    // --- Scenes ---
    // Record first, then Present and Focus, then the user's own in the order they were made.
    public IReadOnlyList<Scene> AllScenes() => [Record, .. Scenes];
    // By identifier or by name, in any letter case. Identifiers win, so a scene named like another's identifier cannot hide it.
    public Scene? FindScene(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim(); var all = AllScenes();
        return all.FirstOrDefault(s => s.Id.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault(s => s.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
    }
    public Scene SelectedScene() => AllScenes().FirstOrDefault(s => s.Id == CurrentScene) ?? Record;
    // The name to show for whatever owns a journal entry, or null when it is not a scene this file knows.
    public string? SceneName(string owner) => Scene.IsOwner(owner) ? AllScenes().FirstOrDefault(s => s.Owner == owner)?.Name ?? Scene.BuiltInName(Scene.IdOf(owner)) : null;
    // Why a name cannot be used for a scene (other than the one named by except), or null.
    public string? SceneNameProblem(string? name, string? except = null)
    {
        name = name?.Trim() ?? "";
        if (name.Length == 0) return "Give the scene a name.";
        if (name.Length > Scene.MaxName) return $"Use {Scene.MaxName} characters or fewer.";
        if (name.StartsWith('-') || name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\')) return "A scene name cannot start with a dash or contain a slash.";
        if (AllScenes().Any(s => s.Id != except && (s.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || s.Id.Equals(name, StringComparison.OrdinalIgnoreCase)))) return $"There is already a scene called {name}.";
        return null;
    }
    public Result<Scene> AddScene(string? name)
    {
        if (SceneNameProblem(name) is string problem) return Result<Scene>.Fail(FailureKind.Invalid, problem);
        if (Scenes.Count >= Scene.MaxScenes) return Result<Scene>.Fail(FailureKind.Invalid, $"Poise keeps up to {Scene.MaxScenes + 1} scenes. Delete one first.");
        string id; do id = "scene-" + Guid.NewGuid().ToString("N")[..8]; while (AllScenes().Any(s => s.Id == id));
        var scene = new Scene { Id = id, Name = name!.Trim(), Countdown = false };
        Scenes.Add(scene); return Result<Scene>.Success(scene);
    }
    // The built-in scenes keep their names: scripts and links start them by name.
    public string? RenameScene(string id, string? name)
    {
        var scene = AllScenes().FirstOrDefault(s => s.Id == id); if (scene == null) return "Poise has no such scene.";
        if (scene.IsBuiltIn) return $"{scene.Name} is built in and keeps its name.";
        if (SceneNameProblem(name, id) is string problem) return problem;
        scene.Name = name!.Trim(); return null;
    }
    public string? DeleteScene(string id)
    {
        var scene = AllScenes().FirstOrDefault(s => s.Id == id); if (scene == null) return "Poise has no such scene.";
        if (scene.IsBuiltIn) return $"{scene.Name} is built in and cannot be deleted. You can reset it instead.";
        Scenes.Remove(scene); Hotkeys.Remove(scene.Owner); if (CurrentScene == id) CurrentScene = Scene.RecordId;
        LinkAllowed.RemoveAll(key => key.StartsWith($"scene-start/{id}=", StringComparison.Ordinal)); return null;
    }
    // Puts a built-in scene back to what it turns on when Poise is first installed. Its shortcut is not touched.
    public string? ResetScene(string id)
    {
        var scene = AllScenes().FirstOrDefault(s => s.Id == id); if (scene == null) return "Poise has no such scene.";
        if (!scene.IsBuiltIn) return "Only the built-in scenes can be reset.";
        var d = Scene.Default(id); scene.Switches = d.Switches; scene.Countdown = d.Countdown; scene.Minutes = d.Minutes; scene.Resolution = d.Resolution; return null;
    }
    // Present and Focus always exist, nothing else claims a built-in identifier, and every scene is whole.
    void NormalizeScenes()
    {
        Scenes.RemoveAll(s => s is null || string.IsNullOrWhiteSpace(s.Id) || s.Id == Scene.RecordId);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Scenes.RemoveAll(s => !seen.Add(s.Id));
        var builtIn = Scene.BuiltIn.Skip(1).Select(id => Scenes.FirstOrDefault(s => s.Id == id) ?? Scene.Default(id)).ToList();
        Scenes = [.. builtIn, .. Scenes.Where(s => !s.IsBuiltIn).Take(Scene.MaxScenes - builtIn.Count)];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Record.Name };
        foreach (var s in Scenes)
        {
            if (s.IsBuiltIn) s.Name = Scene.BuiltInName(s.Id)!;
            s.Name = string.IsNullOrWhiteSpace(s.Name) ? s.Id : s.Name.Trim(); if (s.Name.Length > Scene.MaxName) s.Name = s.Name[..Scene.MaxName];
            // Two scenes with one name could not be told apart on the command line; the later one is numbered.
            string wanted = s.Name; for (int n = 2; !names.Add(s.Name); n++) s.Name = $"{wanted} {n}";
            s.Switches ??= []; s.Switches.RemoveAll(string.IsNullOrEmpty); s.Switches = [.. s.Switches.Distinct()];
            s.Resolution ??= "As it is"; s.Minutes = Math.Clamp(s.Minutes, 0, Commands.MaxMinutes);
        }
    }
    // Replace members a hand-edited or older file left null or out of range, so the rest of the app never sees them.
    public Preferences Normalize()
    {
        var d = new Preferences();
        Layout ??= d.Layout; Theme ??= d.Theme; Recording ??= d.Recording; Order ??= d.Order; Shelves ??= d.Shelves; Uses ??= d.Uses; Minutes ??= d.Minutes;
        Hotkeys ??= d.Hotkeys; KeptApps ??= d.KeptApps; Look ??= d.Look; Color ??= d.Color; Color2 ??= d.Color2; Picture ??= d.Picture; SpotlightShape ??= d.SpotlightShape; RecordingResolution ??= d.RecordingResolution;
        Recording.RemoveAll(string.IsNullOrEmpty); Order.RemoveAll(string.IsNullOrEmpty); KeptApps.RemoveAll(string.IsNullOrEmpty);
        Scenes ??= d.Scenes; AppNames ??= []; foreach (string key in AppNames.Where(n => string.IsNullOrWhiteSpace(n.Value)).Select(n => n.Key).ToArray()) AppNames.Remove(key);
        BackdropDisplay ??= d.BackdropDisplay; BackdropDisplayName ??= ""; SpotlightDisplay ??= d.SpotlightDisplay; SpotlightDisplayName ??= "";
        LinkMode = LinkModes.Parse(LinkMode) ?? d.LinkMode; LinkAllowed ??= []; LinkAllowed.RemoveAll(string.IsNullOrWhiteSpace); LinkAllowed = [.. LinkAllowed.Distinct().Take(MaxLinkAllowed)];
        RenameIdentifiers();
        NormalizeScenes();
        if (CurrentScene is null || AllScenes().All(s => s.Id != CurrentScene)) CurrentScene = Scene.RecordId;
        if (!DisplayTargets.Contains(BackdropDisplay)) BackdropDisplay = d.BackdropDisplay;
        if (!DisplayTargets.Contains(SpotlightDisplay)) SpotlightDisplay = d.SpotlightDisplay;
        if (!Layouts.Contains(Layout)) Layout = d.Layout;
        if (!Themes.Contains(Theme)) Theme = d.Theme;
        if (!Looks.Contains(Look)) Look = d.Look;
        if (!SpotlightShapes.Contains(SpotlightShape)) SpotlightShape = d.SpotlightShape;
        foreach (string key in Shelves.Where(p => !ShelfNames.Contains(p.Value)).Select(p => p.Key).ToArray()) Shelves.Remove(key);
        foreach (string key in Hotkeys.Where(p => p.Value is null).Select(p => p.Key).ToArray()) Hotkeys.Remove(key);
        foreach (string key in Minutes.Keys.ToArray()) Minutes[key] = Math.Clamp(Minutes[key], 0, Commands.MaxMinutes);
        foreach (string key in Uses.Keys.ToArray()) Uses[key] = Math.Max(0, Uses[key]);
        RecordingMinutes = Math.Clamp(RecordingMinutes, 0, Commands.MaxMinutes);
        // The same limits the overlays apply when drawing, so a stored value is never outside what is shown.
        Blur = Math.Clamp(Blur, 0, 60); Angle = Math.Clamp(Angle, 0, 360); SpotlightSize = Math.Clamp(SpotlightSize, 40, 700); Dim = Math.Clamp(Dim, 0.1, 0.95);
        return this;
    }
}
public sealed class JournalEntry
{
    public Guid Token { get; set; } = Guid.NewGuid();
    public string Switch { get; set; } = "";
    public string Owner { get; set; } = "manual";
    public Snapshot Before { get; set; } = new("", "", false);
    public Snapshot After { get; set; } = new("", "", true);
    public string Phase { get; set; } = "prepared";
    public DateTimeOffset? Deadline { get; set; }
    public DateTimeOffset? Created { get; set; } = DateTimeOffset.UtcNow;
    public string? Error { get; set; }
}
public sealed class Journal
{
    // The file's structure. Unchanged since 0.1.2; earlier versions refuse any other value.
    public int Version { get; set; } = 1;
    // The identifier scheme of the switch names in Entries. See Schema.
    public int Identifiers { get; set; } = Schema.Current;
    // A scene is running. Earlier versions read this as "Recording Mode is on" and restore everything at startup.
    public bool Recording { get; set; }
    // Which scene. Earlier versions ignore this member; a journal without it that says Recording is a Record session.
    public string? Scene { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? RunningScene => Recording ? string.IsNullOrWhiteSpace(Scene) ? Poise.Scene.RecordId : Scene : null;
    public DateTimeOffset? RecordingEnd { get; set; }
    public DateTimeOffset? RecordingStart { get; set; }
    public List<JournalEntry> Entries { get; set; } = [];
    public const string Incomplete = "This record is incomplete, so Poise cannot tell what to restore. Check the setting yourself, then Forget this change.";
    // Makes a hand-edited or damaged journal safe to work with, without dropping anything that names a change:
    // a record with missing parts is kept, marked, never written to the PC, and can be forgotten.
    public Journal Validate()
    {
        Entries ??= [];
        Entries.RemoveAll(e => e is null);
        if (!Recording || string.IsNullOrWhiteSpace(Scene)) Scene = null;
        foreach (var e in Entries)
        {
            bool whole = e.Before is { Identity: not null, Value: not null } && e.After is { Identity: not null, Value: not null };
            if (string.IsNullOrEmpty(e.Switch)) e.Switch = "unknown";
            if (string.IsNullOrEmpty(e.Owner)) e.Owner = "manual";
            // An unknown phase is treated like an interrupted change: its outcome is not assumed.
            if (string.IsNullOrEmpty(e.Phase)) e.Phase = "prepared";
            if (e.Token == Guid.Empty) e.Token = Guid.NewGuid();
            if (whole) continue;
            e.Before = new("", e.Before?.Value ?? "", e.Before?.On ?? false); e.After = new("", e.After?.Value ?? "", e.After?.On ?? true);
            e.Error = Incomplete;
        }
        return this;
    }
}
public sealed class FileStore
{
    public string Root { get; }
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public FileStore(string root) { Root = Path.GetFullPath(root); Directory.CreateDirectory(Root); }
    public string PathOf(string name) => Path.Combine(Root, name);
    public T Load<T>(string name, Func<T> empty)
    {
        var path = Path.Combine(Root, name);
        if (!File.Exists(path)) return empty();
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{name} is empty.");
    }
    // For data that is not safety-critical: a malformed file falls back to its backup, then to defaults.
    // The unreadable file is kept beside it (never deleted) so the user can recover it by hand.
    public T LoadOrRecover<T>(string name, Func<T> empty, out string? notice)
    {
        notice = null;
        try { return Load(name, empty); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException)
        {
            string path = Path.Combine(Root, name), kept = path + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
            File.Copy(path, kept);
            T value;
            try { value = File.Exists(path + ".bak") ? JsonSerializer.Deserialize<T>(File.ReadAllText(path + ".bak"), Json) ?? empty() : empty(); notice = $"{name} could not be read, so its last backup was used."; }
            catch (Exception inner) when (inner is JsonException or NotSupportedException) { value = empty(); notice = $"{name} could not be read, so defaults were used."; }
            notice += $" The unreadable copy was kept as {Path.GetFileName(kept)}.";
            Save(name, value); return value;
        }
    }
    public void Save<T>(string name, T value)
    {
        string path = Path.Combine(Root, name), temp = path + ".new";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(stream, value, Json); stream.Flush(true); }
        if (File.Exists(path)) File.Replace(temp, path, path + ".bak", true);
        else File.Move(temp, path);
    }
}
public static class ProductInfo
{
    public static string Version { get; } = typeof(ProductInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
// A bounded local log. It never leaves this PC.
public static class Log
{
    static string? path;
    static readonly object gate = new();
    public static void Open(string root) { string dir = Path.Combine(root, "logs"); Directory.CreateDirectory(dir); path = Path.Combine(dir, "poise.log"); }
    public static void Write(string message)
    {
        if (path is null) return;
        try
        {
            lock (gate)
            {
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Move(path, path + ".1", true);
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
