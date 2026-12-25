using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

/// The parts of Windows itself that the knob needs.
static class Native {
    [StructLayout(LayoutKind.Sequential)] public struct Spot { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Box {
        public int Left, Top, Right, Bottom;
        public Rect Rect { get { return new Rect(Left, Top, Math.Max(0, Right - Left), Math.Max(0, Bottom - Top)); } }
    }
    [StructLayout(LayoutKind.Sequential)] public struct WindowPos { public IntPtr Window, After; public int X, Y, Width, Height; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Box Monitor, Work; public uint Flags; }

    public const int WindowPosChanging = 0x46, HotKey = 0x312, DisplayChange = 0x7E, SettingChange = 0x1A;
    public static readonly IntPtr Bottom = new IntPtr(1), TopMost = new IntPtr(-1);
    const uint NoActivate = 0x10, NoOrder = 4, NoSize = 1, NoMove = 2;

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Spot p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Spot p);
    [DllImport("user32.dll")] static extern uint GetMessagePos();
    /// Where the mouse was at the click. On a busy PC it can be somewhere else already.
    public static Spot ClickSpot() { uint p = GetMessagePos(); return new Spot { X = (short)(p & 0xFFFF), Y = (short)(p >> 16) }; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Box b);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref Box b, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr m, ref MonitorInfo i);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr w, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr w, int i, int v);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr w, int id);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, uint what);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string type, string title);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int what, out int value, int size);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr m, uint flags, UIntPtr id, string text);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr w, IntPtr zero);

    public delegate void FrontChanged(IntPtr hook, uint what, IntPtr window, int o, int c, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, FrontChanged call, uint process, uint thread, uint flags);

    /// Calls each time another window comes to the front. Keep the delegate, or .NET throws it away.
    public static void WatchFront(FrontChanged call) { SetWinEventHook(3, 3, IntPtr.Zero, call, 0, 0, 0); }

    /// No button on the taskbar, not in Alt+Tab, and a click does not take the keyboard from the app in use.
    public static void MakeTile(IntPtr w) { SetWindowLong(w, -20, GetWindowLong(w, -20) | 0x80 | 0x08000000); }

    public static Rect Frame(IntPtr w) { Box b; GetWindowRect(w, out b); return b.Rect; }
    public static void Move(IntPtr w, Rect r) { SetWindowPos(w, IntPtr.Zero, (int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height), NoActivate | NoOrder); }
    public static void Order(IntPtr w, IntPtr after) { SetWindowPos(w, after, 0, 0, 0, 0, NoActivate | NoSize | NoMove); }
    public static uint WithOrder(uint flags) { return flags & ~NoOrder; }

    /// The free area, without the taskbar, of the screen where this place is.
    public static Rect Area(Rect r) {
        var b = new Box { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };
        var i = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        GetMonitorInfoW(MonitorFromRect(ref b, 2), ref i);
        return i.Work.Rect;
    }

    /// True when the desktop is in front of all app windows, as after Windows + D.
    public static bool DesktopInFront(IntPtr tile) {
        for (var w = GetTopWindow(IntPtr.Zero); w != IntPtr.Zero; w = GetWindow(w, 2)) {
            if (w == tile || !IsWindowVisible(w) || IsIconic(w)) continue;
            if (FindWindowExW(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return true;
            int hidden;
            if ((GetWindowLong(w, -20) & 8) != 0 || (DwmGetWindowAttribute(w, 14, out hidden, 4) == 0 && hidden != 0)) continue;
            var f = Frame(w);
            if (f.Width > 1 && f.Height > 1) return false;
        }
        return false;
    }

    /// A normal Windows menu at the mouse. A line is text, with "*" in front for a check mark, or null for a separator.
    /// Gives the number of the picked line, or -1.
    public static int Menu(IntPtr w, string[] lines) {
        var m = CreatePopupMenu();
        for (int i = 0; i < lines.Length; i++) {
            var t = lines[i];
            if (t == null) AppendMenuW(m, 0x800, UIntPtr.Zero, null);
            else AppendMenuW(m, t[0] == '*' ? 8u : 0u, new UIntPtr((uint)i + 1), t.TrimStart('*'));
        }
        Spot p;
        GetCursorPos(out p);
        SetForegroundWindow(w);  // else the menu stays open after a click somewhere else
        int picked = TrackPopupMenuEx(m, 0x100 | 2, p.X, p.Y, w, IntPtr.Zero);
        DestroyMenu(m);
        return picked - 1;
    }
}

/// Keeps the tile at a safe distance from the screen edges and the taskbar.
static class Magnet {
    public const double Gap = 16;
    /// The tile jumps into line when it comes this close.
    public const double Reach = 12;

    /// All in pixels. The scale is 1.5 on a screen with 150%. Also makes a tile smaller if the screen is too small for it.
    public static Rect Place(Rect f, Rect area, double scale) {
        double gap = Gap * scale, fit = Math.Min(1, Math.Min((area.Width - 2 * gap) / f.Width, (area.Height - 2 * gap) / f.Height));
        double w = f.Width * fit, h = f.Height * fit;
        return new Rect(Near(f.X, area.Left + gap, area.Right - gap - w, scale), Near(f.Y, area.Top + gap, area.Bottom - gap - h, scale), w, h);
    }
    static double Near(double now, double first, double last, double scale) {
        return now < first + Reach * scale ? first : now > last - Reach * scale ? last : now;
    }
}
