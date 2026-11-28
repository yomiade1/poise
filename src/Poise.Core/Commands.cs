using System.Web;

namespace Poise;

public static class Commands
{
    // Plain names for switches whose stored identifiers predate the Windows release.
    // Identifiers stay unchanged because journals and preferences on disk refer to them.
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["taskbar"] = "dock", ["trayIcons"] = "menuBar", ["nightLight"] = "nightShift", ["adaptiveColor"] = "trueTone", ["headphones"] = "airPods",
    };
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
    static readonly HashSet<string> UriCommands = ["show", "settings", "status", "list", "on", "off", "toggle", "recording-start", "recording-stop", "restore"];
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
        else if (path.Length > 0) return Result<string[]>.Fail(FailureKind.Invalid, "This link has an unexpected path.");
        string? minutes = HttpUtility.ParseQueryString(uri.Query)["minutes"];
        if (minutes != null)
        {
            if (command is not ("on" or "toggle" or "recording-start")) return Result<string[]>.Fail(FailureKind.Invalid, "Minutes apply only to on, toggle and recording-start.");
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
    public static bool TryHotkey(string text, out uint modifiers, out uint key)
    {
        modifiers = 0; key = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL": modifiers |= 2; break;
                case "ALT": modifiers |= 1; break;
                case "SHIFT": modifiers |= 4; break;
                case "WIN": modifiers |= 8; break;
                default: if (part.Length != 1 || !char.IsAsciiLetterOrDigit(part[0]) || key != 0) return false; key = char.ToUpperInvariant(part[0]); break;
            }
        }
        return modifiers != 0 && key != 0;
    }
}
