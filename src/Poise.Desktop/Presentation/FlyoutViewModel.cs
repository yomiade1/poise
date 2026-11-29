using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Poise.Windows;

namespace Poise;

// What the flyout shows. Built once; Refresh copies the current state of the PC (through app.State, never a
// direct read) and of the journal into properties, and the view follows by binding.

// One switch as a row, a tile or the heading of its options page.
public sealed class SwitchRow : Observable
{
    readonly DesktopApp app;
    public SwitchRow(DesktopApp app, SwitchDefinition definition, Action<string> open)
    {
        this.app = app; Id = definition.Id; Name = definition.Name; Description = definition.Description; Look = SwitchLook.Of(Id);
        Open = new Command(() => open(Id));
        Act = new Command(app.StartScreenSaver);
        ShelfShown = new Command(() => app.SetShelf(Id, "Shown")); ShelfMore = new Command(() => app.SetShelf(Id, "Under Show all")); ShelfHidden = new Command(() => app.SetShelf(Id, "Hidden"));
    }
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public SwitchLook Look { get; }
    public string Glyph => Look.Glyph;
    public bool IsSwitch => Look.Kind == SwitchKind.Switch;
    public bool IsAction => Look.Kind == SwitchKind.Action;
    public string OptionsName => Name + " options";
    public string ActionName => "Start screen saver";
    public ICommand Open { get; }
    public ICommand Act { get; }
    public ICommand ShelfShown { get; }
    public ICommand ShelfMore { get; }
    public ICommand ShelfHidden { get; }
    bool on, available = true, compact; string caption = "", reason = "", tile = "Off", shelf = "Shown";
    // The toggle is bound both ways. Setting it asks the app to change the switch; what it then shows is read
    // back from here, so a change that was refused leaves the toggle where it was.
    public bool IsOn
    {
        get => on;
        set
        {
            if (value != on && IsSwitch) app.Toggle(Id);
            // A binding ignores a change reported while it is writing, so say it again once it has finished.
            Dispatcher.CurrentDispatcher.BeginInvoke(() => Raise(nameof(IsOn)));
        }
    }
    public bool CanToggle { get => available; private set => Set(ref available, value); }
    public string Caption { get => caption; private set => Set(ref caption, value); }
    // Why the switch cannot be used, or empty. Shown as the caption, and carried by the toggle and the options
    // button as help text and tooltip, so it is reachable whichever control has focus.
    public string Reason { get => reason; private set => Set(ref reason, value); }
    // Off, On or Warn: how the icon tile is drawn.
    public string Tile { get => tile; private set => Set(ref tile, value); }
    public bool Compact { get => compact; set { if (Set(ref compact, value)) { Raise(nameof(RowHeight)); Raise(nameof(TileSize)); Raise(nameof(GlyphSize)); } } }
    public double RowHeight => compact ? 44 : 52;
    public double TileSize => compact ? 26 : 32;
    public double GlyphSize => compact ? 13 : 16;
    public string Shelf { get => shelf; set { if (Set(ref shelf, value)) { Raise(nameof(OnShelfShown)); Raise(nameof(OnShelfMore)); Raise(nameof(OnShelfHidden)); } } }
    public bool OnShelfShown => shelf == "Shown";
    public bool OnShelfMore => shelf == "Under Show all";
    public bool OnShelfHidden => shelf == "Hidden";
    public void Refresh(DateTimeOffset now)
    {
        if (IsAction) { Caption = Look.Hint; Tile = "Off"; return; }
        var state = app.State(Id); var pending = app.Coordinator.Pending(Id);
        bool isOn = state.Value?.On == true;
        if (isOn != on) { on = isOn; Raise(nameof(IsOn)); }
        CanToggle = state.Ok; Reason = state.Error?.Message ?? "";
        Caption = SwitchCaption.Describe(state, pending, now, compact ? "" : Look.Hint, pending == null ? null : app.Preferences.SceneName(pending.Owner));
        Tile = pending?.Error != null ? "Warn" : isOn ? "On" : "Off";
    }
}
public sealed class SwitchGroup(string name) : Observable
{
    public string Name { get; } = name;
    public ObservableCollection<SwitchRow> Items { get; } = [];
}
// Something Windows manages itself: a shortcut to the page in Windows Settings that does.
public sealed class ManagedShortcut(DesktopApp app, SwitchDefinition definition, string reason)
{
    public string Id => definition.Id;
    public string Name => definition.Name;
    public string Reason => reason;
    public string Label => $"{definition.Name}, opens Windows Settings";
    public ICommand Go { get; } = new Command(() => app.OpenLink(SwitchLook.Of(definition.Id).Settings!));
}
// A change Poise could not restore, at the top of the flyout with what can be done about it. Works for
// anything in the journal, whether or not this version knows it as a switch.
public sealed class Attention : Observable
{
    public Attention(DesktopApp app, string id, string problem)
    {
        Id = id; Problem = problem; string name = Catalog.Find(id)?.Name ?? id; Title = name + " needs restoring";
        RetryName = "Retry " + name; ForgetName = "Forget " + name;
        Retry = new Command(() => app.Report(app.Coordinator.Retry(id), "Restored."));
        Forget = new Command(() => Confirming = true);
        Keep = new Command(() => Confirming = false);
        Confirm = new Command(() => { Confirming = false; app.Report(app.Coordinator.Forget(id), "Forgotten. Poise no longer tracks this change."); });
    }
    public string Id { get; }
    public string Title { get; }
    public string Problem { get; }
    public string RetryName { get; }
    public string ForgetName { get; }
    public const string Question = "Forget this change? Poise will stop trying to restore it. Nothing on your PC is changed, so check the setting yourself first.";
    public string ConfirmText => Question;
    public ICommand Retry { get; }
    public ICommand Forget { get; }
    public ICommand Keep { get; }
    public ICommand Confirm { get; }
    bool confirming;
    public bool Confirming { get => confirming; set => Set(ref confirming, value); }
}
// One scene in a picker. Its text for screen readers is the scene's name followed by "scene".
public sealed class SceneTab(Scene scene)
{
    public string Id => scene.Id;
    public string Name => scene.Name;
    public override string ToString() => scene.Name + " scene";
    // What the pickers are rebuilt on: which scenes there are, in order, and what they are called.
    public static string Shape(Preferences p) => string.Join("|", p.AllScenes().Select(s => s.Id + ":" + s.Name));
}
// One scene on a switch's options page: whether that scene turns the switch on.
public sealed class SceneMembership(DesktopApp app, Scene scene, string id) : Observable
{
    public string Name => scene.Name;
    public string Label => $"Turn on with the {scene.Name} scene";
    public void Changed() => Raise(nameof(Included));
    public bool Included
    {
        get => scene.Switches.Contains(id);
        set { if (value == Included) return; if (value) scene.Switches.Add(id); else scene.Switches.RemoveAll(x => x == id); app.SavePreferences(); Raise(); app.Refresh(); }
    }
}
public sealed class Swatch(string hex, string name, Action<string> pick) : Observable
{
    public string Hex { get; } = hex;
    public string Name { get; } = "Backdrop color " + name;
    public Brush Fill { get; } = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    public ICommand Pick { get; } = new Command(() => pick(hex));
    bool selected;
    public bool Selected { get => selected; set => Set(ref selected, value); }
}

