using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace Poise;

// The small amount of plumbing the views are bound through. Views are written once in XAML; what they show
// changes only because a property here said it changed.
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; PropertyChanged?.Invoke(this, new(name)); return true;
    }
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}
public sealed class Command(Action run, Func<bool>? allowed = null) : ICommand
{
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? parameter) => allowed?.Invoke() ?? true;
    public void Execute(object? parameter) => run();
}
// Text in XAML, by its key in Strings/en.json: Text="{p:Str Link.AllowOnce}". Read once, when the view is built;
// the language does not change while Poise runs.
[System.Windows.Markup.MarkupExtensionReturnType(typeof(string))]
public sealed class StrExtension : System.Windows.Markup.MarkupExtension
{
    public StrExtension() { }
    public StrExtension(string key) => Key = key;
    [System.Windows.Markup.ConstructorArgument("key")] public string Key { get; set; } = "";
    public override object ProvideValue(IServiceProvider serviceProvider) => T.S(Key);
}
// One choice in a segmented control or list: what it is called and what it stands for.
public sealed record Choice<T>(T Value, string Name)
{
    public override string ToString() => Name;
}
// What a stored choice is called on screen. Settings keep values such as "Compact" or "Under Show all" in
// English, whatever the language; this gives the name to show for one: the string Choice.<parameter>.<value>
// when there is one, otherwise the value itself (a display's name, a scene the user named).
public sealed class ChoiceNameConverter : IValueConverter
{
    public static string Name(string? family, object? value)
    {
        string text = value?.ToString() ?? ""; string key = $"Choice.{family}.{text.Replace(" ", "")}";
        return family != null && T.Has(key) ? T.S(key) : text;
    }
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Name(parameter as string, value);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
// true, a non-empty string, a count above zero or a non-null object shows the element; with parameter "not", the opposite.
public sealed class VisConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool show = value switch { bool b => b, string s => s.Length > 0, int i => i > 0, null => false, _ => true };
        if (parameter as string == "not") show = !show;
        return show ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
// An empty string as null, so that a control with no reason to give has no tooltip rather than an empty one.
public sealed class NullIfEmptyConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is string { Length: > 0 } s ? s : null;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
