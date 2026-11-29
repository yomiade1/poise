using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace Poise.Windows;

// The displays Windows has now, as the overlays and their options choose between them.
internal static class Screens
{
    internal static IReadOnlyList<DisplayInfo> All() =>
        [.. Forms.Screen.AllScreens.Select(s => new DisplayInfo(s.DeviceName, s.Primary, new(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height)))];
}

// The apps that have a window open, by the name people know them by. Poise still keeps an app by its process
// name ("obs64"); the name ("OBS Studio") and the icon come from the program's own file and are only for show.
internal static class AppNames
{
    static readonly Dictionary<string, (string Name, ImageSource? Picture)> known = new(StringComparer.OrdinalIgnoreCase);
    // What a program calls itself, and its icon. Either can be missing; a program whose file cannot be read
    // (another user's, or a protected system process) is shown by its process name.
    static (string Name, ImageSource? Picture) Describe(string process, string? path)
    {
        if (path == null) return (process, null);
        if (known.TryGetValue(path, out var found)) return found;
        string name = process; ImageSource? picture = null;
        try
        {
            string? described = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrWhiteSpace(described) && described.Length <= 60) name = described;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon != null) { var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32)); source.Freeze(); picture = source; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception) { }
        return known[path] = (name, picture);
    }
    // One entry per process name, sorted by the name shown.
    internal static List<RunningApp> Running()
    {
        var found = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (process.Id == Environment.ProcessId || process.MainWindowHandle == 0 || string.IsNullOrWhiteSpace(process.MainWindowTitle) || found.ContainsKey(process.ProcessName)) continue;
                var (name, picture) = Describe(process.ProcessName, Native.ProcessPath((uint)process.Id));
                found[process.ProcessName] = new RunningApp(process.ProcessName, name, picture);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            finally { process.Dispose(); }
        }
        return [.. found.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Process, StringComparer.OrdinalIgnoreCase)];
    }
}