// A switch's options page. One is made each time a page is opened; the view is the same one, re-bound.
public sealed class DetailViewModel : Observable
{
    readonly DesktopApp app;
    readonly FlyoutViewModel owner;
    readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(350) };
    Preferences P => app.Preferences;
    public DetailViewModel(DesktopApp app, FlyoutViewModel owner, SwitchRow row)
    {
        this.app = app; this.owner = owner; Row = row; string id = row.Id;
        // Sliders change many times a second. The setting is updated at once and written, with the overlays
        // redrawn, shortly after the last change.
        save.Tick += (_, _) => { save.Stop(); app.SavePreferences(); app.RefreshOverlays(); };
        Retry = new Command(() => app.Report(app.Coordinator.Set(id, false), "Restored."));
        Forget = new Command(() => Confirming = true); Keep = new Command(() => Confirming = false);
        Confirm = new Command(() => { Confirming = false; app.Report(app.Coordinator.Forget(id), "Forgotten. Poise no longer tracks this change."); });
        OpenSettings = new Command(() => app.OpenLink(row.Look.Settings!));
        Midnight = new Command(() => app.Until(id, DateTime.Today.AddDays(1)));
        Tomorrow = new Command(() => app.Until(id, DateTime.Today.AddDays(1).AddHours(9)));
        SetUntil = new Command(() =>
        {
            if (!TimeOnly.TryParse(UntilText, out var at)) { app.Say(NoticeKind.Warning, "Enter a time such as 17:30."); return; }
            var end = DateTime.Today.Add(at.ToTimeSpan()); if (end <= DateTime.Now) end = end.AddDays(1); app.Until(id, end);
        });
        Extend15 = new Command(() => Extend(15)); Extend60 = new Command(() => Extend(60)); Extend240 = new Command(() => Extend(240));
        ChoosePicture = new Command(() => owner.ChoosePicture?.Invoke());
        Swatches = [.. SwatchColors.Select(c => new Swatch(c.Hex, c.Name, PickColor))];
        untilText = DateTime.Now.AddHours(1).ToString("HH:mm");
        color1 = P.Color; color2 = P.Color2;
        RefreshDisplays();
        Refresh(DateTimeOffset.UtcNow);
    }
    public SwitchRow Row { get; }
    public string Description => Row.Description;
    public bool IsSwitch => Row.IsSwitch;
    public bool IsAction => Row.IsAction;
    public bool IsManaged => Row.Look.Kind == SwitchKind.Managed;
    public bool IsBackdrop => Row.Id == "backdrop";
    public bool IsSpotlight => Row.Id == "spotlight";
    // With settings locked by an administrator, the options here are shown and cannot be changed. The switch itself still works.
    public bool CanEdit => !app.Policy.LockSettings;
    public string ManagedNote => app.Policy.LockSettings ? PolicySettings.SettingsLocked : "";

    // --- A change that could not be restored ---
    string problem = ""; bool confirming;
    public string Problem { get => problem; private set => Set(ref problem, value); }
    public bool Confirming { get => confirming; set => Set(ref confirming, value); }
    public string ConfirmText => Attention.Question;
    public ICommand Retry { get; }
    public ICommand Forget { get; }
    public ICommand Keep { get; }
    public ICommand Confirm { get; }

    // --- Unavailable, and where in Windows Settings to look ---
    string reason = "";
    public string Reason { get => reason; private set { if (Set(ref reason, value)) { Raise(nameof(HasSettingsLink)); Raise(nameof(HasTimer)); } } }
    public bool HasSettingsLink => Row.Look.Settings != null && (IsManaged || reason.Length > 0);
    public string SettingsLinkText => "Open Windows Settings";
    string reasonDetail = "";
    public string ReasonDetail { get => reasonDetail; private set => Set(ref reasonDetail, value); }
    public ICommand OpenSettings { get; }

    // --- Turn off automatically: one control ---
    public static readonly int[] PresetMinutes = [0, 5, 15, 30, 60, 120, 240];
    public IReadOnlyList<Choice<int>> Presets { get; } = [.. PresetMinutes.Select(m => new Choice<int>(m, m == 0 ? "No end" : m < 60 ? m + " min" : m / 60 + " h"))];
    public bool HasTimer => IsSwitch && reason.Length == 0;
    // The usual duration: used every time the switch is turned on, and applied to the change that is on now.
    public Choice<int>? Preset
    {
        get => Presets.FirstOrDefault(p => p.Value == P.Minutes.GetValueOrDefault(Row.Id));
        set
        {
            if (value is null || value.Value == P.Minutes.GetValueOrDefault(Row.Id)) return;
            int m = value.Value; P.Minutes[Row.Id] = m; app.SavePreferences(); app.Coordinator.SetDeadline(Row.Id, m);
            app.Say(NoticeKind.Info, m == 0 ? "No end selected." : $"Timer set to {SwitchCaption.Span(TimeSpan.FromMinutes(m))}."); Raise(); Refresh(DateTimeOffset.UtcNow);
        }
    }
    string timerHint = "", untilText; bool canExtend;
    public string TimerHint { get => timerHint; private set => Set(ref timerHint, value); }
    public string UntilText { get => untilText; set => Set(ref untilText, value); }
    public bool CanExtend { get => canExtend; private set => Set(ref canExtend, value); }
    public ICommand Midnight { get; }
    public ICommand Tomorrow { get; }
    public ICommand SetUntil { get; }
    public ICommand Extend15 { get; }
    public ICommand Extend60 { get; }
    public ICommand Extend240 { get; }
    void Extend(int minutes) => app.Report(app.Coordinator.Extend(Row.Id, minutes), SwitchCaption.Span(TimeSpan.FromMinutes(minutes)) + " more.");

    // --- Where the switch is listed, and which scenes turn it on ---
    public bool ShelfShown { get => Row.OnShelfShown; set { if (value) app.SetShelf(Row.Id, "Shown"); } }
    public bool ShelfMore { get => Row.OnShelfMore; set { if (value) app.SetShelf(Row.Id, "Under Show all"); } }
    public bool ShelfHidden { get => Row.OnShelfHidden; set { if (value) app.SetShelf(Row.Id, "Hidden"); } }
    // One line per scene. Rebuilt when scenes are added, removed or renamed while the page is open.
    public ObservableCollection<SceneMembership> Memberships { get; } = [];
    string sceneShape = "";
    void RefreshMemberships()
    {
        string shape = SceneTab.Shape(P);
        if (shape != sceneShape) { sceneShape = shape; Memberships.Clear(); foreach (var scene in P.AllScenes()) Memberships.Add(new SceneMembership(app, scene, Row.Id)); }
        else foreach (var m in Memberships) m.Changed();
    }

    // --- Which displays the backdrop or the spotlight covers ---
    public bool HasDisplays => IsBackdrop || IsSpotlight;
    public string DisplaysName => IsBackdrop ? "Displays the backdrop covers" : "Displays the spotlight covers";
    IReadOnlyList<Choice<string>> displayChoices = [];
    public IReadOnlyList<Choice<string>> DisplayChoices { get => displayChoices; private set { displayChoices = value; Raise(); } }
    string DisplayTarget { get => IsBackdrop ? P.BackdropDisplay : P.SpotlightDisplay; set { if (IsBackdrop) P.BackdropDisplay = value; else P.SpotlightDisplay = value; } }
    string DisplayNamed { get => IsBackdrop ? P.BackdropDisplayName : P.SpotlightDisplayName; set { if (IsBackdrop) P.BackdropDisplayName = value; else P.SpotlightDisplayName = value; } }
    string DisplayKey => DisplayTarget == "Chosen" ? "Chosen:" + DisplayNamed : DisplayTarget;
    public Choice<string>? DisplayChoice
    {
        get => displayChoices.FirstOrDefault(c => string.Equals(c.Value, DisplayKey, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is null || string.Equals(value.Value, DisplayKey, StringComparison.OrdinalIgnoreCase)) return;
            if (value.Value.StartsWith("Chosen:")) { DisplayTarget = "Chosen"; DisplayNamed = value.Value["Chosen:".Length..]; } else DisplayTarget = value.Value;
            app.SavePreferences(); app.RefreshOverlays(); RefreshDisplays(); app.Say(NoticeKind.Info, $"{Row.Name}: {value.Name.ToLowerInvariant()}.");
        }
    }
    // All, primary, pointer, then each display that is connected. A chosen display that is not connected
    // stays in the list, saying what is used instead, so the setting is not silently lost.
    public void RefreshDisplays()
    {
        if (!HasDisplays) return;
        var all = Screens.All();
        var list = new List<Choice<string>> { new("All", "All displays"), new("Primary", "The primary display"), new("Pointer", "The display the pointer is on") };
        if (all.Count > 1) list.AddRange(all.Select(d => new Choice<string>("Chosen:" + d.Name, Displays.Label(d, all))));
        if (DisplayTarget == "Chosen" && !list.Any(c => string.Equals(c.Value, DisplayKey, StringComparison.OrdinalIgnoreCase))) list.Add(new(DisplayKey, "Not connected (primary is used)"));
        if (!list.Select(c => c.Value + c.Name).SequenceEqual(displayChoices.Select(c => c.Value + c.Name))) DisplayChoices = list;
        Raise(nameof(DisplayChoice));
    }

    // --- Backdrop ---
    public static readonly (string Hex, string Name)[] SwatchColors =
    [
        ("#5145AC", "Indigo"), ("#264C7E", "Navy"), ("#258474", "Teal"), ("#294B3F", "Forest"), ("#A5545B", "Rosewood"), ("#8E5AA7", "Orchid"), ("#E58C76", "Coral"),
        ("#202229", "Graphite"), ("#D9CFB4", "Sand"), ("#5F7794", "Slate"), ("#B58A41", "Ochre"), ("#833F62", "Plum"), ("#477B89", "Lagoon"), ("#41723F", "Moss"),
    ];
    public IReadOnlyList<string> Looks => Preferences.Looks;
    public IReadOnlyList<Swatch> Swatches { get; }
    public string Look
    {
        get => P.Look;
        set { if (value is null || value == P.Look) return; P.Look = value; app.SavePreferences(); BackdropChanged(); }
    }
    string color1, color2, colorProblem = "", pictureProblem = "";
    public string Color1 { get => color1; set { if (Set(ref color1, value)) TypedColors(); } }
    public string Color2 { get => color2; set { if (Set(ref color2, value)) TypedColors(); } }
    public string ColorProblem { get => colorProblem; private set => Set(ref colorProblem, value); }
    static bool IsColor(string text) { try { return !string.IsNullOrWhiteSpace(text) && ColorConverter.ConvertFromString(text.Trim()) is Color; } catch (FormatException) { return false; } catch (NotSupportedException) { return false; } }
    // Typed colours are saved as soon as both are colours. Until then nothing changes and the row says what is expected.
    void TypedColors()
    {
        if (!IsColor(color1) || !IsColor(color2)) { ColorProblem = "Enter colors such as #5145AC."; return; }
        ColorProblem = "";
        if (color1.Trim() == P.Color && color2.Trim() == P.Color2) return;
        P.Color = color1.Trim(); P.Color2 = color2.Trim(); app.SavePreferences(); BackdropChanged();
    }
    void PickColor(string hex) { P.Color = hex; color1 = hex; Raise(nameof(Color1)); ColorProblem = IsColor(color2) ? "" : ColorProblem; app.SavePreferences(); BackdropChanged(); }
    public ICommand ChoosePicture { get; }
    // Called by the view once the file dialog has returned a file.
    public void PictureChosen(string file)
    {
        P.Picture = file; P.Look = "Picture"; app.SavePreferences(); Raise(nameof(Look)); BackdropChanged();
        if (PictureProblem.Length > 0) app.Say(NoticeKind.Warning, "That picture cannot be shown. See the note in the backdrop options.");
    }
    public string PictureName => string.IsNullOrEmpty(P.Picture) ? "No picture chosen" : Path.GetFileName(P.Picture);
    // Says why a chosen picture is not what the backdrop shows. Without it a picture Windows cannot decode
    // silently became a gradient.
    public string PictureProblem { get => pictureProblem; private set => Set(ref pictureProblem, value); }
    public double Angle { get => P.Angle; set { if (P.Angle == value) return; P.Angle = value; Raise(); Raise(nameof(Preview)); Later(); } }
    public double Blur { get => P.Blur; set { if (P.Blur == value) return; P.Blur = value; Raise(); Later(); } }
    // A small picture of the chosen look. Colours here are the user's own, not theme colours.
    public Brush Preview
    {
        get
        {
            Color a = IsColor(P.Color) ? (Color)ColorConverter.ConvertFromString(P.Color) : Colors.Gray, b = IsColor(P.Color2) ? (Color)ColorConverter.ConvertFromString(P.Color2) : a;
            double r = P.Angle * Math.PI / 180, dx = Math.Cos(r) / 2, dy = Math.Sin(r) / 2;
            return P.Look switch
            {
                "Gradient" => new LinearGradientBrush(a, b, new System.Windows.Point(0.5 - dx, 0.5 - dy), new System.Windows.Point(0.5 + dx, 0.5 + dy)),
                "Mesh" => new RadialGradientBrush(b, a) { GradientOrigin = new(0.22, 0.2), Center = new(0.22, 0.2), RadiusX = 0.9, RadiusY = 0.9 },
                _ => new SolidColorBrush(a),
            };
        }
    }
    public string PreviewNote => P.Look switch { "Picture" => "Picture: " + PictureName, "Wallpaper" => "Your Windows wallpaper", _ => "" };
    void BackdropChanged()
    {
        foreach (var s in Swatches) s.Selected = string.Equals(s.Hex, P.Color, StringComparison.OrdinalIgnoreCase);
        Raise(nameof(Preview)); Raise(nameof(PreviewNote)); Raise(nameof(PictureName)); Raise(nameof(Look));
        CheckPicture();
        if (app.State("backdrop").Value?.On == true) app.RefreshOverlays();
    }
    void CheckPicture()
    {
        if (!IsBackdrop) return;
        string? found = BackdropPicture.Problem(P);
        PictureProblem = found == null ? "" : "The backdrop is using your colors instead of the picture. " + found;
    }

    // --- Pointer spotlight ---
    public IReadOnlyList<string> Shapes => Preferences.SpotlightShapes;
    public string Shape { get => P.SpotlightShape; set { if (value is null || value == P.SpotlightShape) return; P.SpotlightShape = value; app.SavePreferences(); app.RefreshOverlays(); Raise(); } }
    public double Size { get => P.SpotlightSize; set { if (P.SpotlightSize == value) return; P.SpotlightSize = value; Raise(); Later(); } }
    public double Dim { get => P.Dim; set { if (P.Dim == value) return; P.Dim = value; Raise(); Later(); } }
    void Later() { save.Stop(); save.Start(); }
    // Writes a slider change that is still waiting, when the page is left.
    public void Leave() { if (save.IsEnabled) { save.Stop(); app.SavePreferences(); app.RefreshOverlays(); } }

    public void Refresh(DateTimeOffset now)
    {
        string id = Row.Id; var pending = app.Coordinator.Pending(id);
        Problem = pending?.Error ?? ""; if (Problem.Length == 0) Confirming = false;
        Reason = IsAction ? "" : app.State(id).Error?.Message ?? "";
        CanExtend = pending?.Deadline != null;
        int usual = P.Minutes.GetValueOrDefault(id);
        TimerHint = pending?.Deadline is DateTimeOffset end ? $"On until {end.ToLocalTime():t}, {SwitchCaption.Span(end - now)} from now. Your setting is put back then."
            : usual > 0 ? $"Turns off {SwitchCaption.Span(TimeSpan.FromMinutes(usual))} after you switch it on, and puts your setting back."
            : "Stays on until you turn it off or choose Restore.";
        Raise(nameof(Preset)); RefreshMemberships(); Raise(nameof(ShelfShown)); Raise(nameof(ShelfMore)); Raise(nameof(ShelfHidden));
        // What Windows itself said about a switch that cannot be read, with its code. Never the caption.
        ReasonDetail = IsAction ? "" : app.State(id).Error?.Detail ?? "";
        if (IsBackdrop) { foreach (var s in Swatches) s.Selected = string.Equals(s.Hex, P.Color, StringComparison.OrdinalIgnoreCase); CheckPicture(); }
    }
}

