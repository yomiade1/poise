using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Poise.Windows;

namespace Poise;

// What the settings window shows. Every setting is written the moment it changes; there is no Save button
// anywhere. What happened is said in the message line at the bottom of the window.

// Name is what the page is called in code, links and commands, and never changes; Title is what it is called on screen.
public sealed record SettingsPage(string Name, string Glyph, string TitleKey, string LeadKey, bool Listed = true)
{
    public string Title => T.S(TitleKey);
    public string Lead => T.S(LeadKey);
    public override string ToString() => Title;
}
// A change waiting to be restored. Works for anything in the journal, including a resolution change and
// switches from another version, so nothing here may depend on the entry being in the catalog.
public sealed class PendingChange : Observable
{
    public PendingChange(DesktopApp app, SettingsViewModel owner, JournalEntry entry)
    {
        Id = entry.Switch; var known = Catalog.Find(Id); Name = PendingText.Name(Id); Problem = entry.Error ?? "";
        Line = PendingText.Line(entry, app.Preferences, DateTimeOffset.UtcNow);
        CanOpen = known != null && SwitchLook.Of(Id).Kind != SwitchKind.Managed;
        SettingsLink = SwitchLook.RestoreIn(Id);
        Open = new Command(() => { app.Flyout.ShowDetail(Id); app.Flyout.ShowAtTray(); });
        OpenWindows = new Command(() => { if (SettingsLink != null) app.OpenLink(SettingsLink); });
        Retry = new Command(() => { string? error = app.Coordinator.Retry(Id); app.Report(error, T.S("SettingsVm.Pending.Restored")); owner.Say(error ?? T.F("SettingsVm.Said.Restored", Name), error != null); owner.RefreshPending(); });
        Forget = new Command(() => Confirming = true); Keep = new Command(() => Confirming = false);
        Confirm = new Command(() => { string? error = app.Coordinator.Forget(Id); app.Report(error, T.S("SettingsVm.Pending.Forgotten")); owner.Say(error ?? T.F("SettingsVm.Said.Forgotten", Name), error != null); owner.RefreshPending(); });
    }
    public string Id { get; }
    public string Name { get; }
    // Who turned it on, when, when it ends, and whether it needs restoring.
    public string Line { get; }
    public string Problem { get; }
    public bool NeedsAttention => Problem.Length > 0;
    public bool IsHealthy => Problem.Length == 0;
    public bool CanOpen { get; }
    public string? SettingsLink { get; }
    public bool HasSettingsLink => SettingsLink != null;
    public string OpenName => T.F("SettingsVm.Pending.OpenName", Name);
    public string RetryName => T.F("SettingsVm.Pending.RetryName", Name);
    public string RestoreName => T.F("SettingsVm.Pending.RestoreName", Name);
    public string ForgetName => T.F("SettingsVm.Pending.ForgetName", Name);
    public string WindowsName => T.F("SettingsVm.Pending.WindowsName", Name);
    public string ConfirmText => Attention.Question;
    public ICommand Open { get; }
    public ICommand OpenWindows { get; }
    public ICommand Retry { get; }
    public ICommand Forget { get; }
    public ICommand Keep { get; }
    public ICommand Confirm { get; }
    bool confirming;
    public bool Confirming { get => confirming; set => Set(ref confirming, value); }
}
// One switch on the Scenes page: whether the scene being edited turns it on.
public sealed class RecordingMember(DesktopApp app, SettingsViewModel owner, SwitchDefinition definition, string reason) : Observable
{
    public string Id => definition.Id;
    public string Name => Catalog.Title(definition.Id);
    // Why the switch cannot be used: policy's reason first, otherwise what the PC said when Settings opened.
    public string Reason => app.Policy.SwitchRefusal(definition.Id) ?? reason;
    public void Changed() { Raise(nameof(Included)); Raise(nameof(Reason)); }
    public bool Included
    {
        get => owner.Editing.Switches.Contains(definition.Id);
        set
        {
            if (value == Included) return; var scene = owner.Editing;
            if (value) scene.Switches.Add(definition.Id); else scene.Switches.RemoveAll(x => x == definition.Id);
            app.SavePreferences(); app.Refresh(); Raise(); owner.Say(T.F(value ? "SettingsVm.Said.SceneTurnsOn" : "SettingsVm.Said.SceneNoLongerTurnsOn", scene.Name, Name));
        }
    }
}
// An app that is running now, as the picker lists it: the name people know it by, its icon, and the process
// name Poise keeps it by.
public sealed record RunningApp(string Process, string Name, System.Windows.Media.ImageSource? Picture)
{
    public bool HasPicture => Picture != null;
    public override string ToString() => Name;
}
// An app Hide Other Apps leaves alone. Stored by process name; shown by the name people know it by.
public sealed class KeptApp(string process, string name, System.Windows.Media.ImageSource? picture, Action<string> remove)
{
    // The process name, which is what is stored and what a typed name is.
    public string Name => process;
    public string Shown => name;
    public string Tip => name == process ? process : T.F("SettingsVm.Kept.Tip", name, process);
    public System.Windows.Media.ImageSource? Picture => picture;
    public bool HasPicture => picture != null;
    public bool NoPicture => picture == null;
    public string RemoveName => T.F("SettingsVm.Kept.RemoveName", name);
    public ICommand Remove { get; } = new Command(() => remove(process));
}
// An action the user chose "Always allow this action" for, on the Links and automation page.
public sealed class RememberedLink(string key, string name, Action<string> remove)
{
    public string Key => key;
    public string Name => name;
    public string RemoveName => T.F("SettingsVm.Link.RemoveName", name);
    public ICommand Remove { get; } = new Command(() => remove(key));
}
// One switch on the Switches page: where it is listed and its place in its group.
public sealed class OrderItem : Observable
{
    readonly DesktopApp app; readonly SettingsViewModel owner;
    public OrderItem(DesktopApp app, SettingsViewModel owner, SwitchDefinition definition)
    {
        this.app = app; this.owner = owner; Id = definition.Id; Name = Catalog.Title(Id); Glyph = SwitchLook.Of(Id).Glyph;
        Up = new Command(() => owner.Move(Id, -1)); Down = new Command(() => owner.Move(Id, 1));
    }
    public string Id { get; }
    public string Name { get; }
    public string Glyph { get; }
    public string ShelfName => T.F("SettingsVm.Order.ShelfName", Name);
    public string UpName => T.F("SettingsVm.Order.UpName", Name);
    public string DownName => T.F("SettingsVm.Order.DownName", Name);
    public string GripName => T.F("SettingsVm.Order.GripName", Name);
    public ICommand Up { get; }
    public ICommand Down { get; }
    bool canUp, canDown;
    public bool CanUp { get => canUp; set => Set(ref canUp, value); }
    public bool CanDown { get => canDown; set => Set(ref canDown, value); }
    public IReadOnlyList<Choice<string>> Shelves => SettingsViewModel.Shelves;
    public Choice<string>? Shelf
    {
        get => Shelves.First(s => s.Value == app.Preferences.Shelves.GetValueOrDefault(Id, "Shown"));
        set { if (value is null || value == Shelf) return; app.SetShelf(Id, value.Value); Raise(); owner.Say(T.F(value.Value switch { "Shown" => "SettingsVm.Said.Shelf.Shown", "Under Show all" => "SettingsVm.Said.Shelf.UnderShowAll", _ => "SettingsVm.Said.Shelf.Hidden" }, Name)); }
    }
    public void Changed() => Raise(nameof(Shelf));
}
public sealed class OrderGroup(string name)
{
    // The group as SwitchLook names it, which is what switches are matched to; Title is what it is called on screen.
    public string Name { get; } = name;
    public string Title => ChoiceNameConverter.Name("Group", Name);
    public ObservableCollection<OrderItem> Items { get; } = [];
}
// One global shortcut. It is changed by choosing it and pressing the new keys.
public sealed class HotkeyItem : Observable
{
    public HotkeyItem(SettingsViewModel owner, string id, string name)
    {
        Id = id; Name = name;
        Listen = new Command(() => { if (Listening) owner.StopListening(); else owner.StartListening(this); });
        Clear = new Command(() => owner.SetHotkey(this, ""));
    }
    public string Id { get; }
    public string Name { get; }
    public string ChangeName => T.F("SettingsVm.Hotkey.ChangeName", Name);
    public string ClearName => T.F("SettingsVm.Hotkey.ClearName", Name);
    public ICommand Listen { get; }
    public ICommand Clear { get; }
    string keys = "", problem = ""; bool listening;
    // The saved shortcut, as text ("Ctrl+Alt+R") and as the keys to draw.
    public string Keys { get => keys; set { if (Set(ref keys, value)) { Raise(nameof(Parts)); Raise(nameof(Prompt)); Raise(nameof(Hint)); Raise(nameof(HasKeys)); } } }
    public bool HasKeys => keys.Length > 0;
    public string[] Parts => listening || keys.Length == 0 ? [] : keys.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    public bool Listening { get => listening; set { if (Set(ref listening, value)) { Raise(nameof(Parts)); Raise(nameof(Prompt)); Raise(nameof(Hint)); } } }
    // Why the shortcut does not work, or why the keys just pressed were refused.
    public string Problem { get => problem; set { if (Set(ref problem, value)) { Raise(nameof(Hint)); Raise(nameof(HasProblem)); } } }
    public bool HasProblem => problem.Length > 0;
    public string Prompt => listening ? T.S("SettingsVm.Hotkey.Prompt.Listening") : keys.Length == 0 ? T.S("SettingsVm.Hotkey.Prompt.Unset") : "";
    public string Hint => problem.Length > 0 ? problem : listening ? T.S("SettingsVm.Hotkey.Hint.Listening") : keys.Length > 0 ? T.S("SettingsVm.Hotkey.Hint.Active") : T.S("SettingsVm.Hotkey.Hint.Unset");
}

