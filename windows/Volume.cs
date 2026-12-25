using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

/// The pointer turns 270 degrees: from bottom left (0%) to bottom right (100%).
static class Turn {
    public const double Sweep = 270;
    /// One press of an arrow key, or one step of the mouse wheel.
    public const double Step = 0.02;

    public static double Angle(double level) { return -Sweep / 2 + Sweep * level; }

    /// Degrees from the top of the knob to the mouse, clockwise, -180 to 180. Down is a bigger y.
    public static double Degrees(double dx, double dy) { return Math.Atan2(dx, -dy) * 180 / Math.PI; }

    /// The volume that points at the mouse. In the open part at the bottom, a moving knob stops at the end it came from,
    /// and a click (no volume before) goes to the nearest end.
    public static double Level(double degrees, double? before) {
        if (Math.Abs(degrees) <= Sweep / 2) return degrees / Sweep + 0.5;
        return (before.HasValue ? before.Value < 0.5 : degrees < 0) ? 0 : 1;
    }

    /// The knob ticks when this number changes: once for each 2%.
    public static int Notch(double level) { return (int)(level * 50 + 1e-4); }
    public static double Clamp(double level) { return Math.Min(Math.Max(level, 0), 1); }
}

/// The name and picture of a sound output, like in the sound settings of Windows.
sealed class Output {
    public readonly string Name, Icon;
    public Output(string name, string icon) { Name = name; Icon = icon; }

    /// The number is the form of the device that Windows gives. The pictures are in the icon font of Windows.
    public static string IconFor(uint form) {
        return form == 3 ? "\uE7F6" : form == 5 ? "\uE95B" : form == 9 ? "\uE7F4" : form == 1 ? "\uE7F5" : "\uE767";
    }
    public static Output From(IMMDevice device) {
        IPropertyStore all;
        if (device.OpenPropertyStore(0, out all) != 0) return new Output("", IconFor(10));
        var name = new PropertyKey { Set = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
        var form = new PropertyKey { Set = new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), Id = 0 };
        PropertyValue v;
        string text = "";
        uint kind = 10;
        if (all.GetValue(ref name, out v) == 0) {
            if (v.Type == 31) text = Marshal.PtrToStringUni(v.Data).Replace("(R)", "").Replace("(TM)", "");
            PropVariantClear(ref v);
        }
        if (all.GetValue(ref form, out v) == 0 && v.Type == 19) kind = (uint)(v.Data.ToInt64() & 0xFFFFFFFF);
        return new Output(text, IconFor(kind));
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropertyValue v);
}

/// The volume and mute of the sound output that Windows uses now.
sealed class Volume : IMMNotificationClient, IAudioEndpointVolumeCallback {
    public double Level { get; private set; }
    public bool Muted { get; private set; }
    /// False when there is no sound output.
    public bool CanChange { get; private set; }
    public Output Output { get; private set; }

    public event Action Changed = delegate { };
    public event Action LevelChanged = delegate { };
    public event Action DeviceChanged = delegate { };
    /// The number of notches when this app turns the knob. Changes from outside do not tick.
    public event Action<int> Passed = delegate { };

    /// Marks our own changes, so that they do not come back as news.
    static Guid mine = Guid.NewGuid();
    readonly Dispatcher main = Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer gliding = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
    IMMDeviceEnumerator devices;
    IAudioEndpointVolume end;
    double wanted, aim;
    DateTime lastTurn = DateTime.MinValue, lastStep;

    public Volume() {
        Output = new Output("", Output.IconFor(10));
        gliding.Tick += delegate { GlideStep(); };
    }

    /// Follows the output that Windows uses, also when it changes.
    public void Start() {
        devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        devices.RegisterEndpointNotificationCallback(this);
        UseCurrentDevice();
    }
    void UseCurrentDevice() {
        IMMDevice device;
        object found = null;
        var id = typeof(IAudioEndpointVolume).GUID;
        bool ok = devices.GetDefaultAudioEndpoint(0, 0, out device) == 0 && device.Activate(ref id, 23, IntPtr.Zero, out found) == 0;
        Use(ok ? (IAudioEndpointVolume)found : null, ok ? Output.From(device) : new Output("", Output.IconFor(10)));
    }
    public void Use(IAudioEndpointVolume next, Output output) {
        gliding.Stop();
        if (end != null) end.UnregisterControlChangeNotify(this);
        end = next;
        Output = output;
        lastTurn = DateTime.MinValue;
        if (end != null) end.RegisterControlChangeNotify(this);
        DeviceChanged();
        Read();
    }