public sealed class FlyoutViewModel : Observable
{
    readonly DesktopApp app;
    readonly Dictionary<string, SwitchRow> rows = [];
    Preferences P => app.Preferences;
    public FlyoutViewModel(DesktopApp app)
    {
        this.app = app;
        foreach (var d in Catalog.All) rows[d.Id] = new SwitchRow(app, d, ShowDetail);
        foreach (string group in SwitchLook.Groups) Groups.Add(new SwitchGroup(group));
        Managed = [.. SwitchLook.All.Where(l => l.Kind == SwitchKind.Managed).Select(l => new ManagedShortcut(app, Catalog.Get(l.Id), app.Coordinator.Read(l.Id).Error?.Message ?? ""))];
        Record = new Command(() => app.ToggleScene());
        RecordOptions = new Command(() => app.OpenSettings("Scenes", (app.Coordinator.RunningScene ?? P.SelectedScene()).Id));
        OpenSettings = new Command(() => app.OpenSettings());
        Restore = new Command(() => app.RestoreEverything());
        Dismiss = new Command(app.DismissNotice);
        More = new Command(ToggleAll);
        Back = new Command(ShowHome);
        Rebuild();
    }
    // Set by the view: whether anyone can see the flyout. While nobody can, nothing is read from the PC for it.
    public Func<bool> Showing { get; set; } = () => false;
    // Set by the view: opens the file picker under the flyout's own modal guard.
    public Action? ChoosePicture { get; set; }
    public ObservableCollection<SwitchGroup> Groups { get; } = [];
    public IReadOnlyList<ManagedShortcut> Managed { get; }
    public ObservableCollection<Attention> Attentions { get; } = [];
    public ICommand Record { get; }
    public ICommand RecordOptions { get; }
    public ICommand OpenSettings { get; }
    public ICommand Restore { get; }
    public ICommand Dismiss { get; }
    public ICommand More { get; }
    public ICommand Back { get; }

