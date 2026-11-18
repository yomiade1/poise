using System.Runtime.InteropServices;

namespace Poise.Windows;
public static class Audio
{
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float value, ref Guid context);
        void SetMasterVolumeLevelScalar(float value, ref Guid context);
        void GetMasterVolumeLevel(out float value);
        void GetMasterVolumeLevelScalar(out float value);
        void SetChannelVolumeLevel(uint channel, float value, ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel, float value, ref Guid context);
        void GetChannelVolumeLevel(uint channel, out float value);
        void GetChannelVolumeLevelScalar(uint channel, out float value);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    const int Render = 0, Capture = 1, Console = 0, Communications = 2;
    const uint Active = 1;
    // The microphone target is every distinct default capture device (the console default most apps use and the
    // communications default that call apps use), identified by endpoint ID and joined with '|'. Value holds one
    // mute bit per device in the same order. A single ID is the format earlier versions wrote.
    public static Snapshot Microphone() => Microphones(DefaultCaptureIds(), null);
    public static Snapshot Microphone(string identity, string? values = null)
    {
        string[] ids = identity.Split('|');
        if (values != null && (values.Length != ids.Length || values.Any(c => c is not ('0' or '1')))) throw new InvalidOperationException("The recorded microphone state is not in a recognized format. It was preserved.");
        return Microphones(ids, values);
    }
    static string[] DefaultCaptureIds()
    {
        var ids = new List<string>();
        WithEnumerator(e =>
        {
            foreach (int role in new[] { Console, Communications })
            {
                IDevice? device = null;
                try { e.GetDefaultAudioEndpoint(Capture, role, out device); device.GetId(out string id); if (!ids.Contains(id)) ids.Add(id); }
                catch (COMException) { }
                finally { if (device != null) Marshal.ReleaseComObject(device); }
            }
        });
        if (ids.Count == 0) throw new InvalidOperationException("No microphone is connected.");
        ids.Sort(StringComparer.Ordinal); return [.. ids];
    }
    static Snapshot Microphones(string[] ids, string? values)
    {
        var bits = new char[ids.Length];
        WithEnumerator(e =>
        {
            for (int i = 0; i < ids.Length; i++)
            {
                IDevice? device = null; IEndpointVolume? volume = null;
                try
                {
                    try { e.GetDevice(ids[i], out device); } catch (COMException) { throw new InvalidOperationException("A microphone Poise muted is no longer known to Windows. Check it in Sound settings, then Forget this change."); }
                    device.GetState(out uint state);
                    if (state != Active) throw new InvalidOperationException("A microphone Poise muted is disconnected. Reconnect it to restore it, or Forget this change.");
                    var iid = typeof(IEndpointVolume).GUID; device.Activate(ref iid, 23, IntPtr.Zero, out object obj); volume = (IEndpointVolume)obj;
                    if (values != null) { var context = Guid.Empty; volume.SetMute(values[i] == '1', ref context); }
                    volume.GetMute(out bool muted); bits[i] = muted ? '1' : '0';
                }
                finally { if (volume != null) Marshal.ReleaseComObject(volume); if (device != null) Marshal.ReleaseComObject(device); }
            }
        });
        string value = new(bits); return new(string.Join('|', ids), value, value.All(c => c == '1'));
    }
    // The System Sounds target is the session on one output device, identified by that device's endpoint ID.
    public static Snapshot Alerts() => Alerts(null, null);
    public static Snapshot Alerts(string? endpointId, bool? set)
    {
        Snapshot? found = null;
        Visit(endpointId, (id, control, volume) =>
        {
            if (found != null || control.IsSystemSoundsSession() != 0) return;
            if (set.HasValue) { var context = Guid.Empty; volume.SetMute(set.Value, ref context); }
            volume.GetMute(out bool mute); found = new(id, mute ? "1" : "0", mute);
        });
        return found ?? throw new InvalidOperationException(endpointId == null ? "No Windows System Sounds session exists yet. Play a system sound and try again." : "The output device Poise changed has no System Sounds session right now. Reconnect it to restore, or Forget this change.");
    }
    static void WithEnumerator(Action<IDevices> action)
    {
        IDevices? e = null;
        try { e = (IDevices)new Enumerator(); action(e); }
        finally { if (e != null) Marshal.ReleaseComObject(e); }
    }
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Enumerator
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices
    {
        void EnumAudioEndpoints(int flow, uint mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice endpoint);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice endpoint);
        void RegisterEndpointNotificationCallback(IntPtr client);
        void UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        void OpenPropertyStore(uint access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager
    {
        void GetAudioSessionControl(IntPtr id, uint flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr id, uint flags, out IntPtr volume);
        void GetSessionEnumerator(out ISessions sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions
    {
        void GetCount(out int count);
        void GetSession(int index, out IControl control);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, ref Guid context);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);
        [PreserveSig]
        int IsSystemSoundsSession();
        void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    static void Visit(string? endpointId, Action<string, IControl2, IVolume> action)
    {
        IDevices? enumerator = null;
        IDevice? endpoint = null;
        IManager? manager = null;
        ISessions? sessions = null;
        try
        {
            enumerator = (IDevices)new Enumerator();
            if (endpointId == null) enumerator.GetDefaultAudioEndpoint(Render, Console, out endpoint);
            else
            {
                try { enumerator.GetDevice(endpointId, out endpoint); } catch (COMException) { throw new InvalidOperationException("The output device Poise changed is no longer known to Windows. Check it in Sound settings, then Forget this change."); }
                endpoint.GetState(out uint state);
                if (state != Active) throw new InvalidOperationException("The output device Poise changed is disconnected. Reconnect it to restore, or Forget this change.");
            }
            endpoint.GetId(out string id);
            var iid = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
            endpoint.Activate(ref iid, 23, IntPtr.Zero, out var obj);
            manager = (IManager)obj;
            manager.GetSessionEnumerator(out sessions);
            sessions.GetCount(out int count);
            for (int i = 0; i < Math.Min(count, 1024); i++)
            {
                IControl? control = null;
                try
                {
                    sessions.GetSession(i, out control);
                    action(id, (IControl2)control, (IVolume)control);
                }
                finally
                {
                    if (control is not null)
                        Marshal.ReleaseComObject(control);
                }
            }
        }
        finally
        {
            if (sessions is not null)
                Marshal.ReleaseComObject(sessions);
            if (manager is not null)
                Marshal.ReleaseComObject(manager);
            if (endpoint is not null)
                Marshal.ReleaseComObject(endpoint);
            if (enumerator is not null)
                Marshal.ReleaseComObject(enumerator);
        }
    }
}
