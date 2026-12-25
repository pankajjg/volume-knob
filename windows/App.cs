using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Volume Knob")]
[assembly: AssemblyProduct("Volume Knob")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

static class Settings {
    public static string Key = @"HKEY_CURRENT_USER\Software\Volume Knob";
    public static string Get(string name, string usual) { return Registry.GetValue(Key, name, usual) as string ?? usual; }
    public static void Set(string name, string value) { Registry.SetValue(Key, name, value); }

    // The same places that Windows Settings and Task Manager use.
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Allowed = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Name = "Volume Knob";
    public static bool StartWithWindows {
        get {
            using (var run = Registry.CurrentUser.OpenSubKey(Run))
            using (var allowed = Registry.CurrentUser.OpenSubKey(Allowed)) {
                var state = allowed == null ? null : allowed.GetValue(Name) as byte[];
                return run != null && run.GetValue(Name) != null && (state == null || state.Length == 0 || state[0] % 2 == 0);
            }
        }
        set {
            using (var run = Registry.CurrentUser.CreateSubKey(Run))
            using (var allowed = Registry.CurrentUser.CreateSubKey(Allowed)) {
                allowed.DeleteValue(Name, false);
                if (value) run.SetValue(Name, "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                else run.DeleteValue(Name, false);
            }
        }
    }
}

/// The tile on the desktop. Takes all mouse and arrow key work: change the volume, mute, move the tile, or pull the bottom right corner to resize.
sealed class Tile : Window {
    public static readonly string[] SizeNames = { "Small", "Medium", "Large", "Extra Large", "Portrait" };
    public static readonly Size[] Sizes = { new Size(164, 164), new Size(344, 164), new Size(344, 344), new Size(704, 344), new Size(344, 704) };
    enum Grab { None, Knob, Corner, Move }

    public readonly Volume Volume;
    public readonly KnobView View;
    public readonly Ticks Ticks = new Ticks();
    public bool ArrowsOn { get; private set; }
    public IntPtr Handle { get; private set; }

    Grab grab;
    Native.Spot down;
    Rect start;
    bool turning, inside, picked, raised, menuOpen;
    double aim;
    int looks;
    readonly DispatcherTimer hideNumber, hideOutput, letGo, watchClicks, settleSoon, lookAgain;
    readonly Native.FrontChanged front;

    public Tile(Volume volume) {
        Volume = volume;
        Title = "Volume Knob";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = 164;
        Content = View = new KnobView(volume);

        hideNumber = Once(1.5, delegate { View.ShowNumber = false; View.Refresh(); });
        hideOutput = Once(2, delegate { View.ShowOutput = false; View.Refresh(); });
        letGo = Once(5, delegate { Pick(false); });
        settleSoon = Once(0.5, Settle);
        // Windows needs a moment to show or hide the desktop, so look a few times. Keep looking while the tile is up.
        lookAgain = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.3) };
        lookAgain.Tick += delegate { CheckDesktop(); if (!raised && ++looks >= 6) lookAgain.Stop(); };
        watchClicks = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        watchClicks.Tick += delegate {
            // A click somewhere else: the arrow keys belong to the other app again.
            bool pressed = (Native.GetAsyncKeyState(1) | Native.GetAsyncKeyState(2)) != 0;
            if (pressed && !MouseOnTile()) Pick(false);
        };

        volume.Changed += View.Refresh;
        volume.LevelChanged += FlashNumber;
        volume.Passed += Ticks.Turned;
        volume.DeviceChanged += Ticks.OutputChanged;
        front = delegate { looks = 0; CheckDesktop(); lookAgain.Start(); };
    }

    static DispatcherTimer Once(double seconds, Action then) {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += delegate { t.Stop(); then(); };
        return t;
    }
    static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }

    /// Pixels for one unit: 1.5 on a screen with 150%.
    double PixelScale { get { return VisualTreeHelper.GetDpi(this).DpiScaleX; } }

    protected override void OnSourceInitialized(EventArgs e) {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        Native.MakeTile(Handle);
        HwndSource.FromHwnd(Handle).AddHook(Message);
        Native.WatchFront(front);

        // Two times: the first can bring the tile to a screen with another scale.
        var saved = Settings.Get("tile", "").Split(' ').Select(s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }).ToArray();
        bool ok = saved.Length == 4 && saved.All(v => !double.IsNaN(v)) && saved[2] >= 50 && saved[3] >= 50;
        var area = Native.Area(new Rect(0, 0, 1, 1));
        for (int i = 0; i < 2; i++) {
            double s = PixelScale;
            Native.Move(Handle, ok ? new Rect(saved[0], saved[1], saved[2] * s, saved[3] * s) : new Rect(area.Right - 164 * s, area.Top, 164 * s, 164 * s));
        }
        Settle();
        CheckDesktop();
        lookAgain.Start();
    }

    IntPtr Message(IntPtr w, int message, IntPtr a, IntPtr b, ref bool handled) {
        switch (message) {
            case Native.WindowPosChanging:
                // Always behind the app windows, like a part of the desktop.
                var p = (Native.WindowPos)Marshal.PtrToStructure(b, typeof(Native.WindowPos));
                p.After = raised ? Native.TopMost : Native.Bottom;
                p.Flags = Native.WithOrder(p.Flags);
                Marshal.StructureToPtr(p, b, false);
                break;
            case Native.HotKey:
                handled = true;
                if (!picked) CheckMouse(); else Pick(true);
                if (ArrowsOn) Volume.TurnBy(a.ToInt32() <= 2 ? Turn.Step : -Turn.Step);
                break;
            case Native.DisplayChange:
            case Native.SettingChange:
                Restart(settleSoon);
                break;
        }
        return IntPtr.Zero;
    }

    /// "Show desktop" (Windows + D) puts the desktop in front of the tile. Then the tile must come up too.
    void CheckDesktop() {
        bool now = Native.DesktopInFront(Handle);
        if (now == raised) return;
        raised = now;
        Native.Order(Handle, raised ? Native.TopMost : Native.Bottom);
    }

    void FlashNumber() {
        View.ShowOutput = false;
        View.ShowNumber = true;
        Restart(hideNumber);
    }

    /// For 5 seconds after a click or an arrow key, the arrow keys work with the mouse somewhere else.
    void Pick(bool on) {
        picked = on;
        if (on) { Restart(letGo); watchClicks.Start(); } else { letGo.Stop(); watchClicks.Stop(); }
        UpdateArrows();
    }
    /// The arrow keys come here only while they are needed. All other keys always go to the app in use.
    void UpdateArrows() {
        bool on = (picked || inside) && !menuOpen;
        if (on == ArrowsOn) return;
        ArrowsOn = on;
        uint[] keys = { 0x26, 0x27, 0x28, 0x25 };  // up, right, down, left
        for (int i = 0; i < 4; i++) {
            if (on) Native.RegisterHotKey(Handle, i + 1, 0, keys[i]); else Native.UnregisterHotKey(Handle, i + 1);
        }
    }

    bool MouseOnTile() {
        Native.Spot p;
        return Native.GetCursorPos(out p) && Native.WindowFromPoint(p) == Handle;
    }
    void CheckMouse() {
        bool now = MouseOnTile();
        if (now) Ticks.Wake();
        if (now != inside) {
            inside = View.ShowCorner = now;
            // While the knob is held, the number stays, also with the mouse outside the tile.
            if (grab == Grab.None) {
                View.ShowOutput = now && Volume.Output.Name != "";
                if (!now) View.ShowNumber = false;
                Restart(hideOutput);
            }
            View.Refresh();
        }
        UpdateArrows();
    }
    protected override void OnMouseEnter(MouseEventArgs e) { CheckMouse(); }
    protected override void OnMouseLeave(MouseEventArgs e) { CheckMouse(); }

    double Side { get { return Math.Min(ActualWidth, ActualHeight); } }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
        CheckMouse();
        Pick(true);
        down = Native.ClickSpot();
        start = Native.Frame(Handle);
        var p = new Point((down.X - start.X) / PixelScale, (down.Y - start.Y) / PixelScale);
        double dx = p.X - Side / 2, dy = p.Y - Side / 2, far = Math.Sqrt(dx * dx + dy * dy) / Side, angle = Turn.Degrees(dx, dy);
        turning = false;
        if (far <= KnobView.Cap || (far <= KnobView.Rim && Math.Abs(angle) > 145)) {
            grab = Grab.Knob;
            aim = Volume.Level;
        } else if (far <= KnobView.RingEnd && Math.Abs(angle) <= 145) {
            grab = Grab.Knob;
            turning = true;
            aim = Turn.Level(angle, null);
            Volume.Glide(aim);
        } else grab = ActualWidth - p.X < 24 && ActualHeight - p.Y < 24 ? Grab.Corner : Grab.Move;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        if (grab == Grab.None) return;
        Native.Spot now;
        Native.GetCursorPos(out now);
        double dx = now.X - down.X, dy = now.Y - down.Y, scale = PixelScale;
        if (grab == Grab.Knob) {
            if (!turning && Math.Sqrt(dx * dx + dy * dy) < 4 * scale) return;
            turning = true;
            Point p = e.GetPosition(this);
            double x = p.X - Side / 2, y = p.Y - Side / 2;
            // At the very middle the mouse has no clear direction.
            if (Math.Sqrt(x * x + y * y) < Side * 0.05) return;
            aim = Turn.Level(Turn.Degrees(x, y), aim);
            Volume.Glide(aim);
        } else if (grab == Grab.Corner) {
            double small = Math.Min(start.Width, start.Height), pulled = small + (dx * start.Width + dy * start.Height) / (start.Width + start.Height);
            double k = Math.Min(Math.Max(pulled, 120 * scale), 600 * scale) / small;
            Native.Move(Handle, new Rect(start.X, start.Y, start.Width * k, start.Height * k));
        } else {
            var f = Native.Frame(Handle);
            var to = new Rect(start.X + dx, start.Y + dy, f.Width, f.Height);
            to.Location = Magnet.Place(to, Native.Area(new Rect(now.X, now.Y, 1, 1)), scale).Location;
            Native.Move(Handle, to);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
        if (grab == Grab.Knob && !turning) Volume.ToggleMute();
        if (grab != Grab.None) Pick(true);
        ReleaseMouseCapture();
    }
    /// Also runs when Windows takes the mouse away in the middle of a turn.
    protected override void OnLostMouseCapture(MouseEventArgs e) {
        bool moved = grab == Grab.Move || grab == Grab.Corner;
        grab = Grab.None;
        if (moved) Settle();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e) { Volume.TurnBy(e.Delta / 120.0 * Turn.Step); }

    /// Keeps the tile on the screen and remembers its place.
    public void Settle() {
        var f = Native.Frame(Handle);
        double s = PixelScale;
        var to = Magnet.Place(f, Native.Area(f), s);
        if (to != f) Native.Move(Handle, to);
        Settings.Set("tile", string.Join(" ", new[] { to.X, to.Y, to.Width / s, to.Height / s }.Select(v => Math.Round(v, 2).ToString(CultureInfo.InvariantCulture))));
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) {
        double s = PixelScale;
        var f = Native.Frame(Handle);
        var lines = Sizes.Select((z, i) => (Math.Abs(f.Width / s - z.Width) < 1 && Math.Abs(f.Height / s - z.Height) < 1 ? "*" : "") + SizeNames[i])
            .Concat(new[] { null, Ticks.On ? "Mute Tick Sound" : "Unmute Tick Sound", null, (Settings.StartWithWindows ? "*" : "") + "Start with Windows", null, "Quit Volume Knob" }).ToArray();
        // The arrow keys move in the menu while it is open.
        menuOpen = true;
        UpdateArrows();
        int picked = Native.Menu(Handle, lines);
        menuOpen = false;
        CheckMouse();
        if (picked >= 0 && picked < Sizes.Length) {
            Native.Move(Handle, new Rect(f.X, f.Y, Sizes[picked].Width * s, Sizes[picked].Height * s));
            Settle();
        } else if (picked == 6) {
            Ticks.On = !Ticks.On;
            if (!Ticks.On) Ticks.Rest();
        } else if (picked == 8) Settings.StartWithWindows = !Settings.StartWithWindows;
        else if (picked == 10) Close();
    }
}

static class Program {
    [STAThread] static void Main() {
        bool first;
        using (new Mutex(true, "Volume Knob", out first)) {
            if (!first) return;  // it is already open
            // Only the first time, so turning it off later stays off.
            if (Settings.Get("askedStart", "") == "") {
                Settings.Set("askedStart", "1");
                Settings.StartWithWindows = true;
            }
            var volume = new Volume();
            var tile = new Tile(volume);
            volume.Start();
            new Application().Run(tile);
        }
    }
}
