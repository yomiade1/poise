using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace Poise;

// The theme: which set of colour tokens is in use, and the marks the smoke walk reads to tell a control that
// Poise styled from one that still has the look Windows gives it by default.
public static class Skin
{
    // Set by every style in Theme.xaml. A visible control without it is using a default template.
    public static readonly DependencyProperty ThemedProperty = DependencyProperty.RegisterAttached("Themed", typeof(bool), typeof(Skin), new PropertyMetadata(false));
    public static bool GetThemed(DependencyObject o) => (bool)o.GetValue(ThemedProperty);
    public static void SetThemed(DependencyObject o, bool value) => o.SetValue(ThemedProperty, value);
    // Set on the few elements whose colour is the user's own data (backdrop swatches and preview), which is
    // why it is not a token.
    public static readonly DependencyProperty OwnColorProperty = DependencyProperty.RegisterAttached("OwnColor", typeof(bool), typeof(Skin), new PropertyMetadata(false));
    public static bool GetOwnColor(DependencyObject o) => (bool)o.GetValue(OwnColorProperty);
    public static void SetOwnColor(DependencyObject o, bool value) => o.SetValue(OwnColorProperty, value);

    public static readonly string[] Themes = ["Dark", "Light", "Contrast"];
    public static string Current { get; private set; } = "";
    static ResourceDictionary? tokens;
    // The theme to use: high contrast whenever Windows has it on, whatever the user chose; otherwise their
    // choice, where "System" follows the Windows app mode.
    public static string Choose(string preference, bool highContrast, bool systemLight) =>
        highContrast ? "Contrast" : preference == "Light" || (preference == "System" && systemLight) ? "Light" : "Dark";
    public static ResourceDictionary Load(string theme) => theme == "Contrast" ? FromSystemColors()
        : new ResourceDictionary { Source = new Uri($"/{Assembly};component/Presentation/Tokens.{theme}.xaml", UriKind.Relative) };
    // The theme files are compiled into whichever program shows them: Poise itself, and its installer.
    static readonly string Assembly = typeof(Skin).Assembly.GetName().Name!;
    public static Uri ThemeUri => new($"/{Assembly};component/Presentation/Theme.xaml", UriKind.Relative);
    // Right to left for languages written that way. Every window takes it from WindowBase in Theme.xaml.
    public static FlowDirection Flow => T.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    // Set while nobody is watching (an unattended run): nothing animates.
    public static bool Still { get; set; }
    // High contrast themes are the user's own colours. Each token maps to the system colour with the same job,
    // so text is always the theme's text colour on the theme's background and nothing relies on a tint.
    static ResourceDictionary FromSystemColors()
    {
        var d = new ResourceDictionary();
        void Set(string key, Color c) { var b = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B)); b.Freeze(); d[key] = b; }
        Set("Bg", SystemColors.WindowColor); Set("Surface", SystemColors.WindowColor); Set("Raised", SystemColors.WindowColor);
        Set("Line", SystemColors.WindowTextColor); Set("Ctl", SystemColors.WindowTextColor);
        Set("Text", SystemColors.WindowTextColor); Set("Muted", SystemColors.WindowTextColor);
        Set("Accent", SystemColors.HighlightColor); Set("OnAccent", SystemColors.HighlightTextColor);
        Set("Focus", SystemColors.HotTrackColor);
        Set("WarnBg", SystemColors.WindowColor); Set("WarnLine", SystemColors.WindowTextColor); Set("WarnText", SystemColors.WindowTextColor);
        return d;
    }
    // Swaps the one token dictionary. Everything in Theme.xaml and the views refers to tokens dynamically.
    public static void Apply(Application app, string theme)
    {
        var next = Load(theme);
        var merged = app.Resources.MergedDictionaries;
        if (tokens != null) merged[merged.IndexOf(tokens)] = next; else merged.Insert(0, next);
        tokens = next; Current = theme;
        foreach (Window w in app.Windows) Chrome.Refresh(w);
    }
    public static Color Of(string token) => ((SolidColorBrush)Application.Current.Resources[token]).Color;
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    // The colours of a theme as the contrast check wants them.
    public static Dictionary<string, string> Colours(ResourceDictionary d) => d.Keys.Cast<object>().ToDictionary(k => k.ToString()!, k => Hex(((SolidColorBrush)d[k]).Color));
}

// A glyph from Segoe Fluent Icons (Windows 11) or Segoe MDL2 Assets (the same code points, older drawings).
// Icons here are decoration beside a name, so they are left out of the UI Automation tree.
public sealed class Icon : TextBlock
{
    static readonly FontFamily Family = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public Icon()
    {
        // Only what no use ever changes is set here. Size and alignment come from the implicit style in Theme.xaml:
        // a value set here would be a local value, which outranks what a template says for its own elements.
        FontFamily = Family; TextWrapping = TextWrapping.NoWrap; IsHitTestVisible = false; Focusable = false;
    }
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}

