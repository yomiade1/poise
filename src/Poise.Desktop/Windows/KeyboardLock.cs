using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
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
    KeyboardLockWindow? hud;
    readonly Dispatcher dispatcher;
    public event Action? Unlocked;
    public KeyboardLockAdapter(Dispatcher dispatcher) : base("keyboardLock") { this.dispatcher = dispatcher; callback = OnKey; }
    protected override Snapshot Observe() => new("owned-keyboard-hook", Volatile.Read(ref hook) == 0 ? "0" : "1", Volatile.Read(ref hook) != 0);
    protected override void Apply(Snapshot state)
    {
        if (!state.On) { Dispose(); return; }
        if (hook != 0) return;
        Start();
        hud = new KeyboardLockWindow(Release);
        hud.Closed += (_, _) => { if (hook != 0) Release(); };
        hud.Place();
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
        Pressed(Marshal.ReadInt32(lparam), wparam == 0x100 || wparam == 0x104);
        return 1;
    }
    // One key going down or up while locked. Five presses of Esc in a row unlock; any other key starts the
    // count again. The window is told on the UI thread, which may be busy: the count never waits for it.
    internal void Pressed(int key, bool down)
    {
        int before = escapeCount;
        if (key == 27)
        {
            if (down && !escapeDown) { escapeCount++; if (escapeCount >= Confirmations.EscPresses) dispatcher.BeginInvoke(Release); }
            escapeDown = down;
        }
        else if (down) escapeCount = 0;
        if (escapeCount != before) { int now = escapeCount; dispatcher.BeginInvoke(() => hud?.ShowProgress(now)); }
    }
    // For the smoke walk.
    internal KeyboardLockWindow? Window => hud;
    void Release() { Dispose(); Unlocked?.Invoke(); }
    public void Dispose()
    {
        var t = thread; thread = null;
        if (t != null) { Native.PostThreadMessage(hookThread, 0x12, 0, 0); if (!t.Join(2000)) throw new InvalidOperationException("The keyboard lock did not stop. Press Esc five times."); }
        var old = hud; hud = null; old?.Close();
    }
}