public sealed class SettingsViewModel : Observable
{
    readonly DesktopApp app;
    readonly DispatcherTimer quiet = new() { Interval = TimeSpan.FromSeconds(6) };
    Preferences P => app.Preferences;
    public static string Resting => T.S("SettingsVm.Resting");
    public static readonly IReadOnlyList<Choice<string>> Shelves = [new("Shown", T.S("SettingsVm.Shelf.Shown")), new("Under Show all", T.S("SettingsVm.Shelf.UnderShowAll")), new("Hidden", T.S("SettingsVm.Shelf.Hidden"))];
    public static readonly IReadOnlyList<SettingsPage> AllPages =
    [
        new("General", Glyphs.Settings, "SettingsVm.Page.General.Title", "SettingsVm.Page.General.Lead"),
        new("Scenes", Glyphs.Record, "SettingsVm.Page.Scenes.Title", "SettingsVm.Page.Scenes.Lead"),
        new("Switches", Glyphs.List, "SettingsVm.Page.Switches.Title", "SettingsVm.Page.Switches.Lead"),
        new("Shortcuts", Glyphs.Keyboard, "SettingsVm.Page.Shortcuts.Title", "SettingsVm.Page.Shortcuts.Lead"),
        new("Taskbar & Tray", Glyphs.Taskbar, "SettingsVm.Page.Taskbar.Title", "SettingsVm.Page.Taskbar.Lead"),
        new("Links and automation", Glyphs.Link, "SettingsVm.Page.Links.Title", "SettingsVm.Page.Links.Lead"),
        new("About", Glyphs.Info, "SettingsVm.Page.About.Title", "SettingsVm.Page.About.Lead"),
        new("Welcome", Glyphs.Info, "SettingsVm.Page.Welcome.Title", "SettingsVm.Page.Welcome.Lead", false),
    ];
    public SettingsViewModel(DesktopApp app)
    {
        this.app = app;
        quiet.Tick += (_, _) => { quiet.Stop(); Message = Resting; MessageIsProblem = false; };
        OpenFlyout = new Command(app.Flyout.ShowAtTray);
        ResetUsage = new Command(() => { P.Uses.Clear(); app.SavePreferences(); app.Flyout.Rebuild(); Say(T.S("SettingsVm.Said.UsageReset")); });
        RestoreAll = new Command(() => { string? error = app.RestoreEverything(); Say(error ?? T.S("SettingsVm.Said.AllRestored"), error != null); RefreshPending(); });
        Quit = new Command(app.Quit);
        ToggleRecording = new Command(StartOrStop);
        ExtendRecording = new Command(() => { app.Coordinator.ExtendScene(15); app.Refresh(); Say(T.F("SettingsVm.Said.Extended", app.Coordinator.RunningSceneName)); });
        NewScene = new Command(AddScene);
        DeleteScene = new Command(() => Ask("delete")); ResetScene = new Command(() => Ask("reset"));
        ConfirmSceneAction = new Command(DoAsked); CancelSceneAction = new Command(() => Ask(""));
        GoShortcuts = new Command(() => Show("Shortcuts"));
        AddPicked = new Command(() => AddApp(PickedApp?.Process, PickedApp?.Name)); AddTyped = new Command(() => { AddApp(TypedApp, null); TypedApp = ""; });
        OpenTaskbarSettings = new Command(() => app.OpenLink("ms-settings:taskbar"));
        TaskbarOptions = new Command(() => { app.Flyout.ShowDetail("taskbar"); app.Flyout.ShowAtTray(); });
        CopyReport = new Command(() =>
        {
            string report = JsonSerializer.Serialize(new { application = "Poise " + ProductInfo.Version, os = Environment.OSVersion.VersionString, recording = app.Coordinator.Journal.RunningScene == Scene.RecordId, scene = app.Coordinator.Journal.RunningScene, policy = app.Policy.InForce(), pending = app.Coordinator.Journal.Entries.Select(e => new { e.Switch, e.Phase, e.Error }), capabilities = Catalog.All.Select(d => new { d.Id, available = app.State(d.Id).Ok }) }, FileStore.Json);
            Clipboard.SetText(report);
            Say(T.S("SettingsVm.Said.ReportCopied"));
        });
        OpenDataFolder = new Command(() => app.OpenLink(app.Store.Root));
        GetStarted = new Command(() => { P.WelcomeDone = true; app.SavePreferences(); CloseRequested?.Invoke(); app.Flyout.ShowAtTray(); });
        RecordingMembers = [.. Catalog.All.Where(d => SwitchLook.IsSwitch(d.Id)).Select(d => new RecordingMember(app, this, d, app.State(d.Id).Error?.Message ?? ""))];
        foreach (string group in SwitchLook.Groups) OrderGroups.Add(new OrderGroup(group));
        editing = P.SelectedScene(); limitText = editing.Minutes.ToString(T.Culture); nameText = editing.Name;
        page = AllPages[0];
        Show("General");
    }
    public event Action? CloseRequested;
    // Raised after a switch has been moved, so the view can put keyboard focus back on the button that moved it.
    public event Action<string, int>? Moved;

