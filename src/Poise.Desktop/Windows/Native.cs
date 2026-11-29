using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Poise.Windows;
internal static class Native
{
    internal delegate bool EnumProc(nint hwnd, nint param);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, nint param);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    internal static bool Cloaked(nint hwnd) => DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
    [DllImport("user32.dll")] internal static extern int GetMessage(out Message message, nint hwnd, uint min, uint max);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool PostThreadMessage(uint thread, uint message, nint wparam, nint lparam);
    [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] internal static extern bool AttachConsole(int process);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern nint FindWindow(string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent, nint after, string? cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern nint SendMessage(nint hwnd, uint message, nint wparam, nint lparam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern nint SendMessageTimeout(nint hwnd, uint msg, nint wparam, string? lparam, uint flags, uint timeout, out nint result);
    [DllImport("shell32.dll")] internal static extern nuint SHAppBarMessage(uint message, ref AppBar data);
    [DllImport("user32.dll")] internal static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] internal static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    internal delegate nint HookProc(int code, nint wparam, nint lparam);
    [DllImport("user32.dll", SetLastError = true)] internal static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hook, int code, nint wparam, nint lparam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern nint GetModuleHandle(string? name);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern nint PowerCreateRequest(ref ReasonContext context);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool PowerSetRequest(nint handle, int type);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool PowerClearRequest(nint handle, int type);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(nint handle);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern bool IsHungAppWindow(nint hwnd);
    // Asks Windows to start Poise again, with these arguments, if it crashes or stops responding.
    // Flags 4 | 8: not after an update or a restart of Windows, which sign-in recovery covers. Returns an HRESULT.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern int RegisterApplicationRestart(string? commandLine, int flags);
    [DllImport("kernel32.dll")] internal static extern int UnregisterApplicationRestart();
    internal delegate void WinEventProc(nint hook, uint eventId, nint hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public uint Size; public Rect Monitor, Work; public uint Flags; }
    // The work area, in pixels, and the scale of one monitor. The scale is that monitor's own, whatever monitor
    // the asking window is on.
    static (PixelRect Work, double Scale) Monitor(nint monitor)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfo(monitor, ref info)) throw new InvalidOperationException("The display Poise should open on could not be read.");
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
        return (new(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top), scale);
    }
    internal static (PixelRect Work, double Scale) MonitorAtCursor() { GetCursorPos(out var at); return Monitor(MonitorFromPoint(at, 2)); }
    internal static (PixelRect Work, double Scale) MonitorOf(nint hwnd) => Monitor(MonitorFromWindow(hwnd, 2));
    internal static PixelRect Bounds(nint hwnd) { GetWindowRect(hwnd, out var r); return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);
    // Whether a process runs elevated (as administrator). Windows does not let a process that is not elevated
    // minimize, restore or message the windows of one that is. A process that cannot even be opened for a
    // limited query is beyond our reach in the same way.
    internal static bool Elevated(uint pid)
    {
        nint process = OpenProcess(0x1000, false, pid);
        if (process == 0) return Marshal.GetLastWin32Error() == 5;
        try
        {
            if (!OpenProcessToken(process, 8, out nint token)) return Marshal.GetLastWin32Error() == 5;
            try { return GetTokenInformation(token, 20, out int elevated, sizeof(int), out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref uint size);
    // The full path of a process's program, or null when Windows will not say. Works for programs that run as
    // administrator, which Process.MainModule does not.
    internal static string? ProcessPath(uint pid)
    {
        nint process = OpenProcess(0x1000, false, pid); if (process == 0) return null;
        try { var path = new StringBuilder(1024); uint size = (uint)path.Capacity; return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null; }
        finally { CloseHandle(process); }
    }
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    // The size of a small icon (what the notification area shows) at the primary display's scale.
    internal static int SmallIconSize() { try { int size = GetSystemMetricsForDpi(49, GetDpiForSystem()); return size > 0 ? size : 16; } catch (EntryPointNotFoundException) { return 16; } }
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Message { public nint Hwnd; public uint Id; public nint WParam, LParam; public uint Time; public Point Point; public uint Private; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct AppBar { public uint Size; public nint Window; public uint Callback, Edge; public Rect Rect; public nint Param; }
    [StructLayout(LayoutKind.Sequential, Size = 32)] internal struct ReasonContext { public uint Version, Flags; public nint Reason; }
    // For the smoke walk: MSG, APPBARDATA, REASON_CONTEXT and MONITORINFO as this process lays them out.
    internal static (int Message, int AppBar, int Reason, int Monitor) StructSizes() => (Marshal.SizeOf<Message>(), Marshal.SizeOf<AppBar>(), Marshal.SizeOf<ReasonContext>(), Marshal.SizeOf<MonitorInfo>());
    internal static AppBar Bar() => new() { Size = (uint)Marshal.SizeOf<AppBar>() };
    internal static string Identity(nint hwnd)
    {
        if (!IsWindow(hwnd)) throw new InvalidOperationException("The window no longer exists.");
        GetWindowThreadProcessId(hwnd, out uint pid);
        using var p = Process.GetProcessById((int)pid);
        return $"{hwnd.ToInt64()}:{pid}:{p.StartTime.ToUniversalTime().Ticks}";
    }
    // true: the window recorded by identity still exists. false: it is provably gone (closed, or its handle now
    // belongs to a different process). null: its identity cannot be read right now.
    internal static bool? Matches(nint hwnd, string identity)
    {
        if (!IsWindow(hwnd)) return false;
        try { return Identity(hwnd) == identity; }
        catch (InvalidOperationException) { return IsWindow(hwnd) ? null : false; }
        catch (ArgumentException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
    internal static string Class(nint hwnd) { var b = new StringBuilder(256); GetClassName(hwnd, b, b.Capacity); return b.ToString(); }
}
