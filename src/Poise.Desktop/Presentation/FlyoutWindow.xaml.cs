using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Poise.Windows;

namespace Poise;

// The flyout: what opens from the tray icon. The view is FlyoutWindow.xaml, built once; what it shows comes
// from FlyoutViewModel. This file is the window itself: where it goes, when it closes, and focus.
public partial class FlyoutWindow : Window
{
    readonly DesktopApp app;
    readonly FlyoutViewModel view;
    // Fixed, in WPF units. Not read back from the window, whose width in units can be a fraction off after
    // being set in whole pixels on a scaled monitor.
    const double FlyoutWidth = 400;
    public FlyoutWindow(DesktopApp app)
    {
        this.app = app; InitializeComponent();
        DataContext = view = new FlyoutViewModel(app) { Showing = () => IsVisible };
        view.ChoosePicture = ChoosePicture;
        view.Navigated += AfterNavigation;
        app.Updated += Refresh;
        SourceInitialized += (_, _) => Chrome.Refresh(this);
        Deactivated += (_, _) => { if (HidesWhenDeactivated && IsVisible) { lastDismissed = Environment.TickCount64; Dismiss(); } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { if (view.IsDetail) ShowHome(); else Dismiss(); e.Handled = true; } };
        Closing += (_, e) => { if (Application.Current.ShutdownMode != ShutdownMode.OnLastWindowClose) { e.Cancel = true; Hide(); } };
    }
    public void Capture(string path) => Inspect.Capture(this, path);

    // The flyout closes when the user clicks away from it. A dialog it opened itself is not "away": a file
    // picker is a system window, not one of OwnedWindows, and taking focus for it used to close the flyout
    // underneath the dialog.
    int modal;
    internal bool HidesWhenDeactivated => modal == 0 && !OwnedWindows.Cast<Window>().Any(w => w.IsVisible);
    internal T Modal<T>(Func<T> dialog) { modal++; try { return dialog(); } finally { modal--; if (IsVisible) Activate(); } }
    // A click on the tray icon takes focus away first, which closes the flyout; the click itself must then
    // not open it again.
    long lastDismissed = -1000;
    internal bool ClosedJustNow => Environment.TickCount64 - lastDismissed < 300;

