using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.IO;

namespace Poise.Windows;

internal abstract class Adapter(string id) : ISwitchAdapter
{
    public string Id { get; } = id;
    protected abstract Snapshot Observe();
    protected abstract void Apply(Snapshot target);
    public Result<Snapshot> Read() => Guard(Observe);
    public virtual Result<Change> Prepare(bool on) => Guard(() =>
    {
        var before = Observe(); return new Change(before, before.On == on ? before : new(before.Identity, on ? "1" : "0", on));
    });
    public Result<Snapshot> Write(Snapshot target) => Guard(() => { Apply(target); return Reread(target); });
    // Reads back the target that was just written. Adapters that address a recorded target override this.
    protected virtual Snapshot Reread(Snapshot target) => Observe();
    protected Result<T> Guard<T>(Func<T> call)
    {
        try { return Result<T>.Success(call()); }
        catch (UnauthorizedAccessException ex) { return Result<T>.Fail(FailureKind.Permission, ex.Message); }
        // InvalidCastException is how a COM object reports that it lacks an interface (some audio drivers).
        // Unhandled exceptions now end the app, so a failed native read must stay a failed read.
        catch (Exception ex) when (ex is Win32Exception or COMException or InvalidCastException or InvalidOperationException or IOException or ArgumentException or NotSupportedException or JsonException)
        {
            // What Windows said is for Details and the log. What the user reads is a sentence about this switch.
            int? code = ex switch { Win32Exception w => unchecked((int)(0x80070000u | (uint)(w.NativeErrorCode & 0xFFFF))), COMException c => c.HResult, InvalidCastException => unchecked((int)0x80004002), _ => null };
            var (message, detail) = SystemErrors.Plain(Id, code, ex.Message);
            if (detail != null) Remember(Id, detail);
            return Result<T>.Fail(FailureKind.Native, message, detail);
        }
    }
    // Each distinct failure is logged once, not once a second while the flyout is open.
    static readonly HashSet<string> logged = [];
    static void Remember(string id, string detail) { bool first; lock (logged) first = logged.Add(id + "|" + detail); if (first) Log.Write($"{id}: {detail}"); }
}
// One-time commands Windows runs at the user's next sign-in, then forgets.
internal static class RunOnce
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";
    // Sets the entry, or removes it when command is null. False when Windows did not allow it (a policy can).
    internal static bool Write(string name, string? command)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (command != null) key.SetValue(name, command); else key.DeleteValue(name, false);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Log.Write($"sign-in recovery entry: {ex.Message}"); return false; }
    }
    internal static string? Read(string name) { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(name) as string; }
}
internal sealed class Unavailable(string id, string reason) : ISwitchAdapter
{
    public string Id => id;
    public Result<Snapshot> Read() => Result<Snapshot>.Fail(FailureKind.Unavailable, reason);
    public Result<Change> Prepare(bool on) => Result<Change>.Fail(FailureKind.Unavailable, reason);
    public Result<Snapshot> Write(Snapshot state) => Read();
}
internal sealed class PowerAdapter() : Adapter("keepAwake"), IDisposable
{
    nint handle;
    protected override Snapshot Observe() => new("owned-power-request", handle == 0 ? "0" : "1", handle != 0);
    protected override void Apply(Snapshot state)
    {
        if (!state.On) { Dispose(); return; }
        if (handle != 0) return;
        nint text = Marshal.StringToHGlobalUni("Poise: Keep Awake");
        try
        {
            var reason = new Native.ReasonContext { Version = 0, Flags = 1, Reason = text };
            handle = Native.PowerCreateRequest(ref reason);
            if (handle == 0 || handle == -1) { handle = 0; throw new Win32Exception(); }
            if (!Native.PowerSetRequest(handle, 0) || !Native.PowerSetRequest(handle, 1)) { Dispose(); throw new Win32Exception(); }
        }
        finally { Marshal.FreeHGlobal(text); }
    }
    public void Dispose()
    {
        if (handle == 0) return;
        Native.PowerClearRequest(handle, 0); Native.PowerClearRequest(handle, 1); Native.CloseHandle(handle); handle = 0;
    }
}
// Read() here and in the other adapters marked IBackgroundRead uses no instance state, or only state that is
// replaced as a whole, so the background reader may call it while the UI thread prepares or writes.
internal sealed class TaskbarAdapter() : Adapter("taskbar"), IBackgroundRead
{
    protected override Snapshot Observe() { if (Native.FindWindow("Shell_TrayWnd", null) == 0) throw new InvalidOperationException("The Windows taskbar is unavailable in this desktop session."); var bar = Native.Bar(); var flags = (long)Native.SHAppBarMessage(4, ref bar); return new("windows-taskbar-state", flags.ToString(), (flags & 1) != 0); }
    public override Result<Change> Prepare(bool on) => Guard(() => { var b = Observe(); long value = long.Parse(b.Value); var a = new Snapshot(b.Identity, (on ? value | 1 : value & ~1L).ToString(), on); return new Change(b, a); });
    protected override void Apply(Snapshot target) { var b = Native.Bar(); b.Param = (nint)long.Parse(target.Value); Native.SHAppBarMessage(10, ref b); }
}
internal sealed class DesktopIconsAdapter() : Adapter("desktopIcons"), ITargetedRead, IBackgroundRead
{
    static nint View()
    {
        nint view = 0;
        Native.EnumWindows((w, _) => { var def = Native.FindWindowEx(w, 0, "SHELLDLL_DefView", null); if (def != 0) view = Native.FindWindowEx(def, 0, "SysListView32", null); return view == 0; }, 0);
        if (view == 0) throw new InvalidOperationException("Windows desktop icon view is unavailable. Explorer may be restarting.");
        return view;
    }
    protected override Snapshot Observe() { nint w = View(); bool hidden = !Native.IsWindowVisible(w); return new(Native.Identity(w), hidden ? "1" : "0", hidden); }
    // Poise only hides the icon window itself. When Explorer restarts, that window is destroyed and the new one
    // follows the user's own "Show desktop icons" setting, so a change to a destroyed window needs no restoration.
    public Result<Snapshot> ReadTarget(Snapshot before)
    {
        string[] parts = before.Identity.Split(':');
        if (parts.Length == 3 && long.TryParse(parts[0], out long handle) && Native.Matches((nint)handle, before.Identity) == false)
            return Result<Snapshot>.Fail(FailureKind.Gone, "The desktop icon window Poise hid no longer exists.");
        return Read();
    }
    protected override void Apply(Snapshot target)
    {
        nint w = View(); if (Native.Identity(w) != target.Identity) throw new InvalidOperationException("Explorer desktop identity changed. No new window was modified.");
        Native.ShowWindow(w, target.On ? 0 : 5);
    }
}
internal sealed class ThemeAdapter() : Adapter("darkMode"), IBackgroundRead
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    static readonly string[] Names = ["AppsUseLightTheme", "SystemUsesLightTheme"];
    protected override Snapshot Observe()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        int?[] values = Names.Select(n => key?.GetValue(n) switch { null => (int?)null, int i => i, _ => throw new InvalidOperationException("Windows theme settings have an unsupported value type. They were preserved.") }).ToArray();
        return new("HKCU-theme", JsonSerializer.Serialize(values), values.All(v => v == 0));
    }
    public override Result<Change> Prepare(bool on) => Guard(() => { var b = Observe(); return new Change(b, b.On == on ? b : new(b.Identity, JsonSerializer.Serialize(new[] { on ? 0 : 1, on ? 0 : 1 }), on)); });
    protected override void Apply(Snapshot state)
    {
        var values = JsonSerializer.Deserialize<int?[]>(state.Value)!;
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        for (int i = 0; i < Names.Length; i++) if (values[i] is int value) key.SetValue(Names[i], value, RegistryValueKind.DWord); else key.DeleteValue(Names[i], false);
        // Broadcasting waits on each top-level window in turn, so a hung app could freeze the panel. Notify in the background.
        _ = Task.Run(() => Native.SendMessageTimeout((nint)0xffff, 0x1a, 0, "ImmersiveColorSet", 2, 1000, out _));
    }
}
internal sealed record WindowState(long Handle, string Identity, bool Minimized);
internal sealed class OtherAppsAdapter(Func<nint> foreground, Preferences prefs) : Adapter("otherApps"), ICompositeRestore, IBackgroundRead, IChangeNote
{
    static readonly bool selfElevated = Native.Elevated((uint)Environment.ProcessId);
    // What the last Prepare left alone, for the user. Windows refuses to let Poise minimize a window that runs
    // as administrator, and a window that is not responding would not act on the request in time; waiting for
    // either only stalled the flyout for a second and then reported a failure.
    public string? Note { get; private set; }
    static string Count(int n, string one, string many) => n == 1 ? one : $"{n} {many}";

