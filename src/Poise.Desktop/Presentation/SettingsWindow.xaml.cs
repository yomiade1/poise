using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Poise.Windows;

namespace Poise;

// The settings window. The view is SettingsWindow.xaml and what it shows is SettingsViewModel; this file is the
// window: its size and place, the reflow when it is narrow, entering shortcuts, and dragging on the Switches page.
public partial class SettingsWindow : Window
{
    readonly DesktopApp app;
    readonly SettingsViewModel view;
    // Narrower than this, the navigation moves above the page.
    const double NarrowBelow = 720;
    public SettingsWindow(DesktopApp app)
    {
        this.app = app; InitializeComponent();
        DataContext = view = new SettingsViewModel(app);
        // 920 x 720 where there is room. On a small or heavily scaled display (1366 x 768 at 125% has 614 units of
        // height) the window opens no larger than the work area, so its title bar is always reachable.
        var (work, scale) = Native.MonitorAtCursor();
        var (width, height) = Placement.Fit(920, 720, work, scale);
        Width = width; Height = height; MinWidth = Math.Min(480, width); MinHeight = Math.Min(360, height);
        // WPF centres using the scale it started with, which can be another monitor's. Check the result.
        Loaded += (_, _) => KeepInWorkArea();
        SourceInitialized += (_, _) => Chrome.Refresh(this);
        SizeChanged += (_, _) => Reflow();
        PreviewKeyDown += Keys;
        view.CloseRequested += Close;
        view.Said += () => UIElementAutomationPeer.FromElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        view.Moved += AfterMove;
        view.KeptChanged += () => Dispatcher.BeginInvoke(() => { if (IsActive) (RunningBox.IsEnabled ? RunningBox : (UIElement)Nav).Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        RunningBox.DropDownOpened += (_, _) => view.RefreshRunningApps();
        // A new scene is named first; after a scene is deleted or reset, focus goes back to the list of scenes.
        view.SceneAdded += () => Dispatcher.BeginInvoke(() => { if (IsActive) { SceneNameBox.Focus(); SceneNameBox.SelectAll(); } }, System.Windows.Threading.DispatcherPriority.Input);
        view.SceneDeleted += () => Dispatcher.BeginInvoke(() => { if (IsActive) SceneTabList.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        app.Updated += view.Tick;
        Closed += (_, _) => { app.Updated -= view.Tick; view.StopListening(); };
        Reflow();
    }
    public void Capture(string path) => Inspect.Capture(this, path);
    public void ShowPage(string name) { CancelDrag(); view.Show(name); PageScroll.ScrollToTop(); }
    void KeepInWorkArea()
    {
        nint handle = new WindowInteropHelper(this).Handle; if (handle == 0) return;
        var now = Native.Bounds(handle); var inside = Placement.Into(now, Native.MonitorOf(handle).Work);
        if (inside != now) Native.SetWindowPos(handle, 0, inside.Left, inside.Top, inside.Width, inside.Height, 0x4 | 0x10);
    }
    // For the smoke walk: null when the whole window is inside its monitor's work area.
    internal string? PlacementProblem()
    {
        nint handle = new WindowInteropHelper(this).Handle; var now = Native.Bounds(handle); var work = Native.MonitorOf(handle).Work;
        return Placement.Into(now, work) == now ? null : $"Settings is at {now}, outside the work area {work}";
    }
    // For the smoke walk: whether the current page offers a button with this accessible name (or this text).
    internal bool HasButton(string name) { UpdateLayout(); return Inspect.Visuals(this).OfType<Button>().Any(b => AutomationProperties.GetName(b) == name || b.Content as string == name); }
    internal SettingsViewModel View => view;
    internal bool Narrow => view.Narrow;
    internal FrameworkElement PageArea => PageScroll;
    internal ComboBox ResolutionCombo => ResolutionBox;
    // The window as it is, and, when the page scrolls, the whole page at full length beside it.
    internal void CaptureAll(string path)
    {
        PageScroll.ScrollToTop(); PageScroll.UpdateLayout(); Capture(path);
        if (PageScroll.ScrollableHeight > 0) Inspect.CaptureElement(PageHost, path.Replace(".png", "-full.png"));
    }

    // --- Reflow ---
    // Wide: navigation in a column on the left. Narrow: navigation above the page, its items wrapping, and
    // smaller margins. Rows inside the page reflow by themselves (ReflowRow).
    void Reflow()
    {
        bool narrow = (ActualWidth > 0 ? ActualWidth : Width) < NarrowBelow;
        view.Narrow = narrow;
        DockPanel.SetDock(NavPane, narrow ? Dock.Top : Dock.Left);
        NavPane.Width = narrow ? double.NaN : 244;
        NavPane.BorderThickness = narrow ? new Thickness(0, 0, 0, 1) : new Thickness(0, 0, 1, 0);
        NavPane.Padding = narrow ? new Thickness(8, 10, 4, 4) : new Thickness(12, 18, 8, 8);
        PageHost.Margin = narrow ? new Thickness(16, 16, 8, 20) : new Thickness(28, 22, 18, 24);
        MessageBar.Padding = narrow ? new Thickness(16, 10, 16, 10) : new Thickness(28, 10, 28, 10);
    }

    // --- Keys ---
    void Keys(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        // While a shortcut is being entered, every key belongs to it, including Esc.
        if (view.ListeningTo != null) { if (view.Capture(key, Keyboard.Modifiers)) e.Handled = true; return; }
        if (key == Key.Escape) { if (dragged != null) CancelDrag(); else Close(); e.Handled = true; }
    }
    void KeysLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: HotkeyItem item } && view.ListeningTo == item) view.StopListening();
    }
    // For the smoke walk: the keys as the window's own handler would pass them on.
    internal bool PressKey(Key key, ModifierKeys modifiers) => view.Capture(key, modifiers);

    // --- Moving a switch ---
    FrameworkElement? RowOf(string id) => Inspect.Visuals(SwitchesPage).OfType<FrameworkElement>().FirstOrDefault(e => e.Tag as string == "orderRow" && e.DataContext is OrderItem item && item.Id == id);
    // After a move the row's container has been taken out and put back, which drops keyboard focus. Put it
    // back on the button that was used, or on its neighbour when that one is now disabled (top or bottom).
    void AfterMove(string id, int delta) => Dispatcher.BeginInvoke(() =>
    {
        if (RowOf(id) is not { } row) return;
        var buttons = Inspect.Visuals(row).OfType<Button>().ToList();
        var wanted = buttons.FirstOrDefault(b => b.Tag as string == (delta < 0 ? "up" : "down") && b.IsEnabled) ?? buttons.FirstOrDefault(b => b.Tag is "up" or "down" && b.IsEnabled);
        wanted?.Focus(); row.BringIntoView();
    }, System.Windows.Threading.DispatcherPriority.Input);
    // For the smoke walk: which control of a row has keyboard focus ("up", "down" or "").
    internal string FocusedMove(string id) => FocusManager.GetFocusedElement(this) is Button { Tag: string tag, DataContext: OrderItem item } && item.Id == id ? tag : "";
    internal bool FocusMove(string id, string which) { UpdateLayout(); return RowOf(id) is { } row && Inspect.Visuals(row).OfType<Button>().FirstOrDefault(b => b.Tag as string == which) is { } button && (button.Focus() || FocusManager.GetFocusedElement(this) == button); }

    // Dragging by the handle. Nothing moves until the pointer has travelled the distance Windows uses to tell a
    // drag from a click; from then on a line shows where the switch will land, and Esc cancels.
    OrderItem? dragged; Point dragFrom; bool dragging; int dropAt = -1;
    void GripDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: OrderItem item } grip) return;
        dragged = item; dragFrom = e.GetPosition(this); dragging = false; dropAt = -1; grip.CaptureMouse(); e.Handled = true;
    }
    void GripMove(object sender, MouseEventArgs e)
    {
        if (dragged == null || sender is not UIElement { IsMouseCaptured: true }) return;
        var at = e.GetPosition(this);
        if (!dragging && Math.Abs(at.Y - dragFrom.Y) < SystemParameters.MinimumVerticalDragDistance && Math.Abs(at.X - dragFrom.X) < SystemParameters.MinimumHorizontalDragDistance) return;
        dragging = true; dropAt = ShowDrop(dragged.Id, e.GetPosition(Overlay).Y);
    }
    void GripUp(object sender, MouseButtonEventArgs e)
    {
        var item = dragged; int position = dropAt; bool moved = dragging;
        CancelDrag();
        if (item != null && moved && position >= 0) DropInto(item.Id, position);
    }
    void GripLost(object sender, MouseEventArgs e) { if (dragged != null) CancelDrag(); }
    void CancelDrag()
    {
        var was = dragged; dragged = null; dragging = false; dropAt = -1; DropLine.Visibility = Visibility.Collapsed;
        if (was != null && Mouse.Captured is UIElement held) held.ReleaseMouseCapture();
    }
    // The rows of the group a switch belongs to, top to bottom, as rectangles in the overlay.
    List<Rect> GroupRows(string id)
    {
        var group = view.OrderGroups.FirstOrDefault(g => g.Items.Any(i => i.Id == id)); if (group == null) return [];
        return [.. group.Items.Select(i => RowOf(i.Id)).OfType<FrameworkElement>().Select(row => row.TransformToVisual(Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight)))];
    }
    // Shows the drop line for a pointer at this height and returns the gap it is in: 0 is above the first row
    // of the group, n is below the last.
    internal int ShowDrop(string id, double y)
    {
        var rows = GroupRows(id); if (rows.Count == 0) { DropLine.Visibility = Visibility.Collapsed; return -1; }
        int gap = rows.Count(r => y > r.Top + r.Height / 2);
        double line = gap < rows.Count ? rows[gap].Top : rows[^1].Bottom;
        Canvas.SetLeft(DropLine, rows[0].Left); Canvas.SetTop(DropLine, line - 1.5); DropLine.Width = rows[0].Width; DropLine.Visibility = Visibility.Visible;
        return gap;
    }
    // Drops a switch into a gap: the gap just above or below itself is where it already is.
    internal bool DropInto(string id, int gap)
    {
        var group = view.OrderGroups.FirstOrDefault(g => g.Items.Any(i => i.Id == id)); if (group == null) return false;
        int from = group.Items.IndexOf(group.Items.First(i => i.Id == id));
        return view.MoveTo(id, gap > from ? gap - 1 : gap);
    }
    // For the smoke walk: the drop line as it stands (whether it shows, and where in the overlay).
    internal (bool Shown, double Top, double Width) DropMark => (DropLine.Visibility == Visibility.Visible, Canvas.GetTop(DropLine), DropLine.Width);
    internal double RowMiddle(string id) { UpdateLayout(); return RowOf(id) is { } row ? row.TransformToVisual(Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight)) is var r ? r.Top + r.Height / 2 : 0 : double.NaN; }
    internal void EndDrop() => CancelDrag();
}
