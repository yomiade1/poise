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
public sealed partial class DesktopApp : Application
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
    // --- On-screen feedback ---
    // What happens while the flyout is closed is said on screen: a brief confirmation, the countdown, or, for a
    // problem, a card that stays. A run nobody is watching (--once) shows nothing; the smoke walk does.
    Hud? hud;
    internal Hud Hud => hud ??= new Hud(this);
    bool Watched => !unattended || smoke;
    // A problem raised while the flyout is closed. When it is about changes that could not be restored, the card
    // waits for a decision: Retry now, Details (the list in Settings), or dismiss. Anything else goes away by itself.
    void Toast(NoticeKind kind, string text)
    {
        LastToast = text; Log.Write("shown outside the flyout: " + text);
        if (!Watched) return;
        var failed = Coordinator.Journal.Entries.Where(e => e.Error != null && text.Contains(e.Error)).Select(e => e.Switch).Distinct().ToList();
        if (failed.Count > 0) Hud.Problem(failed.Count == 1 ? $"{PendingText.Name(failed[0])} could not be restored" : $"{failed.Count} changes could not be restored", text, RetryFailed, () => OpenSettings("General"), null);
        else Hud.Problem(kind == NoticeKind.Error ? "Poise needs your attention" : "Poise", text, null, Flyout.ShowAtTray, NoticeBoard.Attention);
    }
    // Tries again to restore everything that is marked as failed. What still fails is said on the card.
    void RetryFailed()
    {
        if (closing) return;
        var errors = new List<string>();
        foreach (string id in Coordinator.Journal.Entries.Where(e => e.Error != null).Select(e => e.Switch).Distinct().ToArray()) if (Coordinator.Retry(id) is string error) errors.Add(error);
        if (errors.Count == 0) { Hud.DismissProblem(); notices.Dismiss(); Say(NoticeKind.Success, "Restored."); Confirm(new Confirmation("Restored", "Everything is back as it was.", "", false)); return; }
        string text = string.Join("\n", errors); LastToast = text;
        var failed = Coordinator.Journal.Entries.Where(e => e.Error != null).Select(e => e.Switch).Distinct().ToList();
        Hud.Problem(failed.Count == 1 ? $"{PendingText.Name(failed[0])} could not be restored" : $"{failed.Count} changes could not be restored", text, RetryFailed, () => OpenSettings("General"), null);
        Updated?.Invoke();
    }
    // A brief confirmation, when the user wants them and is not already looking at the flyout, which shows the same thing.
    void Confirm(Confirmation? what)
    {
        if (what == null || !Preferences.Confirmations || !Watched || closing || Flyout?.IsVisible == true) return;
        LastConfirmation = what; Hud.Confirm(what);
    }
    // For the smoke walk: the last confirmation that was shown.
    internal Confirmation? LastConfirmation { get; private set; }
    void ShowCountdown(Scene scene, int left, string? shortcut)
    {
        if (!Watched || Flyout?.IsVisible == true) { hud?.EndCountdown(); return; }
        Hud.Countdown(Confirmations.CountdownTitle(scene.Name), Confirmations.CountdownDetail(Coordinator.SceneChanges(scene), shortcut), left, () => countdown?.Cancel());
    }
    void EndCountdown() => hud?.EndCountdown();
    // A card that waits for failed changes goes away by itself once nothing is failing any more.
    void SettleProblem() { if (hud is { ProblemWaits: true } && Coordinator.Journal.Entries.All(e => e.Error == null)) hud.DismissProblem(); }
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
    TrayMenu? trayMenu;
    (TrayKind Kind, bool Light, int Size)? trayIcon;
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
        // The language is Windows' display language when Poise has it, otherwise English. The smoke walk compares
        // what it sees with English. --pseudo and --rtl are for testing (docs/LOCALIZATION.md).
        T.Use(args.Contains("--smoke") || args.Contains("--smoke-locale") ? System.Globalization.CultureInfo.GetCultureInfo("en") : System.Globalization.CultureInfo.CurrentUICulture);
        if (args.Contains("--pseudo")) T.Pseudo = true;
        if (args.Contains("--rtl")) T.RightToLeft = true;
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
        smoke = args.Contains("--smoke") || args.Contains("--smoke-locale"); unattended = smoke || args.Contains("--once"); Skin.Still = unattended;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Skin.ThemeUri });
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
        // S4. Policy is read once, here, before anything can be turned on. The smoke walk ignores what this PC's
        // registry says and applies each policy itself, through ApplyPolicy.
        if (!smoke)
        {
            Coordinator.Policy = PolicySettings.Load(new RegistryPolicy());
            if (Coordinator.Policy.Any) Log.Write("policy in force: " + string.Join(", ", Coordinator.Policy.InForce()));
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
        Coordinator.Changed += () => { Updated?.Invoke(); UpdateTray(); SettleProblem(); };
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
            // What is about to end by itself, so that it can be confirmed once it has.
            var now = DateTimeOffset.UtcNow; var journal = Coordinator.Journal;
            var due = journal.Entries.Where(e => e.Deadline <= now && e.Error == null).Select(e => e.Switch).Distinct().ToList();
            string? ending = journal.Recording && journal.RecordingEnd <= now ? Coordinator.RunningSceneName : null;
            ExpireLink();
            string? err = Coordinator.Tick(now); if (err != null) Say(NoticeKind.Error, err);
            if (ending != null && !journal.Recording) Confirm(Confirmations.SceneStopped(ending, timeLimit: true));
            else if (due.Count > 0) Confirm(Confirmations.TimerEnded([.. due.Where(id => !Coordinator.Owns(id))]));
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
                // --smoke-locale is the second walk: every view again with pseudo-localized text and right to left (LocaleWalk.cs).
                try { if (Arg(args, "--smoke-locale") is string localeOutput) await LocaleWalk(localeOutput); else await SmokeWalk(Arg(args, "--smoke")!); }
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
        var keyboard = resources.OfType<KeyboardLockAdapter>().Single();
        var themeProblems0 = new List<string>();
        // The steps written before 0.6.0 open links and expect them to run at once, which is now the "allow
        // without asking" mode. Asking, which is the default, has its own steps below. The walk opens more
        // links in a few seconds than a person could, so it starts each group of them with the count at zero.
        Expect(Preferences.LinkMode == LinkModes.Ask && LinkMode == LinkModes.Ask && Preferences.LinkAllowed.Count == 0, "a fresh installation asks before a link changes anything");
        Preferences.LinkMode = LinkModes.Allow;
        void FreshLinks() => links = new LinkGate();
        // The structures handed to Windows have the sizes Windows expects on this processor (x64 and ARM64 agree;
        // a wrong size here is how a pointer-size assumption shows).
        string architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        Expect(nint.Size == 8 && Native.StructSizes() is (48, 48, 32, 40) sizes, $"the structures passed to Windows have their 64-bit sizes on {architecture}: {Native.StructSizes()}");
        Log.Write($"architecture: {architecture} process on {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture} Windows");
        // On-screen feedback: null when a window is shown the way feedback must be, otherwise what is wrong with it.
        // It may never become the active window, must stay on top, and belongs on the display the pointer is on.
        string? Feedback(Window? w, bool corner = false)
        {
            if (w is not { IsVisible: true }) return "it is not shown";
            nint handle = new WindowInteropHelper(w).Handle; long style = Native.GetWindowLongPtr(handle, -20);
            if ((style & 0x08000000) == 0) return "it can become the active window";
            if ((style & 0x8) == 0) return "it is not on top";
            if (w.IsActive || Native.GetForegroundWindow() == handle) return "it took focus";
            var (work, scale) = Native.MonitorAtCursor(); var at = Native.Bounds(handle);
            if (Placement.Into(at, work) != at) return $"it is at {at}, outside the work area {work} of the display with the pointer";
            var want = Placement.Hud(work, scale, w.ActualWidth, w.ActualHeight, corner);
            return Math.Abs(at.Left - want.Left) > 2 || Math.Abs(at.Top - want.Top) > 2 ? $"it is at {at} but belongs at {want}" : null;
        }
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
        // Decision 8: there are two layouts. A setting that still says Tiles is shown as List, here and in Settings.
        Expect(Preferences.Layouts.SequenceEqual(["List", "Compact"]) && new Preferences { Layout = "Tiles" }.Normalize().Layout == "List", "the layouts offered are List and Compact, and Tiles loads as List");
        foreach (string choice in new[] { "Compact", "List", layout })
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
        // Scenes from the card: the picker, the card, and the caption of a switch a scene turned on.
        Expect(Flyout.SceneTabs.SequenceEqual(["Record", "Present", "Focus"]) && Flyout.PickedScene == "Record" && Flyout.CanPickScene && Flyout.SceneRows == 1, "the scene picker offers Record, Present and Focus in one row, with Record picked: " + string.Join(", ", Flyout.SceneTabs));
        Expect(Flyout.RecordCard is { Title: "Record scene", Button: "Start" } idle && idle.Summary.StartsWith("Turns on hide desktop icons, backdrop, keep awake and mute alert sounds."), "the scene card says what Record turns on: " + Flyout.RecordCard.Summary);
        Expect(Flyout.PickScene("Present") && Preferences.CurrentScene == "present" && Schema.LoadPreferences(Store, out _).CurrentScene == "present", "a scene is picked through its segment's selection pattern, and the choice is saved"); await Pause();
        Expect(Flyout.RecordCard is { Title: "Present scene", Button: "Start" } present && present.Summary.Contains("pointer spotlight") && Flyout.HasButton("Start Present scene") && Flyout.HasButton("Present scene options"), "the card follows the scene that is picked: " + Flyout.RecordCard.Summary);
        Expect(Flyout.PickScene("Record") && Preferences.CurrentScene == "record", "and back"); await Pause();
        string? recordingError = Coordinator.StartScene("record"); Coordinator.TakeNote(); Flyout.Refresh(); await Pause();
        Expect(Flyout.RecordCard is { Title: "Record scene is on" } on && on.Button.StartsWith("Stop · 0:0") && Flyout.Row("keepAwake") is { Caption: "On · Record scene" } && !Flyout.CanPickScene && Flyout.PickedScene == "Record" && Flyout.HasButton("Stop Record scene"), $"the Record scene shows as on, on the switches it turned on, and the picker is held (start said: {recordingError ?? "nothing"}; button '{Flyout.RecordCard.Button}')");
        Flyout.CaptureAll(Path.Combine(output, "recording.png"));
        // One scene at a time: a second is refused by name, by the Coordinator and from the command line, and the first runs on.
        string? secondScene = Coordinator.StartScene("focus");
        Expect(secondScene != null && secondScene.Contains("Record") && secondScene.Contains("Focus") && Coordinator.Journal.RunningScene == "record" && Coordinator.Read("keepAwake").Value?.On == true, "a second scene is refused while one runs: " + secondScene);
        using (var refusedReply = JsonDocument.Parse(Execute(["--command", "scene-start", "Focus"])))
            Expect(!refusedReply.RootElement.GetProperty("ok").GetBoolean() && refusedReply.RootElement.GetProperty("error").GetString()!.Contains("Record") && refusedReply.RootElement.GetProperty("scene").GetString() == "record" && refusedReply.RootElement.GetProperty("recording").GetBoolean() && refusedReply.RootElement.GetProperty("sceneName").GetString() == "Record", "scene-start for another scene reports the refusal, and the reply names the scene that is running");
        using (var sceneList = JsonDocument.Parse(Execute(["--command", "scenes"])))
            Expect(sceneList.RootElement.GetProperty("ok").GetBoolean() && sceneList.RootElement.GetProperty("scenes").EnumerateArray().Select(x => x.GetProperty("Id").GetString()).SequenceEqual(["record", "present", "focus"]) && sceneList.RootElement.GetProperty("scenes")[0].GetProperty("running").GetBoolean() && sceneList.RootElement.GetProperty("scenes")[0].GetProperty("shortcut").GetString() == "Ctrl+Alt+R", "scenes lists every scene, which one is running, and its shortcut");
        using (var stopped = JsonDocument.Parse(Execute(["--command", "recording-stop"])))
            Expect(stopped.RootElement.GetProperty("ok").GetBoolean() && !stopped.RootElement.GetProperty("recording").GetBoolean() && stopped.RootElement.GetProperty("scene").ValueKind == JsonValueKind.Null && Coordinator.Journal.Entries.Count == 0, "recording-stop stops the Record scene and restores what it turned on");
        Flyout.Refresh(); DismissNotice();
        Expect(Flyout.RecordCard is { Title: "Record scene", Button: "Start" } && Flyout.Status == "All clear" && Flyout.CanPickScene, "and the card goes back");
        using (var started = JsonDocument.Parse(Execute(["--command", "recording-start", "--minutes", "5"])))
            Expect(started.RootElement.GetProperty("recording").GetBoolean() && started.RootElement.GetProperty("end").ValueKind == JsonValueKind.String && Coordinator.Journal.RunningScene == "record" && Coordinator.Journal.Entries.All(e => e.Owner == "recording"), "recording-start still starts Recording Mode, as the Record scene, with its time limit");
        FreshLinks();
        using (var sceneStopped = JsonDocument.Parse(Execute(["--uri", "poise://scene-stop"])))
            Expect(sceneStopped.RootElement.GetProperty("ok").GetBoolean() && !Coordinator.Journal.Recording && Coordinator.Journal.Entries.Count == 0, "a link's scene-stop stops it");
        Hud.EndConfirmation(); Flyout.Refresh(); DismissNotice();
        // A switch's options page lists every scene; ticking one changes that scene.
        Flyout.ShowDetail("spotlight"); await Pause();
        Expect(Flyout.SceneBoxes.SequenceEqual([("Record", false), ("Present", true), ("Focus", false)]), "a switch's options list every scene and which ones turn it on: " + string.Join(", ", Flyout.SceneBoxes));
        Expect(Flyout.PressSceneBox("Focus") && Preferences.FindScene("focus")!.Switches.Contains("spotlight") && Schema.LoadPreferences(Store, out _).FindScene("focus")!.Switches.Contains("spotlight"), "ticking a scene there adds the switch to that scene and saves it"); await Pause();
        Expect(Flyout.PressSceneBox("Focus") && !Preferences.FindScene("focus")!.Switches.Contains("spotlight") && Flyout.PressSceneBox("Record") && Preferences.Recording.Contains("spotlight") && Flyout.PressSceneBox("Record") && !Preferences.Recording.Contains("spotlight"), "and unticking takes it out again, for Record as for the others");
        Flyout.ShowHome(); await Pause();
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
            var lockWindow = keyboard.Window!; Inspect.Capture(lockWindow, Path.Combine(output, "keyboard-lock.png"));
            var lockProblems = Inspect.Unthemed(lockWindow).Concat(Inspect.HardCoded(lockWindow)).Concat(Inspect.SmallText(lockWindow)).Concat(Inspect.Keyboard(lockWindow)).Concat(Inspect.Unnamed(lockWindow, out int lockControls)).ToList();
            Expect(lockProblems.Count == 0 && lockControls == 1, "the keyboard-lock window: " + string.Join("; ", lockProblems));
            // It shows how far the five presses of Esc have got, never takes focus, and sits on the pointer's display.
            Expect(!lockWindow.IsActive && Hud.LastAnnounced.StartsWith("Keyboard locked") && lockWindow is { FilledDots: 0, ProgressText: "Press Esc 5 times to unlock" } && Feedback(lockWindow) == null, "the keyboard-lock window starts at no presses, without focus: " + Feedback(lockWindow));
            keyboard.Pressed(27, true); keyboard.Pressed(27, false); keyboard.Pressed(27, true); keyboard.Pressed(27, false); await Pause();
            Expect(lockWindow is { FilledDots: 2, ProgressText: "Press Esc 3 more times" } && Hud.LastAnnounced.StartsWith("2 of 5 Esc presses"), "two presses of Esc fill two dots and are announced: " + lockWindow.ProgressText);
            Inspect.Capture(lockWindow, Path.Combine(output, "keyboard-lock-progress.png"));
            keyboard.Pressed(65, true); keyboard.Pressed(65, false); await Pause();
            Expect(lockWindow is { FilledDots: 0 } && Coordinator.Read("keyboardLock").Value?.On == true, "another key starts the count again and stays locked");
            foreach (string link in new[] { "poise://restore", "poise://recording-stop", "poise://scene-stop", "poise://off/keyboardLock", "poise://toggle/keyboardLock" })
            {
                FreshLinks();
                // As if a scene had locked it, so that stopping the scene is asked to undo it.
                if (link == "poise://recording-stop") Coordinator.Pending("keyboardLock")!.Owner = "recording";
                if (link == "poise://scene-stop") Coordinator.Pending("keyboardLock")!.Owner = "scene:present";
                using var reply = JsonDocument.Parse(Execute(["--uri", link]));
                Expect(Coordinator.Read("keyboardLock").Value?.On == true && Coordinator.Owns("keyboardLock"), link + " leaves the keyboard locked");
                Expect(!reply.RootElement.GetProperty("ok").GetBoolean(), link + " reports that it did not unlock");
            }
            // Five presses of Esc, as the hook counts them, unlock; so does the button.
            Expect(Coordinator.Set("keyboardLock", false) == null && Coordinator.Read("keyboardLock").Value?.On == false, "the user's own off still unlocks");
            Expect(Coordinator.Set("keyboardLock", true) == null && keyboard.Window != null, "locked again");
            for (int press = 0; press < 5; press++) { keyboard.Pressed(27, true); keyboard.Pressed(27, false); }
            await Task.Delay(200);
            Expect(Coordinator.Read("keyboardLock").Value?.On == false && !Coordinator.Owns("keyboardLock") && keyboard.Window == null, "five presses of Esc unlock the keyboard and close the window");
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
        // A problem raised while the flyout is closed is shown on screen, as a card that never takes focus, and is
        // still there when the flyout opens.
        Flyout.Hide(); await Task.Delay(NoticeBoard.MinimumGap + TimeSpan.FromMilliseconds(500));
        const string problem = "Smoke walk: a problem raised while the flyout was closed.";
        nint foregroundBefore = Native.GetForegroundWindow();
        Say(NoticeKind.Error, problem); await Pause();
        Expect(LastToast == problem && Hud.ProblemCard is { } card && card.ProblemTitle.Text == "Poise needs your attention" && card.ProblemText.Text == problem && !Hud.ProblemWaits && card.ProblemRetry.Visibility != Visibility.Visible, "a problem raised while the flyout is closed is shown on screen as a card");
        Expect(Feedback(Hud.ProblemCard, corner: true) == null && Native.GetForegroundWindow() == foregroundBefore && Hud.LastAnnounced.Contains(problem), "the card does not take focus, sits in the corner of the pointer's display, and is announced: " + Feedback(Hud.ProblemCard, corner: true));
        Say(NoticeKind.Success, "Smoke walk: a confirmation nobody saw.");
        Hud.PressProblem("details"); await Pause();
        Expect(Flyout.IsVisible && Hud.ProblemCard == null, "Open Poise on the card opens the flyout and the card goes");
        Expect(Flyout.NoticeText == "Smoke walk: a confirmation nobody saw.", "the flyout shows the newest message first");
        Say(NoticeKind.Error, "Smoke walk: a problem raised while the flyout was open.");
        Expect(LastToast == problem && Hud.ProblemCard == null && Flyout.NoticeText == "Smoke walk: a problem raised while the flyout was open.", "a problem raised while the flyout is open appears in it and not on a card");
        DismissNotice(); Expect(Flyout.NoticeText == "", "a notice can be dismissed");
        // A change that could not be restored needs a decision: the card stays, offers Retry now and Details, and
        // goes away by itself once nothing is failing any more.
        Flyout.Hide();
        const string stuck = "This version of Poise cannot restore this change. Forget it once you have checked the setting.";
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied", Error = stuck });
        Toast(NoticeKind.Error, "retiredSwitch: " + stuck); await Pause();
        Expect(Hud.ProblemCard is { } waiting && waiting.ProblemTitle.Text == "retiredSwitch could not be restored" && waiting.ProblemRetry.Visibility == Visibility.Visible && (waiting.ProblemDetails.Content as string) == "Details" && Hud.ProblemWaits && Feedback(waiting, corner: true) == null, "a failed restore is a card that waits, with Retry now and Details");
        Inspect.Capture(Hud.ProblemCard!, Path.Combine(output, "feedback-problem.png"));
        Hud.PressProblem("retry"); await Pause();
        Expect(Hud.ProblemCard != null && Hud.ProblemWaits && Coordinator.Owns("retiredSwitch") && LastToast.Contains("retiredSwitch"), "Retry now tries again and, when it still fails, the card stays");
        Hud.PressProblem("details"); await Task.Delay(250);
        Expect(Hud.ProblemCard == null && Settings is { IsVisible: true } && Settings.View.PageName == "General" && Settings.HasButton("Try again retiredSwitch"), "Details opens the list of changes waiting to be restored");
        Toast(NoticeKind.Error, "retiredSwitch: " + stuck); await Pause();
        Expect(Hud.ProblemWaits && Coordinator.Forget("retiredSwitch") == null && Hud.ProblemCard == null, "once the change is dealt with, the card goes away by itself");
        // Confirmations: a shortcut, a link, a timer and a scene each say what they did while the flyout is closed.
        Expect(!Flyout.IsVisible && Hud.Confirmation == null, "nothing is being confirmed yet");
        Toggle("keepAwake", "Ctrl+Alt+K"); await Pause();
        Expect(Coordinator.Read("keepAwake").Value?.On == true && Hud.Confirmation is { } pill && pill.PillTitle.Text == "Keep Awake on" && pill.PillDetail.Text == "Ctrl+Alt+K to turn it off" && pill.ClickThrough && pill.NoActivate, "a shortcut that turns a switch on is confirmed on screen, with how to undo it");
        Expect(Feedback(Hud.Confirmation) == null && Hud.LastAnnounced == "Keep Awake on. Ctrl+Alt+K to turn it off", "the confirmation lets clicks through, takes no focus, is centred on the pointer's display, and is announced: " + Feedback(Hud.Confirmation));
        Inspect.Capture(Hud.Confirmation!, Path.Combine(output, "feedback-confirmation.png"));
        Toggle("keepAwake", "Ctrl+Alt+K"); await Pause();
        Expect(Coordinator.Read("keepAwake").Value?.On == false && Hud.Confirmation is { } off && off.PillTitle.Text == "Keep Awake off" && off.PillDetail.Text == "Ctrl+Alt+K to turn it on", "and turning it off replaces the confirmation that was showing");
        Hud.EndConfirmation(); FreshLinks();
        using (var linked = JsonDocument.Parse(Execute(["--uri", "poise://on/keepAwake?minutes=5"])))
            Expect(linked.RootElement.GetProperty("ok").GetBoolean() && Hud.Confirmation is { } byLink && byLink.PillTitle.Text == "Keep Awake on" && byLink.PillDetail.Text == "Requested by a link.", "a change a link made is confirmed, and says it came from a link");
        Hud.EndConfirmation();
        Expect(Coordinator.Set("keepAwake", false) == null && Coordinator.Set("keepAwake", true, until: DateTimeOffset.UtcNow.AddSeconds(1)) == null && Hud.Confirmation == null, "a switch on a one-second timer");
        await Task.Delay(2600);
        Expect(Coordinator.Read("keepAwake").Value?.On == false && !Coordinator.Owns("keepAwake") && LastConfirmation is { Title: "Keep Awake off", Detail: "Its timer ended." }, $"a timer that ends is confirmed (last confirmation: {LastConfirmation?.Title})");
        Hud.EndConfirmation();
        // With confirmations turned off, nothing is shown, and the change still happens.
        Preferences.Confirmations = false; Toggle("keepAwake", "Ctrl+Alt+K"); await Pause();
        Expect(Coordinator.Read("keepAwake").Value?.On == true && Hud.Confirmation == null, "with confirmations off, a shortcut still works and nothing is shown");
        Toggle("keepAwake"); Preferences.Confirmations = true;
        Expect(Coordinator.Journal.Entries.Count == 0, "the feedback checks leave nothing pending");
        // --- Link consent (S2) ---
        // In the default mode a link that would change something is asked about first, on a card that never
        // takes focus and whose Allow cannot be pressed at once.
        JsonElement Open(string link) { using var reply = JsonDocument.Parse(Execute(["--uri", link])); return reply.RootElement.Clone(); }
        bool Asked(JsonElement reply) => reply.TryGetProperty("consent", out var c) && c.GetString() == "asked";
        Task AllowDelay() => Task.Delay(LinkGate.AllowDelay + TimeSpan.FromMilliseconds(400));
        Preferences.LinkMode = LinkModes.Ask; FreshLinks(); DismissNotice(); hud?.DismissProblem(); Flyout.Hide(); await Pause();
        foreach (string readOnly in new[] { "poise://status", "poise://list", "poise://scenes" })
            Expect(Open(readOnly).GetProperty("ok").GetBoolean() && Hud.ConsentCard == null, readOnly + " runs without asking");
        nint beforeConsent = Native.GetForegroundWindow(); string toastBefore = LastToast;
        var asked = Open("poise://on/keepAwake?minutes=5"); await Pause();
        Expect(Asked(asked) && asked.GetProperty("ok").GetBoolean() && Coordinator.Read("keepAwake").Value?.On == false && Coordinator.Journal.Entries.Count == 0, "a link that would change something changes nothing until it is allowed");
        Expect(Hud.ConsentCard is { } ask1 && ask1.ConsentTitle.Text == "A link wants to keep this PC awake" && ask1.ConsentDetail.Text == "It turns off by itself after 5 min. You can undo it with Restore in Poise." && ask1.ConsentSource.Text == LinkText.Source && (ask1.ConsentAllow.Content as string) == "Allow once" && (ask1.ConsentRefuse.Content as string) == "Don't allow" && (ask1.ConsentAlways.Content as string) == "Always allow this action" && ask1.ConsentAlways.IsChecked == false && ask1.ConsentKeys.Text == "To answer from the keyboard, press Ctrl+Alt+L.", "the card names the action in plain words, with Allow once, Don't allow and Always allow this action: " + Hud.ConsentCard?.ConsentTitle.Text + " / " + Hud.ConsentCard?.ConsentDetail.Text);
        Expect(Feedback(Hud.ConsentCard) == null && Native.GetForegroundWindow() == beforeConsent && !Hud.ConsentCard!.IsActive && Hud.ConsentCard.NoActivate && !Hud.ConsentCard.ClickThrough && Hud.LastAnnounced.StartsWith("A link wants to keep this PC awake"), "the card takes no focus, stays on top on the pointer's display, and is announced: " + Feedback(Hud.ConsentCard));
        Expect(!Hud.ConsentCard!.ConsentAllow.IsEnabled && !Hud.ConsentCard.ConsentAllow.IsDefault && !Hud.ConsentCard.ConsentRefuse.IsDefault && !Hud.ConsentCard.ConsentRefuse.IsCancel && !Hud.ConsentCard.IsKeyboardFocusWithin, "Allow is not available at first, there is no default button, and the keyboard is not on the card");
        Hud.PressConsent(true); AnswerLink(true, false); await Pause();
        Expect(Hud.ConsentCard != null && links.Pending != null && Coordinator.Read("keepAwake").Value?.On == false, "an Allow that comes before the delay has passed is ignored, and the question stays");
        Expect(!Open("poise://on/spotlight").GetProperty("ok").GetBoolean() && LastLinkRefusal == LinkText.Busy && Hud.ConsentCard!.ConsentTitle.Text == "A link wants to keep this PC awake", "a second link that needs asking is refused while the first waits; questions do not pile up");
        DismissNotice(); hud?.DismissProblem();
        await AllowDelay();
        Expect(Hud.ConsentCard!.ConsentAllow.IsEnabled, "after a moment Allow can be pressed");
        Inspect.Capture(Hud.ConsentCard, Path.Combine(output, "feedback-consent.png"));
        Hud.PressConsent(true); await Pause();
        Expect(Hud.ConsentCard == null && links.Pending == null && Coordinator.Read("keepAwake").Value?.On == true && Coordinator.Pending("keepAwake")?.Deadline != null && Preferences.LinkAllowed.Count == 0 && LastConfirmation is { Title: "Keep Awake on", Detail: "Requested by a link." }, "Allow once runs exactly what was asked, confirms it, and remembers nothing");
        Hud.EndConfirmation(); FreshLinks();
        var askedOff = Open("poise://toggle/keepAwake"); await Pause();
        Expect(Asked(askedOff) && Hud.ConsentCard is { } ask2 && ask2.ConsentTitle.Text == "A link wants to let this PC sleep again" && ask2.ConsentDetail.Text == "You can turn it on again in Poise.", "a toggle is asked about as what it would do now: " + Hud.ConsentCard?.ConsentTitle.Text);
        Hud.PressConsent(false); await Pause();
        Expect(Hud.ConsentCard == null && links.Pending == null && Coordinator.Read("keepAwake").Value?.On == true && LastLinkRefusal == LinkText.Refused, "Don't allow is taken at once and nothing changes");
        // Always allow this action: remembered, saved, used the next time, listed in Settings, and removable there.
        Open("poise://off/keepAwake"); await AllowDelay(); Hud.PressConsent(true, always: true); await Pause();
        Expect(Hud.ConsentCard == null && Coordinator.Read("keepAwake").Value?.On == false && Preferences.LinkAllowed.SequenceEqual(["off/keepAwake"]) && Schema.LoadPreferences(Store, out _).LinkAllowed.SequenceEqual(["off/keepAwake"]), "Always allow this action runs it and saves the allowance");
        Hud.EndConfirmation(); FreshLinks();
        Expect(Coordinator.Set("keepAwake", true) == null && Open("poise://off/keepAwake").GetProperty("ok").GetBoolean() && Hud.ConsentCard == null && Coordinator.Read("keepAwake").Value?.On == false, "the next link for that action runs without asking");
        Hud.EndConfirmation();
        Expect(Asked(Open("poise://on/keepAwake")) && Hud.ConsentCard != null, "and a link for any other action still asks");
        ExpireLink(DateTimeOffset.UtcNow + LinkGate.Timeout + TimeSpan.FromSeconds(1)); await Pause();
        Expect(Hud.ConsentCard == null && links.Pending == null && Coordinator.Read("keepAwake").Value?.On == false && LastLinkRefusal == LinkText.Unanswered, "a question nobody answers goes away as a no");
        OpenSettings("Links and automation"); await Task.Delay(200); var linkView = Settings!.View;
        Expect(linkView is { LinksAsk: true, LinksAllow: false, LinksOff: false, CanChangeLinks: true, LinksNote: "", HasLinkAllowed: true } && linkView.LinkAllowed.Single().Name == "Let this PC sleep again" && Settings.HasButton("Stop always allowing: Let this PC sleep again") && Inspect.Visuals(Settings).OfType<System.Windows.Controls.RadioButton>().Where(r => r.IsVisible).Select(System.Windows.Automation.AutomationProperties.GetName).SequenceEqual(["Ask before a link changes anything", "Allow without asking", "Turn links off"]), "Settings shows the three modes with ask chosen, and what is always allowed");
        Settings.CaptureAll(Path.Combine(output, "settings-links.png"));
        linkView.LinkAllowed.Single().Remove.Execute(null); await Pause();
        Expect(!linkView.HasLinkAllowed && Preferences.LinkAllowed.Count == 0 && Schema.LoadPreferences(Store, out _).LinkAllowed.Count == 0 && !Settings.HasButton("Stop always allowing: Let this PC sleep again"), "removing an allowance means being asked again");
        FreshLinks(); Expect(Coordinator.Set("keepAwake", true) == null && Asked(Open("poise://off/keepAwake")) && Coordinator.Read("keepAwake").Value?.On == true, "and it is");
        Hud.PressConsent(false); Expect(Coordinator.Set("keepAwake", false) == null, "put back");
        // A scene is named, with what it turns on. From a link it never locks the keyboard, in any mode (S1).
        var presentScene = Preferences.FindScene("present")!; var presentSwitches = presentScene.Switches.ToList();
        presentScene.Switches = ["keepAwake", "keyboardLock"]; FreshLinks();
        Expect(Asked(Open("poise://scene-start/Present?minutes=30")) && Hud.ConsentCard is { } ask3 && ask3.ConsentTitle.Text == "A link wants to start the Present scene" && ask3.ConsentDetail.Text == "It turns on keep awake. It stops by itself after 30 min. Lock Keyboard is left out: a link can never lock the keyboard." && !Coordinator.Journal.Recording, "a scene is asked about by name, with what it turns on and what a link leaves out: " + Hud.ConsentCard?.ConsentDetail.Text);
        await AllowDelay(); Hud.PressConsent(true); await Pause();
        Expect(Coordinator.Journal.RunningScene == "present" && Coordinator.Read("keepAwake").Value?.On == true && Coordinator.Read("keyboardLock").Value?.On == false && !Coordinator.Owns("keyboardLock") && Coordinator.Journal.RecordingEnd != null, "allowed, the scene starts with its time limit and without locking the keyboard");
        Coordinator.TakeNote(); Hud.EndConfirmation(); FreshLinks();
        Expect(Asked(Open("poise://scene-stop")) && Hud.ConsentCard!.ConsentTitle.Text == "A link wants to stop the Present scene", "stopping it is asked about too");
        await AllowDelay(); Hud.PressConsent(true); await Pause();
        Expect(!Coordinator.Journal.Recording && Coordinator.Journal.Entries.Count == 0, "and allowed, it stops");
        Hud.EndConfirmation();
        // The modes, chosen in Settings and saved. Allow runs without a card; off ignores links without a word.
        linkView.LinksAllow = true; FreshLinks();
        Expect(Preferences.LinkMode == "Allow" && Schema.LoadPreferences(Store, out _).LinkMode == "Allow" && linkView is { LinksAllow: true, LinksAsk: false } && !linkView.MessageIsProblem, "Allow without asking is saved as it is chosen");
        Expect(Open("poise://scene-start/present").GetProperty("ok").GetBoolean() && Hud.ConsentCard == null && Coordinator.Journal.RunningScene == "present" && Coordinator.Read("keyboardLock").Value?.On == false, "with allow, the link runs at once, and a scene still does not lock the keyboard");
        Expect(Open("poise://scene-stop").GetProperty("ok").GetBoolean() && !Coordinator.Journal.Recording && Coordinator.Journal.Entries.Count == 0, "and stops");
        FreshLinks();
        foreach (string never in new[] { "poise://off/microphone", "poise://on/keyboardLock", "poise://quit", "poise://forget/keepAwake" })
            Expect(!Open(never).GetProperty("ok").GetBoolean() && Hud.ConsentCard == null, never + " is refused with links allowed without asking");
        Hud.EndConfirmation(); DismissNotice(); hud?.DismissProblem(); presentScene.Switches = presentSwitches; Coordinator.TakeNote();
        linkView.LinksOff = true; FreshLinks(); string toastOff = LastToast;
        Expect(Schema.LoadPreferences(Store, out _).LinkMode == "Off" && !Open("poise://on/keepAwake").GetProperty("ok").GetBoolean() && !Open("poise://status").GetProperty("ok").GetBoolean() && Hud.ConsentCard == null && Hud.ProblemCard == null && LastToast == toastOff && LastLinkRefusal == LinkText.TurnedOff && Coordinator.Read("keepAwake").Value?.On == false, "with links off every link is ignored, and nothing is shown");
        using (var byCommand = JsonDocument.Parse(Execute(["--command", "status"]))) Expect(byCommand.RootElement.GetProperty("ok").GetBoolean(), "the command line keeps working with links off");
        linkView.LinksAsk = true; Expect(Schema.LoadPreferences(Store, out _).LinkMode == "Ask", "and back to asking");
        // More links than a person opens are refused without being looked at.
        FreshLinks(); int listened = 0; for (int i = 0; i < 12; i++) if (Open("poise://status").GetProperty("ok").GetBoolean()) listened++;
        Expect(listened == LinkGate.MaxInWindow && LastLinkRefusal == LinkText.TooMany, $"a flood of links is cut off after {LinkGate.MaxInWindow} ({listened} were listened to)");
        // The keyboard reaches the card only when the user sends it there, and lands on Don't allow.
        FreshLinks(); Expect(Asked(Open("poise://on/keepAwake")), "a question to answer from the keyboard"); await Pause();
        string consentKeys;
        if (Hud.FocusConsent() && Hud.ConsentCard is { IsActive: true } focusedCard)
        {
            await Pause();
            Expect(ReferenceEquals(System.Windows.Input.Keyboard.FocusedElement, focusedCard.ConsentRefuse), "sent to the card, the keyboard is on Don't allow");
            focusedCard.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(focusedCard)!, 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent }); await Pause();
            Expect(Hud.ConsentCard == null && Coordinator.Read("keepAwake").Value?.On == false && LastLinkRefusal == LinkText.Refused, "Esc there is a no");
            consentKeys = "exercised";
        }
        else { consentKeys = "not exercised: the card could not be activated in this session"; Hud.PressConsent(false); }
        Log.Write("consent card keyboard: " + consentKeys);
        Expect(Hud.ConsentCard == null && links.Pending == null && Coordinator.Journal.Entries.Count == 0 && Preferences.LinkMode == LinkModes.Ask, "the consent checks leave nothing pending and links asking");
        Settings.ShowPage("General"); Preferences.LinkMode = LinkModes.Allow; FreshLinks(); DismissNotice(); hud?.DismissProblem(); Hud.EndConfirmation();
        // --- Policy (S4) ---
        // Each restriction is applied the way startup applies what the registry says, and must show: the
        // control is disabled, with the reason, and the thing itself is refused.
        Expect(!Policy.Any && view0() is { CanEdit: true, ManagedNote: "" }, "with no policy nothing is managed");
        SettingsViewModel view0() => Settings!.View;
        ApplyPolicy(new PolicySettings { DisableKeyboardLock = true }); Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.Row("keyboardLock") is { ToggleEnabled: false, OptionsReachable: true, Caption: "Lock Keyboard is turned off by your organization.", OptionsHelp: "Lock Keyboard is turned off by your organization." }, $"with DisableKeyboardLock the row is disabled and says why (caption '{Flyout.Row("keyboardLock")?.Caption}')");
        using (var lockRefused = JsonDocument.Parse(Execute(["--command", "on", "keyboardLock"])))
            Expect(!lockRefused.RootElement.GetProperty("ok").GetBoolean() && lockRefused.RootElement.GetProperty("error").GetString() == PolicySettings.KeyboardLockOff && Coordinator.Set("keyboardLock", true) == PolicySettings.KeyboardLockOff && keyboard.Window == null, "the command line and the coordinator refuse to lock the keyboard");
        var focusScene = Preferences.FindScene("focus")!; var focusSwitches = focusScene.Switches.ToList(); focusScene.Switches = ["keepAwake", "keyboardLock"];
        Expect(Coordinator.StartScene("focus") == null && Coordinator.Read("keepAwake").Value?.On == true && keyboard.Window == null && !Coordinator.Owns("keyboardLock") && (Coordinator.TakeNote() ?? "").Contains("Lock Keyboard was left out. " + PolicySettings.KeyboardLockOff), "a scene that includes the lock starts without it and says so");
        Expect(Coordinator.StopScene() == null && Coordinator.Journal.Entries.Count == 0, "and stops");
        Settings!.ShowPage("Scenes"); Settings.View.Edit(focusScene); await Pause();
        Expect(Settings.View.RecordingMembers.Single(m => m.Id == "keyboardLock").Reason == PolicySettings.KeyboardLockOff, "the Scenes page says why Lock Keyboard will be left out");
        focusScene.Switches = focusSwitches;
        ApplyPolicy(new PolicySettings { DisableResolutionChange = true }); await Pause();
        Expect(Settings.View is { CanChooseResolution: false, ResolutionHint: "Changing the display resolution is turned off by your organization." } && !Settings.ResolutionCombo.IsEnabled && Coordinator.Set("recordingResolution", true) == PolicySettings.ResolutionOff && Flyout.Row("keyboardLock") is { ToggleEnabled: true }, "with DisableResolutionChange the resolution choice is disabled with the reason, and the lock is back");
        Settings.CaptureAll(Path.Combine(output, "policy-resolution.png"));
        ApplyPolicy(new PolicySettings { DisableAutomation = true }); Settings.ShowPage("Links and automation"); await Pause();
        using (var statusRefused = JsonDocument.Parse(Execute(["--command", "status"])))
            Expect(!statusRefused.RootElement.GetProperty("ok").GetBoolean() && statusRefused.RootElement.GetProperty("error").GetString() == PolicySettings.AutomationOff && Settings.View.AutomationNote == PolicySettings.AutomationOff, "with DisableAutomation a command is refused with the reason, and the page says so");
        using (var onRefused = JsonDocument.Parse(Execute(["--command", "on", "keepAwake"]))) Expect(!onRefused.RootElement.GetProperty("ok").GetBoolean() && Coordinator.Read("keepAwake").Value?.On == false, "and changes nothing");
        using (var showAllowed = JsonDocument.Parse(Execute(["--command", "show"]))) Expect(showAllowed.RootElement.GetProperty("ok").GetBoolean() && Flyout.IsVisible, "show still opens the flyout, so starting Poise a second time works");
        Expect(Open("poise://status").GetProperty("ok").GetBoolean(), "links are not the command line: their own policy governs them");
        ApplyPolicy(new PolicySettings { DisableLinks = true }); await Pause();
        Expect(LinkMode == LinkModes.Off && Preferences.LinkMode == LinkModes.Allow && Settings.View is { LinksOff: true, LinksAllow: false, CanChangeLinks: false, LinksNote: "What links may do is set by your organization." } && Settings.FindName("LinkModes") is FrameworkElement { IsEnabled: false }, "with DisableLinks the choice shows off, disabled, with the reason, whatever the user chose");
        Expect(!Open("poise://on/keepAwake").GetProperty("ok").GetBoolean() && LastLinkRefusal == LinkText.TurnedOffByPolicy && Coordinator.Read("keepAwake").Value?.On == false && Hud.ConsentCard == null, "and links are ignored");
        Settings.View.LinksAllow = true; Expect(LinkMode == LinkModes.Off && Settings.View.LinksOff, "the managed choice cannot be changed from the view-model either");
        Settings.CaptureAll(Path.Combine(output, "policy-links.png"));
        ApplyPolicy(new PolicySettings { LinkMode = LinkModes.Ask }); await Pause(); Flyout.Hide();
        Expect(LinkMode == LinkModes.Ask && Settings.View is { LinksAsk: true, CanChangeLinks: false } && Asked(Open("poise://on/keepAwake")) && Hud.ConsentCard is { } managedAsk && managedAsk.ConsentAlways.Visibility != Visibility.Visible, "a forced ask mode asks although the user chose allow, and does not offer to remember");
        Hud.PressConsent(false); Expect(Hud.ConsentCard == null && Coordinator.Read("keepAwake").Value?.On == false, "refused");
        // Locked settings: every page says so, its settings are disabled, and what is not a setting still works.
        ApplyPolicy(new PolicySettings { LockSettings = true }); Settings.ShowPage("General"); await Pause();
        var banner = (FrameworkElement)Settings.FindName("ManagedBanner");
        Expect(Settings.View is { CanEdit: false, ManagedNote: "Settings are managed by your organization and cannot be changed here." } && banner.IsVisible && ((System.Windows.Controls.TextBlock)Settings.FindName("ManagedText")).Text == PolicySettings.SettingsLocked, "with LockSettings the window says settings are managed");
        Expect(Inspect.Visuals(Settings).OfType<System.Windows.Controls.CheckBox>().Where(c => c.IsVisible).ToList() is { Count: >= 4 } generalSwitches && generalSwitches.All(c => !c.IsEnabled) && Inspect.Visuals(Settings).OfType<System.Windows.Controls.ListBoxItem>().Where(i => i.IsVisible && i.DataContext is string).All(i => !i.IsEnabled) && Settings.HasButton("Quit Poise") && Inspect.Visuals(Settings).OfType<System.Windows.Controls.Button>().Single(b => b.Content as string == "Quit Poise").IsEnabled, "the General settings are disabled; Quit Poise is not");
        foreach (string locked in new[] { "Scenes", "Switches", "Shortcuts", "Links and automation" })
        {
            Settings.ShowPage(locked); await Pause();
            var inputs = Inspect.Visuals(Settings.PageArea).OfType<System.Windows.Controls.Control>().Where(c => c.IsVisible && c is System.Windows.Controls.CheckBox or System.Windows.Controls.TextBox or System.Windows.Controls.ComboBox or System.Windows.Controls.RadioButton or System.Windows.Controls.Button { Tag: "keys" } && c.TemplatedParent is not System.Windows.Controls.Control).ToList();
            Expect(banner.IsVisible && inputs.Count > 0 && inputs.All(c => !c.IsEnabled), $"{locked}: every setting is disabled under the managed note ({inputs.Count(c => c.IsEnabled)} of {inputs.Count} still enabled)");
        }
        Settings.ShowPage("Scenes"); await Pause();
        Expect(Inspect.Visuals(Settings).OfType<System.Windows.Controls.Button>().Single(b => b.Name == "SceneStart") is { IsEnabled: true, IsVisible: true }, "a scene can still be started from its page");
        Flyout.ShowDetail("backdrop"); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.FindName("ManagedNote") is System.Windows.Controls.TextBlock { IsVisible: true, Text: "Settings are managed by your organization and cannot be changed here." } && !Flyout.DisplayCombo.IsEnabled && Flyout.Row("backdrop") is null or { ToggleEnabled: true }, "a switch's options are shown but locked, with the note");
        foreach (string theme in Skin.Themes)
        {
            ThemeOverride = theme; ApplyTheme(); await Task.Delay(120);
            Settings.ShowPage("General"); await Pause(); Settings.CaptureAll(Path.Combine(output, theme, "policy-locked-general.png")); themeProblems0.AddRange(Inspect.All(Settings, $"locked General, {theme}", out _));
            Settings.ShowPage("Links and automation"); await Pause(); Settings.CaptureAll(Path.Combine(output, theme, "policy-locked-links.png")); themeProblems0.AddRange(Inspect.All(Settings, $"locked Links and automation, {theme}", out _));
            Flyout.CaptureAll(Path.Combine(output, theme, "policy-locked-options.png")); themeProblems0.AddRange(Inspect.All(Flyout, $"locked options, {theme}", out _));
        }
        ThemeOverride = null; ApplyTheme(); await Pause();
        Expect(themeProblems0.Count == 0, "managed views: " + string.Join("; ", themeProblems0.Distinct().Take(8)));
        Flyout.ShowHome(); await Pause();
        Expect(Flyout.PressToggle("keepAwake") && Coordinator.Read("keepAwake").Value?.On == true && Flyout.PressToggle("keepAwake") && Coordinator.Read("keepAwake").Value?.On == false, "with settings locked, switches still turn on and off");
        ApplyPolicy(PolicySettings.None); Settings.ShowPage("General"); await Pause();
        Expect(Settings.View is { CanEdit: true, ManagedNote: "", CanChangeLinks: true, LinksAllow: true } && !banner.IsVisible && LinkMode == LinkModes.Allow && Inspect.Visuals(Settings).OfType<System.Windows.Controls.CheckBox>().Where(c => c.IsVisible).All(c => c.IsEnabled), "without policy everything is the user's again, as they left it");
        FreshLinks(); DismissNotice(); hud?.DismissProblem(); Hud.EndConfirmation(); Coordinator.TakeNote();
        Flyout.ShowAtTray(); await Pause();
        // Window chrome. First with the system backdrop allowed, to see what this Windows grants; then solid, for
        // the screenshots, which WPF renders and which cannot include what the Desktop Window Manager draws.
        Chrome.SolidOnly = false; Chrome.Refresh(Flyout); string chrome = Chrome.GetState(Flyout); Log.Write("flyout chrome: " + chrome); await Pause();
        Expect(!Flyout.AllowsTransparency && (Environment.OSVersion.Version.Build < 22000 || chrome.Contains("rounded corners")) && (chrome.Contains("system backdrop") || chrome.Contains("solid background")), "the flyout is an ordinary window with corners and backdrop from Windows: " + chrome);
        Chrome.SolidOnly = true; Chrome.Refresh(Flyout); Expect(Chrome.GetState(Flyout).Contains("solid background"), "the solid fallback can be chosen");
        // The open and close transitions run to their end and leave the flyout as it was.
        Flyout.Arrive(true); await Task.Delay(400); Expect(Flyout.IsVisible && Flyout.ContentOpacity == 1, "the opening transition ends fully shown");
        Flyout.Leave(true); await Task.Delay(400); Expect(!Flyout.IsVisible, "the closing transition ends hidden");
        Flyout.ShowAtTray(); await Pause(); Expect(Flyout.IsVisible && Flyout.ContentOpacity == 1 && Flyout.PlacementProblem() == null, "and it opens again, in place");
        string[] pages = ["General", "Shortcuts", "Switches", "Taskbar & Tray", "Scenes", "Links and automation", "About", "Welcome"];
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
        // The page Recording Mode had is the Scenes page, opened on Record.
        Settings.ShowPage("Recording Mode"); await Pause();
        Expect(view.PageName == "Scenes" && view.Editing == Preferences.Record && view.SceneTabs.Select(t => t.Name).SequenceEqual(["Record", "Present", "Focus"]) && view.SceneHeading == "Record turns on" && Settings.HasButton("Reset the Record scene") && !Settings.HasButton("Delete the Record scene"), "the Scenes page opens on Record, which can be reset and not deleted");
        view.LimitText = "soon"; Expect(view.LimitProblem.Length > 0 && Preferences.RecordingMinutes == 0, "a time limit that is not a number is explained and not saved");
        view.LimitText = "45"; Expect(view.LimitProblem == "" && Schema.LoadPreferences(Store, out _).RecordingMinutes == 45, "a valid time limit is saved as it is typed");
        view.LimitText = "0"; Expect(Preferences.RecordingMinutes == 0, "and set back");
        // Scenes: create one, name it, fill it, start it, be refused a second, stop it, delete it; reset a built-in one.
        view.NewScene.Execute(null); await Task.Delay(150);
        var mine = view.Editing;
        Expect(!mine.IsBuiltIn && mine.Name == "New scene" && view.SceneTabs.Count == 4 && view.EditTab?.Id == mine.Id && Schema.LoadPreferences(Store, out _).FindScene("New scene") != null && Settings.HasButton("Delete the New scene scene") && !Settings.HasButton("Reset the New scene scene") && !view.MessageIsProblem, "New scene adds a scene, selects it and saves it");
        view.SceneNameText = "record"; Expect(view.SceneNameProblem.Contains("already") && mine.Name == "New scene", "a name another scene has is refused, with the reason: " + view.SceneNameProblem);
        view.SceneNameText = "Smoke walk"; await Pause();
        Expect(view.SceneNameProblem == "" && mine.Name == "Smoke walk" && view.SceneTabs[3].Name == "Smoke walk" && view.SceneHeading == "Smoke walk turns on" && Schema.LoadPreferences(Store, out _).FindScene("smoke WALK")?.Id == mine.Id, "a scene is renamed as its name is typed, here and in the file");
        Expect(view.RecordingMembers.All(m => !m.Included) && view.RecordingMembers.Count == 10, "a new scene turns nothing on, and every switch is offered");
        view.RecordingMembers.Single(m => m.Id == "keepAwake").Included = true; view.LimitText = "30";
        Expect(mine.Switches.SequenceEqual(["keepAwake"]) && mine.Minutes == 30 && !mine.Countdown && Schema.LoadPreferences(Store, out _).FindScene(mine.Id) is { Minutes: 30 } saved && saved.Switches.SequenceEqual(["keepAwake"]), "its switches and time limit are saved as they are chosen");
        Settings.CaptureAll(Path.Combine(output, "scenes-custom.png"));
        Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.SceneTabs.SequenceEqual(["Record", "Present", "Focus", "Smoke walk"]) && Flyout.PickScene("Smoke walk") && Flyout.RecordCard is { Title: "Smoke walk scene" } mineCard && mineCard.Summary == "Turns on keep awake.", $"the new scene is in the flyout's picker and its card says what it turns on (picker: {string.Join(", ", Flyout.SceneTabs)}; picked '{Flyout.PickedScene}'; card '{Flyout.RecordCard.Title}': {Flyout.RecordCard.Summary})"); await Pause();
        view.ToggleRecording.Execute(null); await Pause(); Coordinator.TakeNote();
        Expect(Coordinator.Journal.RunningScene == mine.Id && Coordinator.Read("keepAwake").Value?.On == true && Coordinator.Pending("keepAwake")?.Owner == mine.Owner && Coordinator.Journal.RecordingEnd is DateTimeOffset mineEnd && mineEnd > DateTimeOffset.UtcNow.AddMinutes(29) && view.RecordingButton == "Stop the Smoke walk scene", "the scene starts from its page, owns what it turned on, and has its time limit");
        Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.Row("keepAwake") is { Caption: "On · Smoke walk scene" } && Flyout.RecordCard.Title == "Smoke walk scene is on" && TrayText.Contains("Smoke walk scene is on") && TrayIconShown?.Kind == TrayKind.Scene, $"the flyout, the switch's row and the tray icon name the scene that is running (tray: '{TrayText}', {TrayIconShown?.Kind})");
        view.Edit(Preferences.Record); view.ToggleRecording.Execute(null); await Pause();
        Expect(view.MessageIsProblem && view.Message.Contains("Smoke walk") && view.Message.Contains("Record") && Coordinator.Journal.RunningScene == mine.Id && Coordinator.Journal.Entries.Count == 1, "starting Record from its page while another scene runs is refused there, and nothing changes: " + view.Message);
        view.Edit(mine); view.DeleteScene.Execute(null);
        Expect(view.MessageIsProblem && !view.IsAsking && Preferences.FindScene(mine.Id) != null, "a scene that is running cannot be deleted");
        var endBefore = Coordinator.Journal.RecordingEnd; view.ExtendRecording.Execute(null);
        Expect(Coordinator.Journal.RecordingEnd > endBefore!.Value.AddMinutes(14), "Fifteen more minutes extends the scene that is running");
        view.ToggleRecording.Execute(null); await Pause();
        Expect(!Coordinator.Journal.Recording && Coordinator.Read("keepAwake").Value?.On == false && Coordinator.Journal.Entries.Count == 0 && view.RecordingButton == "Start the Smoke walk scene", "the scene stops from its page and restores what it turned on");
        // Its shortcut is on the Shortcuts page, by name.
        Settings.ShowPage("Shortcuts"); await Pause();
        Expect(view.Hotkeys.Any(h => h.Id == mine.Owner && h.Name == "Start or stop the Smoke walk scene") && view.Hotkeys[0] is { Id: "recording", Name: "Start or stop the Record scene", Keys: "Ctrl+Alt+R" }, "every scene has a shortcut row, and Record keeps the one Recording Mode had");
        // The countdown is on screen with the flyout closed, and can be cancelled from it.
        Settings.ShowPage("Scenes"); view.Edit(mine); view.Countdown = true; Flyout.Hide(); DismissNotice(); await Pause();
        Expect(mine.Countdown && Schema.LoadPreferences(Store, out _).FindScene(mine.Id)!.Countdown, "the countdown is a setting of the scene");
        ToggleScene(mine.Id, "Ctrl+Alt+9"); await Task.Delay(300);
        Expect(CountdownLeft == 3 && CountingScene == mine && Hud.CountdownCard is { } counting3 && counting3.CountNumber.Text == "3" && counting3.CountTitle.Text == "Smoke walk scene starts" && counting3.CountDetail.Text == "1 change will be applied. Ctrl+Alt+9 cancels." && !Coordinator.Journal.Recording, "the countdown shows on screen with the flyout closed, saying what will start and how to cancel");
        Expect(Feedback(Hud.CountdownCard) == null && Hud.LastAnnounced.StartsWith("Smoke walk scene starts in 3"), "the countdown takes no focus and is announced: " + Feedback(Hud.CountdownCard));
        Inspect.Capture(Hud.CountdownCard!, Path.Combine(output, "feedback-countdown.png"));
        Hud.PressCancel(); await Task.Delay(200);
        Expect(CountdownLeft == null && CountingScene == null && Hud.CountdownCard == null && !Coordinator.Journal.Recording && Coordinator.Journal.Entries.Count == 0, "Cancel on the countdown stops it and nothing is changed");
        ToggleScene(mine.Id, "Ctrl+Alt+9"); await Task.Delay(300); ToggleScene(mine.Id, "Ctrl+Alt+9"); await Task.Delay(200);
        Expect(CountdownLeft == null && Hud.CountdownCard == null && !Coordinator.Journal.Recording, "pressing the scene's shortcut again during the countdown cancels it too");
        ToggleScene(mine.Id); await Task.Delay(3500); Coordinator.TakeNote();
        Expect(Coordinator.Journal.RunningScene == mine.Id && Hud.CountdownCard == null && LastConfirmation is { Title: "Smoke walk scene started", Detail: "1 change applied." }, "left alone, the countdown runs out, the scene starts and that is confirmed");
        ToggleScene(mine.Id); await Pause();
        Expect(!Coordinator.Journal.Recording && Coordinator.Journal.Entries.Count == 0 && LastConfirmation is { Title: "Smoke walk scene stopped" }, "its shortcut stops it again, which is confirmed as well");
        Hud.EndConfirmation(); view.Countdown = false;
        // Deleting asks first, in the page.
        view.DeleteScene.Execute(null); await Pause();
        Expect(view.IsAsking && view.SceneQuestion.Contains("Smoke walk") && Settings.HasButton("Delete it") && Settings.HasButton("Keep it as it is") && Preferences.FindScene(mine.Id) != null, "deleting a scene asks first");
        Settings.CaptureAll(Path.Combine(output, "scenes-delete.png"));
        view.CancelSceneAction.Execute(null); Expect(!view.IsAsking && Preferences.FindScene(mine.Id) != null, "Keep it leaves the scene");
        Preferences.Hotkeys[mine.Owner] = "Ctrl+Shift+F7"; view.DeleteScene.Execute(null); view.ConfirmSceneAction.Execute(null); await Pause();
        Expect(Preferences.FindScene(mine.Id) == null && !Preferences.Hotkeys.ContainsKey(mine.Owner) && view.SceneTabs.Count == 3 && view.Editing == Preferences.Record && Preferences.CurrentScene == "record" && Schema.LoadPreferences(Store, out _).AllScenes().Count == 3 && !view.MessageIsProblem, "Delete it removes the scene and its shortcut, and the page and the picker go back to Record");
        Flyout.ShowAtTray(); await Pause(); Expect(Flyout.SceneTabs.Length == 3 && Flyout.PickedScene == "Record", "and it is gone from the flyout");
        // Many scenes: the picker wraps onto more rows instead of squeezing or running off the edge.
        for (int n = 1; n <= 6; n++) Preferences.AddScene("Scene number " + n);
        Flyout.Refresh(); await Task.Delay(150);
        Expect(Flyout.SceneTabs.Length == 9 && Flyout.SceneRows == 3 && Flyout.SceneOverflow.Count == 0, $"nine scenes wrap onto three rows inside the picker ({Flyout.SceneRows} rows; {string.Join("; ", Flyout.SceneOverflow)})");
        Flyout.CaptureAll(Path.Combine(output, "flyout-many-scenes.png"));
        foreach (var extra in Preferences.Scenes.Where(x => !x.IsBuiltIn).ToArray()) Preferences.DeleteScene(extra.Id);
        SavePreferences(); Flyout.Refresh(); await Pause(); Expect(Flyout.SceneTabs.Length == 3 && Flyout.SceneRows == 1, "and back to one row");
        // A built-in scene can be changed and put back.
        view.Edit(Preferences.FindScene("focus")!);
        view.RecordingMembers.Single(m => m.Id == "darkMode").Included = true; view.LimitText = "20";
        Expect(Preferences.FindScene("focus") is { Minutes: 20 } changed && changed.Switches.Contains("darkMode") && Settings.HasButton("Reset the Focus scene"), "a built-in scene can be changed");
        view.ResetScene.Execute(null); Expect(view.IsAsking && view.SceneConfirmText == "Reset it", "resetting asks first"); view.ConfirmSceneAction.Execute(null); await Pause();
        Expect(Preferences.FindScene("focus") is { Minutes: 0 } reset && reset.Switches.SequenceEqual(Scene.Default("focus").Switches) && view.LimitText == "0" && view.RecordingMembers.Single(m => m.Id == "darkMode").Included == false && Schema.LoadPreferences(Store, out _).FindScene("focus")!.Switches.Count == 3, "Reset it puts the scene back to how it comes, here and in the file");
        view.Edit(Preferences.Record);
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
        Expect(Settings.PressKey(System.Windows.Input.Key.R, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Alt) && shortcut.Listening && shortcut.Problem.Contains("Record scene"), "a shortcut Poise already uses is refused: " + shortcut.Problem);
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
        OpenSettings("Scenes"); await Task.Delay(200); Settings!.Capture(Path.Combine(output, "settings.png"));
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
            foreach (string choice in new[] { "Compact", "List" })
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
            OpenSettings("Scenes"); await Pause();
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
            // On-screen feedback in this theme: the confirmation, the countdown, both kinds of problem card, the
            // keyboard-lock window with some progress, and the tray menu. Each goes through the same view checks.
            Flyout.Hide(); await Pause();
            Hud.Confirm(Confirmations.Switch("microphone", true, "Ctrl+Alt+M")); await Task.Delay(120);
            Inspect.Capture(Hud.Confirmation!, Path.Combine(output, theme, "feedback-confirmation.png")); themeProblems.AddRange(Inspect.All(Hud.Confirmation!, $"confirmation, {theme}", out _));
            Hud.Confirm(Confirmations.SceneStopped("Present", timeLimit: true)); await Task.Delay(120);
            Inspect.Capture(Hud.Confirmation!, Path.Combine(output, theme, "feedback-confirmation-off.png")); themeProblems.AddRange(Inspect.All(Hud.Confirmation!, $"confirmation of something turned off, {theme}", out _));
            Hud.EndConfirmation();
            Hud.Countdown(Confirmations.CountdownTitle("Record"), Confirmations.CountdownDetail(4, "Ctrl+Alt+R"), 3, () => { }); await Task.Delay(120);
            Inspect.Capture(Hud.CountdownCard!, Path.Combine(output, theme, "feedback-countdown.png")); themeProblems.AddRange(Inspect.All(Hud.CountdownCard!, $"countdown, {theme}", out int countControls)); controls += countControls;
            Expect(countControls == 1, "the countdown has one control, Cancel");
            Hud.EndCountdown();
            Hud.Consent(new LinkAsk("scene-start/present", "A link wants to start the Present scene", "It turns on hide desktop icons, pointer spotlight, keep awake, mute alert sounds and mute microphone. It stops by itself after 45 min.", []), true, "Ctrl+Alt+L", TimeSpan.FromMilliseconds(40), (_, _) => { }); await Task.Delay(160);
            Inspect.Capture(Hud.ConsentCard!, Path.Combine(output, theme, "feedback-consent.png")); themeProblems.AddRange(Inspect.All(Hud.ConsentCard!, $"consent card, {theme}", out int consentControls)); controls += consentControls;
            Expect(consentControls == 3 && Hud.ConsentCard!.ConsentAllow.IsEnabled, "the consent card has three controls: Always allow this action, Don't allow and Allow once");
            Hud.Consent(new LinkAsk("on/microphone", "A link wants to mute the microphone", "You can undo it with Restore in Poise.", []), false, null, TimeSpan.FromSeconds(30), (_, _) => { }); await Task.Delay(120);
            Inspect.Capture(Hud.ConsentCard!, Path.Combine(output, theme, "feedback-consent-waiting.png")); themeProblems.AddRange(Inspect.All(Hud.ConsentCard!, $"consent card before Allow is available, {theme}", out _));
            Hud.EndConsent();
            Hud.Problem("Hide Taskbar could not be restored", "Hide Taskbar: The Windows taskbar is unavailable in this desktop session. Poise will try again in a minute.", () => { }, () => { }, null); await Task.Delay(120);
            Inspect.Capture(Hud.ProblemCard!, Path.Combine(output, theme, "feedback-problem.png")); themeProblems.AddRange(Inspect.All(Hud.ProblemCard!, $"problem card, {theme}", out int cardControls)); controls += cardControls;
            Expect(cardControls == 3, "a card that waits has three controls: Retry now, Details and Dismiss");
            Hud.Problem("Poise needs your attention", "A poise:// link was refused: Links cannot lock the keyboard.", null, () => { }, null); await Task.Delay(120);
            Inspect.Capture(Hud.ProblemCard!, Path.Combine(output, theme, "feedback-notice.png")); themeProblems.AddRange(Inspect.All(Hud.ProblemCard!, $"notice card, {theme}", out _));
            Hud.DismissProblem();
            var lockShown = new KeyboardLockWindow(() => { }); lockShown.Place(); lockShown.ShowProgress(2, announce: false); await Task.Delay(120);
            Inspect.Capture(lockShown, Path.Combine(output, theme, "keyboard-lock.png")); themeProblems.AddRange(Inspect.All(lockShown, $"keyboard-lock window, {theme}", out _));
            lockShown.Close();
            TrayMenu.Open(); await Task.Delay(250);
            if (TrayMenu.Menu.IsOpen) { themeProblems.AddRange(Inspect.Popup(TrayMenu.Menu, $"tray menu, {theme}")); Inspect.CaptureElement(TrayMenu.Menu, Path.Combine(output, theme, "tray-menu.png"), 8); }
            else themeProblems.Add($"tray menu, {theme}: it did not open");
            TrayMenu.Menu.IsOpen = false; await Pause();
            Flyout.ShowAtTray(); await Pause();
        }
        ThemeOverride = null; ApplyTheme();
        foreach (string line in themeProblems.Distinct()) Log.Write("view check: " + line);
        Expect(themeProblems.Count == 0, $"{themeProblems.Distinct().Count()} problems in the views (default styles, colours outside the theme, small text, keyboard reach, accessible names): " + string.Join("; ", themeProblems.Distinct().Take(12)));
        Expect(controls > 300, "the view checks looked at the controls: " + controls);
        // --- The tray: its picture, its tooltip and its menu ---
        // The icon is drawn for each state, for a dark and a light taskbar, at the sizes Windows asks for from
        // 100% to 300%. Every one has something on it, and no two states look the same.
        var drawn = new Dictionary<(TrayKind, bool, int), byte[]>();
        foreach (TrayKind kind in Enum.GetValues<TrayKind>()) foreach (bool light in new[] { false, true }) foreach (int size in new[] { 16, 20, 24, 32, 48 })
        {
            using var drawing = TrayIcons.Draw(kind, light, size);
            string file = Path.Combine(output, "tray", $"{kind.ToString().ToLowerInvariant()}-{(light ? "light" : "dark")}-{size}.png"); Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            drawing.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            var pixels = new byte[size * size * 4]; var bits = drawing.LockBits(new(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            System.Runtime.InteropServices.Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length); drawing.UnlockBits(bits);
            drawn[(kind, light, size)] = pixels;
            int inked = Enumerable.Range(0, size * size).Count(i => pixels[i * 4 + 3] > 128);
            Expect(drawing.Width == size && inked > size * size / 8 && inked < size * size * 9 / 10, $"the {kind} tray icon at {size} pixels has a mark on a clear ground ({inked} of {size * size} pixels)");
            using var icon = TrayIcons.Icon(kind, light, size); Expect(icon.Width == size, $"and makes an icon of that size ({icon.Width})");
        }
        foreach (bool light in new[] { false, true }) foreach (int size in new[] { 16, 32 })
        {
            var kinds = Enum.GetValues<TrayKind>();
            for (int i = 0; i < kinds.Length; i++) for (int j = i + 1; j < kinds.Length; j++)
            {
                byte[] a = drawn[(kinds[i], light, size)], b = drawn[(kinds[j], light, size)];
                int differing = Enumerable.Range(0, size * size).Count(k => Math.Abs(a[k * 4 + 3] - b[k * 4 + 3]) > 96 || (a[k * 4 + 3] > 128 && b[k * 4 + 3] > 128 && (Math.Abs(a[k * 4] - b[k * 4]) > 64 || Math.Abs(a[k * 4 + 1] - b[k * 4 + 1]) > 64 || Math.Abs(a[k * 4 + 2] - b[k * 4 + 2]) > 64)));
                Expect(differing >= size * size / 20, $"at {size} pixels the {kinds[i]} and {kinds[j]} icons differ in shape, not only in colour ({differing} pixels)");
            }
            int shade = Enumerable.Range(0, size * size).Count(k => drawn[(TrayKind.Idle, light, size)][k * 4 + 3] > 128 && drawn[(TrayKind.Idle, light, size)][k * 4] > 128);
            Expect(light ? shade == 0 : shade > 0, $"the icon is drawn {(light ? "dark for a light taskbar" : "light for a dark taskbar")}");
        }
        Expect(TrayIconShown is { Kind: TrayKind.Idle } shownIdle && shownIdle.Size >= 16 && TrayText == "Poise", $"with nothing going on the tray shows the plain icon and says Poise ({TrayIconShown}, '{TrayText}')");
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "retiredSwitch", Phase = "applied", Error = "This version of Poise cannot restore this change." }); Refresh(); UpdateTray();
        Expect(TrayIconShown?.Kind == TrayKind.Attention && TrayText == "Poise · 1 change needs restoring", $"a change that needs restoring shows on the tray icon and in its tooltip ('{TrayText}')");
        Preferences.TrayStatus = false; UpdateTray(); Expect(TrayIconShown?.Kind == TrayKind.Idle && TrayText.Contains("needs restoring"), "with the setting off the icon stays plain and the tooltip still says it");
        Preferences.TrayStatus = true; UpdateTray();
        // The recovery list in Settings: every pending change, what it is, who turned it on, when, and what can be done.
        Coordinator.Journal.Entries.Add(new JournalEntry { Switch = "recordingResolution", Owner = "recording", Phase = "applied", Before = new("display", "a", false), After = new("display", "b", true), Created = DateTimeOffset.UtcNow.AddSeconds(-270), Error = "The primary monitor identity changed. Its mode was not modified." });
        Expect(Coordinator.Set("keepAwake", true, minutes: 30) == null, "a healthy change to list");
        OpenSettings("General"); await Task.Delay(200); view = Settings!.View;
        Expect(view.Pending.Count == 3 && view.PendingSummary.StartsWith("3 changes"), "the recovery list has every pending change");
        Expect(view.Pending.Single(x => x.Id == "recordingResolution") is { Name: "Display resolution", NeedsAttention: true, HasSettingsLink: true, CanOpen: false } resolutionRow && resolutionRow.Line == "Record scene · Changed 5 min ago · Needs restoring" && Settings.HasButton("Try again Display resolution") && Settings.HasButton("Forget Display resolution") && Settings.HasButton("Open Windows Settings for Display resolution"), "a failed display change says who made it and when, and offers Try again, Forget and Windows Settings: " + view.Pending.Single(x => x.Id == "recordingResolution").Line);
        Expect(view.Pending.Single(x => x.Id == "keepAwake") is { NeedsAttention: false, CanOpen: true } healthy && healthy.Line.StartsWith("Turned on by you · Changed just now · Ends in 30 min") && Settings.HasButton("Restore Keep Awake now") && Settings.HasButton("Keep Awake options") && !Settings.HasButton("Forget Keep Awake"), "a healthy change says when it ends and offers Restore now and its options: " + view.Pending.Single(x => x.Id == "keepAwake").Line);
        Expect(view.Pending.Single(x => x.Id == "retiredSwitch") is { Name: "retiredSwitch", CanOpen: false, HasSettingsLink: false } && Settings.HasButton("Try again retiredSwitch") && Settings.HasButton("Forget retiredSwitch"), "a change this version does not know is listed like the rest");
        foreach (string theme in Skin.Themes) { ThemeOverride = theme; ApplyTheme(); await Task.Delay(120); Settings.CaptureAll(Path.Combine(output, theme, "settings-recovery.png")); themeProblems.AddRange(Inspect.All(Settings, $"Settings, recovery list, {theme}", out _)); }
        ThemeOverride = null; ApplyTheme();
        Expect(themeProblems.Count == 0, "the recovery list: " + string.Join("; ", themeProblems.Distinct().Take(8)));
        view.Pending.Single(x => x.Id == "keepAwake").Retry.Execute(null); await Pause();
        Expect(Coordinator.Read("keepAwake").Value?.On == false && view.Pending.Count == 2 && !view.MessageIsProblem, "Restore now puts that one change back");
        view.Pending.Single(x => x.Id == "recordingResolution").Forget.Execute(null); view.Pending.Single(x => x.Id == "recordingResolution").Confirm.Execute(null); await Pause();
        Expect(view.Pending.Count == 1 && !Coordinator.Owns("recordingResolution"), "Forget, once confirmed, drops the record");
        // The tray menu, as UI Automation sees it and as the keyboard uses it.
        TrayMenu.Open(); await Task.Delay(300);
        Expect(TrayMenu.Menu.IsOpen, "the tray menu opens");
        var menuPeer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(TrayMenu.Menu)!; menuPeer.ResetChildrenCache();
        var lines = (menuPeer.GetChildren() ?? []).Where(x => x.GetAutomationControlType() == System.Windows.Automation.Peers.AutomationControlType.MenuItem).ToList();
        Expect(menuPeer.GetAutomationControlType() == System.Windows.Automation.Peers.AutomationControlType.Menu && menuPeer.GetName() == "Poise" && lines.Select(x => x.GetName()).SequenceEqual(["Open Poise", "Start Record scene", "Restore everything, 1 change", "Settings", "Quit Poise"]), "UI Automation sees a menu named Poise with its five lines: " + string.Join(" | ", lines.Select(x => x.GetName())));
        Expect(lines.All(x => x.IsEnabled() && x.IsKeyboardFocusable() && x.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) != null), "every line can be reached and invoked");
        var firstLine = TrayMenu.Menu.Items.OfType<System.Windows.Controls.MenuItem>().First(); var nextLine = TrayMenu.Menu.Items.OfType<System.Windows.Controls.MenuItem>().Skip(1).First();
        string menuKeys;
        if (firstLine.IsKeyboardFocusWithin || firstLine.Focus())
        {
            firstLine.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(firstLine)!, 0, System.Windows.Input.Key.Down) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent }); await Pause();
            Expect(nextLine.IsKeyboardFocusWithin || nextLine.IsHighlighted, "the Down arrow moves to the next line of the tray menu");
            menuKeys = "exercised";
        }
        else menuKeys = "not exercised: the menu could not take keyboard focus in this session";
        Log.Write("tray menu keyboard: " + menuKeys);
        ((System.Windows.Automation.Provider.IInvokeProvider)lines[3].GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke(); await Task.Delay(300);
        Expect(!TrayMenu.Menu.IsOpen && Settings is { IsVisible: true }, "invoking Settings closes the menu and opens Settings");
        // What Windows Forms asks for when the icon is right-clicked or its menu is called from the keyboard.
        TrayAsk!.Show(System.Windows.Forms.Cursor.Position); await Task.Delay(400);
        Expect(TrayMenu.Menu.IsOpen && !TrayAsk.Visible, "a request for the icon's menu opens the themed one, and Windows' own never shows");
        TrayMenu.Menu.IsOpen = false; await Pause();
        Preferences.FindScene("focus")!.Switches = ["keepAwake"];
        Expect(Coordinator.StartScene("focus") == null && Coordinator.Journal.RunningScene == "focus", "a scene to show in the menu"); Coordinator.TakeNote(); UpdateTray(); TrayMenu.Fill();
        var filled = TrayMenu.Menu.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
        Expect((filled[1].Header as string) == "Stop Focus scene" && filled[1].InputGestureText.StartsWith("0:0") && filled[2].InputGestureText.EndsWith("changes") && TrayText.Contains("Focus scene is on"), $"while a scene runs the menu offers to stop it and says how long it has run ('{filled[1].Header}', '{filled[1].InputGestureText}', '{filled[2].InputGestureText}')");
        TrayCommand("scene"); await Pause(); Expect(!Coordinator.Journal.Recording && Coordinator.Read("keepAwake").Value?.On == false, "Stop from the tray menu stops the scene");
        Preferences.ResetScene("focus"); SavePreferences();
        TrayCommand("restore"); await Pause(); Expect(Coordinator.Journal.Entries.Count == 1, "Restore everything from the tray menu restores what it can");
        Expect(Coordinator.Forget("retiredSwitch") == null && TrayIconShown?.Kind == TrayKind.Idle, "and the icon goes back when nothing is waiting"); DismissNotice(); hud?.DismissProblem(); Hud.EndConfirmation();
        // New settings are saved like the rest.
        view.Confirmations = false; view.TrayStatus = false;
        Expect(Schema.LoadPreferences(Store, out _) is { Confirmations: false, TrayStatus: false } && Settings!.HasButton("Quit Poise"), "Confirm changes on screen and Show status on the tray icon are saved as they change");
        view.Confirmations = true; view.TrayStatus = true;
        // Kept apps: the picker and the chips show the name people know an app by, and store its process name.
        Settings!.ShowPage("Scenes"); await Pause(); view.RefreshRunningApps();
        string keptCheck = "no app with a window was running";
        if (view.RunningApps.FirstOrDefault() is { } runningApp)
        {
            view.PickedApp = runningApp; view.AddPicked.Execute(null); await Pause();
            Expect(Preferences.KeptApps.Contains(runningApp.Process) && view.KeptApps.Single(k => k.Name == runningApp.Process) is { } chip && chip.Shown == runningApp.Name && Settings.HasButton("Remove " + runningApp.Name) && (runningApp.Name == runningApp.Process || Preferences.AppNames[runningApp.Process] == runningApp.Name) && !view.RunningApps.Any(r => r.Process == runningApp.Process), $"a running app is added by its name ({runningApp.Name}) and kept by its process name ({runningApp.Process})");
            Settings.CaptureAll(Path.Combine(output, "kept-apps.png"));
            view.KeptApps.Single(k => k.Name == runningApp.Process).Remove.Execute(null); await Pause();
            Expect(!Preferences.KeptApps.Contains(runningApp.Process) && !Preferences.AppNames.ContainsKey(runningApp.Process), "and removed again, with its name");
            keptCheck = $"{runningApp.Process} as '{runningApp.Name}'{(runningApp.HasPicture ? ", with its icon" : ", without an icon")}";
        }
        Log.Write("kept apps: " + keptCheck);
        // Displays: the backdrop and the spotlight go where they are told, and to the primary display when the chosen one is gone.
        var displays = Screens.All(); var primaryDisplay = displays.FirstOrDefault(d => d.Primary) ?? displays[0];
        Flyout.ShowDetail("backdrop"); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.DisplayChoices.Take(3).SequenceEqual(["All displays", "The primary display", "The display the pointer is on"]) && Flyout.DisplayChoice == "All displays", "the backdrop's options offer which displays to cover: " + string.Join(" | ", Flyout.DisplayChoices));
        Expect(Flyout.ChooseDisplay("The primary display") && Preferences.BackdropDisplay == "Primary" && Schema.LoadPreferences(Store, out _).BackdropDisplay == "Primary", "choosing one saves it");
        Expect(Coordinator.Set("backdrop", true) == null && overlays["backdrop"].Covered.SequenceEqual([primaryDisplay.Name]) && Coordinator.TakeNote() == null, "the backdrop covers only the primary display");
        Preferences.BackdropDisplay = "Pointer"; RefreshOverlays(); Expect(overlays["backdrop"].Covered.Count == 1, "or only the display with the pointer");
        Preferences.BackdropDisplay = "All"; RefreshOverlays(); Expect(overlays["backdrop"].Covered.Count == displays.Count, "or all of them");
        Expect(Coordinator.Set("backdrop", false) == null, "backdrop off");
        Preferences.BackdropDisplay = "Chosen"; Preferences.BackdropDisplayName = @"\\.\DISPLAY77";
        Expect(Coordinator.Set("backdrop", true) == null && overlays["backdrop"].Covered.SequenceEqual([primaryDisplay.Name]) && (Coordinator.TakeNote() ?? "").Contains("not connected"), "a chosen display that is not connected falls back to the primary display, and says so");
        Flyout.ShowDetail("backdrop"); Flyout.ShowAtTray(); await Pause();
        Expect(Flyout.DisplayChoice.StartsWith("Not connected") && Preferences.BackdropDisplayName == @"\\.\DISPLAY77", "the options page shows that the chosen display is missing, and the choice is kept: " + Flyout.DisplayChoice);
        foreach (string theme in Skin.Themes)
        {
            ThemeOverride = theme; ApplyTheme(); await Pause();
            Flyout.DisplayCombo.IsDropDownOpen = true; await Task.Delay(150);
            if (Flyout.DisplayCombo.Template.FindName("PART_Popup", Flyout.DisplayCombo) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement shown }) themeProblems.AddRange(Inspect.Popup(shown, $"display list, {theme}"));
            Flyout.DisplayCombo.IsDropDownOpen = false; Flyout.CaptureAll(Path.Combine(output, theme, "options-backdrop-displays.png")); themeProblems.AddRange(Inspect.All(Flyout, $"backdrop options with a missing display, {theme}", out _));
        }
        ThemeOverride = null; ApplyTheme();
        Expect(Coordinator.Set("backdrop", false) == null && Flyout.ChooseDisplay("All displays") && Preferences.BackdropDisplay == "All", "and put back to all displays");
        Flyout.ShowDetail("spotlight"); await Pause();
        Expect(Flyout.ChooseDisplay("The display the pointer is on") && Preferences.SpotlightDisplay == "Pointer" && Coordinator.Set("spotlight", true) == null && overlays["spotlight"].Covered.Count == 1 && Coordinator.Set("spotlight", false) == null && Flyout.ChooseDisplay("All displays"), "the spotlight has the same choice, kept separately");
        Coordinator.TakeNote(); DismissNotice(); Flyout.ShowHome(); await Pause();
        Expect(themeProblems.Count == 0, "the display choice: " + string.Join("; ", themeProblems.Distinct().Take(8)));
        // No raw system error is a caption: every switch that cannot be read says why in a sentence, and what
        // Windows said, when that was different, is on its options page under Details.
        string plain = ""; Flyout.ShowAtTray(); await Pause();
        foreach (var d in Catalog.All)
        {
            var state = State(d.Id); if (state.Ok) continue;
            Expect(!SystemErrors.LooksRaw(state.Error!.Message), $"{d.Id} says why it is unavailable in a sentence, not a system error: {state.Error.Message}");
            if (state.Error.Detail == null) continue;
            Flyout.ShowDetail(d.Id); await Pause();
            Expect(Flyout.ReasonDetail == state.Error.Detail, $"{d.Id}'s options page keeps what Windows said under Details");
            plain += $"{d.Id}: '{state.Error.Message}' (Windows said: {state.Error.Detail}); ";
        }
        Log.Write("plain error sentences: " + (plain.Length > 0 ? plain : "no switch on this PC failed with a system error"));
        Flyout.ShowHome(); Flyout.ShowAtTray(); await Pause();
        // The knob of a toggle is on the side that matches its state, and slides there when motion is on.
        if (Flyout.KnobOf("keepAwake") is { } knob)
        {
            Expect(Knob.Offset(knob) == 0, "a switch that is off has its knob at the left");
            Expect(Flyout.PressToggle("keepAwake"), "on"); await Pause();
            Expect(Knob.Offset(Flyout.KnobOf("keepAwake")!) == 18, $"turning it on puts the knob at the right ({Knob.Offset(Flyout.KnobOf("keepAwake")!)})");
            Knob.Move(knob, false, animate: true, milliseconds: 900); await Task.Delay(200); double midway = Knob.Offset(knob); await Task.Delay(1100);
            Expect(midway > 0 && midway < 18 && Knob.Offset(knob) == 0, $"with motion on, the knob slides rather than jumps (part-way at {midway:0.0}, then {Knob.Offset(knob)})");
            Knob.Move(knob, true, animate: false); Expect(Knob.Offset(knob) == 18 && Flyout.PressToggle("keepAwake"), "off"); await Pause();
            Expect(Knob.Offset(Flyout.KnobOf("keepAwake")!) == 0 && Coordinator.Journal.Entries.Count == 0, "and back");
        }
        else Expect(false, "the Keep Awake toggle has a knob");
        DismissNotice();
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
        Store.Save("smoke-result.json", new { ok = true, switches = Catalog.All.Length, linkGuard, cached = states.Ids.Count(), chrome, controls, runningApps = running, keptApps = keptCheck, trayMenuKeyboard = menuKeys, consentKeyboard = consentKeys, architecture, displays = displays.Count, plainErrors = plain }); Quit();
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
    void DisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { RefreshOverlays(); UpdateTray(); Say(NoticeKind.Info, "Display configuration changed. Screen overlays were refreshed."); });
    void UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Dispatcher.BeginInvoke(() => ApplyTheme(true));
    public static string? Arg(string[] args, string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    public void ApplyTheme(bool systemChanged = false)
    {
        bool systemLight; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) systemLight = k?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        // High contrast always wins over the user's choice. Its colours are Windows' own and can change while
        // the theme's name does not, so a change reported by Windows re-reads them.
        string theme = ThemeOverride ?? Skin.Choose(Preferences.Theme, SystemParameters.HighContrast, systemLight);
        if (theme != Skin.Current || (systemChanged && theme == "Contrast")) Skin.Apply(this, theme);
        // The taskbar's own colour may have changed with it, and the tray icon is drawn for that colour.
        if (systemChanged) UpdateTray();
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
    public void Toggle(string id, string? shortcut = null)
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
        string? error = Coordinator.Set(id, on, minutes: Preferences.Minutes.GetValueOrDefault(id), until: end);
        ReportChange(error);
        if (error == null) Confirm(Confirmations.Switch(id, on, shortcut));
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
    // The seconds left before a scene starts, while it is counting down.
    public int? CountdownLeft { get; private set; }
    readonly Dictionary<string, DateTimeOffset> nextUntil = [];
    public void Until(string id, DateTime end)
    {
        if (Coordinator.Owns(id)) { nextUntil.Remove(id); Report(Coordinator.SetDeadlineUntil(id, end), "Until " + end.ToString("g")); }
        else { nextUntil[id] = end; Say(NoticeKind.Info, $"The next time you turn this on, it stays on until {end:g}."); }
    }
    // The scene whose countdown is running, if one is.
    public Scene? CountingScene { get; private set; }
    // Starts or stops a scene the way the user does it: with its countdown, and stopping what is running.
    // With no scene named, it is the one that is running, or else the one picked in the flyout. shortcut is the
    // keys that asked, when a shortcut did.
    public async void ToggleScene(string? id = null, string? shortcut = null)
    {
        if (closing) return;
        if (counting) { countdown?.Cancel(); return; }
        var journal = Coordinator.Journal;
        var scene = id == null ? Coordinator.RunningScene ?? Preferences.SelectedScene() : Preferences.AllScenes().FirstOrDefault(s => s.Id == id);
        if (journal.Recording)
        {
            // Another scene's shortcut or button while one runs: refused by name, and the running one goes on.
            if (scene != null && journal.RunningScene != scene.Id) { Report(Coordinator.StartScene(scene.Id)); return; }
            string name = Coordinator.RunningSceneName ?? "The"; string? stopError = Coordinator.StopScene();
            Report(stopError); if (stopError == null) Confirm(Confirmations.SceneStopped(name));
            return;
        }
        if (scene == null) { Say(NoticeKind.Error, "That scene no longer exists."); return; }
        counting = true; CountingScene = scene; countdown = new();
        try
        {
            if (scene.Countdown)
            {
                shortcut ??= Preferences.Hotkeys.GetValueOrDefault(scene.Owner);
                for (int i = 3; i > 0; i--)
                {
                    CountdownLeft = i; Say(NoticeKind.Info, $"{scene.Name} scene starts in {i}   ·   Choose Cancel to stop");
                    ShowCountdown(scene, i, shortcut);
                    await Task.Delay(1000, countdown.Token);
                }
            }
            CountdownLeft = null; EndCountdown();
            if (closing) return;
            string? error = Coordinator.StartScene(scene.Id);
            ReportChange(error);
            if (error == null) Confirm(Confirmations.SceneStarted(scene.Name, journal.Entries.Count(e => e.Owner == scene.Owner)));
        }
        catch (OperationCanceledException) { Say(NoticeKind.Info, $"{scene.Name} scene cancelled. Nothing was changed."); }
        catch (Exception ex) { Say(NoticeKind.Error, ex.Message); }
        finally { counting = false; CountingScene = null; CountdownLeft = null; EndCountdown(); countdown.Dispose(); countdown = null; Updated?.Invoke(); }
    }
    // Recording Mode is the Record scene; this is what Alt-click on the tray icon and older callers use.
    public void ToggleRecording() => ToggleScene();
    // scene: on the Scenes page, the scene to show (by identifier).
    public void OpenSettings(string page = "General", string? scene = null)
    {
        if (Settings == null) { Settings = new SettingsWindow(this); Settings.Closed += (_, _) => Settings = null; }
        Settings.ShowPage(page);
        if (scene != null && Preferences.AllScenes().FirstOrDefault(x => x.Id == scene) is { } wanted) Settings.View.Edit(wanted);
        Settings.Show(); Settings.Activate();
    }
    internal string TrayText => tray?.Text ?? "";
    internal Forms.ContextMenuStrip? TrayAsk => tray?.ContextMenuStrip;
    // The icon itself is still the Windows Forms one. Its picture is drawn here to show state, and its menu is
    // a themed WPF menu: the empty strip below exists only so that Windows Forms tells us when a menu is wanted,
    // by right-click or from the keyboard, and is cancelled before it shows.
    void CreateTray()
    {
        tray = new Forms.NotifyIcon { Visible = false, Text = "Poise" };
        UpdateTray(); tray.Visible = true;
        trayMenu = new TrayMenu(this, TrayCommand);
        var asked = new Forms.ContextMenuStrip();
        asked.Opening += (_, e) => { e.Cancel = true; Dispatcher.BeginInvoke(() => { if (!closing) trayMenu.Open(); }); };
        tray.ContextMenuStrip = asked;
        tray.MouseClick += (_, e) => { if (e.Button != Forms.MouseButtons.Left) return; if ((Forms.Control.ModifierKeys & Forms.Keys.Alt) != 0) ToggleScene(); else if (Flyout.IsVisible) Flyout.Dismiss(); else if (!Flyout.ClosedJustNow) Flyout.ShowAtTray(); };
    }
    internal TrayMenu TrayMenu => trayMenu!;
    void TrayCommand(string id)
    {
        if (closing) return;
        switch (id)
        {
            case "open": Flyout.ShowAtTray(); break;
            case "scene": ToggleScene(); break;
            case "restore": RestoreEverything(); break;
            case "settings": OpenSettings(); break;
            case "quit": Quit(); break;
        }
    }
    // Restore everything, as the flyout's footer, Settings and the tray menu do it.
    public string? RestoreEverything()
    {
        if (closing) return null;
        int held = Coordinator.Journal.Entries.Select(e => e.Switch).Distinct().Count();
        string? error = Coordinator.RestoreAll(); Report(error, "Everything restored.");
        if (error == null && held > 0) Confirm(Confirmations.Restored(held));
        return error;
    }
    // The tooltip always says what is going on. The picture does too, unless the user turned that off; it is
    // redrawn only when what it shows, the taskbar's colour or the icon size changes.
    void UpdateTray()
    {
        if (tray == null) return;
        var journal = Coordinator.Journal;
        string text = TrayState.Text(journal, Coordinator.RunningSceneName, DateTimeOffset.UtcNow);
        if (tray.Text != text) tray.Text = text;
        var wanted = (TrayState.Of(journal, Preferences.TrayStatus), TrayIcons.LightTaskbar(), Native.SmallIconSize());
        if (trayIcon == wanted) return;
        try { var old = tray.Icon; tray.Icon = TrayIcons.Icon(wanted.Item1, wanted.Item2, wanted.Item3); old?.Dispose(); trayIcon = wanted; }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or ArgumentException or InvalidOperationException)
        {
            // Without a drawn icon the application's own is used; the tooltip still carries the state.
            Log.Write("tray icon: " + ex.Message);
            if (tray.Icon == null) { using var exe = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!); tray.Icon = exe is null ? System.Drawing.SystemIcons.Application : (System.Drawing.Icon)exe.Clone(); }
            trayIcon = wanted;
        }
    }
    public void RefreshTray() => UpdateTray();
    internal (TrayKind Kind, bool Light, int Size)? TrayIconShown => trayIcon;
    public List<string> RegisterHotkeys()
    {
        if (hotkeyWindow == null) { hotkeyWindow = new HwndSource(new HwndSourceParameters("Poise hotkeys") { ParentWindow = (nint)(-3) }); hotkeyWindow.AddHook(HotkeyMessage); }
        foreach (int id in hotkeys.Keys) Native.UnregisterHotKey(hotkeyWindow.Handle, id); hotkeys.Clear();
        var errors = new List<string>(); int next = 1; HotkeyProblems.Clear();
        foreach (var pair in Preferences.Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(pair.Value)) continue;
            // The shortcut of a scene that no longer exists (deleted here, or by another version) does nothing.
            if (Scene.IsOwner(pair.Key) && Preferences.AllScenes().All(x => x.Owner != pair.Key)) continue;
            if (!Commands.TryHotkey(pair.Value, out uint modifiers, out uint key)) { HotkeyProblems[pair.Key] = $"{pair.Value} cannot be used. {Commands.HotkeyProblem(pair.Value)}"; errors.Add($"{Commands.HotkeyAction(pair.Key, Preferences)} ({pair.Value}): {Commands.HotkeyProblem(pair.Value)}"); continue; }
            if (!Native.RegisterHotKey(hotkeyWindow.Handle, next, modifiers | 0x4000, key)) { HotkeyProblems[pair.Key] = $"{pair.Value} is already used by Windows or another app."; errors.Add($"{Commands.HotkeyAction(pair.Key, Preferences)}: {pair.Value} is already used by Windows or another app."); }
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
        if (msg == 0x312 && hotkeys.TryGetValue((int)w, out string? id))
        {
            handled = true; string keys = Preferences.Hotkeys.GetValueOrDefault(id, "");
            // A scene's shortcut is saved under the scene's owner name ("recording" for Record).
            if (Scene.IsOwner(id)) ToggleScene(Scene.IdOf(id), keys); else if (id == "panel") { if (hud?.FocusConsent() != true) Flyout.ShowAtTray(); } else Toggle(id, keys);
        }
        return 0;
    }
    // --- Links (S2) ---
    // Every poise:// link comes through Execute. It is counted, parsed and checked against what a link may
    // never do, and then the gate decides: run it, ask first, or refuse. See LinkGate and LinkConsent.
    LinkGate links = new();
    internal LinkGate Links => links;
    // What an administrator has restricted. Read once at startup (ReadPolicy); the smoke walk sets it directly.
    public PolicySettings Policy => Coordinator.Policy;
    public string LinkMode => Policy.EffectiveLinkMode(Preferences);
    // Puts a policy in force and shows it everywhere. Startup does this with what the registry says; the
    // smoke walk calls it with each policy in turn.
    internal void ApplyPolicy(PolicySettings policy)
    {
        Coordinator.Policy = policy;
        hud?.EndConsent(); links = new LinkGate();
        Settings?.View.RefreshPolicy(); Flyout.Rebuild(); UpdateTray(); Updated?.Invoke();
    }
    // For the smoke walk: what was last said about a link that was not run.
    internal string LastLinkRefusal { get; private set; } = "";
    void AskAboutLink(LinkAsk ask)
    {
        // An allowance is a setting, so it is not offered where settings are managed.
        bool canRemember = !Policy.LockSettings && !Policy.LinksManaged;
        Hud.Consent(ask, canRemember, Preferences.Hotkeys.GetValueOrDefault("panel"), LinkGate.AllowDelay, AnswerLink);
    }
    void AnswerLink(bool allow, bool always)
    {
        switch (links.Answer(allow, DateTimeOffset.UtcNow, out var ask))
        {
            case LinkAnswer.TooSoon: return;
            case LinkAnswer.Nothing: hud?.EndConsent(); return;
            case LinkAnswer.Refused: hud?.EndConsent(); LastLinkRefusal = LinkText.Refused; Log.Write($"a poise:// link was not allowed ({ask!.Key}): {LinkText.Refused}"); return;
            case LinkAnswer.Allowed:
                hud?.EndConsent();
                if (closing) return;
                if (always && !Policy.LockSettings && !Policy.LinksManaged) { Preferences.AllowLink(ask!.Key); SavePreferences(); Settings?.View.RefreshLinks(); }
                Log.Write($"a poise:// link was allowed{(always ? " for good" : " once")}: {ask!.Key}");
                Run(ask.Args, fromLink: true);
                return;
        }
    }
    // A question nobody answered is a no. Called once a second.
    void ExpireLink(DateTimeOffset? at = null)
    {
        if (links.Expire(at ?? DateTimeOffset.UtcNow) is not { } expired) return;
        hud?.EndConsent(); LastLinkRefusal = LinkText.Unanswered; Log.Write($"a poise:// link was not allowed ({expired.Key}): {LinkText.Unanswered}");
    }
    public string Execute(string[] args)
    {
        if (!Commands.IsUriLaunch(args, out string? refused)) return Run(args, fromLink: false);
        try
        {
            if (closing) throw new InvalidOperationException("Poise is restoring changes and quitting. Try again after it restarts.");
            var now = DateTimeOffset.UtcNow;
            // Counted before anything else, so a flood of links is cheap to refuse. With links off, they are
            // ignored without a word on screen: a page must not be able to make Poise say anything.
            string mode = LinkMode; bool listened = links.Count(now);
            if (mode == LinkModes.Off || !listened)
            {
                LastLinkRefusal = mode == LinkModes.Off ? Policy.LinksManaged ? LinkText.TurnedOffByPolicy : LinkText.TurnedOff : LinkText.TooMany;
                Log.Write("a poise:// link was ignored: " + LastLinkRefusal);
                return JsonSerializer.Serialize(new { ok = false, error = LastLinkRefusal });
            }
            if (refused != null) throw new ArgumentException(refused);
            var parsed = Commands.FromUri(args[1]);
            if (!parsed.Ok) throw new ArgumentException(parsed.Error!.Message);
            var (verdict, reason) = links.Admit(mode, LinkConsent.Describe(parsed.Value!, Coordinator), Preferences.LinkAllowed, now, canAsk: Watched, offByPolicy: Policy.LinksManaged);
            if (verdict == LinkVerdict.Refuse) throw new ArgumentException(reason);
            if (verdict == LinkVerdict.Ask) { AskAboutLink(links.Pending!); return JsonSerializer.Serialize(new { ok = true, consent = "asked", note = LinkText.Asked }); }
            return Run(parsed.Value!, fromLink: true);
        }
        catch (Exception ex)
        {
            string refusal = "A poise:// link was refused: " + ex.Message; LastLinkRefusal = ex.Message; Log.Write(refusal); Say(NoticeKind.Error, refusal);
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
    }
    // Runs a command. fromLink: it came from a link that has been let through; S1's rules apply to everything it does.
    string Run(string[] args, bool fromLink)
    {
        try
        {
            if (closing) throw new InvalidOperationException("Poise is restoring changes and quitting. Try again after it restarts.");
            string command = Arg(args, "--command") ?? "show"; int i = Array.IndexOf(args, "--command"); string? named = i >= 0 && i + 2 < args.Length ? args[i + 2] : null; string? id = Commands.ResolveSwitch(named);
            if (!fromLink && Policy.CommandRefusal(command) is string managed) throw new InvalidOperationException(managed);
            string? error = null; bool listScenes = false, turnedOn = false;
            string? by = fromLink ? "Requested by a link." : null, wasRunning = Coordinator.RunningSceneName; int heldBefore = Coordinator.Journal.Entries.Select(e => e.Switch).Distinct().Count();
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
                else { turnedOn = command == "toggle" ? !state.Value!.On : command == "on"; error = Coordinator.Set(id!, turnedOn, minutes: minutes, fromLink: fromLink); }
                // A change a link made is confirmed on screen: the user did not ask for it by hand.
                if (error == null && fromLink) Confirm(Confirmations.Switch(id!, turnedOn, null, by));
            }
            else switch (command)
            {
                case "show": Flyout.ShowAtTray(); break;
                case "settings": OpenSettings(); break;
                // Recording Mode is the Record scene: these two commands, and "recording" in the reply, are about it.
                case "recording-start": error = Coordinator.StartRecording(Limit(args), fromLink); break;
                // From a link, these leave the microphone muted and the keyboard locked.
                case "recording-stop": error = Coordinator.StopRecording(fromLink); break;
                case "scene-start":
                    if (string.IsNullOrEmpty(named) || named.StartsWith('-')) throw new ArgumentException("Name the scene to start. Scenes: " + string.Join(", ", Preferences.AllScenes().Select(x => x.Name)) + ".");
                    int? minutes = Limit(args);
                    error = Preferences.FindScene(named) is { } scene ? Coordinator.StartScene(scene.Id, minutes, fromLink) : $"Poise has no scene called '{named}'. Scenes: {string.Join(", ", Preferences.AllScenes().Select(x => x.Name))}.";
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
            // A scene started or stopped from a script or a link, and a link's restore, are confirmed like any other.
            if (error == null && command is "scene-start" or "recording-start" or "scene-stop" or "recording-stop" or "restore")
            {
                string? running = Coordinator.RunningSceneName;
                if (running != null && wasRunning == null) Confirm(Confirmations.SceneStarted(running, Coordinator.Journal.Entries.Count(e => Scene.IsOwner(e.Owner)), by));
                else if (running == null && wasRunning != null) Confirm(Confirmations.SceneStopped(wasRunning, false, by));
                else if (command == "restore" && fromLink && heldBefore > 0) Confirm(Confirmations.Restored(heldBefore));
            }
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
        try { trayMenu?.Close(); hud?.Close(); } catch (Exception ex) { Log.Write("closing feedback: " + ex); }
        if (tray != null) { tray.Visible = false; var icon = tray.Icon; tray.Dispose(); icon?.Dispose(); }
        mutex?.ReleaseMutex(); mutex?.Dispose(); Shutdown(exitCode);
    }
}