// The knob of a toggle switch. It slides to the other side when the switch changes, unless Windows' "animation
// effects" setting is off or nobody is watching (an unattended run), in which case it is simply there.
public static class Knob
{
    public static readonly DependencyProperty TravelProperty = DependencyProperty.RegisterAttached("Travel", typeof(double), typeof(Knob), new PropertyMetadata(0.0));
    public static double GetTravel(DependencyObject o) => (double)o.GetValue(TravelProperty);
    public static void SetTravel(DependencyObject o, double value) => o.SetValue(TravelProperty, value);
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool?), typeof(Knob), new PropertyMetadata(false, (o, e) => { if (o is FrameworkElement knob) Move(knob, e.NewValue as bool? == true, knob.IsLoaded && Motion); }));
    public static bool? GetOn(DependencyObject o) => (bool?)o.GetValue(OnProperty);
    public static void SetOn(DependencyObject o, bool? value) => o.SetValue(OnProperty, value);
    static bool Motion => SystemParameters.ClientAreaAnimation && !Skin.Still;
    // Where the knob is now, in units from its off position. For the smoke walk.
    internal static double Offset(FrameworkElement knob) => knob.RenderTransform is TranslateTransform t ? t.X : 0;
    internal static void Move(FrameworkElement knob, bool on, bool animate, double milliseconds = 130)
    {
        if (knob.RenderTransform is not TranslateTransform slide || slide.IsFrozen) knob.RenderTransform = slide = new TranslateTransform();
        double to = on ? GetTravel(knob) : 0;
        if (!animate) { slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = to; return; }
        // From where the knob is now (it may be part-way through an earlier glide) to where it belongs. The
        // value underneath is set first, so that is where it rests when the glide ends or is cut short.
        double from = slide.X;
        var glide = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
        slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = to; slide.BeginAnimation(TranslateTransform.XProperty, glide);
    }
}

