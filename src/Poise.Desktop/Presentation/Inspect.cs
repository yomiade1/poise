using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Poise;

// What the smoke walk looks for in a view that is on screen. Each method returns the problems it found, as
// lines a person can act on; an empty list means the view passed.
internal static class Inspect
{
    public static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        int n = root is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(root) : 0;
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false }) continue;
            yield return child;
            foreach (var inner in Visuals(child)) yield return inner;
        }
    }
    static string Where(DependencyObject o)
    {
        string name = o is FrameworkElement { Name.Length: > 0 } f ? " '" + f.Name + "'" : "";
        string said = o is ContentControl { Content: string s } ? " \"" + s + "\"" : o is TextBlock { Text.Length: > 0 } t ? " \"" + (t.Text.Length > 30 ? t.Text[..30] : t.Text) + "\"" : "";
        return o.GetType().Name + name + said;
    }
    // Controls that still look the way Windows draws them by default: any control whose style did not come
    // from Theme.xaml. Windows and plain content hosts draw nothing of their own, so they are not counted.
    public static List<string> Unthemed(DependencyObject root) =>
        [.. Visuals(root).OfType<Control>().Where(c => c.GetType() != typeof(ContentControl) && c is not Window and not UserControl and not Repeater && !Skin.GetThemed(c))
            .Select(c => "default-styled " + Where(c)).Distinct()];
    // Colours that are not one of the current theme's tokens. Transparent is not a colour. Elements marked
    // Skin.OwnColor (and what is inside them) show the user's own colours and are skipped. What is looked at is
    // what draws: borders, panels, shapes and text. A control's own colour properties only matter through the
    // parts of its template, which are these.
    public static List<string> HardCoded(DependencyObject root)
    {
        var allowed = Contrast.Tokens.Select(Skin.Of).Select(c => (c.R, c.G, c.B)).ToHashSet();
        var problems = new List<string>();
        void Check(DependencyObject o, string property, Brush? brush)
        {
            if (brush is null) return;
            if (brush is SolidColorBrush solid) { var c = solid.Color; if (c.A == 0 || allowed.Contains((c.R, c.G, c.B))) return; problems.Add($"{Where(o)} {property} is {Skin.Hex(c)}, which is not a theme colour"); }
            else problems.Add($"{Where(o)} {property} is a {brush.GetType().Name}, not a theme colour");
        }
        void Walk(DependencyObject node)
        {
            foreach (var child in Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node)).Select(i => VisualTreeHelper.GetChild(node, i)))
            {
                if (child is UIElement { IsVisible: false } || Skin.GetOwnColor(child)) continue;
                switch (child)
                {
                    case Border b: Check(b, "Background", b.Background); Check(b, "BorderBrush", b.BorderThickness == default ? null : b.BorderBrush); break;
                    case TextBlock t: Check(t, "Foreground", t.Foreground); Check(t, "Background", t.Background); break;
                    case Panel p: Check(p, "Background", p.Background); break;
                    case Shape s: Check(s, "Fill", s.Fill); Check(s, "Stroke", s.StrokeThickness == 0 ? null : s.Stroke); break;
                }
                Walk(child);
            }
        }
        Walk(root);
        return [.. problems.Distinct()];
    }
    // Text smaller than 12.
    public static List<string> SmallText(DependencyObject root) =>
        [.. Visuals(root).OfType<TextBlock>().Where(t => t is not Icon && t.Text.Length > 0 && t.FontSize < 12).Select(t => $"{Where(t)} is {t.FontSize} high; the minimum is 12").Distinct()];
    // Controls a keyboard user cannot reach, or that would not show where focus is. Parts inside another
    // control's template (a scroll bar's thumb, a combo box's button) are that control's business.
    public static List<string> Keyboard(DependencyObject root)
    {
        var problems = new List<string>();
        var rings = new[] { Application.Current.FindResource("FocusRing"), Application.Current.FindResource("FocusRingInside") };
        foreach (var c in Visuals(root).OfType<Control>())
        {
            if (c.TemplatedParent is Control || !c.IsEnabled) continue;
            if (c is not (ButtonBase or TextBoxBase or ComboBox or Slider or ListBoxItem)) continue;
            if (!c.Focusable || !KeyboardNavigation.GetIsTabStop(c)) problems.Add(Where(c) + " cannot be reached with the keyboard");
            else if (c is not TextBoxBase && !rings.Contains(c.FocusVisualStyle)) problems.Add(Where(c) + " has no focus indicator");
        }
        return [.. problems.Distinct()];
    }
    // What a screen reader is given: every element it can act on needs a name that is words, and no icon glyph
    // may be exposed as text. Read from the automation peers, which is what UI Automation clients see.
    public static List<string> Unnamed(UIElement root, out int interactive)
    {
        var problems = new List<string>(); int count = 0;
        static bool Glyph(string s) => s.Any(ch => ch >= '' && ch <= '');
        void Walk(AutomationPeer peer, int depth)
        {
            if (depth > 60) return;
            var owner = (peer as UIElementAutomationPeer)?.Owner;
            if (owner is { IsVisible: false }) return;
            string name = peer.GetName() ?? "";
            var type = peer.GetAutomationControlType();
            bool acts = peer is ItemAutomationPeer || owner is Control { Focusable: true } and not Window and not ScrollViewer and not ListBox;
            if (owner is ListBox && string.IsNullOrWhiteSpace(name)) problems.Add($"a list ({type}) has no accessible name");
            if (acts)
            {
                count++;
                if (string.IsNullOrWhiteSpace(name)) problems.Add($"{type} {(owner is null ? peer.GetClassName() : Where(owner))} has no accessible name");
            }
            if (Glyph(name)) problems.Add($"{type} exposes an icon glyph as its name or text");
            // Nothing is listening for automation events in this process, so each peer's list of children may be
            // left over from an earlier look at the view; ask for it afresh.
            peer.ResetChildrenCache();
            foreach (var child in peer.GetChildren() ?? []) Walk(child, depth + 1);
        }
        var top = UIElementAutomationPeer.CreatePeerForElement(root);
        if (top == null) problems.Add("the view has no automation peer"); else Walk(top, 0);
        interactive = count;
        return [.. problems.Distinct()];
    }
    // Elements that stick out of the right edge of the area they are laid out in (clipped or overlapping).
    public static List<string> Overflow(FrameworkElement area)
    {
        var problems = new List<string>(); double limit = area.ActualWidth + 1;
        foreach (var e in Visuals(area).OfType<FrameworkElement>())
        {
            if (e.ActualWidth <= 0 || e.TemplatedParent is ScrollBar or Track) continue;
            var box = e.TransformToAncestor(area).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
            if (box.Right > limit || box.Left < -1) problems.Add($"{Where(e)} spans {box.Left:0} to {box.Right:0} in an area {area.ActualWidth:0} wide");
        }
        return [.. problems.Distinct().Take(8)];
    }
    // A picture of one element at its full size, including what a scroll viewer around it would cut off.
    public static void CaptureElement(FrameworkElement element, string path, double margin = 20)
    {
        element.UpdateLayout();
        int width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth + 2 * margin)), height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight + 2 * margin));
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Skin.Of("Bg")), null, new Rect(0, 0, width, height));
        // The element is drawn where it sits in its parent, so the caller scrolls to the top first.
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(ground); bitmap.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var stream = File.Create(path); encoder.Save(stream);
    }
    // --- With the pseudo-locale on (T.Pseudo) ---
    // What is left of a piece of text once everything that came from the string resources is taken away.
    // Pseudo-localized strings are bracketed and may hold each other (a sentence with a name in it).
    static string NotFromResources(string text)
    {
        string before;
        do { before = text; text = System.Text.RegularExpressions.Regex.Replace(text, @"\[[^\[\]]*~+\]", " "); } while (text != before);
        return text;
    }
    // Text a person can see or a screen reader can say that did not come from the string resources: a sentence
    // still written in the code or the XAML. data says what is allowed to be itself: names the user chose,
    // key names, the product's name. Text in the monospace font is an example to type, and is skipped.
    public static List<string> Untranslated(DependencyObject root, Func<string, string> withoutData)
    {
        var problems = new List<string>(); var mono = Application.Current.TryFindResource("MonoFont") as FontFamily;
        void Look(DependencyObject where, string? text, string what)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (withoutData(NotFromResources(text)).Any(char.IsLetter)) problems.Add($"{Where(where)}: {what} is not from the string resources: \"{(text.Length > 80 ? text[..80] + "…" : text)}\"");
        }
        foreach (var o in Visuals(root))
        {
            if (o is UIElement { IsVisible: false }) continue;
            if (o is TextBlock t) { if (t is not Icon && !Equals(t.FontFamily, mono)) Look(t, t.Text, "text"); continue; }
            if (o is not FrameworkElement e) continue;
            Look(e, System.Windows.Automation.AutomationProperties.GetName(e), "the accessible name");
            Look(e, System.Windows.Automation.AutomationProperties.GetHelpText(e), "the help text");
            Look(e, e.ToolTip as string, "the tooltip");
            // A list item's content is its data (a stored value such as "Compact"). What it shows is drawn by its
            // template, whose text is looked at above, and what it is called is its accessible name.
            bool listItem = ItemsControl.ItemsControlFromItemContainer(e) is { } owner && owner.ItemContainerGenerator.ItemFromContainer(e) != DependencyProperty.UnsetValue && (owner.ItemTemplate != null || owner.ItemTemplateSelector != null);
            if (e is ContentControl { Content: string content } && !listItem) Look(e, content, "the label");
            if (e is HeaderedItemsControl { Header: string header }) Look(e, header, "the label");
            if (e is MenuItem { InputGestureText.Length: > 0 } item) Look(e, item.InputGestureText, "the note");
            if (e is Window w) Look(e, w.Title, "the title");
        }
        return [.. problems.Distinct()];
    }
    // Text that does not fit where it is: a line cut off at its right edge, or wrapped text cut off at the
    // bottom. Checked by measuring the text itself against the room its element was given. Data shown with an
    // ellipsis (a file name) may be cut; nothing else may.
    public static List<string> Clipped(DependencyObject root, Func<string, string> withoutData)
    {
        var problems = new List<string>();
        foreach (var t in Visuals(root).OfType<TextBlock>())
        {
            if (t is Icon || !t.IsVisible || t.Text.Length == 0 || t.ActualWidth <= 0) continue;
            // Data (nothing of it from the string resources, such as a file name) may be cut where it was given an
            // ellipsis for that purpose. Anything else that is cut is a problem, data or not.
            if (NotFromResources(t.Text) == t.Text && t.TextTrimming != TextTrimming.None) continue;
            var text = new FormattedText(t.Text, T.Culture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(t).PixelsPerDip);
            double room = t.ActualWidth - t.Padding.Left - t.Padding.Right;
            if (t.TextWrapping == TextWrapping.NoWrap) { if (text.WidthIncludingTrailingWhitespace > room + 1.5) problems.Add($"{Where(t)} needs {text.WidthIncludingTrailingWhitespace:0} and has {room:0}: its text is cut off"); }
            else
            {
                // Layout rounding can leave ActualWidth a fraction short of the width the text was laid out in.
                text.MaxTextWidth = Math.Max(1, room + 1);
                if (text.Height > t.ActualHeight + 2) problems.Add($"{Where(t)} needs {text.Height:0} of height and has {t.ActualHeight:0}: its text is cut off");
            }
        }
        return [.. problems.Distinct()];
    }
    // Everything the smoke walk checks in one view.
    public static List<string> All(Window window, string where, out int interactive)
    {
        window.UpdateLayout();
        return [.. Unthemed(window).Concat(HardCoded(window)).Concat(SmallText(window)).Concat(Keyboard(window)).Concat(Unnamed(window, out interactive)).Select(p => where + ": " + p)];
    }
    // The same for something shown in a popup (a drop-down list, a menu, a tooltip), which is a tree of its own.
    public static List<string> Popup(FrameworkElement root, string where)
    {
        root.UpdateLayout();
        var problems = Unthemed(root).Concat(HardCoded(root)).Concat(SmallText(root)).ToList();
        if (root is Control control && !Skin.GetThemed(control)) problems.Add("default-styled " + Where(control));
        if (!Visuals(root).Any()) problems.Add("nothing was shown");
        return [.. problems.Select(p => where + ": " + p)];
    }
    // A picture of the window as WPF draws it, on the theme's background (what the DWM adds is not in it).
    public static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        // The window's own size includes its title bar and frame, which WPF does not draw; its content's does not.
        var inside = window.Content as FrameworkElement is { ActualWidth: > 0, ActualHeight: > 0 } content ? content : window;
        int width = Math.Max(1, (int)Math.Ceiling(inside.ActualWidth)), height = Math.Max(1, (int)Math.Ceiling(inside.ActualHeight));
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Skin.Of("Bg")), null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(ground); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
