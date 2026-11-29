namespace Poise;

// How each switch appears in the 0.4.0 shell: its icon, the group it is listed under, what its row says while
// it is off, and, for the things Windows manages itself, the Settings page that does.
// Glyphs are code points shared by Segoe Fluent Icons and Segoe MDL2 Assets.
public enum SwitchKind { Switch, Action, Managed }
public sealed record SwitchLook(string Id, SwitchKind Kind, string Group, string Glyph, string Hint, string? Settings = null, string? SettingsName = null)
{
    public const string Screen = "Screen", Pointer = "Pointer and keyboard", Sound = "Sound", Power = "Power", Windows = "Managed by Windows";
    public static readonly string[] Groups = [Screen, Pointer, Sound, Power];
    public static readonly SwitchLook[] All =
    [
        new("desktopIcons", SwitchKind.Switch, Screen, "", "Files stay where they are"),
        new("backdrop", SwitchKind.Switch, Screen, "", "A clean surface behind your window"),
        new("otherApps", SwitchKind.Switch, Screen, "", "Minimizes every other app"),
        new("taskbar", SwitchKind.Switch, Screen, "", "Shows again at the screen edge"),
        new("darkMode", SwitchKind.Switch, Screen, "", "Windows and supported apps"),
        new("spotlight", SwitchKind.Switch, Pointer, "", "Dims the screen around the pointer"),
        new("keyboardLock", SwitchKind.Switch, Pointer, "", "Press Esc five times to unlock"),
        new("microphone", SwitchKind.Switch, Sound, "", "Default and call microphones", "ms-settings:sound"),
        new("alertSounds", SwitchKind.Switch, Sound, "", "System sounds only, media keeps playing", "ms-settings:sound"),
        new("keepAwake", SwitchKind.Switch, Power, "", "Stops the display and PC from sleeping"),
        new("screenSaver", SwitchKind.Action, Power, "", "Starts your Windows screen saver now"),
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
