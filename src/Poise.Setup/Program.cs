using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Poise.Setup;
sealed class Manifest
{
    public string Product { get; set; } = "Poise";
    public int Version { get; set; } = 1;
    public Dictionary<string, string> Files { get; set; } = [];
    // Written only while an install is in progress: the hashes of previous-version files that may still be on
    // disk. They are owned too, so an interrupted install can be retried or uninstalled.
    public Dictionary<string, string>? Pending { get; set; }
    public bool Integrations { get; set; }
}
// What was asked for on the command line. See docs/INSTALLER.md.
sealed record Options(string Target, bool Remove, bool Isolated, bool Quiet, bool CloseApp, bool NoLaunch, string? DataDir, string? ErrorFile);
// How far the work has got, from 0 to 1, and what is being done.
readonly record struct Step(double Fraction, string Text);
// Everything the installer says, by key (Strings/en.setup.json), in one place. What stops an install or an
// uninstall is under Setup.Error, where it is thrown.
static class SetupText
{
    public static string InstallTitle => T.S("Setup.InstallTitle");
    public static string UninstallTitle => T.S("Setup.UninstallTitle");
    public static string InstallLead => T.S("Setup.InstallLead");
    public static string UninstallLead => T.S("Setup.UninstallLead");
    public static string Facts(string version, string architecture) => T.F("Setup.Facts", version, architecture);
    public static string UninstallFacts => T.S("Setup.UninstallFacts");
    public static string InstallsTo => T.S("Setup.InstallsTo");
    public static string RemovesFrom => T.S("Setup.RemovesFrom");
    public static string Install => T.S("Setup.Install");
    public static string Uninstall => T.S("Setup.Uninstall");
    public static string Cancel => T.S("Setup.Cancel");
    public static string Close => T.S("Setup.Close");
    public static string TryAgain => T.S("Setup.TryAgain");
    public static string OpenPoise => T.S("Setup.OpenPoise");
    public static string CloseAndContinue => T.S("Setup.CloseAndContinue");
    public static string RunningTitle => T.S("Setup.RunningTitle");
    public static string RunningInstall => T.S("Setup.RunningInstall");
    public static string RunningUninstall => T.S("Setup.RunningUninstall");
    public static string Checking => T.S("Setup.Checking");
    public static string Closing => T.S("Setup.Closing");
    public static string CheckingFiles => T.S("Setup.CheckingFiles");
    public static string BackingUp => T.S("Setup.BackingUp");
    public static string Registering => T.S("Setup.Registering");
    public static string Finishing => T.S("Setup.Finishing");
    public static string Removing => T.S("Setup.Removing");
    public static string Starting => T.S("Setup.Starting");
    public static string Copying(string name) => T.F("Setup.Copying", name);
    public static string Installed => T.S("Setup.Installed");
    public static string InstalledAndRestarted => T.S("Setup.InstalledAndRestarted");
    public static string Removed => T.S("Setup.Removed");
    public static string InstallFailed => T.S("Setup.InstallFailed");
    public static string UninstallFailed => T.S("Setup.UninstallFailed");
    public static string ProgressName => T.S("Setup.ProgressName");
    public static string Foot => T.S("Setup.Foot");
    public static string StillRunning => T.S("Setup.StillRunning");
    public static string DidNotClose => T.S("Setup.DidNotClose");
    public static string Usage => T.S("Setup.Usage");
    // The caption of a message shown without the window.
    public static string Caption => T.S("Setup.Caption");
    // What a screen reader is told when a card appears: its title, then what it says.
    public static string Announce(string title, string text) => T.F("Setup.Announce", title, text);
}
static class Program
{
    const string Marker = "poise-install.json";
    const string Product = "Poise";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Poise";
    internal static readonly string AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
    // What this installer was built for, as people say it.
    internal static readonly string Architecture = RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "ARM64" : "x64";
    static readonly string DefaultTarget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
    static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Poise.lnk");
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    static string? Arg(string[] args, string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    [STAThread]
    static int Main(string[] args)
    {
        T.Use(args.Contains("--smoke") ? System.Globalization.CultureInfo.GetCultureInfo("en") : System.Globalization.CultureInfo.CurrentUICulture);
        if (args.Contains("--pseudo")) T.Pseudo = true;
        if (args.Contains("--rtl")) T.RightToLeft = true;
        var options = new Options(Path.GetFullPath(Arg(args, "--target") ?? DefaultTarget), args.Contains("--uninstall"), args.Contains("--isolated"), args.Contains("--quiet"), args.Contains("--close-app"), args.Contains("--no-launch"), Arg(args, "--data-dir"), Arg(args, "--error-file"));
        string target = options.Target; bool remove = options.Remove;
        try
        {
            if (args.Contains("--help") || args.Contains("/?")) { if (!options.Quiet) MessageBox.Show(SetupText.Usage, SetupText.Caption, MessageBoxButton.OK, MessageBoxImage.Information); return 0; }
            if (Environment.OSVersion.Version.Build < 22000) throw new NotSupportedException(T.S(Architecture == "ARM64" ? "Setup.Error.NeedsWindows11Arm64" : "Setup.Error.NeedsWindows11X64"));
            if (!Environment.Is64BitOperatingSystem) throw new NotSupportedException(T.S("Setup.Error.NeedsX64"));
            // The installer's own look, checked without installing anything.
            if (Arg(args, "--smoke") is string smoke) return Smoke(options, smoke);
            ValidatePath(target);
            RemoveStaleUninstallers();
            // The temporary copy can delete the installed setup executable without a delayed shell script.
            if (remove && Path.GetFullPath(Environment.ProcessPath!).StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                string temp = Path.Combine(Path.GetTempPath(), "Poise-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe"); File.Copy(Environment.ProcessPath!, temp);
                var start = new ProcessStartInfo(temp) { UseShellExecute = false }; foreach (string a in args) start.ArgumentList.Add(a); Process.Start(start); return 0;
            }
            if (options.Quiet) { Perform(options, options.CloseApp, null); return 0; }
            var app = Themed();
            app.Run(new SetupWindow(options)); return 0;
        }
        catch (Exception ex) { WriteError(options, ex); if (!options.Quiet) MessageBox.Show(ex.Message, SetupText.Caption, MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
    }
    internal static void WriteError(Options options, Exception ex) { try { if (options.ErrorFile != null) File.WriteAllText(options.ErrorFile, ex.ToString()); } catch (Exception inner) when (inner is IOException or UnauthorizedAccessException) { } }
    // An application wearing Poise's theme: high contrast when Windows has it on, otherwise Windows' own light or dark.
    static Application Themed(string? theme = null)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Skin.ThemeUri });
        bool light; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) light = k?.GetValue("AppsUseLightTheme") is not int v || v != 0;
        Skin.Apply(app, theme ?? Skin.Choose("System", SystemParameters.HighContrast, light));
        return app;
    }
    // Installs or removes, as the window and a quiet run both do it. closeFirst: if Poise is running from the
    // target folder, ask it to quit (it restores first) instead of refusing. Returns whether it was running.
    internal static bool Perform(Options options, bool closeFirst, IProgress<Step>? progress)
    {
        bool wasRunning = false;
        if (closeFirst && Running(options.Target)) { wasRunning = true; progress?.Report(new(0.02, SetupText.Closing)); RequestQuit(options); }
        if (options.Remove) Uninstall(options.Target, options.Isolated, options.DataDir, progress); else Install(options.Target, options.Isolated, options.DataDir, progress);
        if (wasRunning && !options.Remove && !options.NoLaunch) { progress?.Report(new(1, SetupText.Starting)); Launch(options, background: true); }
        return wasRunning;
    }
    // Whether Poise is running from the target folder. When that cannot be told, nothing is assumed.
    internal static bool Running(string target)
    {
        bool running = false;
        foreach (var p in Process.GetProcessesByName("Poise"))
        {
            using (p) try { running |= Path.GetFullPath(p.MainModule!.FileName).Equals(Path.Combine(target, "Poise.exe"), StringComparison.OrdinalIgnoreCase); }
            catch (System.ComponentModel.Win32Exception) { throw new IOException(T.S("Setup.Error.CannotVerifyRunning")); }
            catch (InvalidOperationException) { } // It ended while we were looking.
        }
        return running;
    }
    // Asks the running Poise to quit, through its own command pipe, exactly as "Poise.exe --command quit" does.
    // Poise restores everything it changed before it exits. It is never ended from here: if it does not go
    // (it may be asking the user about a change it could not restore), setup stops and says so.
    static void RequestQuit(Options options)
    {
        var ask = new ProcessStartInfo(Path.Combine(options.Target, "Poise.exe")) { UseShellExecute = false, CreateNoWindow = true };
        if (options.DataDir != null) { ask.ArgumentList.Add("--data-dir"); ask.ArgumentList.Add(options.DataDir); }
        ask.ArgumentList.Add("--command"); ask.ArgumentList.Add("quit");
        using (var asked = Process.Start(ask)) asked?.WaitForExit(20000);
        var waited = Stopwatch.StartNew();
        while (Running(options.Target)) { if (waited.Elapsed > TimeSpan.FromSeconds(30)) throw new IOException(SetupText.DidNotClose); Thread.Sleep(250); }
    }
    internal static void Launch(Options options, bool background)
    {
        var start = new ProcessStartInfo(Path.Combine(options.Target, "Poise.exe")) { UseShellExecute = false, WorkingDirectory = options.Target };
        if (background) start.ArgumentList.Add("--background");
        if (options.DataDir != null) { start.ArgumentList.Add("--data-dir"); start.ArgumentList.Add(options.DataDir); }
        Process.Start(start)?.Dispose();
    }
    // Shows every stage of the window in each theme, for installing and for removing, checks each the way the
    // app's own views are checked, and takes a picture. Touches nothing on the PC but the output folder.
    static int Smoke(Options options, string output)
    {
        Directory.CreateDirectory(output); Skin.Still = true; Chrome.SolidOnly = true;
        var app = Themed("Dark"); var problems = new List<string>(); int windows = 0, controls = 0;
        // Windows are opened and closed one after another here; closing the last one must not end the application.
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        foreach (string theme in Skin.Themes)
        {
            Skin.Apply(app, theme);
            foreach (bool remove in new[] { false, true })
            {
                var window = new SetupWindow(options with { Remove = remove }) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40 };
                window.Show(); Settle(); windows++;
                var stages = new (SetupWindow.Stage Stage, double At, string Text, string Focus)[]
                {
                    (SetupWindow.Stage.Ready, 0, "", remove ? SetupText.Uninstall : SetupText.Install),
                    (SetupWindow.Stage.Running, 0, "", SetupText.Cancel),
                    (SetupWindow.Stage.Working, 0.42, SetupText.Copying("Poise.exe"), ""),
                    (SetupWindow.Stage.Done, 1, remove ? SetupText.Removed : SetupText.Installed, remove ? SetupText.Close : SetupText.OpenPoise),
                    (SetupWindow.Stage.Failed, 0, T.F("Setup.Error.UnownedFile", "README.md"), SetupText.TryAgain),
                };
                foreach (var stage in stages)
                {
                    window.Stage_(stage.Stage, stage.At, stage.Text); Settle();
                    string where = $"setup {(remove ? "uninstall" : "install")} {stage.Stage}, {theme}";
                    problems.AddRange(Inspect.All(window, where, out int interactive)); controls += interactive;
                    problems.AddRange(Inspect.Overflow(window.Body).Select(p => where + ": " + p));
                    // With --pseudo: nothing shown may be a sentence that is not from the string resources, and nothing may be cut off.
                    if (T.Pseudo)
                    {
                        string Data(string text) { foreach (string known in new[] { options.Target, AppVersion, Architecture, "Poise.exe", "README.md", "Poise" }) text = text.Replace(known, " ", StringComparison.OrdinalIgnoreCase); return text; }
                        problems.AddRange(Inspect.Untranslated(window, Data).Select(p => where + ": " + p));
                        problems.AddRange(Inspect.Clipped(window, Data).Select(p => where + ": " + p));
                    }
                    if (window.Showing != stage.Stage) problems.Add(where + ": the window is showing " + window.Showing);
                    // The keyboard starts on the right button, and nothing is the default for Enter while a question is asked.
                    string focused = (System.Windows.Input.Keyboard.FocusedElement as System.Windows.Controls.Button)?.Content as string ?? "";
                    if (window.IsActive && stage.Focus.Length > 0 && focused != stage.Focus) problems.Add($"{where}: the keyboard is on '{focused}', not on '{stage.Focus}'");
                    if (Skin.Current != theme) problems.Add(where + ": the theme is " + Skin.Current);
                    Inspect.Capture(window, Path.Combine(output, theme, $"setup-{(remove ? "uninstall" : "install")}-{stage.Stage.ToString().ToLowerInvariant()}.png"));
                }
                window.Close(); Settle();
            }
        }
        File.WriteAllText(Path.Combine(output, "setup-smoke.json"), JsonSerializer.Serialize(new { ok = problems.Count == 0, windows, controls, version = AppVersion, architecture = Architecture, problems }, Indented));
        if (problems.Count > 0) WriteError(options, new InvalidOperationException(string.Join(Environment.NewLine, problems)));
        app.Shutdown();
        return problems.Count == 0 ? 0 : 1;
    }
    internal static Task<T> RunSta<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>();
        var thread = new Thread(() => { try { done.SetResult(action()); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }
    // Earlier uninstalls leave their temporary copy behind because a running program cannot delete itself.
    static void RemoveStaleUninstallers()
    {
        string self = Path.GetFullPath(Environment.ProcessPath!);
        foreach (string file in Directory.EnumerateFiles(Path.GetTempPath(), "Poise-Uninstall-*.exe"))
        {
            if (file.Equals(self, StringComparison.OrdinalIgnoreCase) || File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddMinutes(-10)) continue;
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    static void ValidatePath(string target)
    {
        if (target == Path.GetPathRoot(target)) throw new InvalidOperationException(T.S("Setup.Error.DriveRoot"));
        for (DirectoryInfo? dir = new(target); dir != null; dir = dir.Parent) if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException(T.S("Setup.Error.Links"));
    }
    static bool SafeName(string n) => Path.GetFileName(n) == n && n is not ("." or ".." or "") && n != Marker;
    static Manifest? Existing(string target)
    {
        string path = Path.Combine(target, Marker); if (!File.Exists(path)) return null;
        Manifest? m;
        try { m = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)); } catch (JsonException) { m = null; }
        if (m is null) throw new InvalidDataException(T.S("Setup.Error.MarkerUnreadable"));
        if (m.Product != Product || m.Version != 1 || m.Files is null || !m.Files.Keys.All(SafeName) || (m.Pending != null && !m.Pending.Keys.All(SafeName))) throw new InvalidDataException(T.S("Setup.Error.MarkerUnrecognized"));
        return m;
    }
    static bool Owned(Manifest m, string name, string hash) => m.Files.GetValueOrDefault(name) == hash || m.Pending?.GetValueOrDefault(name) == hash;
    static string Hash(Stream stream) => Convert.ToHexString(SHA256.HashData(stream));
    static string HashFile(string path) { using var s = File.OpenRead(path); return Hash(s); }
    static void WriteMarker(string target, Manifest manifest)
    {
        string path = Path.Combine(target, Marker);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(manifest, Indented)); File.Move(path + ".new", path, true);
    }
    // The last word before files are touched, however setup got here: never while Poise runs from the target,
    // and never while it still has changes to put back.
    static void EnsureStopped(string target, string? dataDir)
    {
        if (Running(target)) throw new IOException(SetupText.StillRunning);
        string journal = Path.Combine(dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product), "journal.json");
        if (File.Exists(journal))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(File.ReadAllText(journal)); }
            catch (JsonException) { throw new IOException(T.S("Setup.Error.JournalUnreadable")); }
            using (doc)
                if (doc.RootElement.ValueKind != JsonValueKind.Object || (doc.RootElement.TryGetProperty("Entries", out var entries) && (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > 0)))
                    throw new IOException(T.S("Setup.Error.ChangesPending"));
        }
    }
    static string BackupPattern(string target) => Path.GetFileName(target.TrimEnd(Path.DirectorySeparatorChar)) + ".backup-*.zip";
    // Backups are recognized by their name and by containing a Poise installation marker; nothing else is deleted.
    static IEnumerable<string> Backups(string target)
    {
        string parent = Path.GetDirectoryName(target.TrimEnd(Path.DirectorySeparatorChar))!;
        if (!Directory.Exists(parent)) yield break;
        foreach (string file in Directory.EnumerateFiles(parent, BackupPattern(target)))
        {
            bool ours = false;
            try
            {
                using var zip = ZipFile.OpenRead(file); var entry = zip.GetEntry(Marker);
                if (entry != null) { using var reader = new StreamReader(entry.Open()); ours = JsonSerializer.Deserialize<Manifest>(reader.ReadToEnd())?.Product == Product; }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException) { }
            if (ours) yield return file;
        }
    }
    static void Install(string target, bool isolated, string? dataDir = null, IProgress<Step>? progress = null)
    {
        progress?.Report(new(0.04, SetupText.Checking));
        EnsureStopped(target, dataDir); ValidatePath(target); var previous = Existing(target);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() && previous == null) throw new IOException(T.S("Setup.Error.NotPoiseFolder"));
        using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")!; using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
        // Pass 1: validate and hash everything before touching the destination.
        var files = new Dictionary<string, string>();
        // Progress is by bytes: checking is the first quarter, the backup the next tenth, copying most of the rest.
        long total = Math.Max(1, zip.Entries.Sum(e => e.Length) + new FileInfo(Environment.ProcessPath!).Length), seen = 0;
        progress?.Report(new(0.05, SetupText.CheckingFiles));
        foreach (var entry in zip.Entries)
        {
            if (!SafeName(entry.FullName) || entry.Length > 400_000_000) throw new InvalidDataException(T.S("Setup.Error.Payload"));
            using var input = entry.Open(); files.Add(entry.FullName, Hash(input));
            seen += entry.Length; progress?.Report(new(0.05 + 0.20 * seen / total, SetupText.CheckingFiles));
        }
        files["Poise-Setup.exe"] = HashFile(Environment.ProcessPath!);
        if (!isolated)
        {
            using var protocol = Registry.CurrentUser.OpenSubKey(@"Software\Classes\poise");
            if (protocol != null && protocol.GetValue("PoiseOwner") as string != Product) throw new IOException(T.S("Setup.Error.LinkTaken"));
            using var uninstall = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (uninstall != null && uninstall.GetValue("InstallLocation") as string != target) throw new IOException(T.S("Setup.Error.AnotherInstallation"));
            if (File.Exists(Shortcut) && previous == null) throw new IOException(T.S("Setup.Error.ShortcutTaken"));
        }
        foreach (string name in files.Keys)
            if (File.Exists(Path.Combine(target, name)) && previous != null && !previous.Files.ContainsKey(name) && previous.Pending?.ContainsKey(name) != true)
                throw new IOException(T.F("Setup.Error.UnownedFile", name));
        if (previous != null)
        {
            progress?.Report(new(0.27, SetupText.BackingUp));
            string backup = target.TrimEnd(Path.DirectorySeparatorChar) + ".backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".zip";
            using (var archive = ZipFile.Open(backup, ZipArchiveMode.Create))
                foreach (string name in previous.Files.Keys.Append(Marker)) { string path = Path.Combine(target, name); if (File.Exists(path)) archive.CreateEntryFromFile(path, name); }
            // Keep only the newest backup. Each one holds a full copy of the app.
            foreach (string old in Backups(target).Where(b => !b.Equals(backup, StringComparison.OrdinalIgnoreCase)).ToArray())
                try { File.Delete(old); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Directory.CreateDirectory(target);
        bool integrations = !isolated || previous?.Integrations == true;
        // The marker is written first and names every file this install may leave behind, so an interrupted
        // install is still recognized: retrying upgrades it and uninstalling removes it.
        var pending = new Dictionary<string, string>();
        if (previous != null) { foreach (var item in previous.Pending ?? []) pending[item.Key] = item.Value; foreach (var item in previous.Files) pending[item.Key] = item.Value; }
        WriteMarker(target, new Manifest { Files = files, Pending = pending, Integrations = integrations });
        // Pass 2: stream each file to a temporary name, verify it, then move it into place.
        long copied = 0;
        foreach (var entry in zip.Entries)
        {
            progress?.Report(new(0.35 + 0.58 * copied / total, SetupText.Copying(entry.FullName)));
            Place(target, entry.FullName, files[entry.FullName], s => { using var input = entry.Open(); input.CopyTo(s); }); copied += entry.Length;
        }
        progress?.Report(new(0.35 + 0.58 * copied / total, SetupText.Copying("Poise-Setup.exe")));
        Place(target, "Poise-Setup.exe", files["Poise-Setup.exe"], s => { using var input = File.OpenRead(Environment.ProcessPath!); input.CopyTo(s); });
        progress?.Report(new(0.94, isolated ? SetupText.Finishing : SetupText.Registering));
        // Files the previous version installed that this one no longer ships, unless the user changed them.
        foreach (var item in pending.Where(p => !files.ContainsKey(p.Key)))
        {
            string path = Path.Combine(target, item.Key);
            if (File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) && HashFile(path) == item.Value) File.Delete(path);
        }
        WriteMarker(target, new Manifest { Files = files, Integrations = integrations });
        if (!isolated)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Shortcut)!);
            Type shellType = Type.GetTypeFromProgID("WScript.Shell")!; dynamic shell = Activator.CreateInstance(shellType)!; dynamic link = shell.CreateShortcut(Shortcut);
            try { link.TargetPath = Path.Combine(target, "Poise.exe"); link.WorkingDirectory = target; link.Description = "Poise"; link.Save(); }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            long size = files.Keys.Sum(n => new FileInfo(Path.Combine(target, n)).Length) / 1024;
            string uninstaller = $"\"{Path.Combine(target, "Poise-Setup.exe")}\" --uninstall --target \"{target}\"";
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey); key.SetValue("DisplayName", "Poise"); key.SetValue("DisplayVersion", AppVersion); key.SetValue("Publisher", "Poise"); key.SetValue("InstallLocation", target); key.SetValue("DisplayIcon", Path.Combine(target, "Poise.exe")); key.SetValue("UninstallString", uninstaller); key.SetValue("QuietUninstallString", uninstaller + " --quiet --close-app"); key.SetValue("EstimatedSize", (int)Math.Min(size, int.MaxValue), RegistryValueKind.DWord); key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
            using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\poise"); protocol.SetValue("", "URL:Poise"); protocol.SetValue("URL Protocol", ""); protocol.SetValue("PoiseOwner", Product); using var command = protocol.CreateSubKey(@"shell\open\command"); command.SetValue("", $"\"{Path.Combine(target, "Poise.exe")}\" --uri \"%1\"");
        }
    }
    static void Place(string target, string name, string hash, Action<Stream> write)
    {
        string path = Path.Combine(target, name), temp = path + ".new";
        using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) { write(output); output.Flush(true); }
        if (HashFile(temp) != hash) { File.Delete(temp); throw new InvalidDataException(T.F("Setup.Error.FileChanged", name)); }
        File.Move(temp, path, true);
    }
    static void Uninstall(string target, bool isolated, string? dataDir = null, IProgress<Step>? progress = null)
    {
        progress?.Report(new(0.05, SetupText.Checking));
        ValidatePath(target); EnsureStopped(target, dataDir); var manifest = Existing(target) ?? throw new IOException(T.S("Setup.Error.NotInstalled"));
        if (manifest.Integrations && !isolated)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey)) if (key != null && key.GetValue("InstallLocation") as string != target) throw new IOException(T.S("Setup.Error.IdentityChanged"));
            using (var protocol = Registry.CurrentUser.OpenSubKey(@"Software\Classes\poise"))
            {
                using var command = protocol?.OpenSubKey(@"shell\open\command");
                if (protocol?.GetValue("PoiseOwner") as string == Product && command?.GetValue("") as string == $"\"{Path.Combine(target, "Poise.exe")}\" --uri \"%1\"") Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\poise", false);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            if (File.Exists(Shortcut))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; dynamic link = shell.CreateShortcut(Shortcut);
                try { if (string.Equals((string)link.TargetPath, Path.Combine(target, "Poise.exe"), StringComparison.OrdinalIgnoreCase)) File.Delete(Shortcut); }
                finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            }
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (run?.GetValue("Poise") as string == $"\"{Path.Combine(target, "Poise.exe")}\" --background") run.DeleteValue("Poise", false);
        }
        progress?.Report(new(0.4, SetupText.Removing));
        var modified = new List<string>();
        foreach (string name in manifest.Files.Keys.Concat(manifest.Pending?.Keys ?? Enumerable.Empty<string>()).Distinct())
        {
            string path = Path.Combine(target, name); if (!File.Exists(path)) continue;
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || !Owned(manifest, name, HashFile(path))) { modified.Add(name); continue; }
            File.Delete(path);
        }
        foreach (string file in Directory.Exists(target) ? Directory.EnumerateFiles(target, "*.new").ToArray() : [])
            if (manifest.Files.ContainsKey(Path.GetFileNameWithoutExtension(file))) File.Delete(file); // Left by an interrupted install.
        if (modified.Count > 0) throw new IOException(T.F("Setup.Error.ModifiedKept", string.Join(", ", modified)));
        foreach (string backup in Backups(target).ToArray()) try { File.Delete(backup); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        File.Delete(Path.Combine(target, Marker)); if (!Directory.EnumerateFileSystemEntries(target).Any()) Directory.Delete(target);
    }
}