    // What Poise minimized, and whether that is in effect. Replaced as a whole and never edited in place,
    // so a read on the background thread always sees one consistent pair.
    sealed record Held(IReadOnlyList<WindowState> Targets, bool Applied);
    volatile Held held = new([], false);
    // true: the recorded window; false: provably a different window or none; null: identity cannot be read now.
    static bool? Matches(WindowState t) => Native.Matches((nint)t.Handle, t.Identity);
    protected override Snapshot Observe()
    {
        var now = held;
        var states = now.Targets.Select(t => t with { Minimized = Matches(t) == true && Native.IsIconic((nint)t.Handle) }).ToArray();
        return new("owned-window-set", JsonSerializer.Serialize(states), now.Applied && states.Any(t => t.Minimized));
    }
    // Skip windows a user would not think of as an app window: other virtual desktops and suspended Store apps
    // (cloaked), tool palettes, and windows that never take focus.
    static bool Candidate(nint w)
    {
        if (!Native.IsWindowVisible(w) || Native.IsIconic(w) || Native.GetWindow(w, 4) != 0 || Native.Cloaked(w)) return false;
        long ex = Native.GetWindowLongPtr(w, -20);
        return (ex & 0x80) == 0 && (ex & 0x08000000) == 0;
    }
    public override Result<Change> Prepare(bool on) => Guard(() =>
    {
        Note = null;
        if (!on) return new Change(Observe(), new("owned-window-set", "[]", false));
        int elevated = 0, busy = 0;
        nint keep = foreground(); Native.GetWindowThreadProcessId(keep, out uint keepPid);
        var found = new List<WindowState>();
        Native.EnumWindows((w, _) =>
        {
            if (!Candidate(w)) return true;
            Native.GetWindowThreadProcessId(w, out uint pid);
            if (pid == Environment.ProcessId || pid == keepPid) return true;
            if (Native.Class(w) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            try { using var p = Process.GetProcessById((int)pid); if (prefs.KeptApps.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase) || p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return true;
                if (!selfElevated && Native.Elevated(pid)) { elevated++; return true; }
                if (Native.IsHungAppWindow(w)) { busy++; return true; }
                found.Add(new(w.ToInt64(), Native.Identity(w), false)); } catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException) { }
            return true;
        }, 0);
        var left = new List<string>();
        if (elevated > 0) left.Add(Count(elevated, "One window that runs as administrator was left as it is", "windows that run as administrator were left as they are") + ". Poise can only minimize those when it is itself run as administrator.");
        if (busy > 0) left.Add(Count(busy, "One window that is not responding was left as it is", "windows that are not responding were left as they are") + ".");
        Note = left.Count == 0 ? null : string.Join(" ", left);
        held = new(found, false);
        var before = Observe();
        return new Change(before, new(before.Identity, JsonSerializer.Serialize(found.Select(t => t with { Minimized = true }).ToArray()), found.Count > 0));
    });
    // ShowWindowAsync never blocks on a hung app. The window state is then polled briefly so the readback
    // reflects what actually happened; a window that did not respond in time is reported, not assumed.
    static void Settle(IEnumerable<WindowState> rows)
    {
        var pending = rows.ToList();
        for (int i = 0; i < 40 && pending.Count > 0; i++)
        {
            pending.RemoveAll(r => Matches(r) != true || Native.IsIconic((nint)r.Handle) == r.Minimized);
            if (pending.Count > 0) Thread.Sleep(25);
        }
    }
    protected override void Apply(Snapshot state)
    {
        var rows = JsonSerializer.Deserialize<List<WindowState>>(state.Value)!;
        if (rows.Any(r => Matches(r) == null)) throw new InvalidOperationException("An app window's identity could not be read. No windows were changed.");
        var live = rows.Where(r => Matches(r) == true).ToList();
        // SW_SHOWMINNOACTIVE leaves focus where it is; SW_SHOWNOACTIVATE brings a window back at its last size.
        foreach (var row in live) Native.ShowWindowAsync((nint)row.Handle, row.Minimized ? 7 : 4);
        Settle(live);
        held = new(rows, state.On);
    }
    public Result<bool> Restore(Change change) => Guard(() =>
    {
        var before = JsonSerializer.Deserialize<List<WindowState>>(change.Before.Value)!;
        var restore = new List<WindowState>();
        foreach (var row in before)
        {
            // A closed window, or a handle now used by a different process, needs no restoration.
            // A window whose identity cannot be checked right now stays pending.
            bool? same = Matches(row);
            if (same == false) continue;
            if (same == null) throw new InvalidOperationException("A window's identity could not be checked. Restoration remains pending.");
            if (Native.IsIconic((nint)row.Handle) && !row.Minimized) { Native.ShowWindowAsync((nint)row.Handle, 4); restore.Add(row); }
        }
        Settle(restore);
        if (restore.Any(r => Matches(r) == true && Native.IsIconic((nint)r.Handle))) throw new InvalidOperationException("A window did not restore. It may be busy; retry Restore Everything.");
        held = new([], false); return true;
    });
}
