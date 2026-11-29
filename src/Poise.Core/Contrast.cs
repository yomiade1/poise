using System.Globalization;

namespace Poise;

// WCAG 2.x contrast between two opaque colours, and the pairs of theme tokens that must meet it. The pairs are
// here, not in the desktop project, so the same list is checked against the token files by the core suite and
// against the live resources (including the high-contrast set, which comes from Windows) by the smoke walk.
public static class Contrast
{
    public const double Text = 4.5, Boundary = 3.0;
    // Every colour a theme defines. A theme that lacks one, or defines another, fails the checks.
    public static readonly string[] Tokens = ["Bg", "Surface", "Raised", "Line", "Ctl", "Text", "Muted", "Accent", "OnAccent", "Focus", "WarnBg", "WarnLine", "WarnText"];
    // Foreground on background: text, which needs 4.5:1.
    public static readonly (string Fore, string Back)[] TextPairs =
    [
        ("Text", "Bg"), ("Text", "Surface"), ("Text", "Raised"),
        ("Muted", "Bg"), ("Muted", "Surface"), ("Muted", "Raised"),
        ("OnAccent", "Accent"),
        ("WarnText", "WarnBg"), ("WarnText", "Bg"), ("WarnText", "Surface"), ("WarnText", "Raised"),
    ];
    // Control boundaries, state fills and focus rings against what they sit on: 3:1.
    public static readonly (string Fore, string Back)[] BoundaryPairs =
    [
        ("Ctl", "Bg"), ("Ctl", "Surface"), ("Ctl", "Raised"),
        ("Focus", "Bg"), ("Focus", "Surface"), ("Focus", "Raised"),
        ("Accent", "Bg"), ("Accent", "Surface"), ("Accent", "Raised"),
        ("WarnLine", "WarnBg"), ("WarnLine", "Bg"), ("WarnLine", "Surface"),
    ];
    public static (byte R, byte G, byte B) Parse(string hex)
    {
        string h = hex.Trim().TrimStart('#');
        if (h.Length == 8) h = h[2..]; // #AARRGGBB: tokens checked here are opaque.
        if (h.Length != 6) throw new FormatException($"'{hex}' is not a #RRGGBB colour.");
        return (byte.Parse(h[..2], NumberStyles.HexNumber), byte.Parse(h[2..4], NumberStyles.HexNumber), byte.Parse(h[4..], NumberStyles.HexNumber));
    }
    public static double Luminance(byte r, byte g, byte b)
    {
        static double Channel(byte c) { double s = c / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }
    public static double Ratio((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        double la = Luminance(a.R, a.G, a.B), lb = Luminance(b.R, b.G, b.B);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
    public static double Ratio(string a, string b) => Ratio(Parse(a), Parse(b));
    // Every pair that falls short in one set of colours, as readable lines. Empty when the theme passes.
    public static List<string> Problems(string theme, IReadOnlyDictionary<string, string> colours)
    {
        var problems = new List<string>();
        foreach (string missing in Tokens.Where(t => !colours.ContainsKey(t))) problems.Add($"{theme}: no colour for {missing}");
        foreach (string extra in colours.Keys.Where(k => !Tokens.Contains(k))) problems.Add($"{theme}: {extra} is not a known token");
        void Pairs((string Fore, string Back)[] pairs, double needed, string what)
        {
            foreach (var (fore, back) in pairs)
            {
                if (!colours.TryGetValue(fore, out string? f) || !colours.TryGetValue(back, out string? b)) continue;
                double ratio = Ratio(f, b);
                if (ratio < needed) problems.Add($"{theme}: {fore} {f} on {back} {b} is {ratio:0.00}:1, {what} needs {needed:0.0}:1");
            }
        }
        Pairs(TextPairs, Text, "text"); Pairs(BoundaryPairs, Boundary, "a boundary");
        return problems;
    }
}
