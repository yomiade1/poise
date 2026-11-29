using System.Web;

namespace Poise;

public static class Commands
{
    // The names five switches had before 0.3.0. They are still accepted on the command line and in links,
    // in any letter case, and resolve to the current identifier.
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(Schema.Renamed, StringComparer.OrdinalIgnoreCase);
    public static string? ResolveSwitch(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (Aliases.TryGetValue(id, out var canonical)) return canonical;
        return Catalog.All.FirstOrDefault(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Id;
    }
    // Forget and retry must reach anything in the journal: a failed resolution change, or a switch from another version.
    public static string? ResolvePending(string? id, IEnumerable<JournalEntry> pending)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return ResolveSwitch(id) ?? pending.FirstOrDefault(e => e.Switch.Equals(id, StringComparison.OrdinalIgnoreCase))?.Switch;
    }
    public const int MaxMinutes = 10080;
    static readonly HashSet<string> UriCommands = ["show", "settings", "status", "list", "on", "off", "toggle", "recording-start", "recording-stop", "scene-start", "scene-stop", "scenes", "restore"];
    // Every command the command line accepts, for the message when one is not known.
    public const string Known = "show, settings, list, status, on, off, toggle, scenes, scene-start, scene-stop, recording-start, recording-stop, restore, forget, quit";
    // A poise:// link can be opened by any web page or document, so it may only do things that are visible,
    // reversible and cannot reduce the user's privacy: it can never unmute the microphone, lock the keyboard,
    // quit (which skips confirmation), or forget a pending restoration.
    public static Result<string[]> FromUri(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "poise") return Result<string[]>.Fail(FailureKind.Invalid, "Not a poise:// link.");
        string command = uri.Host.ToLowerInvariant();
        if (!UriCommands.Contains(command)) return Result<string[]>.Fail(FailureKind.Permission, $"Links cannot run '{command}'. Use the Poise window or the command line.");
        var args = new List<string> { "--command", command };
        string path = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        if (command is "on" or "off" or "toggle")
        {
            string? id = ResolveSwitch(path);
            if (id is null) return Result<string[]>.Fail(FailureKind.Invalid, "Unknown switch identifier.");
            if (id == "keyboardLock") return Result<string[]>.Fail(FailureKind.Permission, "Links cannot lock the keyboard.");
            if (id == "microphone" && command != "on") return Result<string[]>.Fail(FailureKind.Permission, "Links can mute the microphone but never unmute it.");
            args.Add(id);
        }
        else if (command == "scene-start")
        {
            // The scene is looked up when the command runs. A name that looks like an option is refused here,
            // so a link can never pass one on.
            if (path.Length == 0) return Result<string[]>.Fail(FailureKind.Invalid, "Name the scene to start, such as poise://scene-start/present.");
            if (path.StartsWith('-') || path.Contains('/') || path.Length > Scene.MaxName + 16) return Result<string[]>.Fail(FailureKind.Invalid, "Unknown scene.");
            args.Add(path);
        }
        else if (path.Length > 0) return Result<string[]>.Fail(FailureKind.Invalid, "This link has an unexpected path.");
        string? minutes = HttpUtility.ParseQueryString(uri.Query)["minutes"];
        if (minutes != null)
        {
            if (command is not ("on" or "toggle" or "recording-start" or "scene-start")) return Result<string[]>.Fail(FailureKind.Invalid, "Minutes apply only to on, toggle, scene-start and recording-start.");
            if (!int.TryParse(minutes, out int n) || n < 0 || n > MaxMinutes) return Result<string[]>.Fail(FailureKind.Invalid, $"Minutes must be 0 through {MaxMinutes}.");
            args.Add("--minutes"); args.Add(n.ToString());
        }
        return Result<string[]>.Success([.. args]);
    }
    // A poise:// launch must carry nothing but the link. Anything else would let a crafted link smuggle
    // options such as --output or --data-dir through a launcher that does not quote arguments.
    public static bool IsUriLaunch(string[] args, out string? error)
    {
        error = null;
        if (!args.Contains("--uri")) return false;
        if (args.Length != 2 || args[0] != "--uri") error = "A poise:// link was combined with other options and was refused.";
        return true;
    }
    // A global shortcut is taken from every app while Poise runs, so it must include Ctrl or Win, or Alt together
    // with another modifier. Shift with a letter, or a key on its own, would swallow ordinary typing, and Alt
    // with a single key belongs to menus (Alt+F opens File). Keys: A-Z, 0-9, F1-F24.
    public static bool TryHotkey(string text, out uint modifiers, out uint key) => HotkeyProblem(text, out modifiers, out key) == null;
    public static string? HotkeyProblem(string text) => HotkeyProblem(text, out _, out _);
    static string? HotkeyProblem(string text, out uint modifiers, out uint key)
    {
        modifiers = 0; key = 0;
        const string keys = "Use one letter, digit or function key (F1 to F24) with Ctrl or Win, or with Alt and another modifier, such as Ctrl+Alt+R.";
        var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            string name = part.ToUpperInvariant();
            switch (name)
            {
                case "CTRL": modifiers |= 2; break;
                case "ALT": modifiers |= 1; break;
                case "SHIFT": modifiers |= 4; break;
                case "WIN": modifiers |= 8; break;
                default:
                    if (key != 0) return keys;
                    if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0])) key = name[0];
                    else if (name.Length is 2 or 3 && name[0] == 'F' && name[1..].All(char.IsAsciiDigit) && int.Parse(name[1..]) is >= 1 and <= 24 and var f) key = (uint)(0x70 + f - 1);
                    else return keys;
                    break;
            }
        }
        if (key == 0) return keys;
        if (modifiers == 1) return "Alt with a single key is used by menus in other apps. Add Ctrl, Shift or Win.";
        if ((modifiers & (1 | 2 | 8)) == 0) return "Add Ctrl or Win, or Alt with Shift. A shortcut without one would take that key away from every app while you type.";
        return null;
    }
    // What a shortcut is for, in words, for messages about it.
    // A scene's shortcut is saved under the scene's owner name ("recording" for Record, as before).
    public static string HotkeyAction(string id, Preferences? preferences = null) =>
        id == "panel" ? "Open Poise"
        : Scene.IsOwner(id) ? (preferences?.SceneName(id) ?? Scene.BuiltInName(Scene.IdOf(id)) ?? "A deleted") + " scene"
        : Catalog.Find(Schema.Id(id))?.Name ?? id;
}
