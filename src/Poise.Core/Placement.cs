namespace Poise;

// A rectangle in physical pixels, as Windows reports monitors and windows.
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}
// Where windows go, kept free of any window so it can be tested. Sizes the app thinks in are WPF units
// (1/96 inch); scale is the target monitor's DPI divided by 96, and it must be the monitor the window is going
// to, not the one it was last on.
public static class Placement
{
    // The flyout: bottom-right corner of the work area, a margin in from both edges, no taller than the work area allows.
    public static (PixelRect Bounds, double Height) Flyout(PixelRect work, double scale, double width = 430, double maxHeight = 730, double minHeight = 320, double margin = 12)
    {
        if (!(scale > 0)) scale = 1;
        double room = work.Height / scale;
        double height = Math.Min(room, Math.Max(minHeight, Math.Min(maxHeight, room - 2 * margin)));
        int w = Math.Min(work.Width, (int)Math.Round(width * scale)), h = Math.Min(work.Height, (int)Math.Round(height * scale)), m = (int)Math.Round(margin * scale);
        return (new(Math.Max(work.Left, work.Right - w - m), Math.Max(work.Top, work.Bottom - h - m), w, h), h / scale);
    }
    // On-screen feedback: a window of this size (in units) on the given monitor, centred above the bottom edge
    // of its work area, or in its bottom-right corner. Never outside the work area.
    public static PixelRect Hud(PixelRect work, double scale, double width, double height, bool corner = false, double margin = 24)
    {
        if (!(scale > 0)) scale = 1;
        int w = Math.Min(work.Width, (int)Math.Ceiling(width * scale)), h = Math.Min(work.Height, (int)Math.Ceiling(height * scale)), m = (int)Math.Round(margin * scale);
        int left = corner ? work.Right - w - m : work.Left + (work.Width - w) / 2;
        return Into(new(left, work.Bottom - h - (corner ? m : 3 * m), w, h), work);
    }
    // A window's preferred size, or as much of the work area as there is.
    public static (double Width, double Height) Fit(double width, double height, PixelRect work, double scale, double margin = 16)
    {
        if (!(scale > 0)) scale = 1;
        return (Math.Max(1, Math.Min(width, work.Width / scale - 2 * margin)), Math.Max(1, Math.Min(height, work.Height / scale - 2 * margin)));
    }
    // The nearest rectangle that lies inside the work area: shrunk if it is larger, then moved if it sticks out.
    public static PixelRect Into(PixelRect window, PixelRect work)
    {
        int w = Math.Min(window.Width, work.Width), h = Math.Min(window.Height, work.Height);
        return new(Math.Clamp(window.Left, work.Left, work.Right - w), Math.Clamp(window.Top, work.Top, work.Bottom - h), w, h);
    }
}