    // --- Navigation and the message line ---
    public IReadOnlyList<SettingsPage> Pages { get; } = [.. AllPages.Where(p => p.Listed)];
    SettingsPage page;
    // The page selected in the navigation list, or null while a page that is not listed (Welcome) is showing.
    public SettingsPage? Page { get => page.Listed ? page : null; set { if (value != null && value != page) Show(value.Name); } }
    public string PageName => page.Name;
    // What the page is called on screen. PageName is its name in code.
    public string PageTitle => page.Title;
    public string Lead => page.Lead;
    public bool IsGeneral => page.Name == "General";
    public bool IsRecording => page.Name == "Scenes";
    public bool IsSwitches => page.Name == "Switches";
    public bool IsShortcuts => page.Name == "Shortcuts";
    public bool IsTaskbar => page.Name == "Taskbar & Tray";
    public bool IsLinks => page.Name == "Links and automation";
    public bool IsAbout => page.Name == "About";
    public bool IsWelcome => page.Name == "Welcome";
    public void Show(string name)
    {
        StopListening();
        // The page Recording Mode had is the Scenes page, on Record.
        if (name == "Recording Mode") { name = "Scenes"; editing = P.Record; }
        page = AllPages.FirstOrDefault(p => p.Name == name) ?? AllPages.First(p => p.Name == "About");
        // Each page shows the PC and the settings as they are when it is opened.
        switch (page.Name)
        {
            case "General": RefreshGeneral(); break;
            case "Scenes": RefreshRecording(); break;
            case "Switches": RefreshOrder(); break;
            case "Shortcuts": RefreshHotkeys(); break;
            case "Links and automation": RefreshLinks(); break;
        }
        foreach (string property in new[] { nameof(Page), nameof(PageName), nameof(PageTitle), nameof(Lead), nameof(IsGeneral), nameof(IsRecording), nameof(IsSwitches), nameof(IsShortcuts), nameof(IsTaskbar), nameof(IsLinks), nameof(IsAbout), nameof(IsWelcome) }) Raise(property);
    }
    // --- Policy (S4) ---
    // With settings locked by an administrator every page says so and its settings are disabled. Starting and
    // stopping, restoring, and quitting are not settings and stay available.
    public bool CanEdit => !app.Policy.LockSettings;
    public string ManagedNote => app.Policy.LockSettings ? PolicySettings.SettingsLocked : "";
    public void RefreshPolicy()
    {
        foreach (string property in new[] { nameof(CanEdit), nameof(ManagedNote), nameof(ResolutionLocked), nameof(CanChooseResolution), nameof(ResolutionHint) }) Raise(property);
        RaiseLinks(); foreach (var member in RecordingMembers) member.Changed();
    }
    // --- Links and automation ---
    // What happens when a poise:// link would change something. Policy can force the answer; the forced mode
    // is then what is shown, disabled, with the reason.
    public bool LinksAsk { get => app.LinkMode == LinkModes.Ask; set { if (value) SetLinkMode(LinkModes.Ask); } }
    public bool LinksAllow { get => app.LinkMode == LinkModes.Allow; set { if (value) SetLinkMode(LinkModes.Allow); } }
    public bool LinksOff { get => app.LinkMode == LinkModes.Off; set { if (value) SetLinkMode(LinkModes.Off); } }
    public bool CanChangeLinks => !app.Policy.LinksManaged && !app.Policy.LockSettings;
    public string LinksNote => app.Policy.LinksManaged ? PolicySettings.LinksForced : app.Policy.LockSettings ? PolicySettings.Managed : "";
    public string AutomationNote => app.Policy.DisableAutomation ? PolicySettings.AutomationOff : "";
    void SetLinkMode(string mode)
    {
        if (!CanChangeLinks || P.LinkMode == mode) { RaiseLinks(); return; }
        P.LinkMode = mode; app.SavePreferences(); RaiseLinks();
        Say(T.S(mode switch { LinkModes.Allow => "SettingsVm.Said.LinksAllow", LinkModes.Off => "SettingsVm.Said.LinksOff", _ => "SettingsVm.Said.LinksAsk" }));
    }
    void RaiseLinks() { foreach (string property in new[] { nameof(LinksAsk), nameof(LinksAllow), nameof(LinksOff), nameof(CanChangeLinks), nameof(LinksNote), nameof(AutomationNote), nameof(HasLinkAllowed) }) Raise(property); }
    public ObservableCollection<RememberedLink> LinkAllowed { get; } = [];
    public bool HasLinkAllowed => LinkAllowed.Count > 0;
    public void RefreshLinks()
    {
        LinkAllowed.Clear();
        foreach (string key in P.LinkAllowed) LinkAllowed.Add(new(key, LinkText.Remembered(key, P), ForgetLink));
        RaiseLinks();
    }
    void ForgetLink(string key)
    {
        if (app.Policy.LockSettings) { Say(PolicySettings.SettingsLocked, true); return; }
        string name = LinkText.Remembered(key, P);
        if (P.ForgetLink(key)) { app.SavePreferences(); Say(T.F("SettingsVm.Said.LinkForgotten", name)); }
        RefreshLinks();
    }
    string message = Resting; bool messageIsProblem, narrow;
    public string Message { get => message; private set => Set(ref message, value); }
    public bool MessageIsProblem { get => messageIsProblem; private set => Set(ref messageIsProblem, value); }
    // The inline confirmation, or what went wrong. A problem stays until the next message; a confirmation gives way to the resting line.
    public void Say(string text, bool problem = false)
    {
        quiet.Stop(); Message = text; MessageIsProblem = problem; Said?.Invoke();
        if (!problem) quiet.Start();
    }
    public event Action? Said;
    // Below about 720 units of width the navigation moves above the page and its items wrap.
    public bool Narrow { get => narrow; set { if (Set(ref narrow, value)) Raise(nameof(NavItemWidth)); } }
    public double NavItemWidth => narrow ? double.NaN : 220;
    public ICommand OpenFlyout { get; }
    // Called once a second with the app's own tick: Recording Mode can start or stop, and changes can be restored, from elsewhere.
    public void Tick()
    {
        Raise(nameof(RecordingButton)); Raise(nameof(IsRecordingOn)); Raise(nameof(ResolutionLocked)); Raise(nameof(CanChooseResolution)); Raise(nameof(ResolutionHint));
        if (IsRecording) { SyncScenes(); foreach (var member in RecordingMembers) member.Changed(); }
        if (IsGeneral && PendingShape() != pendingShape) RefreshPending();
    }