// An items control that is only a way of repeating a template. A plain ItemsControl tells UI Automation that
// each item is a "data item" named after its class; this one says nothing, so a screen reader meets the
// buttons and switches inside directly, under the headings that group them.
public sealed class Repeater : ItemsControl
{
    public Repeater() { Focusable = false; IsTabStop = false; }
    protected override AutomationPeer OnCreateAutomationPeer() => new Plain(this);
    sealed class Plain(FrameworkElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}

// A row with a label on the left and a control on the right, which puts the control under the label when the
// two no longer fit side by side. This is what lets Settings work in a 480-unit-wide window.
public sealed class ReflowRow : Panel
{
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(ReflowRow), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    // The least width the label keeps before the control moves below it.
    public static readonly DependencyProperty LabelMinProperty = DependencyProperty.Register(nameof(LabelMin), typeof(double), typeof(ReflowRow), new FrameworkPropertyMetadata(200.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double LabelMin { get => (double)GetValue(LabelMinProperty); set => SetValue(LabelMinProperty, value); }
    bool stacked;
    protected override Size MeasureOverride(Size available)
    {
        if (InternalChildren.Count == 0) return default;
        var label = InternalChildren[0]; var rest = InternalChildren.Cast<UIElement>().Skip(1).Where(c => c.Visibility != Visibility.Collapsed).ToArray();
        double width = double.IsInfinity(available.Width) ? 10000 : available.Width;
        double controls = 0, tallest = 0;
        foreach (var c in rest) { c.Measure(new Size(width, double.PositiveInfinity)); controls += c.DesiredSize.Width; tallest = Math.Max(tallest, c.DesiredSize.Height); }
        controls += Gap * Math.Max(0, rest.Length - 1);
        stacked = rest.Length > 0 && width < LabelMin + Gap + controls;
        if (stacked)
        {
            label.Measure(new Size(width, double.PositiveInfinity));
            // Controls go side by side under the label, onto further lines when they do not fit.
            var lines = Lines(rest, width); double used = lines.Max(l => l.Width);
            return new Size(Math.Min(width, Math.Max(label.DesiredSize.Width, used)), label.DesiredSize.Height + Gap * 0.5 + lines.Sum(l => l.Height) + Gap * 0.5 * (lines.Count - 1));
        }
        label.Measure(new Size(Math.Max(0, width - controls - (rest.Length > 0 ? Gap : 0)), double.PositiveInfinity));
        return new Size(double.IsInfinity(available.Width) ? label.DesiredSize.Width + Gap + controls : width, Math.Max(label.DesiredSize.Height, tallest));
    }
    List<(List<UIElement> Items, double Width, double Height)> Lines(UIElement[] controls, double width)
    {
        var lines = new List<(List<UIElement> Items, double Width, double Height)>(); var items = new List<UIElement>(); double x = 0, tallest = 0;
        foreach (var c in controls)
        {
            double w = c.DesiredSize.Width;
            if (items.Count > 0 && x + Gap + w > width) { lines.Add((items, x, tallest)); items = []; x = 0; tallest = 0; }
            x += (items.Count > 0 ? Gap : 0) + w; tallest = Math.Max(tallest, c.DesiredSize.Height); items.Add(c);
        }
        if (items.Count > 0 || lines.Count == 0) lines.Add((items, x, tallest));
        return lines;
    }
    protected override Size ArrangeOverride(Size final)
    {
        if (InternalChildren.Count == 0) return final;
        var label = InternalChildren[0]; var rest = InternalChildren.Cast<UIElement>().Skip(1).Where(c => c.Visibility != Visibility.Collapsed).ToArray();
        double controls = rest.Sum(c => c.DesiredSize.Width) + Gap * Math.Max(0, rest.Length - 1);
        if (stacked)
        {
            label.Arrange(new Rect(0, 0, final.Width, label.DesiredSize.Height));
            double y = label.DesiredSize.Height + Gap * 0.5;
            foreach (var line in Lines(rest, final.Width))
            {
                double x = 0;
                foreach (var c in line.Items) { double w = Math.Min(c.DesiredSize.Width, Math.Max(0, final.Width - x)); c.Arrange(new Rect(x, y, w, line.Height)); x += w + Gap; }
                y += line.Height + Gap * 0.5;
            }
            return final;
        }
        label.Arrange(new Rect(0, 0, Math.Max(0, final.Width - controls - (rest.Length > 0 ? Gap : 0)), final.Height));
        double right = final.Width - controls;
        foreach (var c in rest) { c.Arrange(new Rect(Math.Max(0, right), 0, c.DesiredSize.Width, final.Height)); right += c.DesiredSize.Width + Gap; }
        return final;
    }
}

// Window chrome from the Desktop Window Manager: rounded corners, a border in the theme's line colour, a title
// bar that matches the theme, and (for the flyout) the system backdrop behind a tint. None of it needs a
// layered window, which is what AllowsTransparency made of the flyout and why it had no shadow.
public static class Chrome
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
    // Whether a window asked for the system backdrop, and what Windows said. For the smoke walk and the log.
    public static readonly DependencyProperty BackdropProperty = DependencyProperty.RegisterAttached("Backdrop", typeof(bool), typeof(Chrome), new PropertyMetadata(false));
    public static bool GetBackdrop(DependencyObject o) => (bool)o.GetValue(BackdropProperty);
    public static void SetBackdrop(DependencyObject o, bool value) => o.SetValue(BackdropProperty, value);
    public static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(string), typeof(Chrome), new PropertyMetadata(""));
    public static string GetState(DependencyObject o) => (string)o.GetValue(StateProperty);
    // Set for the smoke walk, whose screenshots are rendered by WPF and cannot include what the DWM draws.
    public static bool SolidOnly { get; set; }
    static int ColorRef(Color c) => c.R | c.G << 8 | c.B << 16;
    // Call once the window has a handle, and again whenever the theme changes.
    public static void Refresh(Window window)
    {
        nint hwnd = new WindowInteropHelper(window).Handle; if (hwnd == 0) return;
        bool contrast = Skin.Current == "Contrast";
        int dark = Skin.Current == "Dark" ? 1 : 0, round = 2, border = ColorRef(Skin.Of(contrast ? "Text" : "Line")), caption = ColorRef(Skin.Of("Bg")), text = ColorRef(Skin.Of("Text"));
        var state = new List<string>();
        // Each attribute is tried on its own: an older Windows refuses the ones it does not know and keeps the rest.
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));                                              // DWMWA_USE_IMMERSIVE_DARK_MODE
        if (DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)) == 0) state.Add("rounded corners");      // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND
        if (DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int)) == 0) state.Add("border");              // DWMWA_BORDER_COLOR
        if (!contrast) { DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int)); } // DWMWA_CAPTION_COLOR, DWMWA_TEXT_COLOR
        bool material = false;
        if (GetBackdrop(window) && HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target })
        {
            // DWMWA_SYSTEMBACKDROP_TYPE: 3 is the acrylic used by transient surfaces such as flyouts; 1 turns it off.
            // Not in high contrast, and not on a Windows that does not know the attribute (before 22H2). With
            // transparency effects turned off in Windows, the DWM itself draws a plain colour instead.
            int type = !contrast && !SolidOnly && Environment.OSVersion.Version.Build >= 22621 && SystemParameters.IsGlassEnabled ? 3 : 1;
            material = type == 3 && DwmSetWindowAttribute(hwnd, 38, ref type, sizeof(int)) == 0;
            if (!material && type == 3) { type = 1; DwmSetWindowAttribute(hwnd, 38, ref type, sizeof(int)); }
            var margins = material ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 } : new Margins();
            if (material && DwmExtendFrameIntoClientArea(hwnd, ref margins) != 0) material = false;
            var bg = Skin.Of("Bg");
            // With the backdrop, the window's own background is a tint that still carries most of the colour, so
            // text contrast stays close to the token values. Without it, the background is the solid token.
            target.BackgroundColor = material ? Colors.Transparent : bg;
            var fill = new SolidColorBrush(material ? System.Windows.Media.Color.FromArgb(0xD9, bg.R, bg.G, bg.B) : bg); fill.Freeze();
            window.Background = fill;
            state.Add(material ? "system backdrop" : "solid background");
        }
        window.SetValue(StateProperty, string.Join(", ", state));
    }
}
