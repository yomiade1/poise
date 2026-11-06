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
    public Result<Snapshot> Write(Snapshot target) => Guard(() => { Apply(target); return Observe(); });
    protected static Result<T> Guard<T>(Func<T> call)
    {
        try { return Result<T>.Success(call()); }
        catch (UnauthorizedAccessException ex) { return Result<T>.Fail(FailureKind.Permission, ex.Message); }
        catch (Exception ex) when (ex is Win32Exception or COMException or InvalidOperationException or IOException or ArgumentException or NotSupportedException)
        { return Result<T>.Fail(FailureKind.Native, ex.Message); }
    }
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
internal sealed class TaskbarAdapter() : Adapter("dock")
{
    protected override Snapshot Observe() { if (Native.FindWindow("Shell_TrayWnd", null) == 0) throw new InvalidOperationException("The Windows taskbar is unavailable in this desktop session."); var bar = Native.Bar(); var flags = (long)Native.SHAppBarMessage(4, ref bar); return new("windows-taskbar-state", flags.ToString(), (flags & 1) != 0); }
    public override Result<Change> Prepare(bool on) => Guard(() => { var b = Observe(); long value = long.Parse(b.Value); var a = new Snapshot(b.Identity, (on ? value | 1 : value & ~1L).ToString(), on); return new Change(b, a); });
    protected override void Apply(Snapshot target) { var b = Native.Bar(); b.Param = (nint)long.Parse(target.Value); Native.SHAppBarMessage(10, ref b); }
}
internal sealed class DesktopIconsAdapter() : Adapter("desktopIcons")
{
    static nint View()
    {
        nint view = 0;
        Native.EnumWindows((w, _) => { var def = Native.FindWindowEx(w, 0, "SHELLDLL_DefView", null); if (def != 0) view = Native.FindWindowEx(def, 0, "SysListView32", null); return view == 0; }, 0);
        if (view == 0) throw new InvalidOperationException("Windows desktop icon view is unavailable. Explorer may be restarting.");
        return view;
    }
    protected override Snapshot Observe() { nint w = View(); bool hidden = !Native.IsWindowVisible(w); return new(Native.Identity(w), hidden ? "1" : "0", hidden); }
    protected override void Apply(Snapshot target)
    {
        nint w = View(); if (Native.Identity(w) != target.Identity) throw new InvalidOperationException("Explorer desktop identity changed. No new window was modified.");
        Native.ShowWindow(w, target.On ? 0 : 5);
    }
}
internal sealed class ThemeAdapter() : Adapter("darkMode")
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
        Native.SendMessageTimeout((nint)0xffff, 0x1a, 0, "ImmersiveColorSet", 2, 1000, out _);
    }
}
internal sealed record WindowState(long Handle, string Identity, bool Minimized);
internal sealed class OtherAppsAdapter(Func<nint> foreground, Preferences prefs) : Adapter("otherApps"), ICompositeRestore
{
    List<WindowState> targets = [];
    bool applied;
    static bool Matches(WindowState t) { try { return Native.Identity((nint)t.Handle) == t.Identity; } catch { return false; } }
    protected override Snapshot Observe()
    {
        var states = targets.Select(t => t with { Minimized = Matches(t) && Native.IsIconic((nint)t.Handle) }).ToArray();
        return new("owned-window-set", JsonSerializer.Serialize(states), applied && states.Any(t => t.Minimized));
    }
    public override Result<Change> Prepare(bool on) => Guard(() =>
    {
        if (!on) return new Change(Observe(), new("owned-window-set", "[]", false));
        nint keep = foreground(); Native.GetWindowThreadProcessId(keep, out uint keepPid);
        var found = new List<WindowState>();
        Native.EnumWindows((w, _) =>
        {
            if (!Native.IsWindowVisible(w) || Native.IsIconic(w) || Native.GetWindow(w, 4) != 0) return true;
            Native.GetWindowThreadProcessId(w, out uint pid);
            if (pid == Environment.ProcessId || pid == keepPid) return true;
            if (Native.Class(w) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            try { using var p = Process.GetProcessById((int)pid); if (prefs.KeptApps.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase) || p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return true; found.Add(new(w.ToInt64(), Native.Identity(w), false)); } catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException) { }
            return true;
        }, 0);
        targets = found; applied = false;
        var before = Observe();
        return new Change(before, new(before.Identity, JsonSerializer.Serialize(found.Select(t => t with { Minimized = true }).ToArray()), found.Count > 0));
    });
    protected override void Apply(Snapshot state)
    {
        var rows = JsonSerializer.Deserialize<List<WindowState>>(state.Value)!;
        foreach (var row in rows)
        {
            if (!Matches(row)) throw new InvalidOperationException("An app window changed identity; unchanged targets are retained for restoration.");
            Native.ShowWindow((nint)row.Handle, row.Minimized ? 6 : 4);
        }
        targets = rows; applied = state.On;
    }
    public Result<bool> Restore(Change change) => Guard(() =>
    {
        var before = JsonSerializer.Deserialize<List<WindowState>>(change.Before.Value)!;
        foreach (var row in before)
        {
            // Exited windows need no restore; an existing window with unresolved identity remains pending.
            if (!Native.IsWindow((nint)row.Handle)) continue;
            if (!Matches(row)) throw new InvalidOperationException("A window handle was reused. Restoration remains pending for identity review.");
            if (Native.IsIconic((nint)row.Handle) && !row.Minimized) Native.ShowWindow((nint)row.Handle, 4);
            if (Native.IsIconic((nint)row.Handle)) throw new InvalidOperationException("A window did not restore. Retry Restore Everything.");
        }
        targets = []; applied = false; return true;
    });
}
