using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

/// The mechanical sound of the knob: five clicks cut from a recording of a real radio knob.
sealed class Ticks {
    /// The choice in the right click menu.
    public static bool On {
        get { return Settings.Get("tickSound", "1") == "1"; }
        set { Settings.Set("tickSound", value ? "1" : "0"); }
    }
    struct Voice { public int Clip; public long Start; public double Speed; public float Loud; }
    const int Rate = 48000;
    /// Ticks closer together than this sound like noise.
    const int Closest = (int)(Rate * 0.022);

    public int Count { get; private set; }
    public bool Awake { get; private set; }
    /// What went wrong the last time the sound started, or null.
    public string Problem { get; private set; }
    /// Samples played so far. Stands still while the sound is asleep.
    public long Played { get { lock (voices) return clock; } }

    readonly List<float[]> clips = new List<float[]>();
    readonly List<Voice> voices = new List<Voice>();
    readonly Random dice = new Random();
    readonly DispatcherTimer sleep = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
    long clock, nextFree;
    int lastClip = -1;
    DateTime lastTurn = DateTime.MinValue;
    ManualResetEvent stop;

    public Ticks() {
        for (int n = 1; n <= 5; n++) {
            using (var file = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("tick-" + n + ".wav"))) {
                file.BaseStream.Position = 12;
                while (new string(file.ReadChars(4)) != "data") { int skip = file.ReadInt32(); file.BaseStream.Position += skip; }
                var clip = new float[file.ReadInt32() / 2];
                for (int i = 0; i < clip.Length; i++) clip[i] = file.ReadInt16() / 32768f;
                clips.Add(clip);
            }
        }
        sleep.Tick += delegate { Rest(); };
    }

    /// Gets the sound ready when the mouse comes, so the first tick is not late. Sleeps again after 5 quiet seconds to save power.
    public void Wake() {
        if (!On) return;
        sleep.Stop();
        sleep.Start();
        if (!Awake) Start();
    }
    public void Rest() {
        sleep.Stop();
        Awake = false;
        if (stop != null) stop.Set();
        stop = null;
    }
    /// A new output, such as headphones.
    public void OutputChanged() {
        if (!Awake) return;
        stop.Set();
        Start();
    }
    void Start() {
        Awake = true;
        var end = stop = new ManualResetEvent(false);
        new Thread(delegate () { Play(end); }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "ticks" }.Start();
    }

    /// The knob went over this many notches.
    public void Turned(int notches) {
        if (!On || notches <= 0) return;
        Wake();
        var now = DateTime.UtcNow;
        double space = Math.Max(0.022, Math.Min(0.3, (now - lastTurn).TotalSeconds) / notches);
        lastTurn = now;
        double fast = Math.Min(1, Math.Max(0, (0.12 - space) / 0.1));  // 0 is a slow turn, 1 is a fast turn
        lock (voices) {
            for (int i = 0; i < notches; i++) {
                // More than one notch at once: spread the ticks out, as a real knob does, but stay close to the hand.
                long start = Math.Max(clock + (long)(i * space * Rate), nextFree);
                if (start > clock + (long)(0.09 * Rate)) return;
                nextFree = start + Closest;
                int clip = dice.Next(clips.Count - 1);
                if (clip >= lastClip && lastClip >= 0) clip++;  // never the same click two times in a row
                lastClip = clip;
                voices.Add(new Voice { Clip = clip, Start = start, Speed = 1 + fast * 0.06 + (dice.NextDouble() - 0.5) * 0.05, Loud = (float)((1 - fast * 0.25) * (0.88 + dice.NextDouble() * 0.24)) });
                Count++;
            }
        }
    }

    /// Mixes the ticks that play now.
    public void Render(float[] sound, int count) {
        lock (voices) {
            for (int i = 0; i < count; i++) {
                float sum = 0;
                foreach (var v in voices) {
                    if (clock + i < v.Start) continue;
                    double place = (clock + i - v.Start) * v.Speed;
                    int n = (int)place;
                    var clip = clips[v.Clip];
                    if (n + 1 < clip.Length) sum += (clip[n] + (clip[n + 1] - clip[n]) * (float)(place - n)) * v.Loud;
                }
                sound[i] = (float)Math.Tanh(sum * 1.117);  // a little louder, with the peaks rounded off
            }
            clock += count;
            voices.RemoveAll(v => (clock - v.Start) * v.Speed >= clips[v.Clip].Length);
        }
    }

    /// Sends the sound to Windows until the stop signal. Runs on its own thread.
    void Play(ManualResetEvent end) {
        IntPtr format = Marshal.AllocHGlobal(18);
        try {
            IMMDevice device;
            object found;
            if (((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 0, out device) != 0) { Problem = "no sound output"; return; }
            var id = typeof(IAudioClient).GUID;
            Marshal.ThrowExceptionForHR(device.Activate(ref id, 23, IntPtr.Zero, out found));
            var client = (IAudioClient)found;
            // One channel of 32 bit numbers. Windows changes it to what the output needs.
            Marshal.WriteInt16(format, 0, 3); Marshal.WriteInt16(format, 2, 1); Marshal.WriteInt32(format, 4, Rate); Marshal.WriteInt32(format, 8, Rate * 4);
            Marshal.WriteInt16(format, 12, 4); Marshal.WriteInt16(format, 14, 32); Marshal.WriteInt16(format, 16, 0);
            Marshal.ThrowExceptionForHR(client.Initialize(0, unchecked((int)0x88040000), 200000, 0, format, IntPtr.Zero));
            using (var ready = new AutoResetEvent(false)) {
                uint size, busy;
                Marshal.ThrowExceptionForHR(client.GetBufferSize(out size));
                Marshal.ThrowExceptionForHR(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));
                id = typeof(IAudioRenderClient).GUID;
                Marshal.ThrowExceptionForHR(client.GetService(ref id, out found));
                var render = (IAudioRenderClient)found;
                var sound = new float[size];
                Marshal.ThrowExceptionForHR(client.Start());
                Problem = null;
                while (!end.WaitOne(0)) {
                    // Fails when the output is gone. A new output starts the sound again.
                    Marshal.ThrowExceptionForHR(client.GetCurrentPadding(out busy));
                    int free = (int)(size - busy);
                    if (free > 0) {
                        IntPtr place;
                        Marshal.ThrowExceptionForHR(render.GetBuffer((uint)free, out place));
                        Render(sound, free);
                        Marshal.Copy(sound, 0, place, free);
                        Marshal.ThrowExceptionForHR(render.ReleaseBuffer((uint)free, 0));
                    }
                    ready.WaitOne(200);
                }
                client.Stop();
            }
        } catch (Exception e) {
            // The knob still works without its tick.
            Problem = e.Message;
            Trace.WriteLine("Tick sound failed: " + e);
        } finally { Marshal.FreeHGlobal(format); }
    }
}

// More of Core Audio. The order of the lines must stay as it is.
[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient {
    [PreserveSig] int Initialize(int share, int flags, long buffer, long period, IntPtr format, IntPtr session);
    [PreserveSig] int GetBufferSize(out uint size);
    [PreserveSig] int GetStreamLatency(out long time);
    [PreserveSig] int GetCurrentPadding(out uint busy);
    [PreserveSig] int IsFormatSupported(int share, IntPtr format, IntPtr closest);
    [PreserveSig] int GetMixFormat(out IntPtr format);
    [PreserveSig] int GetDevicePeriod(out long normal, out long least);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr handle);
    [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object found);
}
[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioRenderClient {
    [PreserveSig] int GetBuffer(uint count, out IntPtr place);
    [PreserveSig] int ReleaseBuffer(uint count, int flags);
}