    // --- Opening and closing ---
    // Windows' own "animation effects" setting decides whether anything moves. Nothing moves in an unattended run.
    bool Motion => SystemParameters.ClientAreaAnimation && !app.Unattended;
    bool leaving;
    public void ShowAtTray()
    {
        // Ask for the PC's current state before showing it, but never wait long for Windows on this thread.
        if (!IsVisible) app.RefreshStates(queue: true).Wait(150);
        bool opening = !IsVisible || leaving;
        if (leaving) { leaving = false; Root.BeginAnimation(OpacityProperty, null); }
        // Size and position come from the monitor the flyout is going to (the one with the pointer), in that
        // monitor's pixels. Using this window's current scale would be the scale of wherever it was last shown.
        var (work, scale) = Native.MonitorAtCursor();
        var (bounds, height) = Placement.Flyout(work, scale, FlyoutWidth, 730, MinHeight);
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        // Move first, without resizing, so that Windows and WPF switch this window to the new monitor's scale
        // before any size is applied. Then set the final rectangle, which is now in the right pixels.
        Native.SetWindowPos(handle, 0, bounds.Left, bounds.Top, 0, 0, 0x1 | 0x4 | 0x10);
        Height = height; Show();
        Native.SetWindowPos(handle, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x4 | 0x10);
        Activate(); Refresh();
        if (opening) { HomeScroll.ScrollToTop(); Arrive(Motion); if (Keyboard.FocusedElement is not DependencyObject d || GetWindow(d) != this) (view.IsDetail ? BackButton : RecordButton).Focus(); }
    }
    // A short rise and fade. The window itself (its corners, shadow and backdrop) appears at once; what moves is its content.
    internal void Arrive(bool animate)
    {
        if (!animate) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { FillBehavior = FillBehavior.Stop });
        Shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }
    // Closes the flyout the way the user closes it (Esc, a click away), with the fade when motion is on.
    public void Dismiss() => Leave(Motion);
    internal void Leave(bool animate)
    {
        if (!IsVisible || leaving) return;
        if (!animate) { Hide(); return; }
        leaving = true;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(80)) { FillBehavior = FillBehavior.Stop };
        fade.Completed += (_, _) => { if (!leaving) return; leaving = false; Hide(); };
        Root.BeginAnimation(OpacityProperty, fade);
    }
    // For the smoke walk: null when the flyout is where Placement says it belongs on the pointer's monitor.
    internal string? PlacementProblem()
    {
        var (work, scale) = Native.MonitorAtCursor(); var want = Placement.Flyout(work, scale, FlyoutWidth, 730, MinHeight).Bounds; var got = Native.Bounds(new WindowInteropHelper(this).Handle);
        bool close = Math.Abs(got.Left - want.Left) <= 2 && Math.Abs(got.Top - want.Top) <= 2 && Math.Abs(got.Width - want.Width) <= 2 && Math.Abs(got.Height - want.Height) <= 2;
        return close ? null : $"the flyout is at {got} but belongs at {want} (work area {work}, scale {scale})";
    }

    // --- What it shows ---
    string announced = "";
    public void Refresh()
    {
        if (app.Coordinator == null || !IsVisible) return;
        view.Refresh();
        // The message area is a live region: tell assistive technology when what it says changes.
        if (view.Message != announced)
        {
            announced = view.Message;
            if (announced.Length > 0) UIElementAutomationPeer.FromElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
    // Order, shelves or layout changed: put the rows where they now belong, staying on the current view.
    public void Rebuild() => view.Rebuild();
    public void ShowHome() => view.ShowHome();
    public void ShowDetail(string id) => view.ShowDetail(id);
    public void ToggleAll() => view.ToggleAll();
    string? lastDetail;
    void AfterNavigation()
    {
        if (view.Detail is { } detail)
        {
            lastDetail = detail.Row.Id; DetailScroll.ScrollToTop();
            if (IsActive) Dispatcher.BeginInvoke(() => BackButton.Focus(), System.Windows.Threading.DispatcherPriority.Input);
            return;
        }
        // Back on the home view: focus returns to the options button it left from, when that row is still listed.
        string? from = lastDetail; lastDetail = null;
        if (IsActive) Dispatcher.BeginInvoke(() => { if ((from == null ? null : Part<Button>(from, "options")) is { } button) button.Focus(); else RecordButton.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
    }
    void ChoosePicture()
    {
        var dialog = new OpenFileDialog { Filter = T.S("Flyout.Backdrop.Picture.Filter.Pictures") + "|*.png;*.jpg;*.jpeg;*.bmp;*.webp|" + T.S("Flyout.Backdrop.Picture.Filter.All") + "|*.*" };
        if (Modal(() => dialog.ShowDialog(this)) == true) view.Detail?.PictureChosen(dialog.FileName);
    }

    // --- For the smoke walk: what is really on screen, read from the controls and not from the view-model ---
    IEnumerable<FrameworkElement> Parts(string id) { UpdateLayout(); return Inspect.Visuals(Home).OfType<FrameworkElement>().Where(e => e.DataContext is SwitchRow row && row.Id == id || e.DataContext is ManagedShortcut m && m.Id == id); }
    T? Part<T>(string id, string? tag = null) where T : FrameworkElement => Parts(id).OfType<T>().FirstOrDefault(e => tag == null || e.Tag as string == tag);
    internal int RowCount => view.RowCount;
    internal string NoticeText => MessageText.IsVisible ? MessageText.Text : "";
    internal string PictureProblem => view.IsDetail && PictureNote.IsVisible ? PictureNote.Text : "";
    internal string Status => view.Status;
    internal string RestoreLabel => view.RestoreLabel;
    // A switch's row on the home view: its caption, whether its toggle can be used, and whether the options
    // button beside it can be reached by keyboard and what reason it carries.
    internal (string Caption, bool ToggleEnabled, bool OptionsReachable, string OptionsHelp)? Row(string id)
    {
        if (!view.IsHome || view.Row(id) == null) return null;
        var toggle = Part<CheckBox>(id); var options = Part<Button>(id, "options"); var caption = Part<TextBlock>(id, "caption");
        if (options == null) return null;
        return (caption is { IsVisible: true } ? caption.Text : "", toggle is { IsEnabled: true, IsVisible: true }, options is { Focusable: true, IsTabStop: true, IsEnabled: true, IsVisible: true }, AutomationProperties.GetHelpText(options));
    }
    // A "Managed by Windows" shortcut: whether the keyboard reaches it, the reason it carries as help text, and its tooltip.
    internal (bool Reachable, string Help, string Tip)? Shortcut(string id)
    {
        if (!view.IsHome || Parts(id).OfType<Button>().FirstOrDefault(b => b.DataContext is ManagedShortcut) is not { } button) return null;
        return (button is { Focusable: true, IsTabStop: true, IsEnabled: true, IsVisible: true }, AutomationProperties.GetHelpText(button), button.ToolTip as string ?? "");
    }
    internal (string Title, string Button, string Summary) RecordCard => (view.RecordTitle, RecordButton.Content as string ?? "", view.RecordSummary);
    // The scene picker as it is on screen: its segments, which one is selected, and whether it can be changed.
    internal string[] SceneTabs => [.. ScenePicker.Items.Cast<SceneTab>().Select(t => t.Name)];
    internal string PickedScene => (ScenePicker.SelectedItem as SceneTab)?.Name ?? "";
    internal bool CanPickScene => ScenePicker.IsEnabled;
    internal List<string> SceneOverflow { get { UpdateLayout(); return Inspect.Overflow(ScenePicker); } }
    internal int SceneRows { get { UpdateLayout(); return Inspect.Visuals(ScenePicker).OfType<ListBoxItem>().Select(i => Math.Round(i.TransformToAncestor(ScenePicker).Transform(new Point(0, 0)).Y)).Distinct().Count(); } }
    // Chooses a scene the way assistive technology does, through the segment's selection pattern.
    internal bool PickScene(string name)
    {
        UpdateLayout();
        if (ScenePicker.Items.Cast<SceneTab>().FirstOrDefault(t => t.Name == name) is not { } tab || ScenePicker.ItemContainerGenerator.ContainerFromItem(tab) is not ListBoxItem item || !ScenePicker.IsEnabled) return false;
        if (UIElementAutomationPeer.CreatePeerForElement(ScenePicker) is not ListBoxAutomationPeer list) return false;
        // The list of segments may have changed since the peer last listed its children; ask afresh.
        list.ResetChildrenCache();
        var peer = list.GetChildren()?.OfType<ItemAutomationPeer>().FirstOrDefault(p => p.Item == tab);
        if (peer?.GetPattern(PatternInterface.SelectionItem) is not System.Windows.Automation.Provider.ISelectionItemProvider select) return false;
        select.Select(); return true;
    }
    // "Include in scenes" on an options page: each scene's check box, and pressing one through its toggle pattern.
    internal (string Scene, bool On)[] SceneBoxes { get { UpdateLayout(); return [.. Inspect.Visuals(SceneList).OfType<CheckBox>().Select(c => (c.Content as string ?? "", c.IsChecked == true))]; } }
    internal bool PressSceneBox(string scene)
    {
        UpdateLayout();
        if (Inspect.Visuals(SceneList).OfType<CheckBox>().FirstOrDefault(c => c.Content as string == scene) is not { } box || new CheckBoxAutomationPeer(box).GetPattern(PatternInterface.Toggle) is not System.Windows.Automation.Provider.IToggleProvider press) return false;
        press.Toggle(); return true;
    }
    // "Show on" on the backdrop and spotlight pages.
    internal string[] DisplayChoices => view.Detail is { HasDisplays: true } d ? [.. d.DisplayChoices.Select(c => c.Name)] : [];
    internal string DisplayChoice => view.Detail?.DisplayChoice?.Name ?? "";
    internal bool ChooseDisplay(string name) { if (view.Detail?.DisplayChoices.FirstOrDefault(c => c.Name == name) is not { } choice) return false; view.Detail.DisplayChoice = choice; return true; }
    internal ComboBox DisplayCombo => view.Detail?.IsSpotlight == true ? SpotlightDisplays : BackdropDisplays;
    internal string ReasonDetail => view.IsDetail && ReasonDetailText.IsVisible ? ReasonDetailText.Text : "";
    // The knob of a row's toggle, for checking that it is on the side it should be.
    internal FrameworkElement? KnobOf(string id) { UpdateLayout(); return Part<CheckBox>(id) is { } toggle ? toggle.Template.FindName("knob", toggle) as FrameworkElement : null; }
    internal double ContentOpacity => Root.Opacity;
    // Presses a row's toggle the way assistive technology does, through its UI Automation toggle pattern.
    internal bool PressToggle(string id)
    {
        if (Part<CheckBox>(id) is not { IsEnabled: true } toggle || new CheckBoxAutomationPeer(toggle).GetPattern(PatternInterface.Toggle) is not System.Windows.Automation.Provider.IToggleProvider press) return false;
        press.Toggle(); return true;
    }
    // The window as it is, and, when the view scrolls, the whole view at full length beside it.
    internal void CaptureAll(string path)
    {
        var scroll = view.IsDetail ? DetailScroll : HomeScroll; scroll.ScrollToTop(); scroll.UpdateLayout();
        Capture(path);
        if (scroll.ScrollableHeight > 0 && scroll.Content is FrameworkElement content) Inspect.CaptureElement(content, path.Replace(".png", "-full.png"));
    }
    // The right-click menu of a row, and the row it belongs to.
    internal (ContextMenu Menu, FrameworkElement Row)? ShelfMenu(string id) => Parts(id).FirstOrDefault(e => e.ContextMenu != null) is { } row ? (row.ContextMenu!, row) : null;
    // An attention card's buttons, by accessible name.
    internal bool HasButton(string name) { UpdateLayout(); return Inspect.Visuals(this).OfType<Button>().Any(b => AutomationProperties.GetName(b) == name || b.Content as string == name); }
}
