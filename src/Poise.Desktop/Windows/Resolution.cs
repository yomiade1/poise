using System.Runtime.InteropServices;
using System.Text.Json;

namespace Poise.Windows;
// The display resolution a scene asks for while it runs. wanted is the running scene's choice ("As it is" when
// none runs); held is the mode recorded in the journal while a change is pending. "On" means the display is in
// the mode Poise put it in, read from the journal's record so that it still holds after the scene has stopped
// or Poise has restarted, when the scene's setting can no longer be asked.
internal sealed class ResolutionAdapter(Func<string> wanted, Func<string?> held) : Adapter("recordingResolution")
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Device
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, DriverExtra;
        public uint Fields;
        public int X, Y;
        public uint Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel, Width, Height, Flags, Frequency, ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    sealed record Values(uint Width, uint Height, uint Bits, uint Frequency);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string? device, uint index, ref Device result, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref Mode result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref Mode mode, nint hwnd, uint flags, nint param);
    static (Device Device, string Identity) Primary()
    {
        for (uint i = 0; i < 64; i++)
        {
            var d = new Device { Size = (uint)Marshal.SizeOf<Device>(), Name = "", Description = "", Id = "", Key = "" };
            if (!EnumDisplayDevices(null, i, ref d, 0)) break;
            if ((d.Flags & 5) != 5) continue;
            var monitor = new Device { Size = (uint)Marshal.SizeOf<Device>(), Name = "", Description = "", Id = "", Key = "" };
            if (!EnumDisplayDevices(d.Name, 0, ref monitor, 1) || string.IsNullOrEmpty(monitor.Id)) throw new InvalidOperationException("The primary monitor identity could not be resolved.");
            return (d, d.Name + "|" + d.Id + "|" + monitor.Id);
        }
        throw new InvalidOperationException("No primary monitor is available.");
    }
    static Mode Current(string device)
    {
        var mode = new Mode { Size = (ushort)Marshal.SizeOf<Mode>(), DeviceName = "", FormName = "" };
        if (!EnumDisplaySettings(device, -1, ref mode)) throw new InvalidOperationException("Current display mode could not be read.");
        return mode;
    }
    static string Value(Mode mode) => JsonSerializer.Serialize(new Values(mode.Width, mode.Height, mode.BitsPerPel, mode.Frequency));
    protected override Snapshot Observe()
    {
        var (device, identity) = Primary(); var mode = Current(device.Name);
        string value = Value(mode);
        return new(identity, value, held() is string recorded ? recorded == value : wanted() == $"{mode.Width} × {mode.Height}");
    }
    public static string[] Modes()
    {
        try
        {
            var (device, _) = Primary(); var rows = new HashSet<string>();
            for (int i = 0; i < 1024; i++) { var mode = new Mode { Size = (ushort)Marshal.SizeOf<Mode>(), DeviceName = "", FormName = "" }; if (!EnumDisplaySettings(device.Name, i, ref mode)) break; if (mode.Width >= 800 && mode.Height >= 600) rows.Add($"{mode.Width} × {mode.Height}"); }
            return ["As it is", .. rows.OrderBy(s => int.Parse(s.Split(' ')[0]))];
        }
        catch { return ["As it is"]; }
    }
    public override Result<Change> Prepare(bool on) => Guard(() =>
    {
        var before = Observe(); if (before.On || !on) return new Change(before, before);
        string[] parts = wanted().Split('×', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !uint.TryParse(parts[0], out uint width) || !uint.TryParse(parts[1], out uint height)) throw new InvalidOperationException("Choose a supported resolution for this scene first.");
        var (device, _) = Primary(); var mode = Current(device.Name); mode.Width = width; mode.Height = height;
        mode.Fields = 0x80000 | 0x100000 | 0x40000 | 0x400000;
        if (ChangeDisplaySettingsEx(device.Name, ref mode, 0, 2, 0) != 0) throw new InvalidOperationException("This monitor does not support that resolution with its current refresh rate and color depth.");
        return new Change(before, new(before.Identity, Value(mode), true));
    });
    protected override void Apply(Snapshot target)
    {
        var (device, identity) = Primary(); if (identity != target.Identity) throw new InvalidOperationException("The primary monitor identity changed. Its mode was not modified.");
        var values = JsonSerializer.Deserialize<Values>(target.Value)!; var mode = Current(device.Name);
        mode.Width = values.Width; mode.Height = values.Height; mode.BitsPerPel = values.Bits; mode.Frequency = values.Frequency; mode.Fields = 0x80000 | 0x100000 | 0x40000 | 0x400000;
        if (ChangeDisplaySettingsEx(device.Name, ref mode, 0, 2, 0) != 0) throw new InvalidOperationException("The requested display mode is no longer supported.");
        int result = ChangeDisplaySettingsEx(device.Name, ref mode, 0, 0, 0); if (result != 0) throw new InvalidOperationException("Windows refused the display mode (" + result + ").");
    }
}
