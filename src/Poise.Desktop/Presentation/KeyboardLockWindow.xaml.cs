using System.Windows;
using System.Windows.Shapes;

namespace Poise;

// Shown while the keyboard is locked: how far the five presses of Esc have got, and a button for the mouse.
// It never takes focus (there is no keyboard to give it), and appears on the display the pointer is on.
public partial class KeyboardLockWindow : Window
{
    public KeyboardLockWindow(Action unlock)
    {
        InitializeComponent();
        Unlock.Click += (_, _) => unlock();
        SourceInitialized += (_, _) => { Hud.NeverActive(this); Chrome.Refresh(this); };
        ShowProgress(0, announce: false);
    }
    internal int Pressed { get; private set; }
    internal int FilledDots => Dots.Children.OfType<Ellipse>().Count(dot => dot.Fill != null);
    internal string ProgressText => Progress.Text;
    // pressed: how many presses of Esc in a row have been counted.
    public void ShowProgress(int pressed, bool announce = true)
    {
        Pressed = Math.Clamp(pressed, 0, Confirmations.EscPresses);
        int i = 0;
        foreach (var dot in Dots.Children.OfType<Ellipse>())
        {
            bool filled = i++ < Pressed;
            if (filled) { dot.SetResourceReference(Shape.FillProperty, "Accent"); dot.SetResourceReference(Shape.StrokeProperty, "Accent"); }
            else { dot.Fill = null; dot.SetResourceReference(Shape.StrokeProperty, "Ctl"); }
        }
        Progress.Text = Confirmations.EscProgress(Pressed);
        if (announce) Hud.Announce(Progress, Confirmations.EscProgressName(Pressed) + ". " + Progress.Text);
    }
    public void Place()
    {
        Hud.Place(this);
        Hud.Announce(Progress, "Keyboard locked. " + Progress.Text + ", or use the Unlock button with the mouse.", important: true);
    }
}
