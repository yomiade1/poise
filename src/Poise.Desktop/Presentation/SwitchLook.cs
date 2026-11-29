namespace Poise;

// How each switch appears in the 0.4.0 shell: its icon, the group it is listed under, what its row says while
// it is off, and, for the things Windows manages itself, the Settings page that does.
// Glyphs are code points shared by Segoe Fluent Icons and Segoe MDL2 Assets.
public enum SwitchKind { Switch, Action, Managed }
public sealed record SwitchLook(string Id, SwitchKind Kind, string Group, string Glyph, string Hint, string? Settings = null, string? SettingsName = null)
{
    public const string Screen = "Screen", Pointer = "Pointer and keyboard", Sound = "Sound", Power = "Power", Windows = "Managed by Windows";
    public static readonly string[] Groups = [Screen, Pointer, Sound, Power];
    // The constants above say which group a switch is in and never change; this is what a group is called on screen.
    public static string GroupTitle(string group) => group switch
    {
        Screen => T.S("Group.Screen"), Pointer => T.S("Group.Pointer"), Sound => T.S("Group.Sound"), Power => T.S("Group.Power"), _ => group,
    };
    // What a row says while its switch is off. Each look is made with the key of that sentence (Hint.<id>), or
    // with nothing; what is read back is the sentence itself.
    readonly string hintKey = Hint;
    public string Hint => hintKey.Length == 0 ? "" : T.S(hintKey);
    public static readonly SwitchLook[] All =
    [
        new("desktopIcons", SwitchKind.Switch, Screen, "", "Hint.desktopIcons"),
        new("backdrop", SwitchKind.Switch, Screen, "", "Hint.backdrop"),
        new("otherApps", SwitchKind.Switch, Screen, "", "Hint.otherApps"),
        new("taskbar", SwitchKind.Switch, Screen, "", "Hint.taskbar"),
        new("darkMode", SwitchKind.Switch, Screen, "", "Hint.darkMode"),
        new("spotlight", SwitchKind.Switch, Pointer, "", "Hint.spotlight"),
        new("keyboardLock", SwitchKind.Switch, Pointer, "", "Hint.keyboardLock"),
        new("microphone", SwitchKind.Switch, Sound, "", "Hint.microphone", "ms-settings:sound"),
        new("alertSounds", SwitchKind.Switch, Sound, "", "Hint.alertSounds", "ms-settings:sound"),
        new("keepAwake", SwitchKind.Switch, Power, "", "Hint.keepAwake"),
        new("screenSaver", SwitchKind.Action, Power, "", "Hint.screenSaver"),
        new("doNotDisturb", SwitchKind.Managed, Windows, "", "", "ms-settings:notifications", "Notifications"),
        new("nightLight", SwitchKind.Managed, Windows, "", "", "ms-settings:nightlight", "Night light"),
        new("adaptiveColor", SwitchKind.Managed, Windows, "", "", "ms-settings:display", "Display"),
        new("trayIcons", SwitchKind.Managed, Windows, "", "", "ms-settings:taskbar", "Taskbar"),
        new("headphones", SwitchKind.Managed, Windows, "", "", "ms-settings:bluetooth", "Bluetooth & devices"),
    ];
    public static SwitchLook Of(string id) => All.FirstOrDefault(l => l.Id == id) ?? new(id, SwitchKind.Switch, Screen, "", "");
    public static bool IsSwitch(string id) => Of(id).Kind == SwitchKind.Switch;
    // Where in Windows Settings the user can check or put back by hand what a pending change touched, when
    // there is such a place. Works for things that are not switches.
    public static string? RestoreIn(string id) => id switch
    {
        "recordingResolution" => "ms-settings:display",
        "darkMode" => "ms-settings:colors",
        "taskbar" => "ms-settings:taskbar",
        _ => All.FirstOrDefault(l => l.Id == id)?.Settings,
    };
}
// Other glyphs used by the shell.
public static class Glyphs
{
    public const string Settings = "", Restore = "", External = "", Next = "", Back = "", Warning = "",
        Up = "", Down = "", Remove = "", Record = "", List = "", Keyboard = "", Taskbar = "", Info = "",
        Link = "", Grip = "", Check = "";
}
