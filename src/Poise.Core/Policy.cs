namespace Poise;

// Restrictions an administrator sets for this PC or this user (S4). They are read once at startup from
// HKLM\Software\Policies\Poise and HKCU\Software\Policies\Poise, never written, and always win over the user's
// own settings. A value under HKLM wins over the same value under HKCU. Reading goes through IPolicySource so
// that every policy can be tested without a registry.
public interface IPolicySource
{
    // The value as stored (an int for REG_DWORD, a string for REG_SZ), or null when it is not set. machine: HKLM.
    object? Read(bool machine, string name);
}
public sealed class NoPolicy : IPolicySource { public object? Read(bool machine, string name) => null; }

// One value an administrator can set: its registry name, its type, and what it does, for the documentation and
// the ADMX template, which a test keeps in step with this list.
public sealed record PolicyValue(string Name, string Type, string Effect);

public sealed record PolicySettings
{
    public const string Key = @"Software\Policies\Poise";
    public static readonly PolicySettings None = new();
    public static readonly PolicyValue[] Values =
    [
        new("DisableLinks", "REG_DWORD", "1: poise:// links are ignored, whatever the user chose."),
        new("LinkMode", "REG_SZ", "Ask, Allow or Off: forces what happens when a poise:// link is opened. DisableLinks wins over it."),
        new("DisableKeyboardLock", "REG_DWORD", "1: Lock Keyboard cannot be turned on, by hand, by a shortcut, from the command line or as part of a scene."),
        new("DisableAutomation", "REG_DWORD", "1: commands from the command line and the pipe are refused, except show, settings and quit."),
        new("DisableResolutionChange", "REG_DWORD", "1: a scene never changes the display resolution."),
        new("LockSettings", "REG_DWORD", "1: settings are shown but cannot be changed."),
        new("DisableUpdateCheck", "REG_DWORD", "1: Poise never checks for a newer version, and the setting is not offered."),
    ];
    public bool DisableLinks { get; init; }
    // The forced mode, or null when the user's own choice stands.
    public string? LinkMode { get; init; }
    public bool DisableKeyboardLock { get; init; }
    public bool DisableAutomation { get; init; }
    public bool DisableResolutionChange { get; init; }
    public bool LockSettings { get; init; }
    public bool DisableUpdateCheck { get; init; }
    public bool Any => this != None;
    // The names of the values that are in force, for the log and the diagnostic report.
    public IEnumerable<string> InForce()
    {
        if (DisableLinks) yield return nameof(DisableLinks);
        if (LinkMode != null) yield return $"{nameof(LinkMode)}={LinkMode}";
        if (DisableKeyboardLock) yield return nameof(DisableKeyboardLock);
        if (DisableAutomation) yield return nameof(DisableAutomation);
        if (DisableResolutionChange) yield return nameof(DisableResolutionChange);
        if (LockSettings) yield return nameof(LockSettings);
        if (DisableUpdateCheck) yield return nameof(DisableUpdateCheck);
    }

    public const string Managed = "Managed by your organization.";
    public const string KeyboardLockOff = "Lock Keyboard is turned off by your organization.";
    public const string ResolutionOff = "Changing the display resolution is turned off by your organization.";
    public const string AutomationOff = "Command-line automation is turned off by your organization.";
    public const string SettingsLocked = "Settings are managed by your organization and cannot be changed here.";
    public const string LinksForced = "What links may do is set by your organization.";

    public static PolicySettings Load(IPolicySource source)
    {
        object? Value(string name) => source.Read(true, name) ?? source.Read(false, name);
        // On: a non-zero number, or the text of one. Anything else that is present but unreadable also counts
        // as on, so a mistyped restriction restricts rather than silently doing nothing.
        bool On(string name) => Value(name) switch { null => false, int n => n != 0, long n => n != 0, string s when int.TryParse(s.Trim(), out int n) => n != 0, string s => s.Trim().Length > 0 && !s.Trim().Equals("false", StringComparison.OrdinalIgnoreCase), _ => true };
        // A forced mode that cannot be read is the most restrictive one.
        string? mode = Value("LinkMode") switch { null => null, string s when s.Trim().Length == 0 => null, string s => LinkModes.Parse(s) ?? LinkModes.Off, int n => n switch { 0 => LinkModes.Ask, 1 => LinkModes.Allow, _ => LinkModes.Off }, _ => LinkModes.Off };
        return new()
        {
            DisableLinks = On("DisableLinks"), LinkMode = mode, DisableKeyboardLock = On("DisableKeyboardLock"), DisableAutomation = On("DisableAutomation"),
            DisableResolutionChange = On("DisableResolutionChange"), LockSettings = On("LockSettings"), DisableUpdateCheck = On("DisableUpdateCheck"),
        };
    }
    // What happens when a link is opened: the policy's answer if it has one, otherwise the user's.
    public string EffectiveLinkMode(Preferences preferences) => DisableLinks ? LinkModes.Off : LinkMode ?? LinkModes.Parse(preferences.LinkMode) ?? LinkModes.Ask;
    public bool LinksManaged => DisableLinks || LinkMode != null;
    // Why a command from the command line or the pipe is refused, or null. Opening the flyout or Settings and
    // quitting are what the tray icon offers anyway, and the installer has to be able to ask Poise to quit.
    public string? CommandRefusal(string command) => DisableAutomation && command is not ("show" or "settings" or "quit") ? AutomationOff : null;
    // Why a switch cannot be turned on, or null.
    public string? SwitchRefusal(string id) => id == "keyboardLock" && DisableKeyboardLock ? KeyboardLockOff : id == "recordingResolution" && DisableResolutionChange ? ResolutionOff : null;
}
