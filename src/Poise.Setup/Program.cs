using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
static class Program
{
    const string Marker = "poise-install.json";
    const string Product = "Poise";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Poise";
    static readonly string AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
    static readonly string DefaultTarget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
    static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Poise.lnk");
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    static string? Arg(string[] args, string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
    [STAThread]
    static int Main(string[] args)
    {
        string target = Path.GetFullPath(Arg(args, "--target") ?? DefaultTarget);
        bool remove = args.Contains("--uninstall"), isolated = args.Contains("--isolated");
        try
        {
            if (Environment.OSVersion.Version.Build < 22000) throw new NotSupportedException("This build requires Windows 11 x64 or newer.");
            if (!Environment.Is64BitOperatingSystem) throw new NotSupportedException("An x64 Windows installation is required.");
            ValidatePath(target);
            RemoveStaleUninstallers();
            // The temporary copy can delete the installed setup executable without a delayed shell script.
            if (remove && Path.GetFullPath(Environment.ProcessPath!).StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                string temp = Path.Combine(Path.GetTempPath(), "Poise-Uninstall-" + Guid.NewGuid().ToString("N") + ".exe"); File.Copy(Environment.ProcessPath!, temp);
                var start = new ProcessStartInfo(temp) { UseShellExecute = false }; foreach (string a in args) start.ArgumentList.Add(a); Process.Start(start); return 0;
            }
            if (args.Contains("--quiet")) { if (remove) Uninstall(target, isolated); else Install(target, isolated); return 0; }
            var app = new Application(); var window = new Window { Title = remove ? "Uninstall Poise" : "Install Poise", Width = 550, Height = 410, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brush("#191A21"), Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI") };
            var stack = new StackPanel { Margin = new Thickness(32) };
            stack.Children.Add(new TextBlock { Text = "P  Poise", FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) });
            stack.Children.Add(new TextBlock { Text = remove ? "Remove the app and its shortcuts. Your settings and restoration journal will be kept." : $"A clean screen, one click away.\n\nVersion {AppVersion} · Windows 11 x64 · No administrator access needed\nThe .NET runtime is included.", TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 14), Foreground = Brushes.LightGray });
            stack.Children.Add(new TextBlock { Text = target, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 18) });
            var button = new Button { Content = remove ? "Uninstall" : "Install", Padding = new Thickness(20, 10, 20, 10), Background = Brush("#BBE96A"), FontSize = 15 };
            var status = new TextBlock { Foreground = Brushes.LightGray, Margin = new Thickness(0, 10, 0, 0) };
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false; status.Text = remove ? "Removing…" : "Installing…";
                // Copying the payload takes a few seconds. Keep the window responsive while it runs.
                try { await RunSta(() => { if (remove) Uninstall(target, isolated); else Install(target, isolated); }); MessageBox.Show(remove ? "Poise removed. Your user data was kept." : "Poise installed. Open it from the Start menu.", "Poise"); window.Close(); if (!remove) Process.Start(new ProcessStartInfo(Path.Combine(target, "Poise.exe")) { UseShellExecute = true }); }
                catch (Exception ex) { status.Text = ""; MessageBox.Show(ex.Message, "Setup could not finish", MessageBoxButton.OK, MessageBoxImage.Error); button.IsEnabled = true; }
            };
            stack.Children.Add(button); stack.Children.Add(status); stack.Children.Add(new TextBlock { Text = "Desktop controls, presentation tools and reversible settings. No account required.", Foreground = Brushes.Gray, Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap }); window.Content = stack; app.Run(window); return 0;
        }
        catch (Exception ex) { string? output = Arg(args, "--error-file"); if (output != null) File.WriteAllText(output, ex.ToString()); if (!args.Contains("--quiet")) MessageBox.Show(ex.Message, "Poise Setup", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
    }
    static Task RunSta(Action action)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() => { try { action(); done.SetResult(); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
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
    static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    static void ValidatePath(string target)
    {
        if (target == Path.GetPathRoot(target)) throw new InvalidOperationException("Cannot install into a drive root.");
        for (DirectoryInfo? dir = new(target); dir != null; dir = dir.Parent) if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("Installation paths cannot traverse symbolic links or junctions.");
    }
    static bool SafeName(string n) => Path.GetFileName(n) == n && n is not ("." or ".." or "") && n != Marker;
    static Manifest? Existing(string target)
    {
        string path = Path.Combine(target, Marker); if (!File.Exists(path)) return null;
        Manifest? m;
        try { m = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)); } catch (JsonException) { m = null; }
        if (m is null) throw new InvalidDataException("Installation marker is unreadable; files were not changed.");
        if (m.Product != Product || m.Version != 1 || m.Files is null || !m.Files.Keys.All(SafeName) || (m.Pending != null && !m.Pending.Keys.All(SafeName))) throw new InvalidDataException("Unrecognized installation marker; files were not changed.");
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
    static void EnsureStopped(string target)
    {
        foreach (var p in Process.GetProcessesByName("Poise"))
        {
            using (p) try { if (Path.GetFullPath(p.MainModule!.FileName).Equals(Path.Combine(target, "Poise.exe"), StringComparison.OrdinalIgnoreCase)) throw new IOException("Quit Poise from its tray menu before installing or removing it. That restores your settings first."); }
            catch (System.ComponentModel.Win32Exception) { throw new IOException("Cannot verify whether Poise is running. Close it before continuing."); }
        }
        string journal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product, "journal.json");
        if (File.Exists(journal))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(File.ReadAllText(journal)); }
            catch (JsonException) { throw new IOException("Poise's restoration journal could not be read, so setup cannot tell whether changes still need restoring. Open Poise to review it. Nothing was changed."); }
            using (doc)
                if (doc.RootElement.ValueKind != JsonValueKind.Object || (doc.RootElement.TryGetProperty("Entries", out var entries) && (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > 0)))
                    throw new IOException("Poise has changes awaiting restoration. Open Poise, use Restore Everything (or Forget changes you have checked), then quit before continuing.");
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
    static void Install(string target, bool isolated)
    {
        EnsureStopped(target); ValidatePath(target); var previous = Existing(target);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() && previous == null) throw new IOException("The destination is not a recognized Poise installation. Existing files were preserved.");
        using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")!; using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
        // Pass 1: validate and hash everything before touching the destination.
        var files = new Dictionary<string, string>();
        foreach (var entry in zip.Entries)
        {
            if (!SafeName(entry.FullName) || entry.Length > 400_000_000) throw new InvalidDataException("Unexpected installer payload.");
            using var input = entry.Open(); files.Add(entry.FullName, Hash(input));
        }
        files["Poise-Setup.exe"] = HashFile(Environment.ProcessPath!);
        if (!isolated)
        {
            using var protocol = Registry.CurrentUser.OpenSubKey(@"Software\Classes\poise");
            if (protocol != null && protocol.GetValue("PoiseOwner") as string != Product) throw new IOException("The poise URI is registered to another application. It was preserved.");
            using var uninstall = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (uninstall != null && uninstall.GetValue("InstallLocation") as string != target) throw new IOException("Another Poise installation is registered. Remove it before installing at a different path.");
            if (File.Exists(Shortcut) && previous == null) throw new IOException("A Start menu shortcut with this name already exists. It was preserved.");
        }
        foreach (string name in files.Keys)
            if (File.Exists(Path.Combine(target, name)) && previous != null && !previous.Files.ContainsKey(name) && previous.Pending?.ContainsKey(name) != true)
                throw new IOException("An unowned file occupies " + name + ". Nothing was changed.");
        if (previous != null)
        {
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
        foreach (var entry in zip.Entries) Place(target, entry.FullName, files[entry.FullName], s => { using var input = entry.Open(); input.CopyTo(s); });
        Place(target, "Poise-Setup.exe", files["Poise-Setup.exe"], s => { using var input = File.OpenRead(Environment.ProcessPath!); input.CopyTo(s); });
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
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey); key.SetValue("DisplayName", "Poise"); key.SetValue("DisplayVersion", AppVersion); key.SetValue("Publisher", "Poise"); key.SetValue("InstallLocation", target); key.SetValue("DisplayIcon", Path.Combine(target, "Poise.exe")); key.SetValue("UninstallString", uninstaller); key.SetValue("QuietUninstallString", uninstaller + " --quiet"); key.SetValue("EstimatedSize", (int)Math.Min(size, int.MaxValue), RegistryValueKind.DWord); key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
            using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\poise"); protocol.SetValue("", "URL:Poise"); protocol.SetValue("URL Protocol", ""); protocol.SetValue("PoiseOwner", Product); using var command = protocol.CreateSubKey(@"shell\open\command"); command.SetValue("", $"\"{Path.Combine(target, "Poise.exe")}\" --uri \"%1\"");
        }
    }
    static void Place(string target, string name, string hash, Action<Stream> write)
    {
        string path = Path.Combine(target, name), temp = path + ".new";
        using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) { write(output); output.Flush(true); }
        if (HashFile(temp) != hash) { File.Delete(temp); throw new InvalidDataException("A file changed while it was being installed: " + name); }
        File.Move(temp, path, true);
    }
    static void Uninstall(string target, bool isolated)
    {
        ValidatePath(target); EnsureStopped(target); var manifest = Existing(target) ?? throw new IOException("Not a recognized Poise installation.");
        if (manifest.Integrations && !isolated)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey)) if (key != null && key.GetValue("InstallLocation") as string != target) throw new IOException("Registered installation identity changed; nothing was removed.");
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
        var modified = new List<string>();
        foreach (string name in manifest.Files.Keys.Concat(manifest.Pending?.Keys ?? Enumerable.Empty<string>()).Distinct())
        {
            string path = Path.Combine(target, name); if (!File.Exists(path)) continue;
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || !Owned(manifest, name, HashFile(path))) { modified.Add(name); continue; }
            File.Delete(path);
        }
        foreach (string file in Directory.Exists(target) ? Directory.EnumerateFiles(target, "*.new").ToArray() : [])
            if (manifest.Files.ContainsKey(Path.GetFileNameWithoutExtension(file))) File.Delete(file); // Left by an interrupted install.
        if (modified.Count > 0) throw new IOException("Modified files were preserved: " + string.Join(", ", modified));
        foreach (string backup in Backups(target).ToArray()) try { File.Delete(backup); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        File.Delete(Path.Combine(target, Marker)); if (!Directory.EnumerateFileSystemEntries(target).Any()) Directory.Delete(target);
    }
}