    // --- Which view ---
    DetailViewModel? detail;
    public DetailViewModel? Detail { get => detail; private set { var old = detail; if (Set(ref detail, value)) { old?.Leave(); Raise(nameof(IsHome)); Raise(nameof(IsDetail)); } } }
    public bool IsHome => detail == null;
    public bool IsDetail => detail != null;
    public event Action? Navigated;
    public void ShowHome() { Detail = null; Rebuild(); Navigated?.Invoke(); }
    public void ShowDetail(string id)
    {
        // Pending changes can name things that are not switches here; those are handled by the attention card and in Settings.
        if (!rows.TryGetValue(id, out var row)) { ShowHome(); return; }
        Detail = new DetailViewModel(app, this, row); Refresh(); Navigated?.Invoke();
    }
    bool all;
    public bool All => all;
    public void ToggleAll() { all = !all; Rebuild(); }
    public int RowCount => Groups.Sum(g => g.Items.Count);
    public SwitchRow? Row(string id) => Groups.SelectMany(g => g.Items).FirstOrDefault(r => r.Id == id);
    public SwitchRow? AnyRow(string id) => rows.GetValueOrDefault(id);

    // Puts the rows into their groups in the user's order (or by use), leaving out hidden ones and, until
    // "More switches" is chosen, the ones kept under it. The rows themselves are never recreated.
    public void Rebuild()
    {
        IEnumerable<string> ids = P.Order.Concat(Catalog.All.Select(d => d.Id)).Distinct().Where(rows.ContainsKey);
        if (P.UsageOrder) ids = ids.OrderByDescending(id => P.Uses.GetValueOrDefault(id));
        var order = ids.ToList(); bool more = false;
        foreach (var group in Groups)
        {
            var wanted = new List<SwitchRow>();
            foreach (string id in order)
            {
                var row = rows[id]; if (row.Look.Group != group.Name || row.Look.Kind == SwitchKind.Managed) continue;
                row.Shelf = P.Shelves.GetValueOrDefault(id, "Shown"); row.Compact = P.Layout == "Compact";
                if (row.Shelf == "Under Show all") more = true;
                if (row.Shelf == "Hidden" || (row.Shelf == "Under Show all" && !all)) continue;
                wanted.Add(row);
            }
            if (!group.Items.SequenceEqual(wanted)) { group.Items.Clear(); foreach (var row in wanted) group.Items.Add(row); }
        }
        HasMore = more; MoreText = all ? "Fewer switches" : "More switches";
        Raise(nameof(RowCount)); Raise(nameof(All));
        Refresh();
    }
    bool hasMore; string moreText = "More switches";
    public bool HasMore { get => hasMore; private set => Set(ref hasMore, value); }
    public string MoreText { get => moreText; private set => Set(ref moreText, value); }

