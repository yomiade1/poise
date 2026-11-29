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
    // What the flyout shows on its notice line. Messages are posted with Say or Report; see NoticeBoard for lifetimes.
    readonly NoticeBoard notices = new();
    public string Notice => notices.Current(DateTimeOffset.UtcNow, Flyout?.IsVisible == true)?.Text ?? "";
    // For the smoke walk: the last message shown outside the flyout.
    internal string LastToast { get; private set; } = "";
    public void Say(NoticeKind kind, string? text)
    {
        if (notices.Post(kind, text, DateTimeOffset.UtcNow, Flyout?.IsVisible == true)) Toast(kind, text!);
        Updated?.Invoke();
    }
    // The outcome of an action: its error if it has one, otherwise the given confirmation (or nothing).
    public void Report(string? error, string success = "") => Say(error != null ? NoticeKind.Error : NoticeKind.Success, error ?? success);
    // The outcome of turning something on: its error, or what the switch had to leave out, or nothing.
    void ReportChange(string? error)
    {
        string? note = Coordinator.TakeNote();
        if (error != null || note == null) Report(error); else Say(NoticeKind.Warning, note);
    }
    public void DismissNotice() { notices.Dismiss(); Updated?.Invoke(); }
    // Until the on-screen feedback of a later release, problems raised while the flyout is closed use the tray
    // icon's notification. Clicking it opens the flyout, where the full text is.
    void Toast(NoticeKind kind, string text)
    {
        LastToast = text; Log.Write("shown from the tray: " + text);
        if (tray == null) return;
        string line = text.ReplaceLineEndings(" "); if (line.Length > 250) line = line[..249] + "…";
        tray.ShowBalloonTip(10000, kind == NoticeKind.Error ? "Poise needs your attention" : "Poise", line, kind == NoticeKind.Error ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Warning);
    }
    public FlyoutWindow Flyout { get; private set; } = null!;
    public SettingsWindow? Settings { get; private set; }
    public nint LastForeground { get; private set; }
    // The last window the user worked in that is not Poise or the taskbar. Kept current by a WinEvent hook, so
    // the backdrop follows focus at once; the one-second timer checks too, in case an event is missed.
    Native.WinEventProc? foregroundCallback; // Held here so the delegate outlives the hooks that call it.
    readonly List<nint> foregroundHooks = [];
    event Action? ForegroundChanged;
    void TrackForeground()
    {
        var w = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(w, out uint pid);
        if (w == 0 || w == LastForeground || pid == Environment.ProcessId || Native.Class(w) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return;
        LastForeground = w; ForegroundChanged?.Invoke();
    }
    void HookForeground()
    {
        // Called by Windows on this thread, outside the dispatcher's exception handling, so nothing may escape.
        foregroundCallback = (_, _, _, _, _, _, _) => { try { if (!closing) TrackForeground(); } catch (Exception ex) { Log.Write("foreground event: " + ex); } };
        // EVENT_SYSTEM_FOREGROUND, and EVENT_SYSTEM_MINIMIZEEND for a window restored straight into the foreground.
        foreach (uint e in new uint[] { 0x0003, 0x0017 }) { nint hook = Native.SetWinEventHook(e, e, 0, foregroundCallback, 0, 0, 0); if (hook != 0) foregroundHooks.Add(hook); else Log.Write($"foreground event {e:X} could not be hooked; the backdrop will follow focus once a second"); }
    }
    internal int ForegroundHooks => foregroundHooks.Count;
    Forms.NotifyIcon? tray;
    readonly List<IDisposable> resources = [];
    readonly CancellationTokenSource stopping = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    Mutex? mutex;
    string pipeName = "";
    HwndSource? hotkeyWindow;
    readonly Dictionary<int, string> hotkeys = [];
    bool quitting;
    // Set while Quit or sign-out restores everything. Commands and timers must not add changes behind it.
    bool closing;
    int exitCode;
    bool counting;
    CancellationTokenSource? countdown;
    // Set once an unexpected failure has started ending the app, so a second one cannot restart that work.
    bool failing;
    // The smoke walk must fail on any unhandled exception, and nobody is there to answer a dialog.
    bool smoke, unattended;
    public event Action? Updated;
    [STAThread]
    public static int Main(string[] args)
    {
        bool automation = args.Contains("--command");
        if (Commands.IsUriLaunch(args, out string? refused))
        {
            if (refused != null) return 1; // Never act on, or write anywhere because of, a malformed link launch.
            automation = false;
        }
        try { return new DesktopApp().Start(args); }
        catch (Exception ex)
        {
            Log.Write("startup failed: " + ex);
            string message = ex.Message + "\nExisting settings and restoration records have been preserved.";
            if (automation) { Output(args, JsonSerializer.Serialize(new { ok = false, error = message })); return 1; }
            MessageBox.Show(message, "Poise", MessageBoxButton.OK, MessageBoxImage.Error); return 1;
        }
    }
    int Start(string[] args)
    {
        string data = Arg(args, "--data-dir") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poise");
        if (Arg(args, "--data-dir") == null)
        {
            string previous = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeversWindows");
            // Only an import needs the previous app stopped. Once settings exist here, it may keep running.
            if (Directory.Exists(previous) && !Directory.Exists(data))
            {
                var running = Process.GetProcessesByName("Levers.Windows");
                bool active = running.Length > 0; foreach (var process in running) process.Dispose();
                if (active) throw new InvalidOperationException("Quit the previous installation from its tray menu before opening Poise. This lets it restore any active changes first.");
                var imported = DataMigration.ImportIfMissing(previous, data);
                if (!imported.Ok) throw new IOException(imported.Error!.Message);
            }
        }
        Store = new(data);
        Log.Open(Store.Root);
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Store.Root.ToUpperInvariant())))[..20];
        pipeName = "Poise-" + identity;
        mutex = new Mutex(true, "Local\\" + pipeName, out bool created);
        if (!created)
        {
            if (args.Contains("--background")) return 0;
            return Forward(args);
        }
        if ((args.Contains("--command") || args.Contains("--uri")) && !args.Contains("--once"))
        {
            mutex.ReleaseMutex(); mutex.Dispose(); mutex = null;
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--background"); start.ArgumentList.Add("--data-dir"); start.ArgumentList.Add(Store.Root);
            Process.Start(start)?.Dispose(); return Forward(args);
        }
        smoke = args.Contains("--smoke"); unattended = smoke || args.Contains("--once");
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Poise;component/Presentation/Theme.xaml", UriKind.Relative) });
        Preferences = Schema.LoadPreferences(Store, out string? recovered);
        var startup = new List<string>(); var startupKind = NoticeKind.Warning;
        if (recovered != null) startup.Add(recovered);
        ApplyTheme();
        LastForeground = Native.GetForegroundWindow();
        var keyboard = new KeyboardLockAdapter(Dispatcher);
        var power = new PowerAdapter(); var backdrop = new OverlayAdapter("backdrop", Preferences, () => LastForeground); var spotlight = new OverlayAdapter("spotlight", Preferences, () => LastForeground);
        resources.AddRange([keyboard, power, backdrop, spotlight]);
        ForegroundChanged += backdrop.Follow;
        ISwitchAdapter[] adapters = [new DesktopIconsAdapter(), backdrop, new OtherAppsAdapter(() => LastForeground, Preferences), new TaskbarAdapter(), new ThemeAdapter(), power, new MicrophoneAdapter(), new AlertsAdapter(), keyboard, spotlight, new ResolutionAdapter(() => Coordinator?.RunningScene?.Resolution ?? "As it is", () => Coordinator?.Pending("recordingResolution")?.After.Value),
            new Unavailable("trayIcons", "Manage notification-area icons in Windows Taskbar Settings. Individual tray icons cannot be hidden from this control."),
            new Unavailable("nightLight", "Use Windows Night light in Display Settings. This build cannot safely control it across Windows versions."),
            new Unavailable("adaptiveColor", "Adaptive color controls depend on your display hardware. Open Display Settings or your display manufacturer's app to see available options."),
            new Unavailable("doNotDisturb", "Use Windows notification settings to turn Do Not Disturb on. Automated control is unavailable in this build."),
            new Unavailable("headphones", "Connect headphones in Windows Bluetooth Settings. Battery information depends on the device and its driver."),
            new Unavailable("screenSaver", "Screen Saver is a one-time action, not a switch. Use Start screen saver in the flyout.")];
        states = new StateCache(adapters);
        try { Coordinator = new(Store, Preferences, adapters); }
        catch (JsonException ex)
        {
            // The journal is what lets Poise undo its changes, so it is never replaced or guessed at.
            throw new InvalidDataException($"The restoration journal could not be read ({ex.Message}). Nothing was changed. It is kept at {Path.Combine(Store.Root, "journal.json")}; the previous version is journal.json.bak in the same folder.", ex);
        }
        journalShape = Shape(); Coordinator.JournalChanged += NoteJournalChange;
        if (!unattended)
        {
            // R6. If Poise crashes or hangs, Windows starts it again and the startup recovery below undoes what
            // was left behind. Windows only does this for an app that had been running for a minute.
            string restart = "--background --data-dir \"" + Store.Root.TrimEnd('\\') + "\"";
            int registered = Native.RegisterApplicationRestart(restart, 4 | 8); if (registered != 0) Log.Write($"restart after a crash could not be registered: 0x{registered:X8}");
            // And if it never gets that far (power loss, a forced sign-out), start once at the next sign-in while
            // anything is waiting to be restored, even when "Open Poise at login" is off. Only for the normal data
            // folder: a copy run with --data-dir for testing must not leave a start-up entry behind.
            string normal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poise");
            if (string.Equals(Store.Root.TrimEnd('\\'), normal, StringComparison.OrdinalIgnoreCase))
            {
                var signIn = new SignInRecovery(command => RunOnce.Write("Poise recovery", command), SignInRecovery.Command(Environment.ProcessPath!));
                Coordinator.JournalChanged += () => signIn.Update(Coordinator.Journal);
                signIn.Update(Coordinator.Journal);
            }
        }
        bool interrupted = Coordinator.Journal.Recording || Coordinator.Journal.Entries.Count > 0;
        if (interrupted)
        {
            if (Coordinator.RestoreAll() is string err) { startup.Add("Recovery needs attention: " + err); startupKind = NoticeKind.Error; }
            else startup.Add("The interrupted session was restored.");
        }
        keyboard.Unlocked += () => { string? err = Coordinator.Set("keyboardLock", false); if (err != null) Say(NoticeKind.Error, err); else Updated?.Invoke(); };
        Coordinator.Changed += () => { Updated?.Invoke(); UpdateTray(); };
        Flyout = new FlyoutWindow(this);
        MainWindow = Flyout;
        CreateTray();
        // A shortcut that could not be registered would otherwise do nothing, silently.
        if (RegisterHotkeys() is { Count: > 0 } conflicts) startup.Add("Some shortcuts are not working. Change them in Settings, Shortcuts.\n" + string.Join("\n", conflicts));
        // Said once the tray icon exists, so that a start in the background can still show it.
        foreach (string line in startup) Log.Write("startup: " + line);
        if (startup.Count > 0) Say(startupKind, string.Join("\n", startup));
        timer.Tick += (_, _) =>
        {
            if (closing) return;
            TrackForeground();
            string? err = Coordinator.Tick(DateTimeOffset.UtcNow); if (err != null) Say(NoticeKind.Error, err);
            // Changes made outside Poise are picked up off this thread, and only while someone is looking.
            if (Flyout.IsVisible) RefreshStates();
            UpdateTray(); Updated?.Invoke();
        };
        timer.Start(); HookForeground();
        _ = Serve();
        if (Arg(args, "--ready-file") is string readyFile) File.WriteAllText(readyFile, Environment.ProcessId.ToString());
        DispatcherUnhandledException += (_, e) => { e.Handled = true; Unhandled(e.Exception); };
        // Taskbar, theme and mute changes outlive the process. Undo them before Windows signs the user out.
        // If the sign-out is then cancelled, Poise keeps running with everything already restored.
        SessionEnding += (_, _) => { closing = true; try { if (Coordinator.RestoreAll() is string error) Log.Write("sign-out restore: " + error); } catch (Exception ex) { Log.Write("sign-out restore failed: " + ex); } finally { closing = false; } };
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
        SystemEvents.UserPreferenceChanged += UserPreferenceChanged;
        SystemParameters.StaticPropertyChanged += HighContrastChanged;
        if (smoke)
        {
            Dispatcher.BeginInvoke(async () =>
            {
                try { await SmokeWalk(Arg(args, "--smoke")!); }
                catch (Exception ex) { Unhandled(ex); }
            });
        }
        else if (args.Contains("--command") || args.Contains("--uri")) Dispatcher.BeginInvoke(() => { string response = Execute(args); Output(args, response); if (args.Contains("--once")) { exitCode = ExitCode(response); Quit(); } });
        else if (!args.Contains("--background")) Dispatcher.BeginInvoke(() => { Flyout.ShowAtTray(); if (!Preferences.WelcomeDone) OpenSettings("Welcome"); });
        return Run();
    }
    // Walks every view the way a user reaches it, each more than once, and checks the fixes that only show in the
    // real UI. Any exception, here or anywhere else on the UI thread, ends the process with a non-zero exit code
    // and no smoke-result.json.
    async Task SmokeWalk(string output)
    {
        static void Expect(bool ok, string what) { if (!ok) throw new InvalidOperationException("Smoke check failed: " + what); }
        static Task Pause() => Task.Delay(60);
        Directory.CreateDirectory(output);
        Flyout.ShowAtTray(); await Task.Delay(700);
        string? misplaced = Flyout.PlacementProblem(); Expect(misplaced == null, misplaced ?? "");
        Flyout.Capture(Path.Combine(output, "main.png"));
        Flyout.ShowDetail("backdrop"); await Task.Delay(200); Flyout.Capture(Path.Combine(output, "backdrop.png"));
        // A picture Windows cannot decode is reported on the backdrop's options page; a good one is not.
        string look = Preferences.Look, picture = Preferences.Picture, broken = Path.Combine(output, "not-a-picture.png");
        File.WriteAllText(broken, "This file has a picture's name but is not a picture.");
        Preferences.Look = "Picture"; Preferences.Picture = broken; Flyout.ShowDetail("backdrop"); await Pause();
        Expect(Flyout.PictureProblem.Contains("could not open this picture"), "a picture that cannot be decoded is reported on the backdrop page");
        Preferences.Picture = Path.Combine(output, "missing.png"); Flyout.ShowDetail("backdrop"); await Pause();
        Expect(Flyout.PictureProblem.Contains("no longer there"), "a picture file that has gone is reported");
        Preferences.Picture = Path.Combine(output, "main.png"); Flyout.ShowDetail("backdrop"); await Pause();
        Expect(Flyout.PictureProblem == "", "a picture that decodes is not reported");
        Preferences.Look = "Mesh"; Preferences.Picture = broken; Flyout.ShowDetail("backdrop"); await Pause();
        Expect(Flyout.PictureProblem == "", "nothing is reported while the backdrop is not using a picture");
        Preferences.Look = look; Preferences.Picture = picture;
        // Back to the home view, then "More switches" and "Fewer switches".
        Flyout.ShowHome(); await Pause(); Expect(Flyout.RowCount > 0, "the home view has rows after coming back from a detail view");
        int listed = Catalog.All.Count(d => SwitchLook.Of(d.Id).Kind != SwitchKind.Managed);
        Expect(Flyout.RowCount == listed && listed == 11, "every switch and the screen saver action has a row; what Windows manages does not");
        SetShelf("keepAwake", "Under Show all"); SetShelf("spotlight", "Hidden"); await Pause();
        Expect(Flyout.RowCount == listed - 2 && Flyout.Row("keepAwake") == null && Flyout.Row("spotlight") == null && Flyout.HasButton("More switches"), "a switch kept under More and a hidden one are not listed");
        Flyout.ToggleAll(); await Task.Delay(200); Flyout.Capture(Path.Combine(output, "main-all.png")); Expect(Flyout.RowCount == listed - 1 && Flyout.Row("keepAwake") != null && Flyout.Row("spotlight") == null && Flyout.HasButton("Fewer switches"), "More switches lists the ones kept under it, and not the hidden one");
        Flyout.ToggleAll(); await Pause(); Expect(Flyout.RowCount == listed - 2, "Fewer switches puts them away again");
        SetShelf("keepAwake", "Shown"); SetShelf("spotlight", "Shown"); await Pause(); Expect(Flyout.RowCount == listed && !Flyout.HasButton("More switches"), "with nothing kept under More, the button is not offered");
        foreach (var d in Catalog.All) for (int pass = 0; pass < 2; pass++) { Flyout.ShowDetail(d.Id); await Pause(); Flyout.ShowHome(); await Pause(); }
        string layout = Preferences.Layout;
        foreach (string choice in new[] { "Tiles", "Compact", "List", layout })
            for (int pass = 0; pass < 2; pass++)
            {
                Preferences.Layout = choice; Flyout.ShowHome(); await Pause();
                // An unavailable switch says why in its row, and the reason is on a control the keyboard can reach.
                Flyout.ShowAtTray();
                await Pause(); int reasons = 0;
                foreach (var d in Catalog.All)
                {
                    var state = State(d.Id); var kind = SwitchLook.Of(d.Id).Kind;
                    if (kind == SwitchKind.Managed)
                    {
                        // What Windows manages itself is no longer a switch that can never be turned on. It is a
                        // shortcut into Windows Settings, and the reason is on that shortcut, where the keyboard reaches it.
                        Expect(state.Error?.Kind == FailureKind.Unavailable && Flyout.Row(d.Id) == null, $"{d.Id} is not listed as a switch ({choice})");
                        Expect(Flyout.Shortcut(d.Id) is { Reachable: true } managed && managed.Help == state.Error!.Message && managed.Tip == state.Error.Message, $"{d.Id}'s reason is on its shortcut, reachable by keyboard ({choice})");
                        reasons++; continue;
                    }
                    if (Flyout.Row(d.Id) is not { } row) { Expect(false, $"{d.Id} has a row ({choice})"); continue; }
                    if (kind == SwitchKind.Action) { Expect(!row.ToggleEnabled && row.OptionsReachable && Flyout.HasButton("Start screen saver"), $"{d.Id} is an action with a Start button, not a toggle ({choice})"); continue; }
                    if (state.Ok) { Expect(row.ToggleEnabled && row.OptionsReachable && row.OptionsHelp == "", $"{d.Id} can be toggled ({choice})"); continue; }
                    // A switch that cannot be used right now says why in its row, and the reason is on a control the keyboard can reach.
                    Expect(row.Caption == state.Error!.Message, $"{d.Id} shows why it is unavailable ({choice})");
                    Expect(!row.ToggleEnabled && row.OptionsReachable && row.OptionsHelp == state.Error.Message, $"{d.Id}'s reason is reachable by keyboard ({choice})");
                    reasons++;
                }
                Expect(reasons >= 5, "the reasons of at least the five Windows-managed items were checked");
            }
        // The toggle in a row, pressed through UI Automation as a screen reader would: the switch really turns on,
        // and the row, the header and Restore say so.
        Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.Status == "All clear" && Flyout.RestoreLabel == "Restore" && Flyout.Row("keepAwake") is { Caption: "Stops the display and PC from sleeping" }, "with nothing on, the flyout says All clear and the row says what the switch does");
        Expect(Flyout.PressToggle("keepAwake") && Coordinator.Read("keepAwake").Value?.On == true, "pressing a row's toggle turns the switch on"); await Pause();
        Expect(Flyout.Row("keepAwake") is { Caption: "On · off in 2 h" } && Flyout.Status == "1 active" && Flyout.RestoreLabel == "Restore 1", $"a switch that is on shows its state and end (caption '{Flyout.Row("keepAwake")?.Caption}', status '{Flyout.Status}')");
        Expect(Flyout.PressToggle("keepAwake") && Coordinator.Read("keepAwake").Value?.On == false, "pressing it again turns the switch off"); await Pause();
        Expect(Flyout.Row("keepAwake") is { Caption: "Stops the display and PC from sleeping" } && Flyout.Status == "All clear", "and the row and header go back");
        // Recording Mode from its card: the card, and the caption of a switch it turned on.
        Expect(Flyout.RecordCard is { Title: "Recording Mode", Button: "Start" } idle && idle.Summary.StartsWith("Turns on hide desktop icons, backdrop, keep awake and mute alert sounds."), "the Recording Mode card says what it turns on: " + Flyout.RecordCard.Summary);
        string? recordingError = Coordinator.StartRecording(); Coordinator.TakeNote(); Flyout.Refresh(); await Pause();
        Expect(Flyout.RecordCard is { Title: "Recording Mode is on", Button: "Stop" } && Flyout.Row("keepAwake") is { Caption: "On · Record scene" }, $"Recording Mode shows as on, and on the switches it turned on (start said: {recordingError ?? "nothing"})");
        Flyout.CaptureAll(Path.Combine(output, "recording.png"));
        Expect(Coordinator.StopRecording() == null && Coordinator.Journal.Entries.Count == 0, "stopping Recording Mode restores what it turned on"); Flyout.Refresh(); DismissNotice();
        Expect(Flyout.RecordCard is { Title: "Recording Mode", Button: "Start" } && Flyout.Status == "All clear", "and the card goes back");
        // A pending change this version does not know: listed with Forget, never opened as a switch, forgettable by any spelling.
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied", Error = "This version of Poise cannot restore this change." });
        OpenSettings("General"); await Task.Delay(200);
        string? outside = Settings!.PlacementProblem(); Expect(outside == null, outside ?? "");
        Expect(Settings!.HasButton("Forget retiredSwitch") && Settings.HasButton("Try again retiredSwitch"), "Settings offers Try again and Forget for an unknown pending change");
        Flyout.ShowDetail("retiredSwitch"); await Pause();
        // The same change is at the top of the flyout, with Retry and Forget, whatever its name is.
        Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.HasButton("Retry retiredSwitch") && Flyout.HasButton("Forget retiredSwitch") && Flyout.Status == "1 active", "the flyout offers Retry and Forget for a change that needs restoring");
        Flyout.CaptureAll(Path.Combine(output, "attention.png"));
        using (var forgot = JsonDocument.Parse(Execute(["--command", "forget", "RETIREDSWITCH"])))
            Expect(forgot.RootElement.GetProperty("ok").GetBoolean() && Coordinator.Journal.Entries.Count == 0, "the forget command clears an unknown pending change");
        Expect(!JsonDocument.Parse(Execute(["--uri", "poise://forget/retiredSwitch"])).RootElement.GetProperty("ok").GetBoolean(), "links still cannot forget");
        // A link must not unlock the keyboard by any route. Uses the real keyboard lock for a moment.
        string linkGuard;
        if (Coordinator.Set("keyboardLock", true) is string lockError) { linkGuard = "not exercised: " + lockError; Coordinator.RestoreAll(); }
        else
        {
            // The window shown while the keyboard is locked is on the theme like everything else.
            await Pause();
            var lockWindow = Windows.OfType<KeyboardLockWindow>().Single(); Inspect.Capture(lockWindow, Path.Combine(output, "keyboard-lock.png"));
            var lockProblems = Inspect.Unthemed(lockWindow).Concat(Inspect.HardCoded(lockWindow)).Concat(Inspect.SmallText(lockWindow)).Concat(Inspect.Keyboard(lockWindow)).Concat(Inspect.Unnamed(lockWindow, out int lockControls)).ToList();
            Expect(lockProblems.Count == 0 && lockControls == 1, "the keyboard-lock window: " + string.Join("; ", lockProblems));
            foreach (string link in new[] { "poise://restore", "poise://recording-stop", "poise://off/keyboardLock", "poise://toggle/keyboardLock" })
            {
                // As if Recording Mode had locked it, so recording-stop is asked to undo it.
                if (link == "poise://recording-stop") Coordinator.Pending("keyboardLock")!.Owner = "recording";
                using var reply = JsonDocument.Parse(Execute(["--uri", link]));
                Expect(Coordinator.Read("keyboardLock").Value?.On == true && Coordinator.Owns("keyboardLock"), link + " leaves the keyboard locked");
                Expect(!reply.RootElement.GetProperty("ok").GetBoolean(), link + " reports that it did not unlock");
            }
            Expect(Coordinator.Set("keyboardLock", false) == null && Coordinator.Read("keyboardLock").Value?.On == false, "the user's own off still unlocks");
            linkGuard = "exercised";
        }
        // The backdrop takes clicks itself; only the spotlight lets them through. Uses the real overlays for a moment.
        var overlays = resources.OfType<OverlayAdapter>().ToDictionary(o => o.Id);
        Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.HidesWhenDeactivated && Flyout.Modal(() => !Flyout.HidesWhenDeactivated) && Flyout.HidesWhenDeactivated, "the flyout stays open under a dialog it opened, and closes on a click away as before");
        Expect(ForegroundHooks == 2, "Windows reports foreground changes to Poise as they happen");
        Expect(Coordinator.Set("backdrop", true) == null && overlays["backdrop"].Shown && !overlays["backdrop"].ClickThrough, "a click on the backdrop does not reach the window underneath");
        Expect(Coordinator.Set("spotlight", true) == null && overlays["spotlight"].Shown && overlays["spotlight"].ClickThrough, "the spotlight still lets clicks through");
        Expect(Coordinator.RestoreAll() == null && !overlays["backdrop"].Shown && !overlays["spotlight"].Shown, "both overlays close on restore");
        DismissNotice();
        Expect(Coordinator.Journal.Entries.Count == 0, "the walk leaves nothing pending");
        // A problem raised while the flyout is closed is shown from the tray icon and is still there when the flyout opens.
        Flyout.Hide(); await Task.Delay(NoticeBoard.MinimumGap + TimeSpan.FromMilliseconds(500));
        const string problem = "Smoke walk: a problem raised while the flyout was closed.";
        Say(NoticeKind.Error, problem);
        Expect(LastToast == problem, "a problem raised while the flyout is closed is shown from the tray icon");
        Say(NoticeKind.Success, "Smoke walk: a confirmation nobody saw.");
        Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.NoticeText == "Smoke walk: a confirmation nobody saw.", "the flyout shows the newest message first");
        Say(NoticeKind.Error, "Smoke walk: a problem raised while the flyout was open.");
        Expect(LastToast == problem && Flyout.NoticeText == "Smoke walk: a problem raised while the flyout was open.", "a problem raised while the flyout is open appears in it and not from the tray");
        DismissNotice(); Expect(Flyout.NoticeText == "", "a notice can be dismissed");
        // Window chrome. First with the system backdrop allowed, to see what this Windows grants; then solid, for
        // the screenshots, which WPF renders and which cannot include what the Desktop Window Manager draws.
        Chrome.SolidOnly = false; Chrome.Refresh(Flyout); string chrome = Chrome.GetState(Flyout); Log.Write("flyout chrome: " + chrome); await Pause();
        Expect(!Flyout.AllowsTransparency && (Environment.OSVersion.Version.Build < 22000 || chrome.Contains("rounded corners")) && (chrome.Contains("system backdrop") || chrome.Contains("solid background")), "the flyout is an ordinary window with corners and backdrop from Windows: " + chrome);
        Chrome.SolidOnly = true; Chrome.Refresh(Flyout); Expect(Chrome.GetState(Flyout).Contains("solid background"), "the solid fallback can be chosen");
        // The open and close transitions run to their end and leave the flyout as it was.
        Flyout.Arrive(true); await Task.Delay(400); Expect(Flyout.IsVisible && Flyout.ContentOpacity == 1, "the opening transition ends fully shown");
        Flyout.Leave(true); await Task.Delay(400); Expect(!Flyout.IsVisible, "the closing transition ends hidden");
        Flyout.ShowAtTray(); await Pause(); Expect(Flyout.IsVisible && Flyout.ContentOpacity == 1 && Flyout.PlacementProblem() == null, "and it opens again, in place");
        string[] pages = ["General", "Shortcuts", "Switches", "Taskbar & Tray", "Recording Mode", "Links and automation", "About", "Welcome"];
        for (int pass = 0; pass < 2; pass++) foreach (string page in pages)
        {
            Settings!.ShowPage(page); await Pause();
            // The navigation shows where you are; the first-run page is not one of its entries.
            Expect(Settings.View.PageName == page && Settings.View.Page?.Name == (page == "Welcome" ? null : page), page + " is the selected page");
        }
        // Every setting is saved the moment it changes, and the window says so. Read back from the file, as the next start would.
        var view = Settings!.View; string layoutBefore = Preferences.Layout;
        view.Layout = "Compact"; Expect(Schema.LoadPreferences(Store, out _).Layout == "Compact" && view.Message.Contains("Compact") && !view.MessageIsProblem, "a changed setting is saved at once and confirmed in the window");
        view.Layout = layoutBefore;
        Settings.ShowPage("Recording Mode"); await Pause();
        view.LimitText = "soon"; Expect(view.LimitProblem.Length > 0 && Preferences.RecordingMinutes == 0, "a time limit that is not a number is explained and not saved");
        view.LimitText = "45"; Expect(view.LimitProblem == "" && Schema.LoadPreferences(Store, out _).RecordingMinutes == 45, "a valid time limit is saved as it is typed");
        view.LimitText = "0"; Expect(Preferences.RecordingMinutes == 0, "and set back");
        view.StartWithWindows = true; Expect(view.StartWithWindows && !view.MessageIsProblem, "Start with Windows can be turned on");
        view.StartWithWindows = false; Expect(!view.StartWithWindows, "and off again, leaving no entry behind");
        // Kept apps: added by name, shown as a chip with its own remove button, removed again.
        view.RefreshRunningApps(); int running = view.RunningApps.Count;
        view.TypedApp = "smokewalk.exe"; view.AddTyped.Execute(null); await Pause();
        Expect(Preferences.KeptApps.Contains("smokewalk") && Settings.HasButton("Remove smokewalk") && view.TypedApp == "", "an app typed by name is kept and listed with a remove button");
        view.KeptApps.Single(k => k.Name == "smokewalk").Remove.Execute(null); await Pause();
        Expect(!Preferences.KeptApps.Contains("smokewalk") && !Settings.HasButton("Remove smokewalk") && Schema.LoadPreferences(Store, out _).KeptApps.Count == Preferences.KeptApps.Count, "and removed again");
        // Shortcuts are entered by pressing them. Refusals say why and keep listening; a good one is saved and registered.
        Settings.ShowPage("Shortcuts"); await Pause();
        var shortcut = view.Hotkeys.Single(h => h.Id == "keepAwake"); int registered = hotkeys.Count;
        shortcut.Listen.Execute(null); Expect(view.ListeningTo == shortcut && shortcut.Listening && hotkeys.Count == 0, "choosing a shortcut starts listening and suspends Poise's own shortcuts");
        Expect(Settings.PressKey(System.Windows.Input.Key.LeftCtrl, System.Windows.Input.ModifierKeys.Control) && shortcut.Listening && shortcut.Problem == "", "a modifier on its own is waited through");
        Expect(Settings.PressKey(System.Windows.Input.Key.A, System.Windows.Input.ModifierKeys.Alt) && shortcut.Listening && shortcut.Problem.Contains("menus"), "Alt with a letter is refused, with the reason: " + shortcut.Problem);
        Expect(Settings.PressKey(System.Windows.Input.Key.A, System.Windows.Input.ModifierKeys.Shift) && shortcut.Listening && shortcut.Problem.Contains("typ"), "Shift with a letter is refused, with the reason");
        Expect(Settings.PressKey(System.Windows.Input.Key.Home, System.Windows.Input.ModifierKeys.Control) && shortcut.Listening && shortcut.Problem.Contains("F1 to F24"), "a key that cannot be a shortcut is refused, with the reason");
        Expect(Settings.PressKey(System.Windows.Input.Key.R, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt) && shortcut.Listening && shortcut.Problem.Contains("Recording Mode"), "a shortcut Poise already uses is refused");
        Expect(Settings.PressKey(System.Windows.Input.Key.F9, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift) && !shortcut.Listening && shortcut.Keys == "Ctrl+Shift+F9" && Schema.LoadPreferences(Store, out _).Hotkeys.GetValueOrDefault("keepAwake") == "Ctrl+Shift+F9", "a good shortcut is saved as soon as it is pressed");
        Expect(shortcut.HasProblem ? HotkeyProblems.ContainsKey("keepAwake") : hotkeys.Count == registered + 1 && hotkeys.ContainsValue("keepAwake"), "and is registered with Windows, or the row says why not: " + shortcut.Problem);
        shortcut.Listen.Execute(null); Expect(Settings.PressKey(System.Windows.Input.Key.Escape, System.Windows.Input.ModifierKeys.None) && !shortcut.Listening && shortcut.Keys == "Ctrl+Shift+F9" && Settings.IsVisible, "Esc cancels entering a shortcut without closing Settings");
        shortcut.Clear.Execute(null); Expect(shortcut.Keys == "" && Preferences.Hotkeys.GetValueOrDefault("keepAwake") == "" && hotkeys.Count == registered, "Clear removes it");
        // Order: the arrow buttons move a switch within its group and keyboard focus stays on the button.
        OpenSettings("Switches"); await Task.Delay(200);
        var screen = view.OrderGroups.First(g => g.Name == SwitchLook.Screen); var orderBefore = Preferences.Order.ToList(); var first = screen.Items[0]; var second = screen.Items[1];
        Expect(!first.CanUp && first.CanDown && Settings.HasButton(first.DownName) && Settings.FocusMove(first.Id, "down"), "the first switch of a group can only move down");
        first.Down.Execute(null); await Task.Delay(200);
        Expect(screen.Items[1] == first && screen.Items[0] == second && Preferences.Order.IndexOf(second.Id) < Preferences.Order.IndexOf(first.Id) && Schema.LoadPreferences(Store, out _).Order.SequenceEqual(Preferences.Order), "Move down swaps it with the next one and saves the order");
        Expect(Settings.FocusedMove(first.Id) == "down", $"keyboard focus stays on the button that moved it (it is on '{Settings.FocusedMove(first.Id)}')");
        Expect(Settings.FocusMove(first.Id, "up"), "its Move up button takes focus"); first.Up.Execute(null); await Task.Delay(200);
        Expect(screen.Items[0] == first && Settings.FocusedMove(first.Id) == "down", "moved back to the top, where Move up is no longer available, focus goes to Move down");
        Expect(Preferences.Order.Count == orderBefore.Count && orderBefore.All(Preferences.Order.Contains), "no switch is dropped from the saved order, including the ones Windows manages");
        // Dragging: the line that shows where a switch will land, and the drop itself. The pointer is not moved; these are the same calls the mouse handlers make.
        var last = screen.Items[^1];
        Expect(Settings.ShowDrop(first.Id, Settings.RowMiddle(last.Id) + 500) == screen.Items.Count && Settings.DropMark is { Shown: true, Width: > 100 } below && below.Top > Settings.RowMiddle(last.Id), "below the last row, the drop line is under it");
        Expect(Settings.ShowDrop(first.Id, Settings.RowMiddle(second.Id) + 1) == 2 && Settings.DropMark.Top > Settings.RowMiddle(second.Id) && Settings.DropMark.Top < Settings.RowMiddle(screen.Items[2].Id), "just past the middle of the second row, the line is between the second and third");
        Settings.CaptureAll(Path.Combine(output, "switches-drop-line.png"));
        Expect(Settings.DropInto(first.Id, 2) && screen.Items[1] == first && !Settings.DropInto(first.Id, 1) && !Settings.DropInto(first.Id, 2), "dropping there moves it one place; dropping it where it already is changes nothing");
        Settings.EndDrop(); Expect(!Settings.DropMark.Shown, "the line goes away");
        Preferences.Order = orderBefore; SavePreferences(); Settings.ShowPage("Switches"); Flyout.Rebuild(); await Pause();
        Expect(screen.Items[0] == first && screen.Items[1] == second, "the order is put back");
        // Narrow: at 480 units wide the navigation is above the page and nothing sticks out of the window.
        double wide = Settings.Width; var narrowProblems = new List<string>();
        Settings.Width = 480; await Task.Delay(200); Expect(Settings.Narrow && Settings.ActualWidth <= 481, "at 480 wide, Settings uses its narrow layout");
        foreach (string page in pages)
        {
            Settings.ShowPage(page); await Task.Delay(120);
            Settings.CaptureAll(Path.Combine(output, "narrow", "settings-" + page.ToLowerInvariant().Replace(" & ", "-").Replace(' ', '-') + ".png"));
            narrowProblems.AddRange(Inspect.Overflow(Settings.PageArea).Concat(Inspect.Overflow((FrameworkElement)Settings.Content)).Select(p => $"Settings, {page}, 480 wide: {p}"));
            narrowProblems.AddRange(Inspect.All(Settings, $"Settings, {page}, 480 wide", out _));
        }
        foreach (string line in narrowProblems.Distinct()) Log.Write("view check: " + line);
        Expect(narrowProblems.Count == 0, "Settings at 480 wide: " + string.Join("; ", narrowProblems.Distinct().Take(10)));
        Settings.Width = wide; await Task.Delay(200); Expect(!Settings.Narrow, "and goes back to the wide layout");
        OpenSettings("Recording Mode"); await Task.Delay(200); Settings!.Capture(Path.Combine(output, "settings.png"));
        foreach (var page in new[] { ("Welcome", "welcome.png"), ("About", "about.png"), ("Taskbar & Tray", "taskbar-tray.png"), ("General", "general.png") })
        {
            Settings.ShowPage(page.Item1); await Task.Delay(200); Settings.Capture(Path.Combine(output, page.Item2));
        }
        Flyout.ShowHome(); await Pause();
        // Themes. The three sets of colours define the same tokens and meet the contrast rules; the high-contrast
        // set is whatever Windows' system colours are on this machine. Then every view is shown in each theme.
        var themeProblems = new List<string>();
        foreach (string theme in Skin.Themes) themeProblems.AddRange(Contrast.Problems(theme, Skin.Colours(Skin.Load(theme))));
        Expect(themeProblems.Count == 0, "theme colours: " + string.Join("; ", themeProblems));
        int controls = 0;
        foreach (string theme in Skin.Themes)
        {
            ThemeOverride = theme; ApplyTheme(); Expect(Skin.Current == theme, theme + " theme is applied");
            // The flyout: each layout, a change that needs restoring, and every options page.
            foreach (string choice in new[] { "Tiles", "Compact", "List" })
            {
                Preferences.Layout = choice; Flyout.ShowHome(); Flyout.ShowAtTray(); await Task.Delay(150);
                Flyout.CaptureAll(Path.Combine(output, theme, $"flyout-{choice.ToLowerInvariant()}.png")); themeProblems.AddRange(Inspect.All(Flyout, $"flyout, {choice}, {theme}", out int n)); controls += n;
            }
            Preferences.Layout = layout;
            Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "microphone", Phase = "applied", Error = "The microphone Poise muted was unplugged, so it could not be unmuted. Reconnect it and retry, or forget this change." });
            Flyout.ShowHome(); Flyout.Refresh(); await Task.Delay(150);
            Flyout.CaptureAll(Path.Combine(output, theme, "flyout-attention.png")); themeProblems.AddRange(Inspect.All(Flyout, $"flyout with a change to restore, {theme}", out _));
            Flyout.ShowDetail("microphone"); await Task.Delay(150);
            Flyout.CaptureAll(Path.Combine(output, theme, "options-microphone-attention.png")); themeProblems.AddRange(Inspect.All(Flyout, $"microphone options with a change to restore, {theme}", out _));
            Expect(Coordinator.Forget("microphone") == null, "the staged change is forgotten");
            foreach (var d in Catalog.All)
            {
                Flyout.ShowDetail(d.Id); await Task.Delay(100);
                Flyout.CaptureAll(Path.Combine(output, theme, $"options-{d.Id}.png")); themeProblems.AddRange(Inspect.All(Flyout, $"{d.Id} options, {theme}", out int n)); controls += n;
            }
            Flyout.ShowHome();
            foreach (string page in pages)
            {
                OpenSettings(page); await Task.Delay(150);
                Settings!.CaptureAll(Path.Combine(output, theme, "settings-" + page.ToLowerInvariant().Replace(" & ", "-").Replace(' ', '-') + ".png")); themeProblems.AddRange(Inspect.All(Settings, $"Settings, {page}, {theme}", out int n)); controls += n;
            }
            // What opens in a popup is a visual tree of its own: a drop-down list, a row's menu, a tooltip.
            OpenSettings("Recording Mode"); await Pause();
            var combo = Settings!.ResolutionCombo; combo.IsDropDownOpen = true; await Task.Delay(150);
            if (combo.Template.FindName("PART_Popup", combo) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement list } && Inspect.Visuals(list).OfType<System.Windows.Controls.ComboBoxItem>().Any()) themeProblems.AddRange(Inspect.Popup(list, $"drop-down list, {theme}")); else themeProblems.Add($"drop-down list, {theme}: it did not open");
            combo.IsDropDownOpen = false;
            Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause();
            if (Flyout.ShelfMenu("keepAwake") is { } shelf)
            {
                shelf.Menu.PlacementTarget = shelf.Row; shelf.Menu.IsOpen = true; await Task.Delay(150);
                themeProblems.AddRange(Inspect.Popup(shelf.Menu, $"row menu, {theme}"));
                Expect(shelf.Menu.Items.Count == 3 && shelf.Menu.Items.OfType<System.Windows.Controls.MenuItem>().Count(i => i.IsChecked) == 1, "a row's menu offers the three places it can be listed, with the current one marked");
                shelf.Menu.IsOpen = false;
            }
            else themeProblems.Add($"row menu, {theme}: the row has no menu");
            var tip = new System.Windows.Controls.ToolTip { Content = "Why a switch cannot be used is shown like this, and wraps when it is long enough to need more than one line.", PlacementTarget = Flyout, IsOpen = true }; await Task.Delay(150);
            themeProblems.AddRange(Inspect.Popup(tip, $"tooltip, {theme}")); tip.IsOpen = false;
        }
        ThemeOverride = null; ApplyTheme();
        foreach (string line in themeProblems.Distinct()) Log.Write("view check: " + line);
        Expect(themeProblems.Count == 0, $"{themeProblems.Distinct().Count()} problems in the views (default styles, colours outside the theme, small text, keyboard reach, accessible names): " + string.Join("; ", themeProblems.Distinct().Take(12)));
        Expect(controls > 300, "the view checks looked at the controls: " + controls);
        // Windows accepts a restart-after-crash registration and a one-time sign-in entry from this process.
        // Both are removed again at once; the walk itself registers neither.
        Expect(Native.RegisterApplicationRestart("--background", 4 | 8) == 0 && Native.UnregisterApplicationRestart() == 0, "Windows accepts the restart-after-crash registration");
        string scratch = "Poise smoke walk " + Environment.ProcessId, once = SignInRecovery.Command(Environment.ProcessPath!);
        Expect(RunOnce.Write(scratch, once) && RunOnce.Read(scratch) == once && RunOnce.Write(scratch, null) && RunOnce.Read(scratch) == null, "the one-time sign-in entry can be written and removed");
        // The background pass has read every slow switch, and what it cached is what a live read says now.
        await RefreshStates(queue: true);
        foreach (string id in states.Ids) Expect(states.Get(id) is { } cached && cached == Coordinator.Read(id), $"the background pass cached the current state of {id}");
        Expect(states.Ids.Count() >= 6 && !states.Covers("keyboardLock") && !states.Covers("keepAwake"), "slow switches are cached and Poise-owned ones are read live");
        if (failing) return;
        Store.Save("smoke-result.json", new { ok = true, switches = Catalog.All.Length, linkGuard, cached = states.Ids.Count(), chrome, controls, runningApps = running }); Quit();
    }
    void Unhandled(Exception ex)
    {
        Log.Write("unhandled: " + ex);
        if (failing) return;
        if (!smoke && Failures.IsBenign(ex))
        {
            try { Say(NoticeKind.Error, ex.Message); } catch (Exception inner) { Log.Write("refresh after a failure: " + inner); }
            return;
        }
        // Anything else may have left Poise's own state wrong, and carrying on could hide a change that was
        // never recorded. Put the PC back, tell the user, and stop. Whatever cannot be restored now stays in
        // the journal and is retried at the next start.
        failing = true; closing = true; countdown?.Cancel();
        string? left;
        try { left = Coordinator.RestoreAll(); } catch (Exception inner) { left = inner.Message; Log.Write("restore after a failure: " + inner); }
        if (left != null) Log.Write("not restored after a failure: " + left);
        if (!unattended)
        {
            string outcome = left == null ? "Everything Poise changed has been restored." : "Some changes could not be restored. Poise will try again the next time it starts:\n" + left;
            try { MessageBox.Show($"Poise ran into a problem and has to close.\n\n{ex.Message}\n\n{outcome}\n\nDetails are in the logs folder inside Poise's data folder.", "Poise", MessageBoxButton.OK, MessageBoxImage.Error); }
            catch (Exception inner) { Log.Write("failure dialog: " + inner); }
        }
        exitCode = 3;
        try { Teardown(); } catch (Exception inner) { Log.Write("shutdown after a failure: " + inner); Environment.Exit(exitCode); }
    }
    int Forward(string[] args)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        pipe.Connect(15000); WriteFrame(pipe, args.Length == 0 ? ["--command", "show"] : args);
        var response = ReadFrame(pipe); Output(args, response); return ExitCode(response);
    }
    // 0: the command succeeded. 2: it ran and reported an error (see the JSON "error").
    static int ExitCode(string response) { try { using var doc = JsonDocument.Parse(response); return doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean() ? 0 : 2; } catch (JsonException) { return 2; } }
    void DisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { RefreshOverlays(); Say(NoticeKind.Info, "Display configuration changed. Screen overlays were refreshed."); });
    void UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() => ApplyTheme(true));
    public static string? Arg(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public void ApplyTheme(bool systemChanged = false)
    {
        bool systemLight; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) systemLight = k?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        // High contrast always wins over the user's choice. Its colours are Windows' own and can change while
        // the theme's name does not, so a change reported by Windows re-reads them.
        string theme = ThemeOverride ?? Skin.Choose(Preferences.Theme, SystemParameters.HighContrast, systemLight);
        if (theme != Skin.Current || (systemChanged && theme == "Contrast")) Skin.Apply(this, theme);
    }
    // For the smoke walk, which shows every view in each theme.
    internal string? ThemeOverride;
    void HighContrastChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(SystemParameters.HighContrast)) Dispatcher.BeginInvoke(() => ApplyTheme(true)); }
    public void SavePreferences() { Coordinator.SavePreferences(); ApplyTheme(); }
    public void RefreshOverlays() { foreach (var overlay in resources.OfType<OverlayAdapter>()) overlay.Refresh(); }
    // --- Switch states for display (R1) ---
    // The flyout, Settings and command replies show switch states from here. Slow switches come from a cache
    // that a background pass keeps current; see StateCache for who owns what. A switch Poise itself has just
    // changed is read live once, on this thread, so its row never shows the value from before the change.
    StateCache states = null!;
    readonly HashSet<string> changedByPoise = [];
    HashSet<(Guid Token, string Phase, string Switch)> journalShape = [];
    Task statePass = Task.CompletedTask;
    HashSet<(Guid, string, string)> Shape() => [.. Coordinator.Journal.Entries.Select(e => (e.Token, e.Phase, e.Switch))];
    void NoteJournalChange()
    {
        var now = Shape();
        foreach (var (_, _, id) in now.Except(journalShape).Concat(journalShape.Except(now)).ToArray()) changedByPoise.Add(id);
        journalShape = now;
    }
    public Result<Snapshot> State(string id)
    {
        if (!states.Covers(id)) return Coordinator.Read(id);
        if (changedByPoise.Remove(id) || states.Get(id) is null) states.Put(id, Coordinator.Read(id));
        return states.Get(id)!;
    }
    // Starts a background pass, or returns the one under way. With queue, the returned pass is one that starts
    // after this call, for callers that need to see the PC as it is now. Call on the UI thread.
    public Task RefreshStates(bool queue = false)
    {
        if (!statePass.IsCompleted && !queue) return statePass;
        return statePass = statePass.ContinueWith(_ =>
        {
            if (states.Refresh() && !stopping.IsCancellationRequested) Dispatcher.BeginInvoke(() => Updated?.Invoke());
        }, TaskScheduler.Default);
    }
    public void Toggle(string id)
    {
        if (closing) return;
        // The screen saver is something to start, not something that is on or off.
        if (SwitchLook.Of(id).Kind == SwitchKind.Action) { StartScreenSaver(); return; }
        var read = Coordinator.Read(id);
        // A switch that cannot be used says why on its options page; from a shortcut, that means opening the flyout there.
        if (!read.Ok) { Flyout.ShowDetail(id); if (!Flyout.IsVisible && !unattended) Flyout.ShowAtTray(); return; }
        bool on = !read.Value!.On;
        // An until time chosen while the switch was off applies to this one change, then is forgotten.
        DateTimeOffset? end = on && nextUntil.Remove(id, out var chosen) && chosen > DateTimeOffset.Now ? chosen : null;
        ReportChange(Coordinator.Set(id, on, minutes: Preferences.Minutes.GetValueOrDefault(id), until: end));
    }
    public void StartScreenSaver()
    {
        if (closing) return;
        // WM_SYSCOMMAND, SC_SCREENSAVE, to the window the user was working in.
        Flyout.Hide(); Native.SendMessageTimeout(Native.GetForegroundWindow(), 0x112, 0xF140, null, 2, 1500, out _);
    }
    // Opens a Windows Settings page, a folder or a document with whatever Windows uses for it.
    public void OpenLink(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    // Where a switch is listed in the flyout: "Shown", "Under Show all" (under More switches) or "Hidden".
    public void SetShelf(string id, string shelf)
    {
        if (Preferences.Shelves.GetValueOrDefault(id, "Shown") == shelf) return;
        Preferences.Shelves[id] = shelf; SavePreferences(); Flyout.Rebuild(); Updated?.Invoke();
    }
    // Something the views show has changed without the Coordinator having changed anything.
    public void Refresh() => Updated?.Invoke();
    internal bool Unattended => unattended;
    // The seconds left before Recording Mode starts, while it is counting down.
    public int? CountdownLeft { get; private set; }
    readonly Dictionary<string, DateTimeOffset> nextUntil = [];
    public void Until(string id, DateTime end)
    {
        if (Coordinator.Owns(id)) { nextUntil.Remove(id); Report(Coordinator.SetDeadlineUntil(id, end), "Until " + end.ToString("g")); }
        else { nextUntil[id] = end; Say(NoticeKind.Info, $"The next time you turn this on, it stays on until {end:g}."); }
    }
    public async void ToggleRecording()
    {
        if (closing) return;
        if (counting) { countdown?.Cancel(); return; }
        if (Coordinator.Journal.Recording) { Report(Coordinator.StopRecording()); return; }
        counting = true; countdown = new();
        try
        {
            if (Preferences.Countdown) for (int i = 3; i > 0; i--) { CountdownLeft = i; Say(NoticeKind.Info, $"Get ready… {i}   ·   Choose Cancel to stop"); await Task.Delay(1000, countdown.Token); }
            CountdownLeft = null;
            ReportChange(closing ? null : Coordinator.StartRecording());
        }
        catch (OperationCanceledException) { Say(NoticeKind.Info, "Recording Mode cancelled. Nothing was changed."); }
        catch (Exception ex) { Say(NoticeKind.Error, ex.Message); }
        finally { counting = false; CountdownLeft = null; countdown.Dispose(); countdown = null; Updated?.Invoke(); }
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
        menu.Items.Add("Open Poise", null, (_, _) => Flyout.ShowAtTray());
        menu.Items.Add("Recording Mode", null, (_, _) => ToggleRecording());
        menu.Items.Add("Restore Everything", null, (_, _) => Report(Coordinator.RestoreAll(), "Everything restored."));
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add("Quit", null, (_, _) => Quit()); tray.ContextMenuStrip = menu;
        tray.BalloonTipClicked += (_, _) => Flyout.ShowAtTray();
        tray.MouseClick += (_, e) => { if (e.Button != Forms.MouseButtons.Left) return; if ((Forms.Control.ModifierKeys & Forms.Keys.Alt) != 0) ToggleRecording(); else if (Flyout.IsVisible) Flyout.Dismiss(); else if (!Flyout.ClosedJustNow) Flyout.ShowAtTray(); };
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
        var errors = new List<string>(); int next = 1; HotkeyProblems.Clear();
        foreach (var pair in Preferences.Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(pair.Value)) continue;
            if (!Commands.TryHotkey(pair.Value, out uint modifiers, out uint key)) { HotkeyProblems[pair.Key] = $"{pair.Value} cannot be used. {Commands.HotkeyProblem(pair.Value)}"; errors.Add($"{Commands.HotkeyAction(pair.Key)} ({pair.Value}): {Commands.HotkeyProblem(pair.Value)}"); continue; }
            if (!Native.RegisterHotKey(hotkeyWindow.Handle, next, modifiers | 0x4000, key)) { HotkeyProblems[pair.Key] = $"{pair.Value} is already used by Windows or another app."; errors.Add($"{Commands.HotkeyAction(pair.Key)}: {pair.Value} is already used by Windows or another app."); }
            else hotkeys[next] = pair.Key;
            next++;
        }
        return errors;
    }
    // Why each shortcut that is not working is not working, by action. Filled by RegisterHotkeys; Settings shows it beside the shortcut.
    public Dictionary<string, string> HotkeyProblems { get; } = [];
    public void SuspendHotkeys()
    {
        if (hotkeyWindow != null) foreach (int id in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, id);
        hotkeys.Clear();
    }
    nint HotkeyMessage(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x312 && hotkeys.TryGetValue((int)w, out string? id)) { handled = true; if (id == "recording") ToggleRecording(); else if (id == "panel") Flyout.ShowAtTray(); else Toggle(id); } return 0;
    }
    public string Execute(string[] args)
    {
        bool fromLink = false;
        try
        {
            if (closing) throw new InvalidOperationException("Poise is restoring changes and quitting. Try again after it restarts.");
            if (Commands.IsUriLaunch(args, out string? refused))
            {
                fromLink = true;
                if (refused != null) throw new ArgumentException(refused);
                var parsed = Commands.FromUri(args[1]);
                if (!parsed.Ok) throw new ArgumentException(parsed.Error!.Message);
                args = parsed.Value!;
            }
            string command = Arg(args, "--command") ?? "show"; int i = Array.IndexOf(args, "--command"); string? named = i >= 0 && i + 2 < args.Length ? args[i + 2] : null; string? id = Commands.ResolveSwitch(named);
            string? error = null; bool listScenes = false;
            static int? Limit(string[] a)
            {
                if (Arg(a, "--minutes") is not string duration) return null;
                if (!int.TryParse(duration, out int n) || n < 0 || n > Commands.MaxMinutes) throw new ArgumentException($"Minutes must be 0 through {Commands.MaxMinutes}.");
                return n;
            }
            if (command is "on" or "off" or "toggle")
            {
                if (id is null) throw new ArgumentException("Unknown switch identifier.");
                int minutes = 0; if (Arg(args, "--minutes") is string value && (!int.TryParse(value, out minutes) || minutes < 0 || minutes > Commands.MaxMinutes)) throw new ArgumentException($"Minutes must be 0 through {Commands.MaxMinutes}.");
                var state = Coordinator.Read(id!); if (!state.Ok) error = state.Error!.Message;
                else error = Coordinator.Set(id!, command == "toggle" ? !state.Value!.On : command == "on", minutes: minutes, fromLink: fromLink);
            }
            else switch (command)
            {
                case "show": Flyout.ShowAtTray(); break;
                case "settings": OpenSettings(); break;
                // Recording Mode is the Record scene: these two commands, and "recording" in the reply, are about it.
                case "recording-start": error = Coordinator.StartRecording(Limit(args)); break;
                // From a link, these leave the microphone muted and the keyboard locked.
                case "recording-stop": error = Coordinator.StopRecording(fromLink); break;
                case "scene-start":
                    if (string.IsNullOrEmpty(named) || named.StartsWith('-')) throw new ArgumentException("Name the scene to start. Scenes: " + string.Join(", ", Preferences.AllScenes().Select(x => x.Name)) + ".");
                    int? minutes = Limit(args);
                    error = Preferences.FindScene(named) is { } scene ? Coordinator.StartScene(scene.Id, minutes) : $"Poise has no scene called '{named}'. Scenes: {string.Join(", ", Preferences.AllScenes().Select(x => x.Name))}.";
                    break;
                case "scene-stop": error = Coordinator.StopScene(fromLink); break;
                case "scenes": listScenes = true; break;
                case "restore": error = Coordinator.RestoreAll(fromLink); break;
                case "forget":
                    // Any identifier in the journal, not only this version's switches.
                    if (string.IsNullOrEmpty(named) || named.StartsWith("--")) throw new ArgumentException("Name the switch whose pending change Poise should forget.");
                    error = Commands.ResolvePending(named, Coordinator.Journal.Entries) is string pending ? Coordinator.Forget(pending) : $"Poise has no pending change named '{named}'."; break;
                case "status": case "list": case "recording-status": break;
                case "quit": Dispatcher.BeginInvoke(Quit); break;
                default: throw new ArgumentException($"Commands: {Commands.Known}.");
            }
            if (fromLink && error != null) Say(NoticeKind.Error, "A poise:// link: " + error);
            var journal = Coordinator.Journal; bool record = journal.RunningScene == Scene.RecordId;
            return JsonSerializer.Serialize(new
            {
                ok = error == null, error, note = Coordinator.TakeNote(),
                // As before: whether Recording Mode (the Record scene) is on, and when it ends.
                recording = record, end = record ? journal.RecordingEnd : null,
                scene = journal.RunningScene, sceneName = Coordinator.RunningSceneName, sceneEnd = journal.Recording ? journal.RecordingEnd : null,
                scenes = listScenes ? Preferences.AllScenes().Select(x => new { x.Id, x.Name, builtIn = x.IsBuiltIn, switches = x.Switches, countdown = x.Countdown, minutes = x.Minutes, resolution = x.Resolution, shortcut = Preferences.Hotkeys.GetValueOrDefault(x.Owner, ""), running = journal.RunningScene == x.Id }) : null,
                switches = Catalog.All.Select(d => new { d.Id, d.Name, state = State(d.Id) }), pending = journal.Entries.Count,
            }, FileStore.Json);
        }
        catch (Exception ex)
        {
            if (fromLink) { string refusal = "A poise:// link was refused: " + ex.Message; Log.Write(refusal); Say(NoticeKind.Error, refusal); }
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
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
                // Reply with the PC as it is now, without reading it on the UI thread. If Windows is slow to
                // answer, the reply carries the last known states rather than hanging the caller.
                try { await (await Dispatcher.InvokeAsync(() => RefreshStates(queue: true))).WaitAsync(TimeSpan.FromSeconds(3), stopping.Token).ConfigureAwait(false); }
                catch (TimeoutException) { }
                string response = await Dispatcher.InvokeAsync(() => Execute(args));
                byte[] bytes = Encoding.UTF8.GetBytes(response); await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length), deadline.Token); await pipe.WriteAsync(bytes, deadline.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or JsonException) { }
            // Any other failure must not end the loop, or every later command would hang until restart.
            catch (Exception ex) { Log.Write("command pipe: " + ex); try { await Task.Delay(250, stopping.Token).ConfigureAwait(false); } catch (OperationCanceledException) { } }
        }
    }
    static void WriteFrame(Stream stream, string[] args) { byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(args); if (bytes.Length > 8192) throw new ArgumentException("Command too long."); stream.Write(BitConverter.GetBytes(bytes.Length)); stream.Write(bytes); }
    static string ReadFrame(Stream stream) { byte[] header = new byte[4]; stream.ReadExactly(header); int size = BitConverter.ToInt32(header); if (size < 0 || size > 1024 * 1024) throw new InvalidDataException("Invalid response."); byte[] bytes = new byte[size]; stream.ReadExactly(bytes); return Encoding.UTF8.GetString(bytes); }
    static void Output(string[] args, string response)
    {
        if (Commands.IsUriLaunch(args, out _)) return; // A link never writes files or a console.
        if (Arg(args, "--output") is string file) File.WriteAllText(Path.GetFullPath(file), response);
        if (!args.Contains("--command")) return;
        // Also print to the calling terminal or pipe. Poise is a Windows app, so attach to the parent console first.
        try { Native.AttachConsole(-1); var stdout = Console.OpenStandardOutput(); if (stdout != Stream.Null) { using var writer = new StreamWriter(stdout); writer.WriteLine(response); } }
        catch (IOException) { }
    }
    public void Quit()
    {
        if (quitting || closing) return;
        // The dialog below runs a nested message loop. Until the user answers, pipe commands, hotkeys and timers
        // must not add changes that this RestoreAll has already passed.
        closing = true; countdown?.Cancel();
        try
        {
            string? error = Coordinator.RestoreAll();
            if (error != null && MessageBox.Show("Some changes could not be restored:\n\n" + error + "\n\nQuit and retry restoration next time?", "Restoration needs attention", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { closing = false; return; }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Cannot save restoration state"); closing = false; return; }
        Teardown();
    }
    void Teardown()
    {
        quitting = true; stopping.Cancel(); timer.Stop(); foreach (nint hook in foregroundHooks) Native.UnhookWinEvent(hook); foregroundHooks.Clear(); SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.UserPreferenceChanged -= UserPreferenceChanged; SystemParameters.StaticPropertyChanged -= HighContrastChanged;
        if (hotkeyWindow != null) { foreach (int key in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, key); hotkeyWindow.Dispose(); }
        foreach (var r in resources) { try { r.Dispose(); } catch (Exception ex) { Log.Write("dispose: " + ex); } }
        tray?.Dispose(); mutex?.ReleaseMutex(); mutex?.Dispose(); Shutdown(exitCode);
    }
}
