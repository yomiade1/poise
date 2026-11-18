using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Poise.Windows;
// The low-level hook runs on its own thread with its own message loop. Windows silently removes a hook whose
// thread stalls past LowLevelHooksTimeout, so it must never share a thread with UI work, audio COM calls or
// window enumeration.
internal sealed class KeyboardLockAdapter : Adapter, IDisposable
{
    nint hook;
    uint hookThread;
    Thread? thread;
    readonly Native.HookProc callback;
    int escapeCount;
    bool escapeDown;
    Window? hud;
    readonly Dispatcher dispatcher;
    public event Action? Unlocked;
    public KeyboardLockAdapter(Dispatcher dispatcher) : base("keyboardLock") { this.dispatcher = dispatcher; callback = OnKey; }
    protected override Snapshot Observe() => new("owned-keyboard-hook", Volatile.Read(ref hook) == 0 ? "0" : "1", Volatile.Read(ref hook) != 0);
    protected override void Apply(Snapshot state)
    {
        if (!state.On) { Dispose(); return; }
        if (hook != 0) return;
        Start();
        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = "⌨  Keyboard locked", Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(new TextBlock { Text = "Press Esc five times to unlock", Foreground = Brushes.LightGray, Margin = new Thickness(0, 8, 0, 12) });
        var unlock = new Button { Content = "Unlock now", Padding = new Thickness(12, 6, 12, 6) };
        unlock.Click += (_, _) => Release(); stack.Children.Add(unlock);
        hud = new Window { Title = "Keyboard locked", Width = 350, Height = 165, Topmost = true, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = new SolidColorBrush(Color.FromRgb(30, 32, 39)), Content = stack };
        hud.Closed += (_, _) => { if (hook != 0) Release(); };
        var area = SystemParameters.WorkArea; hud.Left = area.Left + (area.Width - hud.Width) / 2; hud.Top = area.Bottom - 215; hud.Show();
    }
    void Start()
    {
        escapeCount = 0; escapeDown = false;
        using var ready = new ManualResetEventSlim();
        int error = 0;
        thread = new Thread(() =>
        {
            hookThread = Native.GetCurrentThreadId();
            nint h = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
            if (h == 0) error = Marshal.GetLastWin32Error();
            Volatile.Write(ref hook, h); ready.Set();
            if (h == 0) return;
            while (Native.GetMessage(out _, 0, 0, 0) > 0) { }
            Native.UnhookWindowsHookEx(h); Volatile.Write(ref hook, 0);
        }) { IsBackground = true, Name = "Poise keyboard lock" };
        thread.Start();
        if (!ready.Wait(5000)) throw new InvalidOperationException("The keyboard lock did not start.");
        if (hook == 0) { thread.Join(1000); thread = null; throw new Win32Exception(error); }
    }
    // Runs on the hook thread only.
    nint OnKey(int code, nint wparam, nint lparam)
    {
        if (code < 0) return Native.CallNextHookEx(hook, code, wparam, lparam);
        int key = Marshal.ReadInt32(lparam);
        bool down = wparam == 0x100 || wparam == 0x104;
        if (key == 27)
        {
            if (down && !escapeDown) { escapeCount++; if (escapeCount >= 5) dispatcher.BeginInvoke(Release); }
            escapeDown = down;
        }
        else if (down) escapeCount = 0;
        return 1;
    }
    void Release() { Dispose(); Unlocked?.Invoke(); }
    public void Dispose()
    {
        var t = thread; thread = null;
        if (t != null) { Native.PostThreadMessage(hookThread, 0x12, 0, 0); if (!t.Join(2000)) throw new InvalidOperationException("The keyboard lock did not stop. Press Esc five times."); }
        var old = hud; hud = null; old?.Close();
    }
}