    // --- The scene picker ---
    // One scene is picked: Start starts it, and so do the tray menu and Alt-click on the tray icon. While a
    // scene runs or counts down the picker shows that one and cannot be changed.
    public ObservableCollection<SceneTab> SceneTabs { get; } = [];
    string tabShape = ""; SceneTab? picked; bool canPick = true; int sceneColumns = 3;
    public SceneTab? PickedScene
    {
        get => picked;
        set
        {
            // A list that is being refilled reports "nothing selected" on the way; that is not a choice.
            if (value == null || value == picked || !canPick) { Raise(); return; }
            picked = value; P.CurrentScene = value.Id; app.SavePreferences(); Raise(); Refresh();
        }
    }
    public bool CanPickScene { get => canPick; private set => Set(ref canPick, value); }
    // Up to four scenes share one row. More than that, or long names, wrap onto further rows.
    public int SceneColumns { get => sceneColumns; private set => Set(ref sceneColumns, value); }
    void RefreshScenes(string showing)
    {
        string shape = SceneTab.Shape(P);
        if (shape != tabShape)
        {
            tabShape = shape; picked = null; SceneTabs.Clear();
            foreach (var scene in P.AllScenes()) SceneTabs.Add(new SceneTab(scene));
            SceneColumns = Math.Min(SceneTabs.Count, SceneTabs.Any(t => t.Name.Length > 10) ? 3 : 4);
        }
        var wanted = SceneTabs.FirstOrDefault(t => t.Id == showing) ?? SceneTabs[0];
        if (wanted != picked) { picked = wanted; Raise(nameof(PickedScene)); }
    }

