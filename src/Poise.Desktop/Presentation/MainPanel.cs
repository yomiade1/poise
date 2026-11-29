using System.ComponentModel;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Poise.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Poise;
public sealed class MainPanel : Window
{
    readonly DesktopApp app;
    readonly StackPanel body = new();
    readonly TextBlock notice = Ui.Text("", 12, true);
    // Rebuilt with the home view. An element can have only one parent, so reusing one across rebuilds throws.
    TextBlock counts = null!, recordCaption = null!;
    Button recordButton = null!;
    readonly Dictionary<string, (CheckBox Toggle, TextBlock Caption, Button? Options)> rows = [];
    bool refreshing;
    bool all;
    string? detail;
    readonly ScrollViewer scroll;
    public MainPanel(DesktopApp app)
    {
        this.app = app; Title = "Poise"; Width = FlyoutWidth; Height = 700; MinHeight = 320; MaxHeight = 900;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true;
        var shell = new DockPanel { Margin = new Thickness(18) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var title = Ui.Text("P  Poise", 19); title.FontWeight = FontWeights.SemiBold; title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title); var close = Ui.Button("×", Hide); close.HorizontalAlignment = HorizontalAlignment.Right; header.Children.Add(close); DockPanel.SetDock(header, Dock.Top); shell.Children.Add(header);
        var footer = new DockPanel { Margin = new Thickness(0, 9, 0, 0) };
        footer.Children.Add(Ui.Button("↶ Restore", () => app.Report(app.Coordinator.RestoreAll(), "Everything restored.")));
        footer.Children.Add(Ui.Button("Settings…", () => app.OpenSettings()));
        footer.Children.Add(Ui.Button("Quit", app.Quit)); DockPanel.SetDock(footer, Dock.Bottom); shell.Children.Add(footer);
        var center = new StackPanel(); notice.Margin = new Thickness(2, 0, 2, 8); center.Children.Add(notice); center.Children.Add(body);
        scroll = new ScrollViewer { Content = center }; shell.Children.Add(scroll);
        Content = new Border { Child = shell, Background = (Brush)app.Resources["Background"], CornerRadius = new CornerRadius(18), BorderBrush = Ui.Brush("#42434F"), BorderThickness = new Thickness(1) };
        ((Border)Content).SetResourceReference(Border.BackgroundProperty, "Background");
        // A notice goes away by itself after a while; clicking it dismisses it at once.
        notice.Cursor = Cursors.Hand; notice.ToolTip = "Click to dismiss"; notice.MouseLeftButtonUp += (_, _) => app.DismissNotice();
        app.Updated += Refresh;
        Deactivated += (_, _) => { if (HidesWhenDeactivated) Hide(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { if (detail != null) ShowHome(); else Hide(); e.Handled = true; } };
        Closing += (_, e) => { if (Application.Current.ShutdownMode != ShutdownMode.OnLastWindowClose) { e.Cancel = true; Hide(); } };
        ShowHome();
    }
    // Fixed, in WPF units. Not read back from the window, whose width in units can be a fraction off after
    // being set in whole pixels on a scaled monitor.
    const double FlyoutWidth = 430;
    public void Capture(string path) => Ui.Capture(this, path);
    // The flyout closes when the user clicks away from it. A dialog it opened itself is not "away": a file
    // picker or a confirmation is a system window, not one of OwnedWindows, and taking focus for it used to
    // close the flyout underneath the dialog.
    int modal;
    internal bool HidesWhenDeactivated => modal == 0 && !OwnedWindows.Cast<Window>().Any(w => w.IsVisible);
    internal T Modal<T>(Func<T> dialog) { modal++; try { return dialog(); } finally { modal--; if (IsVisible) Activate(); } }
    public void ShowAtTray()
    {
        // Ask for the PC's current state before showing it, but never wait long for Windows on this thread.
        if (!IsVisible) app.RefreshStates(queue: true).Wait(150);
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
    }
    // For the smoke walk: null when the flyout is where Placement says it belongs on the pointer's monitor.
    internal string? PlacementProblem()
    {
        var (work, scale) = Native.MonitorAtCursor(); var want = Placement.Flyout(work, scale, FlyoutWidth, 730, MinHeight).Bounds; var got = Native.Bounds(new WindowInteropHelper(this).Handle);
        bool close = Math.Abs(got.Left - want.Left) <= 2 && Math.Abs(got.Top - want.Top) <= 2 && Math.Abs(got.Width - want.Width) <= 2 && Math.Abs(got.Height - want.Height) <= 2;
        return close ? null : $"the flyout is at {got} but belongs at {want} (work area {work}, scale {scale})";
    }
    public void ShowHome()
    {
        detail = null; body.Children.Clear(); rows.Clear(); pictureProblem = null;
        counts = Ui.Text("", 11, true); recordCaption = Ui.Text("", 12, true); recordButton = Ui.Button("Start", app.ToggleRecording, true);
        var hero = new DockPanel();
        var texts = new StackPanel(); var h = Ui.Text("●  Recording Mode", 16); h.FontWeight = FontWeights.SemiBold; texts.Children.Add(h); texts.Children.Add(recordCaption);
        DockPanel.SetDock(recordButton, Dock.Right); hero.Children.Add(recordButton);
        var opts = Ui.Button("›", () => app.OpenSettings("Recording Mode")); DockPanel.SetDock(opts, Dock.Right); hero.Children.Add(opts); hero.Children.Add(texts);
        body.Children.Add(Ui.Card(hero));
        var sections = new DockPanel { Margin = new Thickness(3, 14, 3, 7) }; sections.Children.Add(Ui.Text("SWITCHES", 11, true)); counts.HorizontalAlignment = HorizontalAlignment.Right; sections.Children.Add(counts); body.Children.Add(sections);
        var ids = app.Preferences.Order.Concat(Catalog.All.Select(d => d.Id)).Distinct().Where(id => Catalog.All.Any(d => d.Id == id));
        if (app.Preferences.UsageOrder) ids = ids.OrderByDescending(id => app.Preferences.Uses.GetValueOrDefault(id));
        ids = ids.Where(id => app.Preferences.Shelves.GetValueOrDefault(id, "Shown") != "Hidden" && (all || app.Preferences.Shelves.GetValueOrDefault(id, "Shown") == "Shown"));
        if (app.Preferences.Layout == "Tiles")
        {
            var grid = new WrapPanel();
            foreach (string id in ids)
            {
                var d = Catalog.Get(id); var stack = new StackPanel(); stack.Children.Add(Ui.Icon(d));
                var label = Ui.Text(d.Name, 12); label.Margin = new Thickness(0, 9, 0, 5); stack.Children.Add(label);
                var toggle = MakeToggle(id); var caption = Ui.Text("", 10, true); stack.Children.Add(toggle); stack.Children.Add(caption);
                var options = Ui.Button("Options…", () => ShowDetail(id)); AutomationProperties.SetName(options, d.Name + " options"); stack.Children.Add(options);
                var card = Ui.Card(stack, new Thickness(3)); card.Width = 177; grid.Children.Add(card); rows[id] = (toggle, caption, options);
            }
            body.Children.Add(grid);
        }
        else
        {
            var list = new StackPanel(); foreach (string id in ids) list.Children.Add(SwitchRow(id)); body.Children.Add(Ui.Card(list));
        }
        body.Children.Add(Ui.Button(all ? "Show less" : "Show all switches", ToggleAll));
        Refresh();
    }
    public void ToggleAll() { all = !all; ShowHome(); }
    // For the smoke walk: what a row currently shows.
    internal int RowCount => rows.Count;
    internal string NoticeText => notice.Visibility == Visibility.Visible ? notice.Text : "";
    internal (string Caption, bool ToggleEnabled, bool OptionsReachable, string OptionsHelp)? Row(string id) =>
        rows.TryGetValue(id, out var row) ? (row.Caption.Text, row.Toggle.IsEnabled, row.Options is { Focusable: true, IsTabStop: true, IsEnabled: true }, row.Options is null ? "" : AutomationProperties.GetHelpText(row.Options)) : null;
    FrameworkElement SwitchRow(string id)
    {
        var d = Catalog.Get(id); bool compact = app.Preferences.Layout == "Compact";
        var grid = new Grid { Margin = new Thickness(0, compact ? 4 : 8, 0, compact ? 4 : 8) };
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var icon = Ui.Icon(d, compact ? 26 : 31); grid.Children.Add(icon);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; labels.Children.Add(Ui.Text(d.Name, compact ? 12 : 13)); var caption = Ui.Text("", 10, true); labels.Children.Add(caption); Grid.SetColumn(labels, 1); grid.Children.Add(labels);
        var toggle = MakeToggle(id); Grid.SetColumn(toggle, 2); grid.Children.Add(toggle);
        var options = Ui.Button("›", () => ShowDetail(id)); options.Padding = new Thickness(7, 3, 7, 3); AutomationProperties.SetName(options, d.Name + " options"); Grid.SetColumn(options, 3); grid.Children.Add(options);
        var context = new ContextMenu(); foreach (var shelf in new[] { "Shown", "Under Show all", "Hidden" }) { var item = new MenuItem { Header = shelf }; item.Click += (_, _) => { app.Preferences.Shelves[id] = shelf; app.SavePreferences(); ShowHome(); }; context.Items.Add(item); } grid.ContextMenu = context;
        rows[id] = (toggle, caption, options); return grid;
    }
    CheckBox MakeToggle(string id)
    {
        var c = new CheckBox { Style = (Style)app.FindResource("Switch") }; AutomationProperties.SetName(c, Catalog.Get(id).Name);
        ToolTipService.SetShowOnDisabled(c, true);
        c.Click += (_, _) => { if (!refreshing) app.Toggle(id); }; return c;
    }
    public void Refresh()
    {
        if (app.Coordinator == null || !IsVisible) return;
        refreshing = true;
        try
        {
            string said = app.Notice; notice.Text = said; notice.Visibility = string.IsNullOrWhiteSpace(said) ? Visibility.Collapsed : Visibility.Visible;
            int on = 0, available = 0;
            foreach (var d in Catalog.All)
            {
                var state = app.State(d.Id); if (state.Ok) { available++; if (state.Value!.On) on++; }
                if (rows.TryGetValue(d.Id, out var row))
                {
                    string? reason = state.Error?.Message;
                    row.Toggle.IsChecked = state.Value?.On == true; row.Toggle.IsEnabled = state.Ok; row.Toggle.ToolTip = reason;
                    // The reason a switch is unavailable is the row's caption. The detail view already shows it in full.
                    row.Caption.Text = reason != null && detail != null ? "" : SwitchCaption.For(state, app.Coordinator.Pending(d.Id), DateTimeOffset.UtcNow);
                    // A disabled toggle cannot take keyboard focus, so the options button beside it also carries the reason.
                    if (row.Options != null) { row.Options.ToolTip = reason; AutomationProperties.SetHelpText(row.Options, reason ?? ""); }
                }
            }
            counts.Text = $"{on} on  ·  {available - on} off";
            var journal = app.Coordinator.Journal; recordButton.Content = journal.Recording ? "Stop" : "Start";
            recordButton.Background = journal.Recording ? Ui.Brush("#FF7DA7") : Ui.Brush("#BBE96A");
            recordCaption.Text = journal.Recording ? journal.RecordingEnd is DateTimeOffset recordingEnd ? $"{Math.Max(0, (recordingEnd - DateTimeOffset.UtcNow).TotalMinutes):0} min left" : "On until you stop it" : $"{app.Preferences.Recording.Count} things, one click";
        }
        finally { refreshing = false; }
    }
    public void ShowDetail(string id)
    {
        // Pending changes can name things that are not switches here; those are handled in Settings.
        if (Catalog.Find(id) is not { } d) { ShowHome(); return; }
        detail = id; body.Children.Clear(); rows.Clear(); pictureProblem = null;
        body.Children.Add(Ui.Button("‹  Poise", ShowHome));
        var heading = new DockPanel { Margin = new Thickness(0, 18, 0, 8) }; heading.Children.Add(Ui.Icon(d, 44));
        var toggle = MakeToggle(id); DockPanel.SetDock(toggle, Dock.Right); heading.Children.Add(toggle); var title = Ui.Text(d.Name, 22); title.FontWeight = FontWeights.SemiBold; heading.Children.Add(title); body.Children.Add(heading);
        body.Children.Add(Ui.Text(d.Description, 13, true));
        var caption = Ui.Text("", 11, true); body.Children.Add(caption); rows[id] = (toggle, caption, null);
        var state = app.State(id);
        if (app.Coordinator.Pending(id) is { Error: string problem })
        {
            // A change Poise cannot restore by itself (a device unplugged, a different version's record).
            // Forgetting changes nothing on the PC; it only drops Poise's record after the user has checked.
            var card = new StackPanel(); card.Children.Add(Ui.Text("Poise could not restore this change", 13)); card.Children.Add(Ui.Text(problem, 12, true));
            var actions = new WrapPanel();
            actions.Children.Add(Ui.Button("Try again", () => { app.Report(app.Coordinator.Set(id, false), "Restored."); ShowDetail(id); }));
            actions.Children.Add(Ui.Button("Forget this change", () =>
            {
                if (Modal(() => MessageBox.Show(this, "Poise will stop trying to restore this change. Nothing on your PC is changed. Check the setting yourself first.\n\nForget it?", "Forget change", MessageBoxButton.YesNo, MessageBoxImage.Question)) != MessageBoxResult.Yes) return;
                app.Report(app.Coordinator.Forget(id), "Forgotten. Poise no longer tracks this change."); ShowDetail(id);
            }));
            card.Children.Add(actions); body.Children.Add(Ui.Card(card));
        }
        if (!state.Ok)
        {
            body.Children.Add(Ui.Card(Ui.Text(state.Error!.Message, 13, true)));
            string? setting = id switch { "trayIcons" => "ms-settings:taskbar", "nightLight" or "adaptiveColor" => "ms-settings:display", "doNotDisturb" => "ms-settings:notifications", "headphones" => "ms-settings:bluetooth", "microphone" or "alertSounds" => "ms-settings:sound", _ => null };
            if (setting != null) body.Children.Add(Ui.Button("Open Windows Settings", () => Process.Start(new ProcessStartInfo(setting) { UseShellExecute = true })));
        }
        if (id == "screenSaver") body.Children.Add(Ui.Button("Start screen saver", () => { Hide(); Native.SendMessageTimeout(Native.GetForegroundWindow(), 0x112, 0xF140, null, 2, 1500, out _); }));
        if (id == "backdrop") AddLooks();
        if (id == "keepAwake")
        {
            var tabs = new WrapPanel();
            tabs.Children.Add(Ui.Button("Timer", () => { app.Preferences.Minutes[id] = 120; app.SavePreferences(); ShowDetail(id); }));
            tabs.Children.Add(Ui.Button("Until", () => SetUntil(id, DateTime.Today.AddDays(1).AddHours(9))));
            tabs.Children.Add(Ui.Button("No end", () => { app.Preferences.Minutes[id] = 0; app.SavePreferences(); ShowDetail(id); })); body.Children.Add(Ui.Card(tabs));
            int selected = app.Preferences.Minutes.GetValueOrDefault(id);
            var clock = Ui.Text(selected == 0 ? "No end" : $"{selected / 60:00} : {selected % 60:00}", 40); clock.HorizontalAlignment = HorizontalAlignment.Center; clock.Margin = new Thickness(0, 12, 0, 18); body.Children.Add(clock);
        }
        if (id == "spotlight")
        {
            body.Children.Add(Ui.Choice(["Circle", "Square", "Rectangle", "Band"], app.Preferences.SpotlightShape, value => { app.Preferences.SpotlightShape = value; app.SavePreferences(); }));
            AddSlider("Size", 50, 500, app.Preferences.SpotlightSize, v => app.Preferences.SpotlightSize = v);
            AddSlider("Dim", 0.1, 0.95, app.Preferences.Dim, v => app.Preferences.Dim = v);
        }
        if (state.Ok)
        {
            var timers = new StackPanel(); timers.Children.Add(Ui.Text("Turn off after", 12, true));
            var presets = new WrapPanel(); foreach (int minutes in new[] { 0, 5, 15, 30, 60, 120, 240 }) { int m = minutes; presets.Children.Add(Ui.Button(m == 0 ? "No end" : m < 60 ? m + "m" : m / 60 + "h", () => { app.Preferences.Minutes[id] = m; app.SavePreferences(); app.Coordinator.SetDeadline(id, m); app.Say(NoticeKind.Info, m == 0 ? "No end selected." : $"Timer set to {m} minutes."); })); } timers.Children.Add(presets);
            var untilRow = new WrapPanel(); untilRow.Children.Add(Ui.Button("Until midnight", () => SetUntil(id, DateTime.Today.AddDays(1)))); untilRow.Children.Add(Ui.Button("Tomorrow morning", () => SetUntil(id, DateTime.Today.AddDays(1).AddHours(9)))); timers.Children.Add(untilRow);
            var custom = new WrapPanel(); var time = new TextBox { Text = DateTime.Now.AddHours(1).ToString("HH:mm"), Width = 80, Margin = new Thickness(0, 4, 6, 4) }; AutomationProperties.SetName(time, "Until time");
            custom.Children.Add(Ui.Text("Until", 12, true)); custom.Children.Add(time);
            custom.Children.Add(Ui.Button("Set", () =>
            {
                if (!TimeOnly.TryParse(time.Text, out var at)) { app.Say(NoticeKind.Warning, "Enter a time such as 17:30."); return; }
                var end = DateTime.Today.Add(at.ToTimeSpan()); if (end <= DateTime.Now) end = end.AddDays(1); SetUntil(id, end);
            })); timers.Children.Add(custom);
            var extend = new WrapPanel(); foreach (int m in new[] { 15, 60, 240 }) extend.Children.Add(Ui.Button("+" + m + "m", () => app.Report(app.Coordinator.Extend(id, m), $"{m} more minutes."))); timers.Children.Add(extend); body.Children.Add(Ui.Card(timers));
        }
        var include = new CheckBox { Content = "In Recording Mode", IsChecked = app.Preferences.Recording.Contains(id) };
        include.Click += (_, _) => { if (include.IsChecked == true) { if (!app.Preferences.Recording.Contains(id)) app.Preferences.Recording.Add(id); } else app.Preferences.Recording.Remove(id); app.SavePreferences(); };
        body.Children.Add(Ui.Card(include)); Refresh(); scroll.ScrollToTop();
    }
    // An "until" time belongs to the change that is on now. It is never stored as the switch's usual duration.
    void SetUntil(string id, DateTime end) { app.Until(id, end); Refresh(); }
    void AddSlider(string title, double min, double max, double initial, Action<double> set)
    {
        body.Children.Add(Ui.Text(title, 12, true)); var slider = new Slider { Minimum = min, Maximum = max, Value = initial, Margin = new Thickness(3, 10, 3, 15) }; slider.ValueChanged += (_, _) => set(slider.Value);
        void Save() { app.SavePreferences(); app.RefreshOverlays(); }
        slider.LostMouseCapture += (_, _) => Save(); slider.KeyUp += (_, _) => Save(); body.Children.Add(slider);
    }
    // Says why a chosen picture is not what the backdrop shows. Without it a picture Windows cannot decode
    // silently became a gradient.
    TextBlock? pictureProblem;
    internal string PictureProblem => pictureProblem is { Visibility: Visibility.Visible } ? pictureProblem.Text : "";
    bool CheckPicture()
    {
        if (pictureProblem == null) return true;
        string? problem = BackdropPicture.Problem(app.Preferences);
        pictureProblem.Text = problem == null ? "" : "The backdrop is using your colors instead of the picture. " + problem;
        pictureProblem.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
        return problem == null;
    }
    void AddLooks()
    {
        pictureProblem = Ui.Text("", 12); pictureProblem.Margin = new Thickness(2, 8, 2, 4); body.Children.Add(pictureProblem);
        body.Children.Add(Ui.Choice(["Color", "Gradient", "Mesh", "Picture", "Wallpaper"], app.Preferences.Look, value => { app.Preferences.Look = value; app.SavePreferences(); RefreshBackdrop(); CheckPicture(); }));
        var swatches = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        string[] colors = ["#5145AC", "#264C7E", "#258474", "#294B3F", "#A5545B", "#8E5AA7", "#E58C76", "#202229", "#D9CFB4", "#5F7794", "#B58A41", "#833F62", "#477B89", "#41723F"];
        foreach (string color in colors) { var b = Ui.Button("", () => { app.Preferences.Color = color; app.SavePreferences(); RefreshBackdrop(); }); b.Width = 43; b.Height = 32; b.Background = Ui.Brush(color); AutomationProperties.SetName(b, "Backdrop color " + color); swatches.Children.Add(b); }
        body.Children.Add(swatches);
        var edits = new WrapPanel(); var first = new TextBox { Text = app.Preferences.Color, Width = 120 }; var second = new TextBox { Text = app.Preferences.Color2, Width = 120 }; edits.Children.Add(first); edits.Children.Add(second);
        edits.Children.Add(Ui.Button("Set", () => { try { ColorConverter.ConvertFromString(first.Text); ColorConverter.ConvertFromString(second.Text); app.Preferences.Color = first.Text; app.Preferences.Color2 = second.Text; app.SavePreferences(); RefreshBackdrop(); } catch { app.Say(NoticeKind.Warning, "Enter colors such as #5145AC."); } })); body.Children.Add(edits);
        body.Children.Add(Ui.Button("Choose picture…", () => { var dialog = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" }; if (Modal(() => dialog.ShowDialog(this)) == true) { app.Preferences.Picture = dialog.FileName; app.Preferences.Look = "Picture"; app.SavePreferences(); RefreshBackdrop(); if (!CheckPicture()) app.Say(NoticeKind.Warning, "That picture cannot be shown. See the note above the backdrop options."); } }));
        AddSlider("Direction", 0, 360, app.Preferences.Angle, v => app.Preferences.Angle = v);
        AddSlider("Picture blur", 0, 50, app.Preferences.Blur, v => app.Preferences.Blur = v);
        CheckPicture();
    }
    void RefreshBackdrop()
    {
        if (app.State("backdrop").Value?.On != true) return;
        app.RefreshOverlays();
    }
}
