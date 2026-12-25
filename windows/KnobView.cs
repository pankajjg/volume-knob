using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

/// The retro knob with the neon ring. The knob part is a square, and its sizes are for 800 points and scale with it.
/// In a wide tile the knob is on the left, in a tall tile at the top, and the number has the rest.
sealed class KnobView : Grid {
    /// Parts of the knob square, from its middle. The mouse code uses the same numbers.
    public const double Cap = 0.3, Rim = 0.3625, RingEnd = 0.455;
    public static double Corner(double w, double h) { return Math.Min(27, Math.Min(w, h) * 0.165); }

    public static Color Hex(int v, double alpha = 1) { return Color.FromArgb((byte)Math.Round(alpha * 255), (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
    static readonly Color Yellow = Hex(0xFBBC05), Green = Hex(0x34A853), Blue = Hex(0x4285F4), Red = Hex(0xEA4335), Dark = Hex(0x0C0E17), Words = Hex(0xFAF9F5);

    /// One part of the picture. Only the parts that change are drawn again.
    sealed class Layer : FrameworkElement {
        public Action<DrawingContext> Draw;
        public double Shown = 1;
        protected override void OnRender(DrawingContext d) { if (ActualWidth > 0 && ActualHeight > 0) Draw(d); }
        public void Fade(double to, double seconds) {
            if (Shown == to) return;
            Shown = to;
            BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromSeconds(seconds)) { EasingFunction = new QuadraticEase() });
        }
    }

    public readonly Volume Volume;
    public bool ShowNumber, ShowOutput, ShowCorner;
    readonly Layer back, glow, ring, knob, number, name, corner;
    readonly BlurEffect blur = new BlurEffect { KernelType = KernelType.Gaussian };

    public KnobView(Volume volume) {
        Volume = volume;
        back = Add(DrawBack);
        glow = Add(d => DrawRing(d, true));
        ring = Add(d => DrawRing(d, false));
        knob = Add(DrawKnob);
        number = Add(DrawNumber);
        name = Add(DrawName);
        corner = Add(DrawCorner);
        glow.Effect = blur;
        SizeChanged += delegate { Refresh(); };
    }
    Layer Add(Action<DrawingContext> draw) {
        var l = new Layer { Draw = draw };
        Children.Add(l);
        return l;
    }

    /// The size, known before the parts are drawn for the first time.
    double W, H;
    protected override Size ArrangeOverride(Size s) {
        W = s.Width;
        H = s.Height;
        return base.ArrangeOverride(s);
    }
    double Side { get { return Math.Min(W, H); } }
    double U { get { return Side / 800; } }
    bool Square { get { return Math.Abs(W - H) < 1; } }
    Point Middle { get { return new Point(Side / 2, Side / 2); } }
    /// The place for the number and the name.
    Rect Free {
        get {
            double s = Side, w = W, h = H, side = s * 0.06;
            if (Square) return new Rect(s / 2 - 195 * U, s / 2 - 165 * U, 390 * U, 330 * U);
            return w > h ? new Rect(s + side, 0, w - s - 2 * side, h) : new Rect(side, s, w - 2 * side, h - s);
        }
    }

    public string Text { get { return !Volume.CanChange ? "No control" : Volume.Muted ? "Muted" : Math.Round(Volume.Level * 100, MidpointRounding.AwayFromZero) + "%"; } }
    /// Mute is a full red ring and 100% is a full green ring. Any other volume shows a part of the color blend.
    Color? FullRing { get { return !Volume.CanChange ? (Color?)null : Volume.Muted ? Red : Volume.Level >= 0.995 ? Green : (Color?)null; } }

    /// Call this after each change.
    public void Refresh() {
        bool can = Volume.CanChange, muted = Volume.Muted;
        blur.Radius = (FullRing.HasValue ? 60 : 42) * U;
        number.Fade(ShowOutput ? 0 : Square ? (!can || (ShowNumber && !muted) ? 1 : 0) : ShowNumber || muted ? 1 : 0.45, 0.3);
        name.Fade(ShowOutput ? 1 : 0, 0.2);
        corner.Fade(ShowCorner ? 1 : 0, 0.2);
        foreach (Layer l in Children) if (l != back) l.InvalidateVisual();
    }

    void DrawBack(DrawingContext d) {
        double w = W, h = H, r = Corner(w, h);
        d.DrawRoundedRectangle(new LinearGradientBrush(Hex(0x272D4B), Hex(0x1D2239), 90), null, new Rect(0, 0, w, h), r, r);
        d.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Hex(0xFFFFFF, 0.14)), 1), new Rect(0.5, 0.5, w - 1, h - 1), r - 0.5, r - 0.5);
    }

    void DrawRing(DrawingContext d, bool soft) {
        double u = U, r = 345 * u;
        var full = FullRing;
        if (full.HasValue) {
            d.PushOpacity(soft ? 0.85 : 1);
            d.DrawEllipse(null, new Pen(new SolidColorBrush(full.Value), (soft ? 40 : 14) * u), Middle, r, r);
            d.Pop();
            return;
        }
        if (!soft) Arc(d, 1, new Pen(new SolidColorBrush(Hex(0xFFFFFF, 0.16)), 14 * u));
        if (!Volume.CanChange || Volume.Level <= 0) return;
        d.PushOpacity(soft ? 0.8 : 1);
        Arc(d, Volume.Level, new Pen(new ImageBrush(Blend) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, Side, Side) }, (soft ? 34 : 14) * u));
        d.Pop();
    }
    void Arc(DrawingContext d, double part, Pen pen) {
        pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
        double r = 345 * U, sweep = Math.Max(0.1, part * Turn.Sweep);
        var g = new StreamGeometry();
        using (var c = g.Open()) {
            c.BeginFigure(On(135, r), false, false);
            c.ArcTo(On(135 + sweep, r), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, true);
        }
        d.DrawGeometry(null, pen, g);
    }
    /// A place on a circle. 0 degrees is right, 90 is down.
    Point On(double degrees, double r) {
        double a = degrees * Math.PI / 180;
        return new Point(Middle.X + Math.Cos(a) * r, Middle.Y + Math.Sin(a) * r);
    }

    /// Low is yellow, middle is green, higher is blue, high is red. The ring uses 0 to 0.75 of the circle.
    /// Windows has no brush that goes around a circle, so this is a small picture.
    static readonly BitmapSource Blend = MakeBlend();
    static BitmapSource MakeBlend() {
        double[] at = { 0, 0.14, 0.28, 0.38, 0.5, 0.56, 0.68, 0.8, 0.98 };
        Color[] color = { Yellow, Yellow, Green, Green, Blue, Blue, Red, Red, Yellow };
        const int n = 400;
        var pixels = new int[n * n];
        for (int y = 0; y < n; y++) {
            for (int x = 0; x < n; x++) {
                double part = ((Math.Atan2(y + 0.5 - n / 2, x + 0.5 - n / 2) * 180 / Math.PI - 135 + 720) % 360) / 360;
                int i = 1;
                while (i < at.Length && part > at[i]) i++;
                Color a = color[i - 1], b = color[Math.Min(i, color.Length - 1)];
                double t = i < at.Length ? (part - at[i - 1]) / (at[i] - at[i - 1]) : 0;
                pixels[y * n + x] = 255 << 24 | (int)(a.R + (b.R - a.R) * t) << 16 | (int)(a.G + (b.G - a.G) * t) << 8 | (int)(a.B + (b.B - a.B) * t);
            }
        }
        var picture = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgr32, null, pixels, n * 4);
        picture.Freeze();
        return picture;
    }

    void DrawKnob(DrawingContext d) {
        double u = U, angle = Turn.Angle(Volume.Level);
        Point m = Middle, low = new Point(m.X, m.Y + 20 * u);
        var shade = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = low, GradientOrigin = low, RadiusX = 340 * u, RadiusY = 340 * u };
        foreach (var s in new[] { new[] { 0.55, 0.7 }, new[] { 0.47, 0.78 }, new[] { 0.28, 0.853 }, new[] { 0.09, 0.93 }, new[] { 0.0, 1.0 } }) shade.GradientStops.Add(new GradientStop(Hex(0, s[0]), s[1]));
        d.DrawEllipse(shade, null, low, 340 * u, 340 * u);
        d.DrawEllipse(new LinearGradientBrush(Hex(0x363A4C), Dark, 90), null, m, 290 * u, 290 * u);
        var rib = new SolidColorBrush(Hex(0x0C0E17, 0.8));
        for (int i = 0; i < 48; i++) {
            d.PushTransform(new RotateTransform(7.5 * i + angle, m.X, m.Y));
            d.DrawRoundedRectangle(rib, null, new Rect(m.X - 7 * u, m.Y - 290 * u, 14 * u, 46 * u), 7 * u, 7 * u);
            d.Pop();
        }
        d.DrawEllipse(new LinearGradientBrush(Hex(0x5C6276), Dark, 45), null, m, 246 * u, 246 * u);
        d.DrawEllipse(new LinearGradientBrush(Hex(0x343849), Hex(0x1A1D29), 90), null, m, 235 * u, 235 * u);
        var light = new Point(m.X + (0.35 - 0.5) * 470 * u, m.Y + (0.22 - 0.5) * 470 * u);
        d.DrawEllipse(new RadialGradientBrush(Hex(0xFFFFFF, 0.2), Hex(0xFFFFFF, 0)) { MappingMode = BrushMappingMode.Absolute, Center = light, GradientOrigin = light, RadiusX = 250 * u, RadiusY = 250 * u }, null, m, 235 * u, 235 * u);
        if (Square && ShowOutput) return;  // a long name needs the place of the pointer
        d.PushTransform(new RotateTransform(angle, m.X, m.Y));
        d.DrawRoundedRectangle(new SolidColorBrush(Hex(0xFAF9F5, Volume.Muted ? 0.35 : 1)), null, new Rect(m.X - 8 * u, m.Y - 218 * u, 16 * u, 80 * u), 8 * u, 8 * u);
        d.Pop();
    }

    static readonly Typeface Letters = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    static readonly Typeface Icons = new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets");
    FormattedText Line(string text, Typeface type, double size, Color color) {
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, type, size, new SolidColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip) { TextAlignment = TextAlignment.Center };
    }

    void DrawNumber(DrawingContext d) {
        var r = Free;
        bool can = Volume.CanChange;
        double size = !Square ? Side * 0.27 : can ? 104 * U : 60 * U;
        var t = Line(Text, Letters, size, can ? Words : Hex(0xB8B5A9));
        if (t.Width > r.Width) t = Line(Text, Letters, size * r.Width / t.Width, can ? Words : Hex(0xB8B5A9));
        d.DrawText(t, new Point(r.X + r.Width / 2, r.Y + (r.Height - t.Height) / 2));
    }

    void DrawName(DrawingContext d) {
        var r = Free;
        double size = Square ? 56 * U : Side * 0.12;
        var icon = Line(Volume.Output.Icon, Icons, size * 1.7, Words);
        FormattedText t;
        // Smaller letters for a long name, until it fits in two lines.
        for (double k = 1; ; k -= 0.1) {
            t = Line(Volume.Output.Name, Letters, size * k, Words);
            double one = t.Height;
            t.MaxTextWidth = r.Width;
            if (t.Height <= one * 2.1 && t.MinWidth <= r.Width) break;
            if (k > 0.65) continue;
            t.MaxLineCount = 2;
            t.Trimming = TextTrimming.CharacterEllipsis;
            break;
        }
        double top = r.Y + (r.Height - icon.Height - size * 0.35 - t.Height) / 2;
        d.DrawText(icon, new Point(r.X + r.Width / 2, top));
        d.DrawText(t, new Point(r.X, top + icon.Height + size * 0.35));
    }

    void DrawCorner(DrawingContext d) {
        double w = W, h = H, r = Corner(w, h), far = r * 0.82;
        var g = new StreamGeometry();
        Func<double, Point> at = a => new Point(w - r + Math.Cos(a * Math.PI / 180) * far, h - r + Math.Sin(a * Math.PI / 180) * far);
        using (var c = g.Open()) {
            c.BeginFigure(at(14.4), false, false);
            c.ArcTo(at(75.6), new Size(far, far), 0, false, SweepDirection.Clockwise, true, true);
        }
        d.DrawGeometry(null, new Pen(new SolidColorBrush(Hex(0xFFFFFF, 0.6)), Math.Max(1.2, r * 0.05)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }

    protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

    /// For screen readers: a slider that can also mute.
    sealed class Peer : FrameworkElementAutomationPeer, IRangeValueProvider, IToggleProvider {
        readonly Volume volume;
        public Peer(KnobView v) : base(v) { volume = v.Volume; }
        protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Slider; }
        protected override string GetNameCore() { return ("Volume " + volume.Output.Name).Trim(); }
        protected override bool IsControlElementCore() { return true; }
        public override object GetPattern(PatternInterface p) { return p == PatternInterface.RangeValue || p == PatternInterface.Toggle ? this : base.GetPattern(p); }
        public double Value { get { return Math.Round(volume.Level * 100); } }
        public void SetValue(double v) { volume.Glide(v / 100); }
        public bool IsReadOnly { get { return !volume.CanChange; } }
        public double Minimum { get { return 0; } }
        public double Maximum { get { return 100; } }
        public double SmallChange { get { return 2; } }
        public double LargeChange { get { return 10; } }
        public ToggleState ToggleState { get { return volume.Muted ? ToggleState.On : ToggleState.Off; } }
        public void Toggle() { volume.ToggleMute(); }
    }
}
