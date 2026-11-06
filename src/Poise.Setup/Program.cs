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
    public bool Integrations { get; set; }
}
static class Program
{
    const string Marker = "poise-install.json";
    const string Product = "Poise";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Poise";
    static readonly string DefaultTarget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
    static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Poise.lnk");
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
            stack.Children.Add(new TextBlock { Text = remove ? "Remove the app and its shortcuts. Your settings and restoration journal will be kept." : "A clean screen, one click away.\n\nWindows 11 x64 · No administrator access needed\nThe .NET runtime is included. This build is unsigned.", TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 14), Foreground = Brushes.LightGray });
            stack.Children.Add(new TextBlock { Text = target, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 18) });
            var button = new Button { Content = remove ? "Uninstall" : "Install", Padding = new Thickness(20, 10, 20, 10), Background = Brush("#BBE96A"), FontSize = 15 };
            button.Click += (_, _) =>
            {
                try { button.IsEnabled = false; if (remove) Uninstall(target, isolated); else Install(target, isolated); MessageBox.Show(remove ? "Poise removed. Your user data was kept." : "Poise installed. Open it from the Start menu.", "Poise"); window.Close(); if (!remove) Process.Start(new ProcessStartInfo(Path.Combine(target, "Poise.exe")) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Setup could not finish", MessageBoxButton.OK, MessageBoxImage.Error); button.IsEnabled = true; }
            };
            stack.Children.Add(button); stack.Children.Add(new TextBlock { Text = "Desktop controls, presentation tools and reversible settings. No account required.", Foreground = Brushes.Gray, Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap }); window.Content = stack; app.Run(window); return 0;
        }
        catch (Exception ex) { string? output = Arg(args, "--error-file"); if (output != null) File.WriteAllText(output, ex.ToString()); if (!args.Contains("--quiet")) MessageBox.Show(ex.Message, "Poise Setup", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
    }
    static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    static void ValidatePath(string target)
    {
        if (target == Path.GetPathRoot(target)) throw new InvalidOperationException("Cannot install into a drive root.");
        for (DirectoryInfo? dir = new(target); dir != null; dir = dir.Parent) if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("Installation paths cannot traverse symbolic links or junctions.");
    }
    static Manifest? Existing(string target)
    {
        string path = Path.Combine(target, Marker); if (!File.Exists(path)) return null;
        var m = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)) ?? throw new InvalidDataException("Installation marker is unreadable.");
        if (m.Product != Product || m.Version != 1 || m.Files.Keys.Any(n => Path.GetFileName(n) != n || n is "." or "..")) throw new InvalidDataException("Unrecognized installation marker; files were not changed.");
        return m;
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
            using var doc = JsonDocument.Parse(File.ReadAllText(journal));
            if (doc.RootElement.TryGetProperty("Entries", out var entries) && entries.GetArrayLength() > 0) throw new IOException("Poise has changes awaiting restoration. Open Poise, use Restore Everything, then quit before continuing.");
        }
    }
    static void Install(string target, bool isolated)
    {
        EnsureStopped(target); ValidatePath(target); var previous = Existing(target);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() && previous == null) throw new IOException("The destination is not a recognized Poise installation. Existing files were preserved.");
        using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")!; using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
        var files = new Dictionary<string, byte[]>();
        foreach (var entry in zip.Entries)
        {
            if (Path.GetFileName(entry.FullName) != entry.FullName || entry.Length > 400_000_000) throw new InvalidDataException("Unexpected installer payload.");
            using var input = entry.Open(); using var memory = new MemoryStream(); input.CopyTo(memory); files.Add(entry.FullName, memory.ToArray());
        }
        files["Poise-Setup.exe"] = File.ReadAllBytes(Environment.ProcessPath!);
        if (!isolated)
        {
            using var protocol = Registry.CurrentUser.OpenSubKey(@"Software\Classes\poise");
            if (protocol != null && protocol.GetValue("PoiseOwner") as string != Product) throw new IOException("The poise URI is registered to another application. It was preserved.");
            using var uninstall = Registry.CurrentUser.OpenSubKey(UninstallKey);
            if (uninstall != null && uninstall.GetValue("InstallLocation") as string != target) throw new IOException("Another Poise installation is registered. Remove it before installing at a different path.");
            if (File.Exists(Shortcut) && previous == null) throw new IOException("A Start menu shortcut with this name already exists. It was preserved.");
        }
        if (previous != null)
        {
            string backup = target.TrimEnd(Path.DirectorySeparatorChar) + ".backup-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".zip";
            using var archive = ZipFile.Open(backup, ZipArchiveMode.Create);
            foreach (string name in previous.Files.Keys.Append(Marker)) { string path = Path.Combine(target, name); if (File.Exists(path)) archive.CreateEntryFromFile(path, name); }
        }
        Directory.CreateDirectory(target);
        var manifest = new Manifest { Integrations = !isolated };
        foreach (var item in files)
        {
            string path = Path.Combine(target, item.Key);
            if (File.Exists(path) && previous != null && !previous.Files.ContainsKey(item.Key)) throw new IOException("An unowned file occupies " + item.Key);
            File.WriteAllBytes(path + ".new", item.Value); File.Move(path + ".new", path, true); manifest.Files[item.Key] = Convert.ToHexString(SHA256.HashData(item.Value));
        }
        // Marker is written before integrations so interrupted setup remains identifiable and retryable.
        File.WriteAllText(Path.Combine(target, Marker), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        if (!isolated)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Shortcut)!);
            Type shellType = Type.GetTypeFromProgID("WScript.Shell")!; dynamic shell = Activator.CreateInstance(shellType)!; dynamic link = shell.CreateShortcut(Shortcut);
            try { link.TargetPath = Path.Combine(target, "Poise.exe"); link.WorkingDirectory = target; link.Description = "Poise"; link.Save(); }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link); System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
            using var key = Registry.CurrentUser.CreateSubKey(UninstallKey); key.SetValue("DisplayName", "Poise"); key.SetValue("DisplayVersion", "0.1.2"); key.SetValue("InstallLocation", target); key.SetValue("DisplayIcon", Path.Combine(target, "Poise.exe")); key.SetValue("UninstallString", $"\"{Path.Combine(target, "Poise-Setup.exe")}\" --uninstall --target \"{target}\""); key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
            using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\poise"); protocol.SetValue("", "URL:Poise"); protocol.SetValue("URL Protocol", ""); protocol.SetValue("PoiseOwner", Product); using var command = protocol.CreateSubKey(@"shell\open\command"); command.SetValue("", $"\"{Path.Combine(target, "Poise.exe")}\" --uri \"%1\"");
        }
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
        foreach (var item in manifest.Files)
        {
            string path = Path.Combine(target, item.Key); if (!File.Exists(path)) continue;
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) { modified.Add(item.Key); continue; }
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != item.Value) { modified.Add(item.Key); continue; }
            File.Delete(path);
        }
        if (modified.Count > 0) throw new IOException("Modified files were preserved: " + string.Join(", ", modified));
        File.Delete(Path.Combine(target, Marker)); if (!Directory.EnumerateFileSystemEntries(target).Any()) Directory.Delete(target);
    }
}
