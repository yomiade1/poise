using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Poise.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Poise;
public sealed class DesktopApp : Application
{
    public FileStore Store { get; private set; } = null!;
    public Preferences Preferences { get; private set; } = null!;
    public Coordinator Coordinator { get; private set; } = null!;
    public string Notice { get; set; } = "";
    public MainPanel Panel { get; private set; } = null!;
    public SettingsWindow? Settings { get; private set; }
    public nint LastForeground { get; private set; }
    Forms.NotifyIcon? tray;
    readonly List<IDisposable> resources = [];
    readonly CancellationTokenSource stopping = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    Mutex? mutex;
    string pipeName = "";
    HwndSource? hotkeyWindow;
    readonly Dictionary<int, string> hotkeys = [];
    bool quitting;
    bool counting;
    CancellationTokenSource? countdown;
    public event Action? Updated;
    [STAThread]
    public static int Main(string[] args)
    {
        try { return new DesktopApp().Start(args); }
        catch (Exception ex) { MessageBox.Show(ex.Message + "\nExisting settings and restoration records have been preserved.", "Poise", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
    }
    int Start(string[] args)
    {
        string data = Arg(args, "--data-dir") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poise");
        if (Arg(args, "--data-dir") == null)
        {
            string previous = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeversWindows");
            if (Directory.Exists(previous))
            {
                var running = Process.GetProcessesByName("Levers.Windows");
                bool active = running.Length > 0; foreach (var process in running) process.Dispose();
                if (active) throw new InvalidOperationException("Quit the previous installation from its tray menu before opening Poise. This lets it restore any active changes first.");
                var imported = DataMigration.ImportIfMissing(previous, data);
                if (!imported.Ok) throw new IOException(imported.Error!.Message);
            }
        }
        Store = new(data);
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Store.Root.ToUpperInvariant())))[..20];
        pipeName = "Poise-" + identity;
        mutex = new Mutex(true, "Local\\" + pipeName, out bool created);
        if (!created)
        {
            if (args.Contains("--background")) return 0;
            Forward(args); return 0;
        }
        if ((args.Contains("--command") || args.Contains("--uri")) && !args.Contains("--once"))
        {
            mutex.ReleaseMutex(); mutex.Dispose(); mutex = null;
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--background"); start.ArgumentList.Add("--data-dir"); start.ArgumentList.Add(Store.Root);
            Process.Start(start)?.Dispose(); Forward(args); return 0;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Poise;component/Presentation/Theme.xaml", UriKind.Relative) });
        Preferences = Store.Load("preferences.json", () => new Preferences());
        ApplyTheme();
        LastForeground = Native.GetForegroundWindow();
        var keyboard = new KeyboardLockAdapter(Dispatcher);
        var power = new PowerAdapter(); var backdrop = new OverlayAdapter("backdrop", Preferences, () => LastForeground); var spotlight = new OverlayAdapter("spotlight", Preferences, () => LastForeground);
        resources.AddRange([keyboard, power, backdrop, spotlight]);
        ISwitchAdapter[] adapters = [new DesktopIconsAdapter(), backdrop, new OtherAppsAdapter(() => LastForeground, Preferences), new TaskbarAdapter(), new ThemeAdapter(), power, new MicrophoneAdapter(), new AlertsAdapter(), keyboard, spotlight, new ResolutionAdapter(Preferences),
            new Unavailable("menuBar", "Manage notification-area icons in Windows Taskbar Settings. Individual tray icons cannot be hidden from this control."),
            new Unavailable("nightShift", "Use Windows Night light in Display Settings. This build cannot safely control it across Windows versions."),
            new Unavailable("trueTone", "Adaptive color controls depend on your display hardware. Open Display Settings or your display manufacturer's app to see available options."),
            new Unavailable("doNotDisturb", "Use Windows notification settings to turn Do Not Disturb on. Automated control is unavailable in this build."),
            new Unavailable("airPods", "Connect headphones in Windows Bluetooth Settings. Battery information depends on the device and its driver."),
            new Unavailable("screenSaver", "Screen Saver is a one-time action. Choose Start screen saver in its options.")];
        Coordinator = new(Store, Preferences, adapters);
        bool interrupted = Coordinator.Journal.Recording || Coordinator.Journal.Entries.Count > 0;
        if (interrupted) Notice = Coordinator.RestoreAll() is string err ? "Recovery needs attention: " + err : "The interrupted session was restored.";
        keyboard.Unlocked += () => { string? err = Coordinator.Set("keyboardLock", false); if (err != null) Notice = err; Updated?.Invoke(); };
        Coordinator.Changed += () => { Updated?.Invoke(); UpdateTray(); };
        Panel = new MainPanel(this);
        MainWindow = Panel;
        CreateTray(); RegisterHotkeys();
        timer.Tick += (_, _) =>
        {
            var w = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(w, out uint pid);
            if (w != 0 && pid != Environment.ProcessId && Native.Class(w) is not "Shell_TrayWnd" and not "Shell_SecondaryTrayWnd") LastForeground = w;
            string? err = Coordinator.Tick(DateTimeOffset.UtcNow); if (err != null) Notice = err;
            UpdateTray(); Updated?.Invoke();
        };
        timer.Start();
        _ = Serve();
        if (Arg(args, "--ready-file") is string readyFile) File.WriteAllText(readyFile, Environment.ProcessId.ToString());
        DispatcherUnhandledException += (_, e) => { Notice = e.Exception.Message; e.Handled = true; Updated?.Invoke(); };
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
        SystemEvents.UserPreferenceChanged += UserPreferenceChanged;
        if (args.Contains("--smoke"))
        {
            Dispatcher.BeginInvoke(async () =>
            {
                Panel.ShowAtTray(); await Task.Delay(700);
                string output = Arg(args, "--smoke")!; Directory.CreateDirectory(output);
                Panel.Capture(Path.Combine(output, "main.png"));
                Panel.ShowDetail("backdrop"); await Task.Delay(200); Panel.Capture(Path.Combine(output, "backdrop.png"));
                OpenSettings("Recording Mode"); await Task.Delay(200); Settings!.Capture(Path.Combine(output, "settings.png"));
                foreach (var page in new[] { ("Welcome", "welcome.png"), ("About", "about.png"), ("Taskbar & Tray", "taskbar-tray.png") })
                {
                    Settings.ShowPage(page.Item1); await Task.Delay(200); Settings.Capture(Path.Combine(output, page.Item2));
                }
                Store.Save("smoke-result.json", new { ok = true, switches = Catalog.All.Length }); Quit();
            });
        }
        else if (args.Contains("--command") || args.Contains("--uri")) Dispatcher.BeginInvoke(() => { Output(args, Execute(args)); if (args.Contains("--once")) Quit(); });
        else if (!args.Contains("--background")) Dispatcher.BeginInvoke(() => { Panel.ShowAtTray(); if (!Preferences.WelcomeDone) OpenSettings("Welcome"); });
        Run(); return 0;
    }
    void Forward(string[] args)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        pipe.Connect(15000); WriteFrame(pipe, args.Length == 0 ? ["--command", "show"] : args);
        var response = ReadFrame(pipe); Output(args, response);
    }
    void DisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { RefreshOverlays(); Notice = "Display configuration changed. Screen overlays were refreshed."; Updated?.Invoke(); });
    void UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() => { if (Preferences.Theme == "System") ApplyTheme(); });
    public static string? Arg(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public void ApplyTheme()
    {
        bool light = Preferences.Theme == "Light";
        if (Preferences.Theme == "System") { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); light = k?.GetValue("AppsUseLightTheme") is not int v || v != 0; }
        foreach (var pair in light ? new[] { ("Background", "#F2F2F7"), ("Surface", "#FFFFFF"), ("Raised", "#E5E6ED"), ("Text", "#20212A"), ("Muted", "#626575"), ("Line", "#D5D7E0") } : new[] { ("Background", "#18191F"), ("Surface", "#23242C"), ("Raised", "#2D2E39"), ("Text", "#F3F2F7"), ("Muted", "#A2A3B3"), ("Line", "#343540") }) Resources[pair.Item1] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Item2));
    }
    public void SavePreferences() { Coordinator.SavePreferences(); ApplyTheme(); }
    public void RefreshOverlays() { foreach (var overlay in resources.OfType<OverlayAdapter>()) overlay.Refresh(); }
    public void Toggle(string id)
    {
        var read = Coordinator.Read(id);
        if (!read.Ok) { Panel.ShowDetail(id); return; }
        Notice = Coordinator.Set(id, !read.Value!.On, minutes: Preferences.Minutes.GetValueOrDefault(id)) ?? "";
        Updated?.Invoke();
    }
    public async void ToggleRecording()
    {
        if (counting) { countdown?.Cancel(); return; }
        if (Coordinator.Journal.Recording) { Notice = Coordinator.StopRecording() ?? ""; Updated?.Invoke(); return; }
        counting = true; countdown = new();
        try
        {
            if (Preferences.Countdown) for (int i = 3; i > 0; i--) { Notice = $"Get ready… {i}   ·   Click Start again to cancel"; Updated?.Invoke(); await Task.Delay(1000, countdown.Token); }
            Notice = Coordinator.StartRecording() ?? "";
        }
        catch (OperationCanceledException) { Notice = "Recording Mode cancelled. Nothing was changed."; }
        catch (Exception ex) { Notice = ex.Message; }
        finally { counting = false; countdown.Dispose(); countdown = null; Updated?.Invoke(); }
    }
    public void OpenSettings(string page = "General")
    {
        if (Settings == null) { Settings = new SettingsWindow(this); Settings.Closed += (_, _) => Settings = null; }
        Settings.ShowPage(page); Settings.Show(); Settings.Activate();
    }
    void CreateTray()
    {
        using var exeIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        tray = new Forms.NotifyIcon { Icon = exeIcon is null ? System.Drawing.SystemIcons.Application : (System.Drawing.Icon)exeIcon.Clone(), Visible = true, Text = "Poise" };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Poise", null, (_, _) => Panel.ShowAtTray());
        menu.Items.Add("Recording Mode", null, (_, _) => ToggleRecording());
        menu.Items.Add("Restore Everything", null, (_, _) => { Notice = Coordinator.RestoreAll() ?? "Everything restored."; Updated?.Invoke(); });
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Quit", null, (_, _) => Quit()); tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button != Forms.MouseButtons.Left) return; if ((Forms.Control.ModifierKeys & Forms.Keys.Alt) != 0) ToggleRecording(); else if (Panel.IsVisible) Panel.Hide(); else Panel.ShowAtTray(); };
    }
    void UpdateTray()
    {
        if (tray == null) return;
        string text = Coordinator.Journal.Recording ? "● Recording Mode" : "Poise";
        if (Coordinator.Journal.RecordingEnd is DateTimeOffset end) text += $" · {Math.Max(0, (end - DateTimeOffset.UtcNow).TotalMinutes):0} min left";
        else if (Coordinator.Journal.Entries.Count > 0) text += $" · {Coordinator.Journal.Entries.Count} changes";
        tray.Text = text.Length > 63 ? text[..63] : text;
    }
    public List<string> RegisterHotkeys()
    {
        if (hotkeyWindow == null) { hotkeyWindow = new HwndSource(new HwndSourceParameters("Poise hotkeys") { ParentWindow = (nint)(-3) }); hotkeyWindow.AddHook(HotkeyMessage); }
        foreach (int id in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, id); hotkeys.Clear();
        var errors = new List<string>(); int next = 1;
        foreach (var pair in Preferences.Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(pair.Value)) continue;
            if (!TryHotkey(pair.Value, out uint modifiers, out uint key)) { errors.Add($"{pair.Key}: use Ctrl+Alt+R or another letter/digit combination."); continue; }
            if (!Native.RegisterHotKey(hotkeyWindow.Handle, next, modifiers | 0x4000, key)) errors.Add($"{pair.Value} is already in use.");
            else hotkeys[next] = pair.Key;
            next++;
        }
        return errors;
    }
    public void SuspendHotkeys()
    {
        if (hotkeyWindow != null) foreach (int id in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, id);
        hotkeys.Clear();
    }
    public static bool TryHotkey(string text, out uint modifiers, out uint key)
    {
        modifiers = 0; key = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            switch (part.ToUpperInvariant()) { case "CTRL": modifiers |= 2; break; case "ALT": modifiers |= 1; break; case "SHIFT": modifiers |= 4; break; case "WIN": modifiers |= 8; break; default: if (part.Length != 1 || !char.IsAsciiLetterOrDigit(part[0]) || key != 0) return false; key = char.ToUpperInvariant(part[0]); break; }
        }
        return modifiers != 0 && key != 0;
    }
    nint HotkeyMessage(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x312 && hotkeys.TryGetValue((int)w, out string? id)) { handled = true; if (id == "recording") ToggleRecording(); else if (id == "panel") Panel.ShowAtTray(); else Toggle(id); } return 0;
    }
    public string Execute(string[] args)
    {
        try
        {
            string? uriText = Arg(args, "--uri");
            if (uriText != null)
            {
                var uri = new Uri(uriText); if (uri.Scheme != "poise") throw new ArgumentException("Unknown URI scheme.");
                args = ["--command", uri.Host, Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'))];
            }
            string command = Arg(args, "--command") ?? "show"; int i = Array.IndexOf(args, "--command"); string? id = i + 2 < args.Length ? args[i + 2] : null;
            string? error = null;
            if (command is "on" or "off" or "toggle")
            {
                if (!Catalog.All.Any(d => d.Id == id)) throw new ArgumentException("Unknown switch identifier.");
                int minutes = 0; if (Arg(args, "--minutes") is string value && (!int.TryParse(value, out minutes) || minutes < 0 || minutes > 10080)) throw new ArgumentException("Minutes must be 0 through 10080.");
                var state = Coordinator.Read(id!); if (!state.Ok) error = state.Error!.Message;
                else error = Coordinator.Set(id!, command == "toggle" ? !state.Value!.On : command == "on", minutes: minutes);
            }
            else switch (command)
            {
                case "show": Panel.ShowAtTray(); break;
                case "settings": OpenSettings(); break;
                case "recording-start":
                    int? limit = null;
                    if (Arg(args, "--minutes") is string duration) { if (!int.TryParse(duration, out int n) || n < 0 || n > 10080) throw new ArgumentException("Minutes must be 0 through 10080."); limit = n; }
                    error = Coordinator.StartRecording(limit); break;
                case "recording-stop": error = Coordinator.StopRecording(); break;
                case "restore": error = Coordinator.RestoreAll(); break;
                case "status": case "list": case "recording-status": break;
                case "quit": Dispatcher.BeginInvoke(Quit); break;
                default: throw new ArgumentException("Commands: show, settings, list, status, on, off, toggle, recording-start, recording-stop, restore, quit.");
            }
            return JsonSerializer.Serialize(new { ok = error == null, error, recording = Coordinator.Journal.Recording, end = Coordinator.Journal.RecordingEnd, switches = Catalog.All.Select(d => new { d.Id, d.Name, state = Coordinator.Read(d.Id) }), pending = Coordinator.Journal.Entries.Count }, FileStore.Json);
        }
        catch (Exception ex) { return JsonSerializer.Serialize(new { ok = false, error = ex.Message }); }
    }
    async Task Serve()
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stopping.Token).ConfigureAwait(false);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token); deadline.CancelAfter(5000);
                byte[] header = new byte[4]; await pipe.ReadExactlyAsync(header, deadline.Token).ConfigureAwait(false); int size = BitConverter.ToInt32(header);
                if (size < 2 || size > 8192) continue;
                byte[] body = new byte[size]; await pipe.ReadExactlyAsync(body, deadline.Token).ConfigureAwait(false);
                var args = JsonSerializer.Deserialize<string[]>(body) ?? [];
                string response = await Dispatcher.InvokeAsync(() => Execute(args));
                byte[] bytes = Encoding.UTF8.GetBytes(response); await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length), deadline.Token); await pipe.WriteAsync(bytes, deadline.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or JsonException) { }
        }
    }
    static void WriteFrame(Stream stream, string[] args) { byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(args); if (bytes.Length > 8192) throw new ArgumentException("Command too long."); stream.Write(BitConverter.GetBytes(bytes.Length)); stream.Write(bytes); }
    static string ReadFrame(Stream stream) { byte[] header = new byte[4]; stream.ReadExactly(header); int size = BitConverter.ToInt32(header); if (size < 0 || size > 1024 * 1024) throw new InvalidDataException("Invalid response."); byte[] bytes = new byte[size]; stream.ReadExactly(bytes); return Encoding.UTF8.GetString(bytes); }
    static void Output(string[] args, string response) { if (Arg(args, "--output") is string file) File.WriteAllText(Path.GetFullPath(file), response); }
    public void Quit()
    {
        if (quitting) return;
        try
        {
            string? error = Coordinator.RestoreAll();
            if (error != null && MessageBox.Show("Some changes could not be restored:\n\n" + error + "\n\nQuit and retry restoration next time?", "Restoration needs attention", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Cannot save restoration state"); return; }
        quitting = true; countdown?.Cancel(); stopping.Cancel(); timer.Stop(); SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.UserPreferenceChanged -= UserPreferenceChanged;
        if (hotkeyWindow != null) { foreach (int key in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, key); hotkeyWindow.Dispose(); }
        foreach (var r in resources) r.Dispose(); tray?.Dispose(); mutex?.ReleaseMutex(); mutex?.Dispose(); Shutdown();
    }
}
