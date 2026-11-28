using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace Poise;
internal static class Ui
{
    public static TextBlock Text(string text, double size = 13, bool muted = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Text"); return t;
    }
    public static Button Button(string text, Action action, bool accent = false)
    {
        var b = new Button { Content = text }; AutomationProperties.SetName(b, text);
        if (accent) { b.Background = Brush("#BBE96A"); b.Foreground = Brush("#1D2415"); b.FontWeight = FontWeights.SemiBold; }
        b.Click += (_, _) => action(); return b;
    }
    public static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    public static Border Card(UIElement child, Thickness? margin = null)
    {
        var b = new Border { Child = child, CornerRadius = new CornerRadius(13), Padding = new Thickness(13), Margin = margin ?? new Thickness(0, 7, 0, 7), BorderThickness = new Thickness(1) };
        b.SetResourceReference(Border.BackgroundProperty, "Surface"); b.SetResourceReference(Border.BorderBrushProperty, "Line"); return b;
    }
    public static FrameworkElement Icon(SwitchDefinition d, int size = 32)
    {
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(9), Background = Brush(d.Color), Child = new TextBlock { Text = d.Glyph, FontSize = size * 0.6, Foreground = Brush("#20212B"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, Margin = new Thickness(0, 0, 10, 0) };
    }
    public static ComboBox Choice(IEnumerable<string> values, string selected, Action<string> changed)
    {
        var c = new ComboBox { ItemsSource = values.ToArray(), SelectedItem = selected };
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is string value) changed(value); }; return c;
    }
    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node) continue;
            if (node is T match) yield return match;
            foreach (var inner in Descendants<T>(node)) yield return inner;
        }
    }
    public static void Capture(Window window, string path)
    {
        window.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); encoder.Save(stream);
    }
}
