using System.Text.Json;

namespace Poise;

public enum FailureKind { Unavailable, NeedsSetup, Permission, Identity, Conflict, Io, Native, Invalid }
public sealed record Failure(FailureKind Kind, string Message);
public sealed record Result<T>(T? Value, Failure? Error)
{
    public bool Ok => Error is null;
    public static Result<T> Success(T value) => new(value, null);
    public static Result<T> Fail(FailureKind kind, string message) => new(default, new(kind, message));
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
public sealed record SwitchDefinition(string Id, string Name, string Description, string Glyph, string Color);
public static class Catalog
{
    public static readonly SwitchDefinition[] All = [
        new("desktopIcons", "Hide Desktop Icons", "Clear the files and folders off your desktop. Your files stay where they are.", "▦", "#42C7BE"),
        new("backdrop", "Backdrop", "A color, gradient, mesh or picture behind the window you show.", "▣", "#B38AFF"),
        new("otherApps", "Hide Other Apps", "Minimize other apps. Restore only the windows Poise minimized.", "▤", "#65A8FF"),
        new("dock", "Hide Taskbar", "Keep the taskbar out of the way. Reveal it at the screen edge.", "▁", "#6EC9EF"),
        new("menuBar", "Tray Icons", "Choose which icons appear in the Windows notification area.", "☰", "#A8ACEF"),
        new("darkMode", "Dark Mode", "Switch Windows and supported apps to a dark appearance.", "◐", "#B49EFF"),
        new("nightShift", "Night light", "Adjust warmer display colors in Windows Settings.", "☾", "#FFBD63"),
        new("trueTone", "Adaptive Color", "Manage display color adjustments supported by your hardware.", "◉", "#FFB66C"),
        new("screenSaver", "Screen Saver", "Start your configured Windows screen saver now.", "▧", "#FF8CBD"),
        new("doNotDisturb", "Do Not Disturb", "Manage Windows notifications in Settings. One-click control is unavailable.", "☽", "#A68EFF"),
        new("keepAwake", "Keep Awake", "Keep the display and computer awake until the job is done.", "☕", "#FFAB56"),
        new("airPods", "Headphones", "Manage paired headphones in Windows Bluetooth Settings.", "♫", "#80DFBB"),
        new("alertSounds", "Mute Alert Sounds", "Mute the Windows System Sounds audio session, leaving media alone.", "♪", "#FFCD73"),
        new("microphone", "Mute Microphone", "Mute the current default recording input. Other inputs are unaffected.", "♩", "#FF898D"),
        new("keyboardLock", "Lock Keyboard", "Hold ordinary keys while cleaning. Press Esc five times to unlock.", "⌨", "#BFE963"),
        new("spotlight", "Pointer Spotlight", "Dim the screen around your pointer so viewers can follow it.", "⌖", "#FF96CA")
    ];
    public static SwitchDefinition Get(string id) => All.First(x => x.Id == id);
}
public sealed class Preferences
{
    public int Version { get; set; } = 1;
    public string Layout { get; set; } = "List";
    public string Theme { get; set; } = "Dark";
    public bool UsageOrder { get; set; }
    public bool Countdown { get; set; } = true;
    public int RecordingMinutes { get; set; }
    public List<string> Recording { get; set; } = ["desktopIcons", "backdrop", "keepAwake", "alertSounds"];
    public List<string> Order { get; set; } = ["darkMode", "keepAwake", "desktopIcons", "doNotDisturb", "otherApps", "dock", "alertSounds", "microphone", "backdrop", "spotlight", "keyboardLock", "screenSaver", "airPods", "menuBar", "nightShift", "trueTone"];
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
    public string RecordingResolution { get; set; } = "As it is";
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
    public string? Error { get; set; }
}
public sealed class Journal
{
    public int Version { get; set; } = 1;
    public bool Recording { get; set; }
    public DateTimeOffset? RecordingEnd { get; set; }
    public DateTimeOffset? RecordingStart { get; set; }
    public List<JournalEntry> Entries { get; set; } = [];
}
public sealed class FileStore
{
    public string Root { get; }
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public FileStore(string root) { Root = Path.GetFullPath(root); Directory.CreateDirectory(Root); }
    public T Load<T>(string name, Func<T> empty)
    {
        var path = Path.Combine(Root, name);
        if (!File.Exists(path)) return empty();
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? throw new InvalidDataException($"{name} is empty.");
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