    // --- General ---
    public IReadOnlyList<string> Themes => Preferences.Themes;
    public IReadOnlyList<string> Layouts => Preferences.Layouts;
    public string Theme { get => P.Theme; set { if (value is null || value == P.Theme) return; P.Theme = value; app.SavePreferences(); Raise(); Say(value switch { "System" => T.S("SettingsVm.Said.ThemeSystem"), "Light" => T.S("SettingsVm.Said.ThemeLight"), "Dark" => T.S("SettingsVm.Said.ThemeDark"), _ => T.F("SettingsVm.Said.Theme", ChoiceNameConverter.Name("Theme", value)) }); } }
    public string Layout { get => P.Layout; set { if (value is null || value == P.Layout) return; P.Layout = value; app.SavePreferences(); app.Flyout.Rebuild(); Raise(); Say(T.F("SettingsVm.Said.Layout", ChoiceNameConverter.Name("Layout", value))); } }
    public bool UsageOrder { get => P.UsageOrder; set { if (value == P.UsageOrder) return; P.UsageOrder = value; app.SavePreferences(); app.Flyout.Rebuild(); Raise(); Say(T.S(value ? "SettingsVm.Said.UsageOrderOn" : "SettingsVm.Said.UsageOrderOff")); } }
    public ICommand ResetUsage { get; }
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string RunCommand => $"\"{Environment.ProcessPath}\" --background";
    static string? RunEntry() { using var key = Registry.CurrentUser.OpenSubKey(RunPath); return key?.GetValue("Poise") as string; }
    public bool StartWithWindows
    {
        get => RunEntry() == RunCommand;
        set
        {
            // A policy can deny this key. Nothing Poise tracks depends on it, so say so instead of failing.
            try
            {
                using var run = Registry.CurrentUser.CreateSubKey(RunPath);
                if (value) run.SetValue("Poise", RunCommand); else if (run.GetValue("Poise") as string == RunCommand) run.DeleteValue("Poise", false);
                Say(T.S(value ? "SettingsVm.Said.StartOn" : "SettingsVm.Said.StartOff"));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Say(T.F("SettingsVm.Said.StartRefused", ex.Message), true);
            }
            Raise(); Raise(nameof(LoginNote));
        }
    }
    // The entry stores this copy's path. Say so when it points at another copy, such as a moved or ZIP copy.
    public string LoginNote => RunEntry() is string current && current != RunCommand ? T.F("SettingsVm.General.LoginNote", current) : "";
    public ObservableCollection<PendingChange> Pending { get; } = [];
    string pendingSummary = "", pendingShape = "";
    public string PendingSummary { get => pendingSummary; private set => Set(ref pendingSummary, value); }
    string PendingShape() => string.Join("|", app.Coordinator.Journal.Entries.Select(e => $"{e.Token}:{e.Phase}:{e.Error}:{e.Deadline}"));
    public void RefreshPending()
    {
        var entries = app.Coordinator.Journal.Entries.ToArray(); pendingShape = PendingShape();
        Pending.Clear(); foreach (var entry in entries) Pending.Add(new PendingChange(app, this, entry));
        PendingSummary = entries.Length == 0 ? T.S("SettingsVm.Pending.None")
            : T.N("SettingsVm.Pending.Waiting", entries.Length);
    }
    void RefreshGeneral() { RefreshPending(); Raise(nameof(StartWithWindows)); Raise(nameof(LoginNote)); Raise(nameof(Theme)); Raise(nameof(Layout)); Raise(nameof(UsageOrder)); Raise(nameof(Confirmations)); Raise(nameof(TrayStatus)); }
    public bool Confirmations { get => P.Confirmations; set { if (value == P.Confirmations) return; P.Confirmations = value; app.SavePreferences(); Raise(); Say(T.S(value ? "SettingsVm.Said.ConfirmationsOn" : "SettingsVm.Said.ConfirmationsOff")); } }
    public bool TrayStatus { get => P.TrayStatus; set { if (value == P.TrayStatus) return; P.TrayStatus = value; app.SavePreferences(); app.RefreshTray(); Raise(); Say(T.S(value ? "SettingsVm.Said.TrayStatusOn" : "SettingsVm.Said.TrayStatusOff")); } }
    public ICommand RestoreAll { get; }
    public ICommand Quit { get; }

