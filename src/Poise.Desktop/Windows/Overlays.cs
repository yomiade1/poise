using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Poise.Windows;
internal sealed class OverlayAdapter(string id, Preferences preferences, Func<nint> foreground) : Adapter(id), IDisposable, IChangeNote
{
    readonly List<OverlayWindow> windows = [];
    // Which displays this overlay covers is the user's choice (all, the primary one, the one with the pointer,
    // or one they picked). The choice is made again each time the overlay is put up, so a display that has
    // been unplugged is never waited for: the primary display is used, and the user is told once.
    public string? Note { get; private set; }
    IReadOnlyList<DisplayInfo> Chosen(out bool fellBack)
    {
        Native.GetCursorPos(out var at); bool backdrop = Id == "backdrop";
        return Displays.Choose(backdrop ? preferences.BackdropDisplay : preferences.SpotlightDisplay, backdrop ? preferences.BackdropDisplayName : preferences.SpotlightDisplayName, Screens.All(), at.X, at.Y, out fellBack);
    }
    public override Result<Change> Prepare(bool on)
    {
        Note = null;
        if (on && (Id == "backdrop" ? preferences.BackdropDisplay : preferences.SpotlightDisplay) == "Chosen") { Chosen(out bool fellBack); if (fellBack) Note = $"The display chosen for {(Id == "backdrop" ? "the backdrop" : "the spotlight")} is not connected, so the primary display is used."; }
        return base.Prepare(on);
    }
    // For the smoke walk: the device names of the displays covered now.
    internal IReadOnlyList<string> Covered { get; private set; } = [];
    DispatcherTimer? timer;
    protected override Snapshot Observe() => new("owned-overlay-" + Id, windows.Count > 0 ? "1" : "0", windows.Count > 0);
    public void Refresh() { if (windows.Count > 0) Apply(new("owned-overlay-" + Id, "1", true)); }
    // Called as soon as Windows reports a new foreground window, so the backdrop moves behind it at once.
    // The timer below stays as a fallback in case an event is missed.
    public void Follow() { if (Id == "spotlight" || windows.Count == 0) return; nint top = foreground(); foreach (var w in windows) w.Position(top); }
    // For the smoke walk.
    internal bool Shown => windows.Count > 0;
    internal bool ClickThrough => windows.All(w => w.ClickThrough);
    protected override void Apply(Snapshot target)
    {
        Dispose(); if (!target.On) return;
        try
        {
            var displays = Chosen(out _); Covered = [.. displays.Select(d => d.Name)];
            foreach (var display in displays)
            {
                var w = new OverlayWindow(Id == "spotlight", preferences, new System.Drawing.Rectangle(display.Bounds.Left, display.Bounds.Top, display.Bounds.Width, display.Bounds.Height));
                windows.Add(w); w.Show(); w.Position(foreground());
            }
            // Full-screen layered windows are expensive to repaint, so redraw only when something visible changed:
            // the pointer for the spotlight, the window it sits behind for the backdrop.
            nint lastForeground = foreground(); var lastCursor = new Native.Point { X = int.MinValue };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Id == "spotlight" ? 16 : 250) };
            timer.Tick += (_, _) =>
            {
                nint top = foreground();
                if (Id == "spotlight")
                {
                    Native.GetCursorPos(out var cursor);
                    if (cursor.X == lastCursor.X && cursor.Y == lastCursor.Y) return;
                    lastCursor = cursor; foreach (var w in windows) w.Redraw();
                }
                // Follow() has normally done this already; repeating it for the same window changes nothing.
                else if (top != lastForeground) { lastForeground = top; foreach (var w in windows) w.Position(top); }
            };
            timer.Start();
        }
        catch { Dispose(); throw; }
    }
    public void Dispose() { timer?.Stop(); timer = null; foreach (var w in windows) w.Close(); windows.Clear(); Covered = []; }
}
internal sealed class OverlayWindow : Window
{
    readonly bool spotlight;
    readonly Preferences preferences;
    readonly System.Drawing.Rectangle bounds;
    readonly OverlayCanvas canvas;
    public OverlayWindow(bool spotlight, Preferences preferences, System.Drawing.Rectangle bounds)
    {
        this.spotlight = spotlight; this.preferences = preferences; this.bounds = bounds;
        Title = spotlight ? "Poise pointer spotlight" : "Poise backdrop";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Topmost = spotlight; IsHitTestVisible = false;
        Width = bounds.Width; Height = bounds.Height; Left = bounds.X; Top = bounds.Y;
        canvas = new OverlayCanvas(spotlight, preferences, bounds); Content = canvas;
        if (!spotlight && preferences.Look is "Picture" or "Wallpaper") canvas.Effect = new BlurEffect { Radius = Math.Clamp(preferences.Blur, 0, 60) };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            // Both overlays never take focus and stay out of Alt+Tab. Only the spotlight lets clicks through:
            // it covers the whole screen and the user works underneath it. The backdrop is a surface. A click
            // on it used to land on whatever hidden window was underneath, which then jumped in front.
            Native.SetWindowLongPtr(handle, -20, Native.GetWindowLongPtr(handle, -20) | 0x08000000 | 0x80 | (spotlight ? 0x20 : 0));
            // A click on the backdrop must not activate it either (WM_MOUSEACTIVATE -> MA_NOACTIVATE).
            if (!spotlight) HwndSource.FromHwnd(handle)?.AddHook((nint _, int message, nint _, nint _, ref bool handled) => { if (message != 0x21) return 0; handled = true; return 3; });
        };
    }
    // Whether mouse clicks pass through this window to what is underneath.
    internal bool ClickThrough
    {
        get { nint handle = new WindowInteropHelper(this).Handle; return handle != 0 && (Native.GetWindowLongPtr(handle, -20) & 0x20) != 0; }
    }
    public void Position(nint foreground)
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0) return;
        Native.SetWindowPos(handle, spotlight ? (nint)(-1) : foreground != 0 ? foreground : (nint)1, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10);
    }
    public void Redraw() => canvas.InvalidateVisual();
}
internal sealed class OverlayCanvas(bool spotlight, Preferences p, System.Drawing.Rectangle bounds) : FrameworkElement
{
    string? imagePath;
    ImageBrush? image;
    static Color Parse(string value, string fallback) { try { return (Color)ColorConverter.ConvertFromString(value); } catch { return (Color)ColorConverter.ConvertFromString(fallback); } }
    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        var rect = new System.Windows.Rect(0, 0, width, height);
        if (spotlight)
        {
            Native.GetCursorPos(out var pos);
            double x = (pos.X - bounds.X) * width / bounds.Width, y = (pos.Y - bounds.Y) * height / bounds.Height;
            double size = Math.Clamp(p.SpotlightSize, 40, 700), r = size / 2;
            Geometry hole = p.SpotlightShape switch
            {
                "Square" => new RectangleGeometry(new(x - r, y - r, size, size), 18, 18),
                "Rectangle" => new RectangleGeometry(new(x - size, y - r, size * 2, size), 18, 18),
                "Band" => new RectangleGeometry(new(0, y - r / 2, width, r)),
                _ => new EllipseGeometry(new System.Windows.Point(x, y), r, r)
            };
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(p.Dim, 0.1, 0.95) * 255), 0, 0, 0)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(rect), hole));
            return;
        }
        Color a = Parse(p.Color, "#5145AC"), b = Parse(p.Color2, "#1CB8A8");
        if (p.Look is "Picture" or "Wallpaper")
        {
            string path = BackdropPicture.Path(p);
            // Decode once per path. A failure is remembered too, so a broken picture is not retried on every frame.
            // The backdrop then falls back to the gradient; the options page says why (BackdropPicture.Problem).
            if (imagePath != path) { imagePath = path; image = BackdropPicture.Load(path, Math.Min(bounds.Width, 3840), out _); }
            if (image != null) { dc.DrawRectangle(image, null, rect); return; }
        }
        if (p.Look == "Color") { dc.DrawRectangle(new SolidColorBrush(a), null, rect); return; }
        dc.DrawRectangle(new LinearGradientBrush(a, b, p.Angle), null, rect);
        if (p.Look == "Mesh")
        {
            var glow = new RadialGradientBrush(Color.FromArgb(200, 162, 100, 255), Colors.Transparent) { GradientOrigin = new(0.25, 0.2), Center = new(0.25, 0.2), RadiusX = 0.8, RadiusY = 1 };
            dc.DrawRectangle(glow, null, rect);
            dc.DrawRectangle(new RadialGradientBrush(Color.FromArgb(100, 20, 245, 193), Colors.Transparent) { Center = new(0.85, 0.8), GradientOrigin = new(0.85, 0.8) }, null, rect);
        }
    }
}
// The picture behind a Picture or Wallpaper backdrop, and the reason when it cannot be shown.
internal static class BackdropPicture
{
    internal static string Path(Preferences p)
    {
        if (p.Look != "Wallpaper") return p.Picture;
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"); return key?.GetValue("WallPaper") as string ?? "";
    }
    // Only fully qualified local paths are loaded. A network or URL path would make Poise contact another
    // computer, and a UNC path can send the user's Windows credentials to it.
    static bool IsLocal(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.StartsWith("//")) return false;
        try { return new System.IO.DriveInfo(System.IO.Path.GetPathRoot(path)!).DriveType is not System.IO.DriveType.Network; } catch (ArgumentException) { return false; }
    }
    internal static ImageBrush? Load(string path, int pixelWidth, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(path)) { problem = "No picture has been chosen."; return null; }
        if (!IsLocal(path)) { problem = "Only pictures on this PC's own drives can be used, not network locations."; return null; }
        if (!System.IO.File.Exists(path)) { problem = "The picture file is no longer there: " + path; return null; }
        try
        {
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = Math.Max(1, pixelWidth); bitmap.UriSource = new Uri(path, UriKind.Absolute); bitmap.EndInit(); bitmap.Freeze();
            var brush = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill }; brush.Freeze(); return brush;
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException or NotSupportedException or FormatException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            problem = "Windows could not open this picture. The file may be damaged, or it may be in a format (such as WebP or HEIC) that needs an extension from the Microsoft Store.";
            Log.Write($"backdrop picture {path}: {ex.GetType().Name}: {ex.Message}"); return null;
        }
    }
    // Why the current Picture or Wallpaper backdrop cannot show its picture, or null when it can or no picture is in use.
    internal static string? Problem(Preferences p)
    {
        if (p.Look is not ("Picture" or "Wallpaper")) return null;
        string path = Path(p);
        if (p.Look == "Wallpaper" && string.IsNullOrWhiteSpace(path)) return "Windows has no wallpaper picture set (a solid color or a slideshow that has not started).";
        Load(path, 96, out string? problem); return problem;
    }
}
