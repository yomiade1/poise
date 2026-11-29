using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Poise.Windows;
using Drawing = System.Drawing;

namespace Poise;

// The tray icon as a drawing, so that it can say what is going on and be made at whatever size and for
// whichever taskbar colour it is shown on. The mark is Poise's own: a ring with a bar across its middle.
//   Idle: the ring and the bar.            Scene: the ring filled, the bar cut out of it.
//   Muted: a round badge with a slash.     Attention: a triangular badge with an exclamation mark.
// State is told by shape as well as colour, and the tooltip always says it in words.
internal static class TrayIcons
{
    static Drawing.Color Ink(bool lightTaskbar) => lightTaskbar ? Drawing.Color.FromArgb(0x1C, 0x1D, 0x22) : Drawing.Color.White;
    internal static Drawing.Bitmap Draw(TrayKind kind, bool lightTaskbar, int size)
    {
        size = Math.Clamp(size, 16, 256);
        var bitmap = new Drawing.Bitmap(size, size, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Drawing.Graphics.FromImage(bitmap);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias; g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.Clear(Drawing.Color.Transparent);
        var ink = Ink(lightTaskbar); float s = size, stroke = Math.Max(1.6f, s * 0.11f), inset = stroke / 2 + s * 0.05f;
        // With a badge, the mark is drawn a little smaller and towards the top left, so that the badge sits
        // below its bar and only crosses the ring: the mark stays recognisable at 16 pixels.
        float m = kind is TrayKind.Muted or TrayKind.Attention ? s * 0.84f : s;
        var ring = new Drawing.RectangleF(inset, inset, m - 2 * inset, m - 2 * inset);
        float barWidth = m * 0.42f, barHeight = Math.Max(1.6f, s * 0.10f);
        var bar = new Drawing.RectangleF((m - barWidth) / 2, (m - barHeight) / 2, barWidth, barHeight);
        using var solid = new Drawing.SolidBrush(ink); using var clear = new Drawing.SolidBrush(Drawing.Color.Transparent);
        if (kind == TrayKind.Scene)
        {
            g.FillEllipse(solid, Drawing.RectangleF.Inflate(ring, stroke / 2, stroke / 2));
            g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy; g.FillRectangle(clear, bar); g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceOver;
        }
        else { using var pen = new Drawing.Pen(ink, stroke); g.DrawEllipse(pen, ring); g.FillRectangle(solid, bar); }
        if (kind is TrayKind.Muted or TrayKind.Attention)
        {
            // The badge sits in the lower right corner, on a patch cleared out of the mark so that it reads at 16 pixels.
            float b = s * 0.5f; var badge = new Drawing.RectangleF(s - b, s - b, b, b);
            g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceCopy; g.FillEllipse(clear, Drawing.RectangleF.Inflate(badge, s * 0.04f, s * 0.04f)); g.CompositingMode = Drawing.Drawing2D.CompositingMode.SourceOver;
            float line = Math.Max(1.4f, s * 0.09f);
            if (kind == TrayKind.Muted)
            {
                using var red = new Drawing.SolidBrush(lightTaskbar ? Drawing.Color.FromArgb(0xD1, 0x34, 0x38) : Drawing.Color.FromArgb(0xFF, 0x6B, 0x62));
                g.FillEllipse(red, badge);
                using var slash = new Drawing.Pen(lightTaskbar ? Drawing.Color.White : Drawing.Color.FromArgb(0x1C, 0x1D, 0x22), line) { StartCap = Drawing.Drawing2D.LineCap.Round, EndCap = Drawing.Drawing2D.LineCap.Round };
                g.DrawLine(slash, badge.Left + b * 0.28f, badge.Top + b * 0.28f, badge.Right - b * 0.28f, badge.Bottom - b * 0.28f);
            }
            else
            {
                using var amber = new Drawing.SolidBrush(lightTaskbar ? Drawing.Color.FromArgb(0x8A, 0x5A, 0x00) : Drawing.Color.FromArgb(0xFF, 0xD9, 0x8A));
                g.FillPolygon(amber, [new Drawing.PointF(badge.Left + b / 2, badge.Top), new Drawing.PointF(badge.Right, badge.Bottom), new Drawing.PointF(badge.Left, badge.Bottom)]);
                using var mark = new Drawing.Pen(lightTaskbar ? Drawing.Color.White : Drawing.Color.FromArgb(0x1C, 0x1D, 0x22), line);
                g.DrawLine(mark, badge.Left + b / 2, badge.Top + b * 0.38f, badge.Left + b / 2, badge.Top + b * 0.68f);
                g.DrawLine(mark, badge.Left + b / 2, badge.Top + b * 0.78f, badge.Left + b / 2, badge.Top + b * 0.90f);
            }
        }
        return bitmap;
    }
    // An icon that owns its own handle, so the bitmap and the temporary handle can be released at once.
    internal static Drawing.Icon Icon(TrayKind kind, bool lightTaskbar, int size)
    {
        using var bitmap = Draw(kind, lightTaskbar, size);
        nint handle = bitmap.GetHicon();
        try { using var borrowed = Drawing.Icon.FromHandle(handle); return (Drawing.Icon)borrowed.Clone(); }
        finally { Native.DestroyIcon(handle); }
    }
    // Whether the taskbar is light: Windows' own setting, or, in a high-contrast theme, whether its background is.
    internal static bool LightTaskbar()
    {
        if (SystemParameters.HighContrast) { var c = SystemColors.WindowColor; return (c.R * 299 + c.G * 587 + c.B * 114) / 1000 > 140; }
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }
}

// The tray icon's menu: a themed WPF menu in place of the one Windows Forms draws. It is an ordinary context
// menu, so the arrow keys, Enter and Esc work and UI Automation sees a menu with menu items. A menu needs an
// active window of ours to take the keyboard and to close on a click elsewhere; a one-pixel transparent
// window under the pointer is that window while the menu is open.
public sealed class TrayMenu
{
    readonly DesktopApp app;
    readonly Action<string> run;
    Window? host;
    public ContextMenu Menu { get; } = new();
    public TrayMenu(DesktopApp app, Action<string> run)
    {
        this.app = app; this.run = run;
        AutomationProperties.SetName(Menu, "Poise");
        Menu.Closed += (_, _) => host?.Hide();
    }
    public void Fill()
    {
        Menu.Items.Clear(); var coordinator = app.Coordinator;
        foreach (var (id, text, note, enabled) in TrayState.Menu(coordinator.Journal, coordinator.RunningSceneName, (app.CountingScene ?? app.Preferences.SelectedScene()).Name, app.CountdownLeft != null, DateTimeOffset.UtcNow))
        {
            if (id == "settings") Menu.Items.Add(new Separator());
            var item = new MenuItem { Header = text, InputGestureText = note, IsEnabled = enabled, Tag = id, FontWeight = id == "open" ? FontWeights.SemiBold : FontWeights.Normal };
            AutomationProperties.SetName(item, note.Length > 0 ? T.F("TrayMenu.Item.Name", text, note) : text);
            item.Click += (_, _) => run(id);
            Menu.Items.Add(item);
        }
    }
    public void Open()
    {
        Fill();
        host ??= new Window { Title = T.S("TrayMenu.Title"), Width = 1, Height = 1, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowInTaskbar = false, Topmost = true };
        nint handle = new WindowInteropHelper(host).EnsureHandle();
        Native.GetCursorPos(out var at);
        Native.SetWindowPos(handle, -1, at.X, at.Y, 1, 1, 0x10);
        host.Show(); host.Activate(); Native.SetForegroundWindow(handle);
        Menu.PlacementTarget = host; Menu.Placement = PlacementMode.MousePoint; Menu.IsOpen = true;
        // Keyboard focus on the first line, so the arrow keys work at once.
        host.Dispatcher.BeginInvoke(() => { if (Menu.IsOpen && Menu.Items.OfType<MenuItem>().FirstOrDefault() is { } first) first.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
    }
    public void Close() { Menu.IsOpen = false; host?.Close(); host = null; }
}
