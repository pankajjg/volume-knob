using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

/// Checks.exe quick : the numbers, the ticks and the pictures.
/// Checks.exe live  : turns the real tile with a real mouse, but with a pretend sound output. Do not touch the mouse.
/// Checks.exe sound : plays ticks and moves the real volume of this PC a little, then puts it back.
static class Checks {
    /// A pretend sound output.
    sealed class Pretend : IAudioEndpointVolume {
        public float Level = 0.5f; public bool Mute; public IAudioEndpointVolumeCallback Call;
        public int RegisterControlChangeNotify(IAudioEndpointVolumeCallback c) { Call = c; return 0; }
        public int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback c) { Call = null; return 0; }
        public int GetChannelCount(out uint n) { n = 2; return 0; }
        public int SetMasterVolumeLevel(float l, ref Guid g) { return 1; }
        public int SetMasterVolumeLevelScalar(float l, ref Guid g) { Level = l; Tell(g); return 0; }
        public int GetMasterVolumeLevel(out float l) { l = 0; return 1; }
        public int GetMasterVolumeLevelScalar(out float l) { l = Level; return 0; }
        public int SetChannelVolumeLevel(uint c, float l, ref Guid g) { return 1; }
        public int SetChannelVolumeLevelScalar(uint c, float l, ref Guid g) { return 1; }
        public int GetChannelVolumeLevel(uint c, out float l) { l = 0; return 1; }
        public int GetChannelVolumeLevelScalar(uint c, out float l) { l = 0; return 1; }
        public int SetMute(bool m, ref Guid g) { Mute = m; Tell(g); return 0; }
        public int GetMute(out bool m) { m = Mute; return 0; }
        /// Windows tells about each change, also our own.
        public void Tell(Guid from) {
            var p = Marshal.AllocHGlobal(64);
            Marshal.StructureToPtr(from, p, false);
            if (Call != null) Call.OnNotify(p);
            Marshal.FreeHGlobal(p);
        }
    }

    static int good, bad;
    static readonly List<string> story = new List<string>();
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static void Tell(string s) { lock (story) story.Add(clock.ElapsedMilliseconds + " ms: " + s); }
    static string Title(IntPtr w) { var t = new System.Text.StringBuilder(200); GetClassNameW(w, t, 200); string type = t.ToString(); GetWindowTextW(w, t, 200); return type + " '" + t + "'"; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr w, System.Text.StringBuilder t, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr w, System.Text.StringBuilder t, int n);
    static void Check(bool ok, string what) {
        if (ok) good++; else bad++;
        Console.WriteLine((ok ? "ok    " : "WRONG ") + what);
        // What happened since the last check helps to find the cause.
        lock (story) {
            if (!ok) foreach (var s in story) Console.WriteLine("      WRONG because? " + s);
            story.Clear();
        }
    }
    static bool Near(double a, double b, double off = 0.004) { return Math.Abs(a - b) <= off; }

    [STAThread] static int Main(string[] args) {
        string what = args.Length > 0 ? args[0] : "quick";
        if (what == "cover") { new Application().Run(new Window { Title = "Cover", Left = double.Parse(args[1]), Top = double.Parse(args[2]), Width = 420, Height = 420, Background = Brushes.White }); return 0; }
        const string test = @"Software\Volume Knob Checks";
        Registry.CurrentUser.DeleteSubKeyTree(test, false);
        Settings.Key = @"HKEY_CURRENT_USER\" + test;
        Directory.CreateDirectory("shots");
        try {
            if (what == "quick") { Numbers(); Clicks(); Pictures(); } else if (what == "live") Live(); else Sound();
        } catch (Exception e) { Check(false, e.ToString()); }
        Registry.CurrentUser.DeleteSubKeyTree(test, false);
        Console.WriteLine(good + " good, " + bad + " wrong");
        return bad;
    }

    static void Numbers() {
        Check(Turn.Level(0, null) == 0.5 && Turn.Level(-135, null) == 0 && Turn.Level(135, null) == 1, "top is 50%, the ends are 0% and 100%");
        Check(Turn.Level(170, 0.1) == 0 && Turn.Level(-170, 0.9) == 1 && Turn.Level(170, null) == 1 && Turn.Level(-170, null) == 0, "the open part at the bottom");
        Check(Near(Turn.Degrees(0, -1), 0) && Near(Turn.Degrees(1, 0), 90) && Near(Turn.Degrees(-1, 0), -90), "directions");
        Check(Enumerable.Range(0, 101).Select(i => Turn.Notch(i / 100.0)).Distinct().Count() == 51, "one notch for each 2%");
        var area = new Rect(0, 0, 1920, 1032);
        foreach (double s in new[] { 1, 1.25, 1.5, 2 }) {
            double g = 16 * s;
            Check(Magnet.Place(new Rect(-500, 5000, 164, 164), area, s).Location == new Point(g, 1032 - g - 164), "stays on the screen, scale " + s);
            Check(Magnet.Place(new Rect(g + 11 * s, 500, 164, 164), area, s).X == g && Magnet.Place(new Rect(g + 13 * s, 500, 164, 164), area, s).X == g + 13 * s, "jumps to the edge only when near, scale " + s);
        }
        var small = Magnet.Place(new Rect(0, 0, 704, 344), new Rect(0, 0, 500, 400), 1);
        Check(Near(small.Width, 468) && Near(small.Width / small.Height, 704.0 / 344), "smaller on a small screen, with the same shape");
        var next = Magnet.Place(new Rect(2500, 100, 164, 164), new Rect(1920, 0, 1920, 1032), 1);
        Check(next == new Rect(2500, 100, 164, 164), "works on a second screen");
    }

    static void Clicks() {
        var t = new Ticks();
        t.Turned(1);
        var one = new float[9600];
        t.Render(one, 9600);
        Check(one.Max() > 0.1 && one.All(v => Math.Abs(v) <= 1) && one.Skip(4000).All(v => v == 0), "one tick is heard, then silence. Loudest " + one.Max());
        t = new Ticks();
        t.Turned(50);
        Check(t.Count >= 3 && t.Count <= 5, "a very fast turn does not make noise: " + t.Count + " ticks");
        Ticks.On = false;
        t = new Ticks();
        t.Turned(5);
        Check(t.Count == 0 && !t.Awake, "muted ticks make no sound");
        Ticks.On = true;
        Check(Ticks.On, "ticks on again");
    }

    static void Pictures() {
        var v = new Volume();
        var p = new Pretend();
        var all = new DrawingVisual();
        using (var d = all.RenderOpen()) {
            d.DrawRectangle(new SolidColorBrush(KnobView.Hex(0x8491C7)), null, new Rect(0, 0, 1500, 1100));
            Action<double, double, double, double, float, bool, string> put = (x, y, w, h, level, mute, show) => {
                p.Level = level; p.Mute = mute;
                v.Use(show == "none" ? null : p, new Output(show == "long" ? "Headphones (WH-1000XM4 Hands-Free AG Audio by Sony)" : show == "none" ? "" : "Speakers (Realtek Audio)", Output.IconFor(show == "long" ? 3u : 1u)));
                var k = new KnobView(v) { Width = w, Height = h, ShowNumber = show == "number", ShowOutput = show == "name" || show == "long", ShowCorner = show == "name" };
                k.Measure(new Size(w, h)); k.Arrange(new Rect(0, 0, w, h)); k.Refresh(); k.UpdateLayout();
                // The fades need a moment.
                var frame = new DispatcherFrame();
                new DispatcherTimer(TimeSpan.FromSeconds(0.5), DispatcherPriority.Background, delegate { frame.Continue = false; }, Dispatcher.CurrentDispatcher).Start();
                Dispatcher.PushFrame(frame);
                var b = new RenderTargetBitmap((int)w * 2, (int)h * 2, 192, 192, PixelFormats.Pbgra32);
                b.Render(k);
                d.DrawImage(b, new Rect(x, y, w, h));
            };
            put(18, 18, 164, 164, 0.5f, false, "number"); put(200, 18, 344, 164, 0.7f, false, "number"); put(200, 198, 344, 164, 1, false, "");
            put(560, 18, 164, 164, 0.3f, false, "name"); put(740, 18, 164, 164, 0.6f, false, "long"); put(920, 18, 164, 164, 0, false, "none");
            put(560, 198, 344, 164, 0.4f, false, "name"); put(920, 198, 164, 164, 0.4f, true, "");
            put(18, 378, 704, 344, 0.92f, false, "number"); put(740, 378, 344, 344, 0.92f, false, ""); put(1120, 18, 344, 704, 0.5f, true, "");
            put(18, 740, 344, 344, 0.02f, false, "number"); put(378, 740, 704, 344, 0.35f, false, "long");
        }
        var sheet = new RenderTargetBitmap(1500, 1100, 96, 96, PixelFormats.Pbgra32);
        sheet.Render(all);
        Save(sheet, "sizes");
        Check(true, "pictures made");
    }

    // The live part.
    [StructLayout(LayoutKind.Sequential)] struct Input { public int Type, Pad, Dx, Dy, Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public int Type, Pad; public ushort Key, Scan; public int Flags, Time; public IntPtr Extra; public int A, B; }
    [DllImport("user32.dll")] static extern uint SendInput(int n, ref Input i, int size);
    [DllImport("user32.dll", EntryPoint = "SendInput")] static extern uint SendKey(int n, ref KeyInput i, int size);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    static void Mouse(int flags, int data = 0) { var i = new Input { Flags = flags, Data = data }; if (SendInput(1, ref i, Marshal.SizeOf(i)) != 1) throw new Exception("The mouse does not work here"); Native.Spot p; Native.GetCursorPos(out p); if (flags != 1) Tell("test mouse " + flags + " at " + p.X + "," + p.Y + " over " + Title(Native.WindowFromPoint(p)) + ", front " + Title(GetForegroundWindow())); Thread.Sleep(60); }
    static void Go(double x, double y) { SetCursorPos((int)Math.Round(x), (int)Math.Round(y)); Mouse(1); }
    static void Click() { Mouse(2); Mouse(4); Thread.Sleep(300); }
    static void Key(params ushort[] keys) {
        foreach (var k in keys) { var i = new KeyInput { Type = 1, Key = k }; SendKey(1, ref i, Marshal.SizeOf(i)); Thread.Sleep(30); }
        foreach (var k in keys.Reverse()) { var i = new KeyInput { Type = 1, Key = k, Flags = 2 }; SendKey(1, ref i, Marshal.SizeOf(i)); Thread.Sleep(30); }
        Thread.Sleep(100);
    }
    static void Screen(string name) {
        using (var b = new System.Drawing.Bitmap((int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight))
        using (var g = System.Drawing.Graphics.FromImage(b)) { g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save("shots\\" + name + ".png"); }
    }
    static void Save(BitmapSource b, string name) {
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using (var f = File.Create("shots\\" + name + ".png")) e.Save(f);
    }

    static void Live() {
        var pretend = new Pretend();
        var volume = new Volume();
        var tile = new Tile(volume);
        volume.Use(pretend, new Output("Speakers (Realtek Audio)", Output.IconFor(1)));
        var app = new Application();
        Exception wrong = null;
        var hand = new Thread(delegate () {
            try { Hand(tile, pretend); } catch (Exception e) { wrong = e; Screen("wrong"); }
            app.Dispatcher.Invoke(new Action(app.Shutdown));
        }) { IsBackground = true };
        tile.PreviewMouseDown += delegate { Tell("tile gets the press"); };
        tile.PreviewMouseUp += delegate { Tell("tile gets the release"); };
        tile.LostMouseCapture += delegate { Tell("tile loses the mouse"); };
        tile.Loaded += delegate { hand.Start(); };
        app.Run(tile);
        if (wrong != null) Check(false, wrong.ToString());
    }

    static void Hand(Tile t, Pretend p) {
        Func<Func<object>, object> ask = f => t.Dispatcher.Invoke(f);
        Func<Rect> frame = () => Native.Frame(t.Handle);
        Func<bool> onTop = () => { var f = frame(); return Native.WindowFromPoint(new Native.Spot { X = (int)(f.X + f.Width / 2), Y = (int)(f.Y + f.Height / 2) }) == t.Handle; };
        Func<double, double, Point> on = (a, far) => { var f = frame(); double s = Math.Min(f.Width, f.Height), r = a * Math.PI / 180; return new Point(f.X + s / 2 + Math.Sin(r) * far * s, f.Y + s / 2 - Math.Cos(r) * far * s); };
        Action<double, double> go = (a, far) => { var q = on(a, far); Go(q.X, q.Y); };
        double scale = (double)ask(() => VisualTreeHelper.GetDpi(t).DpiScaleX);
        var area = Native.Area(frame());
        Console.WriteLine("screen " + area + " scale " + scale);
        // There is maybe no sound output here, so this takes the place of the sound system.
        new Thread(delegate () { var quiet = new float[480]; while (true) { if (t.Ticks.Problem != null) t.Ticks.Render(quiet, 480); Thread.Sleep(10); } }) { IsBackground = true }.Start();
        Key(0x1B);
        Go(200, 500);
        Thread.Sleep(800);

        Check(frame() == new Rect(area.Right - 180 * scale, area.Top + 16 * scale, 164 * scale, 164 * scale), "starts at the top right: " + frame());
        Check(onTop(), "seen on the desktop");
        Check(!t.ArrowsOn, "arrow keys are free at the start");
        Key(0x26);
        Check(p.Level == 0.5f, "an arrow key far from the knob does nothing");

        var before = GetForegroundWindow();
        go(0, 0);
        Thread.Sleep(500);
        Check((bool)ask(() => t.View.ShowOutput) && t.ArrowsOn, "mouse on the knob: shows the output, takes the arrow keys");
        Screen("hover");
        Click();
        Check(p.Mute, "a click on the middle mutes");
        Screen("mute");
        Click();
        Check(!p.Mute && p.Level == 0.5f, "a second click brings the sound back");
        go(90, 0.43); Click(); Thread.Sleep(700);
        Check(Near(p.Level, 0.8333, 0.01), "a click on the ring goes there: " + p.Level);
        Screen("ring");
        go(90, 0.25); Mouse(2);
        for (int a = 90; a >= -90; a -= 10) go(a, 0.25);
        for (double far = 0.25; far < 1.2; far += 0.1) go(-90, far);
        Mouse(4); Thread.Sleep(500);
        Check(Near(p.Level, 0.1667, 0.01) && !p.Mute, "the knob follows the mouse, also outside the tile: " + p.Level);
        Check(GetForegroundWindow() == before, "the knob does not take the keyboard from the app in use");
        go(0, 0.1);
        Mouse(0x800, 120); Mouse(0x800, 120); Thread.Sleep(200);
        Check(Near(p.Level, 0.2067, 0.01), "wheel up is louder: " + p.Level);
        Mouse(0x800, -120); Thread.Sleep(200);
        Check(Near(p.Level, 0.1867, 0.01), "wheel down is quieter: " + p.Level);
        Key(0x26); Key(0x27); Key(0x27); Key(0x28); Key(0x25); Key(0x26); Thread.Sleep(100);
        Check(Near(p.Level, 0.2267, 0.01), "arrow keys: " + p.Level);
        Check((int)ask(() => t.Ticks.Count) > 20, "ticks: " + ask(() => t.Ticks.Count) + ". Sound: " + (t.Ticks.Problem ?? "plays"));

        p.Level = 0.6f; p.Tell(Guid.NewGuid()); Thread.Sleep(300);
        Check(Near((double)ask(() => t.Volume.Level), 0.6), "the knob follows a change from outside");
        go(0, 0); Click(); p.Mute = false; p.Tell(Guid.NewGuid()); Thread.Sleep(200);
        Check(!(bool)ask(() => t.Volume.Muted), "and mute from outside");

        Go(200, 500); Click(); Thread.Sleep(300);
        Check(!t.ArrowsOn, "a click somewhere else gives the arrow keys back");

        // Move by the empty corner at the bottom left.
        var f0 = frame();
        Point grab = new Point(f0.X + 8 * scale, f0.Bottom - 12 * scale);
        Go(grab.X, grab.Y); Mouse(2);
        for (int i = 1; i <= 10; i++) Go(grab.X - 30 * i, grab.Y + 20 * i);
        Mouse(4); Thread.Sleep(300);
        Check(frame() == new Rect(f0.X - 300, f0.Y + 200, f0.Width, f0.Height), "moves with the mouse: " + frame());
        f0 = frame(); grab = new Point(f0.X + 8 * scale, f0.Bottom - 12 * scale);
        Go(grab.X, grab.Y); Mouse(2);
        for (int i = 1; i <= 12; i++) Go(grab.X - 100 * i, grab.Y);
        Mouse(4); Thread.Sleep(300);
        Check(frame().X == area.Left + 16 * scale, "stops at a safe distance from the edge: " + frame());

        // Resize by the bottom right corner.
        f0 = frame(); grab = new Point(f0.Right - 9 * scale, f0.Bottom - 9 * scale);
        Go(grab.X, grab.Y); Mouse(2);
        for (int i = 1; i <= 8; i++) Go(grab.X + 10 * i, grab.Y + 10 * i);
        Mouse(4); Thread.Sleep(300);
        Check(frame().Location == f0.Location && Near(frame().Width, f0.Width + 80, 2), "the corner makes it bigger: " + frame());
        Check((double)ask(() => t.View.ActualWidth * scale) == frame().Width, "the picture has the size of the tile");

        // The right click menu.
        go(0, 0); Mouse(8); Mouse(16); Thread.Sleep(500);
        Screen("menu");
        float loud = p.Level;
        Key(0x28); Key(0x0D); Thread.Sleep(500);
        // The mouse is maybe on the first line already.
        Check((Near(frame().Width, 344 * scale, 1) || Near(frame().Width, 164 * scale, 1)) && Near(frame().Height, 164 * scale, 1) && p.Level == loud, "the arrow keys work in the menu, not on the knob: " + frame());
        foreach (var pick in new[] { new { Key = 'E', W = 704, H = 344 }, new { Key = 'P', W = 344, H = 704 }, new { Key = 'L', W = 344, H = 344 } }) {
            go(0, 0); Mouse(8); Mouse(16); Thread.Sleep(500);
            Key(pick.Key); Thread.Sleep(500);
            // Smaller, with the same shape, when the screen is too small.
            double k = Math.Min(1, Math.Min((area.Width / scale - 32) / pick.W, (area.Height / scale - 32) / pick.H));
            Check(Near(frame().Width, pick.W * k * scale, 1.5) && Near(frame().Height, pick.H * k * scale, 1.5), "the menu changes the size: " + frame());
            Screen("size-" + pick.Key);
        }
        go(0, 0); Mouse(8); Mouse(16); Thread.Sleep(500);
        Key('M'); Key('M'); Key(0x0D); Thread.Sleep(300);
        Check(!Ticks.On, "the menu mutes the ticks");
        Ticks.On = true;
        go(0, 0); Mouse(8); Mouse(16); Thread.Sleep(300);
        Go(600, 600); Click(); Thread.Sleep(300);
        go(0, 0); Click(); Thread.Sleep(100);
        Check(p.Mute, "a click somewhere else closes the menu");
        Click();

        // Behind app windows, but seen with "Show desktop".
        var f1 = frame();
        Go(700, 600);
        using (var cover = Process.Start(Assembly.GetExecutingAssembly().Location, "cover " + (int)(f1.X / scale) + " " + (int)(f1.Y / scale))) {
            Thread.Sleep(2500);
            Check(!onTop(), "an app window covers the tile");
            Screen("covered");
            Key(0x5B, 0x44); Thread.Sleep(1500);
            Check(onTop(), "Windows + D shows the tile");
            Screen("desktop");
            Key(0x5B, 0x44); Thread.Sleep(1500);
            Tell("front " + Title(GetForegroundWindow()) + ", desktop in front " + Native.DesktopInFront(t.Handle));
            Check(!onTop(), "Windows + D again: the app window covers it again");
            Screen("covered-again");
            cover.Kill();
        }
        Thread.Sleep(800);
        Check(onTop(), "seen again when the window is gone");

        var saved = Settings.Get("tile", "").Split(' ');
        Check(saved.Length == 4 && saved[2] == "344" && saved[3] == "344", "the place is saved: " + string.Join(" ", saved));
        ask(() => { t.Volume.Use(null, new Output("", "")); return null; });
        go(0, 0); Click(); Mouse(0x800, 120); Thread.Sleep(300);
        Check((string)ask(() => t.View.Text) == "No control", "no sound output: the knob says so and does not stop");
        bool was = Settings.StartWithWindows;
        Settings.StartWithWindows = true; bool on1 = Settings.StartWithWindows; Settings.StartWithWindows = false;
        Check(on1 && !Settings.StartWithWindows, "Start with Windows can be on and off");
        Settings.StartWithWindows = was;
        long cpu = Process.GetCurrentProcess().TotalProcessorTime.Ticks;
        Go(700, 600); Thread.Sleep(7000);
        double used = (Process.GetCurrentProcess().TotalProcessorTime.Ticks - cpu) / 1e7 / 7 * 100;
        Check(used < 5, "quiet when nothing moves: " + used.ToString("0.0") + "% of one processor, " + Process.GetCurrentProcess().WorkingSet64 / 1048576 + " MB");
    }

    static void Sound() {
        var v = new Volume();
        var t = new Ticks();
        v.Passed += t.Turned;
        v.Start();
        Action<double> wait = s => {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(s) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        };
        Console.WriteLine("output: " + v.Output.Name + ", volume " + v.Level + ", muted " + v.Muted);
        Check(v.CanChange && v.Output.Name != "", "Windows has a sound output");
        if (!v.CanChange) return;
        double was = v.Level; bool mute = v.Muted;
        t.Wake(); wait(0.5);
        long played = t.Played;
        wait(1);
        Check(t.Problem == null && Near(t.Played - played, 48000, 6000), "the tick sound runs: " + (t.Played - played) + " samples in one second. " + t.Problem);
        double low = was > 0.5 ? was - 0.1 : was, high = low + 0.1;
        for (double x = low; x <= high + 1e-6; x += 0.02) { v.Glide(x); wait(0.25); }
        v.Glide(low); wait(1);
        var other = new Volume();
        other.Start();
        Check(Near(other.Level, low, 0.01), "Windows has the new volume: " + other.Level);
        other.Glide(high); wait(0.6);
        Check(Near(v.Level, high, 0.01), "the knob hears about a change from another app: " + v.Level);
        Check(t.Count >= 8, "ticks: " + t.Count);
        v.Glide(was); wait(0.6);
        if (mute) v.ToggleMute();
        wait(0.2);
        Check(Near(v.Level, was) && v.Muted == mute, "the volume is back: " + v.Level);
    }
}