    /// Turns quickly but not at once, so a click far away is not a sudden loud sound. From 0% to 100% takes 0.4 seconds.
    public void Glide(double to) {
        if (!CanChange) return;
        if (Muted) ToggleMute();
        if (!gliding.IsEnabled && (DateTime.UtcNow - lastTurn).TotalSeconds > 0.5) wanted = Level;
        aim = Turn.Clamp(to);
        if (gliding.IsEnabled) return;
        lastStep = DateTime.UtcNow.AddMilliseconds(-15);
        gliding.Start();
        GlideStep();
    }
    void GlideStep() {
        var now = DateTime.UtcNow;
        double most = 2.7 * Math.Min(0.05, Math.Max(0, (now - lastStep).TotalSeconds)), left = aim - wanted;
        lastStep = now;
        Set(Math.Abs(left) <= most ? aim : wanted + (left < 0 ? -most : most));
        if (wanted == aim) gliding.Stop();
    }

    public void TurnBy(double change) {
        if (!CanChange || change == 0) return;
        gliding.Stop();
        if ((DateTime.UtcNow - lastTurn).TotalSeconds > 0.5) wanted = Level;
        Set(Turn.Clamp(wanted + change));
    }
    void Set(double next) {
        lastTurn = DateTime.UtcNow;
        int notches = Math.Abs(Turn.Notch(next) - Turn.Notch(wanted));
        wanted = next;
        if (notches > 0) Passed(notches);
        if (Muted) ToggleMute();
        if (Level == wanted) return;
        Level = wanted;
        end.SetMasterVolumeLevelScalar((float)Level, ref mine);
        LevelChanged();
        Changed();
    }

    public void ToggleMute() {
        if (!CanChange) return;
        gliding.Stop();
        Muted = !Muted;
        end.SetMute(Muted, ref mine);
        Changed();
    }

    void Read() {
        float level = 0;
        bool muted = false;
        CanChange = end != null && end.GetMasterVolumeLevelScalar(out level) == 0;
        if (CanChange) end.GetMute(out muted);
        bool moved = Math.Abs(level - Level) > 1e-6;
        Level = level;
        Muted = muted;
        if (moved) LevelChanged();
        Changed();
    }

    // Windows calls these on its own threads.
    int IAudioEndpointVolumeCallback.OnNotify(IntPtr data) {
        if ((Guid)Marshal.PtrToStructure(data, typeof(Guid)) != mine) main.BeginInvoke(new Action(Read));
        return 0;
    }
    int IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string id) {
        if (flow == 0 && role == 0) main.BeginInvoke(new Action(UseCurrentDevice));
        return 0;
    }
    int IMMNotificationClient.OnDeviceStateChanged(string id, int state) { return 0; }
    int IMMNotificationClient.OnDeviceAdded(string id) { return 0; }
    int IMMNotificationClient.OnDeviceRemoved(string id) { return 0; }
    int IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { return 0; }
}

// The sound system of Windows (Core Audio). The order of the lines must stay as it is.
[StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Set; public int Id; }
[StructLayout(LayoutKind.Sequential)] struct PropertyValue { public ushort Type, A, B, C; public IntPtr Data, More; }

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator {
    [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice {
    [PreserveSig] int Activate(ref Guid id, int context, IntPtr zero, [MarshalAs(UnmanagedType.IUnknown)] out object found);
    [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
}
[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore {
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int GetAt(int i, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropertyValue value);
}
[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMNotificationClient {
    [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
    [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
}
[ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume {
    [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback call);
    [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback call);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid from);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid from);
    [PreserveSig] int GetMasterVolumeLevel(out float level);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid from);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid from);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid from);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}
