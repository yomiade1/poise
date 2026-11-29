using System.Windows;

namespace Poise;

// Shown while the keyboard is locked. The designed on-screen feedback is a later release; this is the same
// window as before, on the theme, so that no default-styled control is left anywhere.
public partial class KeyboardLockWindow : Window
{
    public KeyboardLockWindow(Action unlock)
    {
        InitializeComponent();
        Unlock.Click += (_, _) => unlock();
        SourceInitialized += (_, _) => Chrome.Refresh(this);
        var area = SystemParameters.WorkArea; Left = area.Left + (area.Width - Width) / 2; Top = area.Bottom - 215;
    }
}
