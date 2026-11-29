using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Poise.Windows;

namespace Poise;
public sealed class SettingsWindow : Window
{
    readonly DesktopApp app;
    readonly StackPanel content = new();
    readonly TextBlock heading = Ui.Text("", 25);
    string page = "General";
    public SettingsWindow(DesktopApp app)
    {
        this.app = app; Title = "Poise Settings";
        // 840 x 700 where there is room. On a small or heavily scaled display (1366 x 768 at 125% has 614 units of
        // height) the window opens no larger than the work area, so its title bar is always reachable.
        var (work, scale) = Native.MonitorAtCursor();
        var (width, height) = Placement.Fit(840, 700, work, scale);
        Width = width; Height = height; MinWidth = Math.Min(680, width); MinHeight = Math.Min(360, height);
        // WPF centres using the scale it started with, which can be another monitor's. Check the result.
        Loaded += (_, _) => KeepInWorkArea();
        Style = (Style)app.FindResource("WindowBase"); SourceInitialized += (_, _) => Chrome.Refresh(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new GridLength(190) }); grid.ColumnDefinitions.Add(new());
        var nav = new StackPanel { Margin = new Thickness(16, 25, 12, 16) }; var brand = Ui.Text("P  Poise", 23); brand.Margin = new Thickness(8, 0, 0, 24); nav.Children.Add(brand);
        foreach (string name in new[] { "General", "Shortcuts", "Switches", "Taskbar & Tray", "Recording Mode", "About" }) nav.Children.Add(Ui.Button(name, () => ShowPage(name)));
        var side = new Border { Child = nav }; side.SetResourceReference(Border.BackgroundProperty, "Surface"); grid.Children.Add(side);
        var area = new DockPanel { Margin = new Thickness(28, 26, 28, 20) }; heading.Margin = new Thickness(0, 0, 0, 20); heading.FontWeight = FontWeights.SemiBold; DockPanel.SetDock(heading, Dock.Top); area.Children.Add(heading); area.Children.Add(new ScrollViewer { Content = content }); Grid.SetColumn(area, 1); grid.Children.Add(area); Content = grid;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
    public void Capture(string path) => Ui.Capture(this, path);
    void KeepInWorkArea()
    {
        nint handle = new System.Windows.Interop.WindowInteropHelper(this).Handle; if (handle == 0) return;
        var now = Native.Bounds(handle); var inside = Placement.Into(now, Native.MonitorOf(handle).Work);
        if (inside != now) Native.SetWindowPos(handle, 0, inside.Left, inside.Top, inside.Width, inside.Height, 0x4 | 0x10);
    }
    // For the smoke walk: null when the whole window is inside its monitor's work area.
    internal string? PlacementProblem()
    {
        nint handle = new System.Windows.Interop.WindowInteropHelper(this).Handle; var now = Native.Bounds(handle); var work = Native.MonitorOf(handle).Work;
        return Placement.Into(now, work) == now ? null : $"Settings is at {now}, outside the work area {work}";
    }
    // For the smoke walk: whether the current page offers a button with this accessible name.
    internal bool HasButton(string name) => Ui.Descendants<Button>(content).Any(b => AutomationProperties.GetName(b) == name);
    void Text(string value, bool muted = true) { var t = Ui.Text(value, 13, muted); t.Margin = new Thickness(2, 4, 2, 12); content.Children.Add(t); }
    void Check(string title, bool value, Action<bool> changed) { var check = new CheckBox { Content = title, IsChecked = value }; check.Click += (_, _) => { changed(check.IsChecked == true); app.SavePreferences(); }; content.Children.Add(check); }
    public void ShowPage(string name)
    {
        page = name; heading.Text = name; content.Children.Clear();
        switch (name)
        {
            case "Welcome": Welcome(); break;
            case "General": General(); break;
            case "Recording Mode": Recording(); break;
            case "Switches": Switches(); break;
            case "Shortcuts": Shortcuts(); break;
            case "Taskbar & Tray": TaskbarAndTray(); break;
            default: About(); break;
        }
    }
    void Welcome()
    {
        Text("A clean screen. One click back.", false);
        Text("Poise lives in your Windows notification area. Click the icon to open it. Alt-click it to start or stop Recording Mode.");
        content.Children.Add(Ui.Card(Ui.Text("Desktop cleanup, a backdrop, focus tools, microphone mute and timers — with a record of what to restore.", 17)));
        Text("Start Recording Mode from the panel or with a shortcut. When you're finished, stop it to restore your previous settings.");
        Text("No account required. Your settings stay on this PC.");
        content.Children.Add(Ui.Button("Get started", () => { app.Preferences.WelcomeDone = true; app.SavePreferences(); Close(); app.Flyout.ShowAtTray(); }, true));
    }
    void General()
    {
        Text("Appearance", false); content.Children.Add(Ui.Choice(["System", "Light", "Dark"], app.Preferences.Theme, v => { app.Preferences.Theme = v; app.SavePreferences(); }));
        Text("The dropdown", false); content.Children.Add(Ui.Choice(["List", "Compact", "Tiles"], app.Preferences.Layout, v => { app.Preferences.Layout = v; app.SavePreferences(); app.Flyout.ShowHome(); }));
        Check("Order by what you reach for", app.Preferences.UsageOrder, v => { app.Preferences.UsageOrder = v; app.Flyout.ShowHome(); });
        const string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        string command = $"\"{Environment.ProcessPath}\" --background";
        using (var key = Registry.CurrentUser.OpenSubKey(runPath))
        {
            string? current = key?.GetValue("Poise") as string;
            Check("Open Poise at login", current == command, enabled =>
            {
                // A policy can deny this key. Nothing Poise tracks depends on it, so say so instead of failing.
                try
                {
                    using var run = Registry.CurrentUser.CreateSubKey(runPath);
                    if (enabled) run.SetValue("Poise", command); else if (run.GetValue("Poise") as string == command) run.DeleteValue("Poise", false);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    MessageBox.Show(this, "Windows did not let Poise change this setting.\n\n" + ex.Message, "Poise"); ShowPage(page);
                }
            });
            // The entry stores this copy's path. Say so when it points at another copy, such as a moved or ZIP copy.
            if (current != null && current != command) Text("Login currently opens a different copy of Poise: " + current + ". Turn this on to use this copy instead.");
        }
        Text("Point to the tray icon to see Recording Mode status and remaining time.");
        var pending = app.Coordinator.Journal.Entries;
        Text(pending.Count == 0 ? "No changes are waiting to be restored." : $"Changes waiting to be restored: {pending.Count}", false);
        foreach (var entry in pending.ToArray())
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
            // This list must work for anything in the journal, including a resolution change and switches from
            // another version, so nothing here may depend on the entry being in the catalog.
            string id = entry.Switch; bool known = Catalog.Find(id) != null; string name = Catalog.Find(id)?.Name ?? id;
            if (known) { var options = Ui.Button("Options", () => { app.Flyout.ShowDetail(id); app.Flyout.ShowAtTray(); }); AutomationProperties.SetName(options, name + " options"); DockPanel.SetDock(options, Dock.Right); row.Children.Add(options); }
            if (entry.Error != null)
            {
                var forget = Ui.Button("Forget", () =>
                {
                    if (MessageBox.Show(this, "Poise will stop trying to restore this change. Nothing on your PC is changed. Check the setting yourself first.\n\nForget it?", "Forget change", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    app.Report(app.Coordinator.Forget(id), "Forgotten. Poise no longer tracks this change."); ShowPage(page);
                }); AutomationProperties.SetName(forget, "Forget " + name); DockPanel.SetDock(forget, Dock.Right); row.Children.Add(forget);
                var retry = Ui.Button("Try again", () => { app.Report(app.Coordinator.Retry(id), "Restored."); ShowPage(page); }); AutomationProperties.SetName(retry, "Try again " + name); DockPanel.SetDock(retry, Dock.Right); row.Children.Add(retry);
            }
            row.Children.Add(Ui.Text($"{name} · {(entry.Owner == "recording" ? "Recording Mode" : "manual")}{(entry.Deadline is DateTimeOffset end ? " · ends " + end.ToLocalTime().ToString("t") : "")}{(entry.Error != null ? " · needs attention" : "")}", 13, entry.Error == null));
            content.Children.Add(row);
            if (entry.Error != null) Text(entry.Error);
        }
        content.Children.Add(Ui.Button("Restore Everything", () => { string? error = app.Coordinator.RestoreAll(); app.Report(error, "Everything restored."); MessageBox.Show(this, error ?? "Everything restored.", "Poise"); ShowPage(page); }));
        content.Children.Add(Ui.Button("Start Learning Again", () => { app.Preferences.Uses.Clear(); app.SavePreferences(); app.Flyout.ShowHome(); }));
    }
    void Recording()
    {
        Text("What Recording Mode does", false);
        Text("Changes are written down before they are applied, then restored in reverse. Existing settings and later changes you make are respected.");
        foreach (var d in Catalog.All)
        {
            var state = app.State(d.Id);
            var check = new CheckBox { Content = d.Name + (state.Ok ? "" : "  ·  unavailable"), IsChecked = app.Preferences.Recording.Contains(d.Id), ToolTip = state.Error?.Message };
            check.Click += (_, _) => { if (check.IsChecked == true) { if (!app.Preferences.Recording.Contains(d.Id)) app.Preferences.Recording.Add(d.Id); } else app.Preferences.Recording.Remove(d.Id); app.SavePreferences(); }; content.Children.Add(check);
        }
        Check("Count down 3 · 2 · 1", app.Preferences.Countdown, v => app.Preferences.Countdown = v);
        Text("Turn off after (minutes, 0 for no end)"); var duration = new TextBox { Text = app.Preferences.RecordingMinutes.ToString(), Width = 160, HorizontalAlignment = HorizontalAlignment.Left }; content.Children.Add(duration);
        content.Children.Add(Ui.Button("Set time limit", () => { if (int.TryParse(duration.Text, out int n) && n >= 0 && n <= Commands.MaxMinutes) { app.Preferences.RecordingMinutes = n; app.SavePreferences(); } else MessageBox.Show("Enter 0 through 10080 minutes."); }));
        var actions = new WrapPanel(); actions.Children.Add(Ui.Button("Start / Stop", app.ToggleRecording, true)); actions.Children.Add(Ui.Button("Fifteen more minutes", () => app.Coordinator.ExtendRecording(15))); content.Children.Add(actions);
        Text("Automatic start when other apps capture the screen is unavailable. A running call or recorder is not reliable evidence of active sharing. Use Alt-click, the global shortcut or the dropdown.");
        Text("Recording resolution (primary monitor)", false);
        var resolution = Ui.Choice(ResolutionAdapter.Modes(), app.Preferences.RecordingResolution, value => { if (app.Coordinator.Journal.Recording || app.Coordinator.Owns("recordingResolution")) { MessageBox.Show("Stop Recording Mode and restore its display change before choosing a different resolution."); ShowPage(page); return; } app.Preferences.RecordingResolution = value; app.SavePreferences(); });
        resolution.IsEnabled = !app.Coordinator.Journal.Recording && !app.Coordinator.Owns("recordingResolution"); content.Children.Add(resolution);
        Text("Only modes offered by the primary display are listed. The previous mode is restored when Recording Mode stops. Use As it is to leave your display unchanged.");
        Text("Apps to keep (process names, one per line). The foreground app and Poise are always kept.", false);
        var kept = new TextBox { Text = string.Join(Environment.NewLine, app.Preferences.KeptApps), AcceptsReturn = true, Height = 110 }; content.Children.Add(kept);
        content.Children.Add(Ui.Button("Save kept apps", () => { app.Preferences.KeptApps = kept.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); app.SavePreferences(); }));
    }
    void Switches()
    {
        Text("Choose what appears in the dropdown. Move switches with the arrows or drag one row onto another.");
        string? dragging = null;
        foreach (string id in app.Preferences.Order.Concat(Catalog.All.Select(d => d.Id)).Distinct().ToArray())
        {
            if (!Catalog.All.Any(d => d.Id == id)) continue;
            var d = Catalog.Get(id); var row = new DockPanel { AllowDrop = true, Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(Ui.Icon(d, 28)); var label = Ui.Text(d.Name); label.Width = 145; label.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(label);
            row.Children.Add(Ui.Choice(["Shown", "Under Show all", "Hidden"], app.Preferences.Shelves.GetValueOrDefault(id, "Shown"), v => { app.Preferences.Shelves[id] = v; app.SavePreferences(); app.Flyout.ShowHome(); }));
            row.Children.Add(Ui.Button("↑", () => Move(id, -1))); row.Children.Add(Ui.Button("↓", () => Move(id, 1)));
            label.PreviewMouseMove += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) { dragging = id; DragDrop.DoDragDrop(label, id, DragDropEffects.Move); } };
            row.Drop += (_, e) => { string? from = e.Data.GetData(typeof(string)) as string; if (from == null || from == id || !app.Preferences.Order.Contains(from)) return; app.Preferences.Order.Remove(from); int target = app.Preferences.Order.IndexOf(id); app.Preferences.Order.Insert(Math.Max(0, target), from); app.SavePreferences(); ShowPage(page); app.Flyout.ShowHome(); };
            content.Children.Add(row);
        }
    }
    void Move(string id, int delta)
    {
        int index = app.Preferences.Order.IndexOf(id), other = index + delta; if (index < 0 || other < 0 || other >= app.Preferences.Order.Count) return;
        (app.Preferences.Order[index], app.Preferences.Order[other]) = (app.Preferences.Order[other], app.Preferences.Order[index]); app.SavePreferences(); ShowPage(page); app.Flyout.ShowHome();
    }
    void Shortcuts()
    {
        Text("Global shortcuts work while Poise is running. Press a letter, digit or function key together with Ctrl, Alt or Win, such as Ctrl+Alt+R. A shortcut another app already uses is reported when you save and when Poise starts.");
        var edits = new Dictionary<string, TextBox>();
        foreach (var item in new[] { ("recording", "Recording Mode"), ("panel", "Open dropdown") }.Concat(Catalog.All.Select(d => (d.Id, d.Name))))
        {
            var row = new DockPanel(); var label = Ui.Text(item.Item2); label.Width = 200; label.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(label);
            var box = new TextBox { Text = app.Preferences.Hotkeys.GetValueOrDefault(item.Item1, ""), Width = 220 }; edits[item.Item1] = box;
            box.GotKeyboardFocus += (_, _) => app.SuspendHotkeys();
            box.LostKeyboardFocus += (_, _) => app.RegisterHotkeys();
            box.PreviewKeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Back || key == Key.Delete) { box.Text = ""; e.Handled = true; return; }
                if (key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24)
                { var mod = Keyboard.Modifiers; string prefix = (mod.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mod.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (mod.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (mod.HasFlag(ModifierKeys.Windows) ? "Win+" : ""); box.Text = prefix + (key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString()); e.Handled = true; }
            }; row.Children.Add(box); content.Children.Add(row);
        }
        content.Children.Add(Ui.Button("Save shortcuts", () =>
        {
            foreach (var pair in edits) if (!string.IsNullOrWhiteSpace(pair.Value.Text) && Commands.HotkeyProblem(pair.Value.Text) is string problem) { MessageBox.Show(this, $"{Commands.HotkeyAction(pair.Key)}: {pair.Value.Text} cannot be used. {problem}", "Poise shortcuts"); return; }
            app.Preferences.Hotkeys = edits.ToDictionary(p => p.Key, p => p.Value.Text); app.SavePreferences(); var errors = app.RegisterHotkeys(); MessageBox.Show(errors.Count == 0 ? "Shortcuts saved." : string.Join("\n", errors), "Poise shortcuts");
        }, true));
        Text("Automation commands", false); Text("Poise.exe --command on keepAwake --minutes 60 --output result.json\nCommands: list, status, on, off, toggle, recording-start, recording-stop, restore, forget, quit. The result is printed as JSON; the exit code is 0 on success and 2 when the command reported an error.\nLinks such as poise://on/keepAwake?minutes=60 also work. For your safety, links cannot unmute the microphone, lock the keyboard, forget changes or quit.");
    }
    void TaskbarAndTray()
    {
        Text("The Windows notification area", false);
        content.Children.Add(Ui.Card(Ui.Text("Choose which icons appear on the taskbar in Windows Settings. Turn on Hide Taskbar to keep the taskbar tucked away until you move to its edge.", 15)));
        Text("Your notification-area preferences are managed by Windows. Individual tray icons cannot be hidden from this app.");
        content.Children.Add(Ui.Button("Open taskbar settings", () => Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true })));
        content.Children.Add(Ui.Button("Hide Taskbar options", () => { app.Flyout.ShowDetail("taskbar"); app.Flyout.ShowAtTray(); }));
    }
    void About()
    {
        Text("Poise " + ProductInfo.Version, false);
        Text("Desktop tools for a quieter workspace and cleaner recordings.");
        Text("Windows 11 · 64-bit. Everything needed to run is included.");
        Text("Privacy", false);
        Text("Your settings and restoration history are stored locally on this PC. No account required. No analytics or background network requests.");
        content.Children.Add(Ui.Button("Copy diagnostic report", () =>
        {
            string report = JsonSerializer.Serialize(new { application = "Poise " + ProductInfo.Version, os = Environment.OSVersion.VersionString, recording = app.Coordinator.Journal.Recording, pending = app.Coordinator.Journal.Entries.Select(e => new { e.Switch, e.Phase, e.Error }), capabilities = Catalog.All.Select(d => new { d.Id, available = app.State(d.Id).Ok }) }, FileStore.Json); Clipboard.SetText(report); MessageBox.Show("Diagnostic report copied. It lists switch availability and pending changes, including any error messages, which can mention device or file names. Review it before sharing.");
        }));
        content.Children.Add(Ui.Button("Open data folder", () => Process.Start(new ProcessStartInfo(app.Store.Root) { UseShellExecute = true })));
        Text("Problems are recorded in the logs folder inside the data folder. The log never leaves this PC.");
    }
}