    // --- Scenes ---
    // One scene is edited at a time. Everything on the page is about that scene, except the apps to keep.
    Scene editing;
    public Scene Editing => editing;
    public ObservableCollection<SceneTab> SceneTabs { get; } = [];
    string tabShape = ""; SceneTab? editTab;
    public SceneTab? EditTab
    {
        get => editTab;
        set { if (value == null || value == editTab) { Raise(); return; } Edit(P.AllScenes().FirstOrDefault(s => s.Id == value.Id) ?? P.Record); }
    }
    // Makes the tabs match the scenes there are, and the page match the scene being edited.
    void SyncScenes()
    {
        if (P.AllScenes().All(s => s != editing)) editing = P.AllScenes().FirstOrDefault(s => s.Id == editing.Id) ?? P.Record;
        string shape = SceneTab.Shape(P);
        if (shape != tabShape) { tabShape = shape; editTab = null; SceneTabs.Clear(); foreach (var scene in P.AllScenes()) SceneTabs.Add(new SceneTab(scene)); }
        var wanted = SceneTabs.First(t => t.Id == editing.Id);
        if (wanted != editTab) { editTab = wanted; Raise(nameof(EditTab)); }
    }
    static readonly string[] SceneProperties = [nameof(SceneHeading), nameof(SceneNameText), nameof(SceneNameProblem), nameof(IsCustomScene), nameof(IsBuiltInScene), nameof(SceneShortcut), nameof(SceneNote), nameof(LimitText), nameof(Countdown), nameof(Resolution), nameof(ResolutionLocked), nameof(CanChooseResolution), nameof(ResolutionHint), nameof(RecordingButton), nameof(IsRecordingOn), nameof(ResolutionName), nameof(DeleteName), nameof(ResetName)];
    public void Edit(Scene scene)
    {
        editing = scene; asked = ""; SyncScenes();
        limitText = scene.Minutes.ToString(T.Culture); LimitProblem = ""; nameText = scene.Name; nameProblem = "";
        foreach (string property in SceneProperties) Raise(property);
        Raise(nameof(SceneQuestion)); Raise(nameof(SceneConfirmText)); Raise(nameof(IsAsking));
        foreach (var member in RecordingMembers) member.Changed();
    }
    public string SceneHeading => T.F("SettingsVm.Scene.Heading", editing.Name);
    public bool IsCustomScene => !editing.IsBuiltIn;
    public bool IsBuiltInScene => editing.IsBuiltIn;
    public string SceneNote => editing.IsBuiltIn ? T.F("SettingsVm.Scene.NoteBuiltIn", editing.Name) : T.S("SettingsVm.Scene.NoteCustom");
    public string SceneShortcut => P.Hotkeys.GetValueOrDefault(editing.Owner) is { Length: > 0 } keys ? keys : T.S("SettingsVm.Scene.NoShortcut");
    public string DeleteName => T.F("SettingsVm.Scene.DeleteName", editing.Name);
    public string ResetName => T.F("SettingsVm.Scene.ResetName", editing.Name);
    public string ResolutionName => T.F("SettingsVm.Scene.ResolutionName", editing.Name);
    public ICommand GoShortcuts { get; }
    // A scene the user made is renamed as its name is typed, once the name can be used.
    string nameText, nameProblem = "";
    public string SceneNameText
    {
        get => nameText;
        set
        {
            if (!Set(ref nameText, value) || editing.IsBuiltIn) return;
            if (value.Trim() == editing.Name) { SceneNameProblem = ""; return; }
            if (P.RenameScene(editing.Id, value) is string problem) { SceneNameProblem = problem; return; }
            SceneNameProblem = ""; app.SavePreferences(); app.Refresh(); SyncScenes(); Raise(nameof(SceneHeading)); Raise(nameof(RecordingButton)); Raise(nameof(DeleteName)); Raise(nameof(ResolutionName));
            Say(T.F("SettingsVm.Said.SceneRenamed", editing.Name));
        }
    }
    public string SceneNameProblem { get => nameProblem; private set => Set(ref nameProblem, value); }
    public ICommand NewScene { get; }
    public ICommand DeleteScene { get; }
    public ICommand ResetScene { get; }
    public ICommand ConfirmSceneAction { get; }
    public ICommand CancelSceneAction { get; }
    // Raised when a scene has been added, so the view can put the keyboard in its name box.
    public event Action? SceneAdded;
    void AddScene()
    {
        string name = T.S("SettingsVm.Scene.NewName"); for (int n = 2; P.SceneNameProblem(name) != null && n < 100; n++) name = T.F("SettingsVm.Scene.NewNameNumbered", n);
        var added = P.AddScene(name);
        if (!added.Ok) { Say(added.Error!.Message, true); return; }
        app.SavePreferences(); app.Refresh(); Edit(added.Value!);
        Say(T.F("SettingsVm.Said.SceneAdded", name)); SceneAdded?.Invoke();
    }
    // Deleting and resetting ask first, in the page.
    string asked = "";
    public bool IsAsking => asked.Length > 0;
    public string SceneQuestion => asked switch
    {
        "delete" => T.F("SettingsVm.Scene.AskDelete", editing.Name),
        "reset" => T.F("SettingsVm.Scene.AskReset", editing.Name),
        _ => "",
    };
    public string SceneConfirmText => T.S(asked == "delete" ? "SettingsVm.Scene.ConfirmDelete" : "SettingsVm.Scene.ConfirmReset");
    void Ask(string what)
    {
        if (what == "delete" && app.Coordinator.Journal.RunningScene == editing.Id) { Say(T.F("SettingsVm.Scene.RunningCannotDelete", editing.Name), true); return; }
        asked = what; Raise(nameof(IsAsking)); Raise(nameof(SceneQuestion)); Raise(nameof(SceneConfirmText));
    }
    void DoAsked()
    {
        string what = asked, name = editing.Name; asked = "";
        string? error = what == "delete" ? app.Coordinator.Journal.RunningScene == editing.Id ? T.F("SettingsVm.Scene.RunningCannotDelete", name) : P.DeleteScene(editing.Id) : what == "reset" ? P.ResetScene(editing.Id) : null;
        if (error != null) { Say(error, true); Ask(""); return; }
        app.SavePreferences(); if (what == "delete") app.RegisterHotkeys(); app.Refresh();
        Edit(what == "delete" ? P.Record : editing);
        Say(T.F(what == "delete" ? "SettingsVm.Said.SceneDeleted" : "SettingsVm.Said.SceneReset", name)); SceneDeleted?.Invoke();
    }
    public event Action? SceneDeleted;
    public IReadOnlyList<RecordingMember> RecordingMembers { get; }
    public bool Countdown { get => editing.Countdown; set { if (value == editing.Countdown) return; editing.Countdown = value; app.SavePreferences(); Raise(); Say(T.F(value ? "SettingsVm.Said.CountdownOn" : "SettingsVm.Said.CountdownOff", editing.Name)); } }
    string limitText, limitProblem = "";
    // Minutes, typed. Saved as soon as it is a whole number from 0 to the maximum; until then the row says what is expected.
    public string LimitText
    {
        get => limitText;
        set
        {
            if (!Set(ref limitText, value)) return;
            if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, T.Culture, out int n) || n < 0 || n > Commands.MaxMinutes) { LimitProblem = T.F("SettingsVm.Scene.LimitProblem", Commands.MaxMinutes); return; }
            LimitProblem = ""; if (n == editing.Minutes) return;
            editing.Minutes = n; app.SavePreferences(); Say(n == 0 ? T.F("SettingsVm.Said.NoLimit", editing.Name) : T.F("SettingsVm.Said.Limit", editing.Name, SwitchCaption.Span(TimeSpan.FromMinutes(n))));
        }
    }
    public string LimitProblem { get => limitProblem; private set => Set(ref limitProblem, value); }
    IReadOnlyList<string> resolutions = ["As it is"];
    public IReadOnlyList<string> Resolutions { get => resolutions; private set { resolutions = value; Raise(); } }
    public bool ResolutionLocked => app.Coordinator.Journal.Recording || app.Coordinator.Owns("recordingResolution");
    public bool CanChooseResolution => !ResolutionLocked && !app.Policy.DisableResolutionChange;
    public string ResolutionHint => app.Policy.DisableResolutionChange ? PolicySettings.ResolutionOff : ResolutionLocked ? T.S("SettingsVm.Scene.ResolutionLocked")
        : T.F("SettingsVm.Scene.ResolutionHint", ChoiceNameConverter.Name("Resolution", "As it is"));
    public string Resolution
    {
        get => editing.Resolution;
        set
        {
            if (value is null || value == editing.Resolution) return;
            if (ResolutionLocked || app.Policy.DisableResolutionChange) { Say(ResolutionHint, true); Raise(); return; }
            editing.Resolution = value; app.SavePreferences(); app.Refresh(); Raise(); Say(value == "As it is" ? T.F("SettingsVm.Said.ResolutionKept", editing.Name) : T.F("SettingsVm.Said.Resolution", editing.Name, value));
        }
    }
    public ICommand ToggleRecording { get; }
    public ICommand ExtendRecording { get; }
    // One scene runs at a time. Asked to start this one while another runs, say so here and change nothing.
    void StartOrStop()
    {
        var journal = app.Coordinator.Journal;
        if (app.CountdownLeft == null && journal.RunningScene is string running && running != editing.Id) { Say(app.Coordinator.StartScene(editing.Id) ?? "", true); return; }
        app.ToggleScene(editing.Id);
    }
    public bool IsRecordingOn => app.Coordinator.Journal.Recording;
    public string RecordingButton => app.CountdownLeft != null ? T.S("SettingsVm.Scene.CancelCountdown") : T.F(app.Coordinator.Journal.RunningScene == editing.Id ? "SettingsVm.Scene.Stop" : "SettingsVm.Scene.Start", editing.Name);
    public ObservableCollection<KeptApp> KeptApps { get; } = [];
    IReadOnlyList<RunningApp> runningApps = []; RunningApp? pickedApp; string typedApp = "";
    public IReadOnlyList<RunningApp> RunningApps { get => runningApps; private set { runningApps = value; Raise(); Raise(nameof(HasRunningApps)); } }
    public bool HasRunningApps => runningApps.Count > 0;
    public RunningApp? PickedApp { get => pickedApp; set => Set(ref pickedApp, value); }
    public string TypedApp { get => typedApp; set => Set(ref typedApp, value); }
    public ICommand AddPicked { get; }
    public ICommand AddTyped { get; }
    // The apps that have a window open right now: the name people know each by, its icon, and the process name
    // Poise keeps it by. Apps already kept are left out.
    public void RefreshRunningApps()
    {
        var found = AppNames.Running().Where(a => !P.KeptApps.Contains(a.Process, StringComparer.OrdinalIgnoreCase)).ToList();
        RunningApps = found;
        if (pickedApp == null || !found.Any(a => a.Process == pickedApp.Process)) PickedApp = found.FirstOrDefault(); else PickedApp = found.First(a => a.Process == pickedApp.Process);
    }
    // A kept app is shown by the name it was added under, or the name of the app if it is running now, or
    // otherwise the process name that was typed.
    void RefreshKept()
    {
        var running = AppNames.Running().ToDictionary(a => a.Process, StringComparer.OrdinalIgnoreCase);
        KeptApps.Clear();
        foreach (string process in P.KeptApps)
        {
            running.TryGetValue(process, out var now);
            string shown = now?.Name ?? P.AppNames.FirstOrDefault(n => n.Key.Equals(process, StringComparison.OrdinalIgnoreCase)).Value ?? process;
            KeptApps.Add(new KeptApp(process, shown, now?.Picture, RemoveApp));
        }
    }
    void AddApp(string? name, string? shown)
    {
        name = name?.Trim(); if (string.IsNullOrEmpty(name)) { Say(T.S("SettingsVm.Said.AppMissing"), true); return; }
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (P.KeptApps.Contains(name, StringComparer.OrdinalIgnoreCase)) { Say(T.F("SettingsVm.Said.AppAlready", shown ?? name)); return; }
        P.KeptApps.Add(name); if (!string.IsNullOrWhiteSpace(shown) && shown != name) P.AppNames[name] = shown;
        app.SavePreferences(); RefreshKept(); RefreshRunningApps(); Say(T.F("SettingsVm.Said.AppKept", Catalog.Title("otherApps"), shown ?? name));
    }
    void RemoveApp(string name)
    {
        string shown = KeptApps.FirstOrDefault(k => k.Name == name)?.Shown ?? name;
        P.KeptApps.RemoveAll(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
        foreach (string key in P.AppNames.Keys.Where(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray()) P.AppNames.Remove(key);
        app.SavePreferences(); RefreshKept(); RefreshRunningApps(); Say(T.F("SettingsVm.Said.AppRemoved", shown));
        KeptChanged?.Invoke();
    }
    public event Action? KeptChanged;
    void RefreshRecording()
    {
        Resolutions = ResolutionAdapter.Modes(); RefreshKept(); RefreshRunningApps();
        Edit(P.AllScenes().FirstOrDefault(s => s == editing) ?? P.SelectedScene());
    }

    // --- Switches: where each is listed, and their order within a group ---
    public ObservableCollection<OrderGroup> OrderGroups { get; } = [];
    readonly Dictionary<string, OrderItem> orderItems = [];
    public bool OrderIsByUse => P.UsageOrder;
    // Everything the flyout lists, in the user's order, group by group.
    IEnumerable<string> Listed() => P.Order.Concat(Catalog.All.Select(d => d.Id)).Distinct().Where(id => Catalog.Find(id) != null && SwitchLook.Of(id).Kind != SwitchKind.Managed);
    void RefreshOrder()
    {
        var listed = Listed().ToList();
        foreach (var group in OrderGroups)
        {
            var wanted = listed.Where(id => SwitchLook.Of(id).Group == group.Name).Select(id => orderItems.TryGetValue(id, out var item) ? item : orderItems[id] = new OrderItem(app, this, Catalog.Get(id))).ToList();
            for (int i = 0; i < wanted.Count; i++)
            {
                int at = group.Items.IndexOf(wanted[i]);
                if (at < 0) group.Items.Insert(i, wanted[i]); else if (at != i) group.Items.Move(at, i);
                wanted[i].CanUp = i > 0; wanted[i].CanDown = i < wanted.Count - 1; wanted[i].Changed();
            }
            while (group.Items.Count > wanted.Count) group.Items.RemoveAt(group.Items.Count - 1);
        }
        Raise(nameof(OrderIsByUse));
    }
    public void Move(string id, int delta)
    {
        var group = OrderGroups.FirstOrDefault(g => g.Items.Any(i => i.Id == id)); if (group == null) return;
        MoveTo(id, group.Items.IndexOf(group.Items.First(i => i.Id == id)) + delta);
    }
    // Puts a switch at a position within its own group. The saved order lists the groups one after another,
    // then everything that is not listed in the flyout, so nothing is ever dropped from it.
    public bool MoveTo(string id, int index)
    {
        var group = OrderGroups.FirstOrDefault(g => g.Items.Any(i => i.Id == id)); if (group == null) return false;
        var ids = group.Items.Select(i => i.Id).ToList(); int from = ids.IndexOf(id);
        index = Math.Clamp(index, 0, ids.Count - 1); if (index == from) return false;
        ids.RemoveAt(from); ids.Insert(index, id);
        var order = OrderGroups.SelectMany(g => g == group ? ids : g.Items.Select(i => i.Id)).ToList();
        P.Order = [.. order, .. P.Order.Concat(Catalog.All.Select(d => d.Id)).Distinct().Where(x => !order.Contains(x))];
        app.SavePreferences(); RefreshOrder(); app.Flyout.Rebuild();
        Say(LinkText.Sentences(T.F(Place(index + 1), orderItems[id].Name, group.Title, index + 1), P.UsageOrder ? T.S("SettingsVm.Said.MovedByUse") : ""));
        Moved?.Invoke(id, index - from);
        return true;
    }
    // The sentence for a place in a group: the switch is {0}, the group {1}, and the place, where it has no word of its own, {2}.
    static string Place(int n) => n switch { 1 => "SettingsVm.Said.Moved.First", 2 => "SettingsVm.Said.Moved.Second", 3 => "SettingsVm.Said.Moved.Third", 4 => "SettingsVm.Said.Moved.Fourth", 5 => "SettingsVm.Said.Moved.Fifth", _ => "SettingsVm.Said.Moved.Nth" };

    // --- Shortcuts ---
    public ObservableCollection<HotkeyItem> Hotkeys { get; } = [];
    public HotkeyItem? ListeningTo { get; private set; }
    void RefreshHotkeys()
    {
        // Recording Mode, the flyout, every switch and the screen saver; and anything else that has a shortcut
        // saved (a Windows-managed item from an earlier version), so that it can be cleared.
        var rows = new List<(string Id, string Name)>(P.AllScenes().Select(scene => (scene.Owner, T.F("SettingsVm.Hotkey.Scene", scene.Name)))) { ("panel", T.S("SettingsVm.Hotkey.Panel")) };
        rows.AddRange(Catalog.All.Where(d => SwitchLook.Of(d.Id).Kind != SwitchKind.Managed || !string.IsNullOrWhiteSpace(P.Hotkeys.GetValueOrDefault(d.Id))).Select(d => (d.Id, SwitchLook.Of(d.Id).Kind == SwitchKind.Action ? T.S("SettingsVm.Hotkey.ScreenSaver") : Catalog.Title(d.Id))));
        if (!Hotkeys.Select(h => h.Id + h.Name).SequenceEqual(rows.Select(r => r.Id + r.Name))) { Hotkeys.Clear(); foreach (var (id, name) in rows) Hotkeys.Add(new HotkeyItem(this, id, name)); }
        foreach (var item in Hotkeys) { item.Listening = false; item.Keys = P.Hotkeys.GetValueOrDefault(item.Id, "") ?? ""; item.Problem = app.HotkeyProblems.GetValueOrDefault(item.Id, ""); }
    }
    // While a shortcut is being entered, Poise's own global shortcuts are off, so pressing one that is already
    // in use reaches this window instead of doing what it does.
    public void StartListening(HotkeyItem item)
    {
        StopListening(); ListeningTo = item; item.Problem = ""; item.Listening = true; app.SuspendHotkeys();
    }
    public void StopListening()
    {
        if (ListeningTo is not { } item) return;
        ListeningTo = null; item.Listening = false; app.RegisterHotkeys(); item.Problem = app.HotkeyProblems.GetValueOrDefault(item.Id, "");
    }
    // A key pressed while a shortcut is being entered. Returns true when the key was taken.
    public bool Capture(Key key, ModifierKeys modifiers)
    {
        if (ListeningTo is not { } item) return false;
        if (key == Key.Tab) { StopListening(); return false; }
        if (key == Key.Escape) { StopListening(); Say(T.S("SettingsVm.Said.ShortcutCancelled")); return true; }
        // A modifier on its own is the start of a combination, not a combination.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or Key.None) return true;
        if (modifiers == ModifierKeys.None && key is Key.Back or Key.Delete) { SetHotkey(item, ""); return true; }
        string name = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key is >= Key.NumPad0 and <= Key.NumPad9 ? ((int)(key - Key.NumPad0)).ToString() : key.ToString();
        string combo = (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (modifiers.HasFlag(ModifierKeys.Windows) ? "Win+" : "") + name;
        if (Commands.HotkeyProblem(combo) is string problem) { item.Problem = T.F("SettingsVm.Hotkey.CannotUse", combo, problem); return true; }
        if (Hotkeys.FirstOrDefault(h => h != item && string.Equals(h.Keys, combo, StringComparison.OrdinalIgnoreCase)) is { } other) { item.Problem = T.F("SettingsVm.Hotkey.Taken", combo, other.Name); return true; }
        SetHotkey(item, combo); return true;
    }
    // Saves a shortcut (or none), registers all shortcuts again, and says what Windows made of it.
    public void SetHotkey(HotkeyItem item, string combo)
    {
        ListeningTo = null; item.Listening = false;
        P.Hotkeys[item.Id] = combo; app.SavePreferences(); item.Keys = combo;
        app.RegisterHotkeys();
        foreach (var each in Hotkeys) each.Problem = app.HotkeyProblems.GetValueOrDefault(each.Id, "");
        if (item.HasProblem) Say(item.Problem, true); else Say(combo.Length == 0 ? T.F("SettingsVm.Said.ShortcutCleared", item.Name) : T.F("SettingsVm.Said.ShortcutSaved", combo, item.Name));
    }

    // --- Taskbar & Tray, About, Welcome ---
    public ICommand OpenTaskbarSettings { get; }
    public ICommand TaskbarOptions { get; }
    public string Version => "Poise " + ProductInfo.Version;
    public ICommand CopyReport { get; }
    public ICommand OpenDataFolder { get; }
    public ICommand GetStarted { get; }
}