    // --- Header, scene card, footer ---
    string status = "All clear", recordTitle = "Record scene", recordSummary = "", recordButton = "Start", recordName = "Start Record scene", optionsName = "Record scene options", message = "", restoreLabel = "Restore";
    bool statusLive, recordBusy, canRestore;
    public string Status { get => status; private set => Set(ref status, value); }
    public bool StatusLive { get => statusLive; private set => Set(ref statusLive, value); }
    public string RecordTitle { get => recordTitle; private set => Set(ref recordTitle, value); }
    public string RecordSummary { get => recordSummary; private set => Set(ref recordSummary, value); }
    public string RecordButton { get => recordButton; private set => Set(ref recordButton, value); }
    public string RecordName { get => recordName; private set => Set(ref recordName, value); }
    public string SceneOptionsName { get => optionsName; private set => Set(ref optionsName, value); }
    // Counting down or on: the button is no longer the call to action, it is the way out.
    public bool RecordBusy { get => recordBusy; private set => Set(ref recordBusy, value); }
    public string Message { get => message; private set => Set(ref message, value); }
    public string RestoreLabel { get => restoreLabel; private set => Set(ref restoreLabel, value); }
    public bool CanRestore { get => canRestore; private set => Set(ref canRestore, value); }

    static string Sentence(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
    public void Refresh()
    {
        if (app.Coordinator == null || !Showing()) return;
        var now = DateTimeOffset.UtcNow; var journal = app.Coordinator.Journal;
        foreach (var row in rows.Values) row.Refresh(now);
        detail?.Refresh(now);
        Message = app.Notice;
        int active = journal.Entries.Select(e => e.Switch).Distinct().Count();
        string? runningName = app.Coordinator.RunningSceneName;
        Status = active == 0 ? journal.Recording ? runningName + " scene" : "All clear" : active + " active"; StatusLive = active > 0 || journal.Recording;
        RestoreLabel = active == 0 ? "Restore" : "Restore " + active; CanRestore = active > 0 || journal.Recording;
        // The card is about the scene that is running or about to start; otherwise the one that is picked.
        var scene = app.CountingScene ?? app.Coordinator.RunningScene ?? P.SelectedScene();
        RefreshScenes(journal.RunningScene ?? scene.Id); CanPickScene = !journal.Recording && app.CountdownLeft == null;
        string name = journal.Recording ? runningName! : scene.Name; SceneOptionsName = name + " scene options";
        if (app.CountdownLeft is int left) { RecordTitle = $"Starting in {left}…"; RecordSummary = "Cancel to leave everything as it is."; RecordButton = "Cancel"; RecordName = "Cancel the countdown"; RecordBusy = true; }
        else if (journal.Recording)
        {
            RecordTitle = name + " scene is on"; RecordName = $"Stop {name} scene"; RecordBusy = true;
            RecordButton = "Stop · " + Confirmations.Clock(journal.RecordingEnd is DateTimeOffset until ? until - now : now - (journal.RecordingStart ?? now));
            RecordSummary = "Stop to put everything back as it was." + (journal.RecordingEnd is DateTimeOffset end ? $" Stops by itself in {SwitchCaption.Span(end - now)}." : "");
        }
        else
        {
            RecordTitle = name + " scene"; RecordButton = "Start"; RecordName = $"Start {name} scene"; RecordBusy = false;
            var names = scene.Switches.Distinct().Where(SwitchLook.IsSwitch).Select(id => Catalog.Find(id)?.Name.ToLowerInvariant()).OfType<string>().ToList();
            string display = scene.Resolution != "As it is" ? $" Sets the display to {scene.Resolution}." : "";
            RecordSummary = names.Count == 0 ? "Nothing is included yet. Choose what it turns on in its options." + display : $"Turns on {Sentence(names)}.{display}";
        }
        // One card per change that needs restoring. Cards are kept while their change is still listed, so a
        // confirmation that is open does not vanish on the next tick.
        var needing = journal.Entries.Where(e => e.Error != null).GroupBy(e => e.Switch).Select(g => (Id: g.Key, Problem: g.Last().Error!)).ToList();
        for (int i = Attentions.Count - 1; i >= 0; i--) if (!needing.Any(n => n.Id == Attentions[i].Id && n.Problem == Attentions[i].Problem)) Attentions.RemoveAt(i);
        foreach (var n in needing) if (!Attentions.Any(a => a.Id == n.Id)) Attentions.Add(new Attention(app, n.Id, n.Problem));
    }
}
