using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Noch.Core;

namespace Noch;

/// A soft shadow under the open card, so it sits a little above the screen instead of flat on it. It lives in its
/// own window just beneath the notch, which lets every click through, so the shadow never catches one.
sealed class ShadowWindow : Window
{
    /// Room around the notch's window for the shadow to spread into.
    public const double Pad = 64;
    readonly Grid _layers = new() { IsHitTestVisible = false, Opacity = 0 };
    IntPtr _h;

    public ShadowWindow(Shell shell, double width, double height)
    {
        Title = "Noch shadow"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false; Focusable = false;
        Width = width + 2 * Pad; Height = height + 2 * Pad;
        // A wide, faint one for lift and a close, darker one where the card meets the screen.
        _layers.Children.Add(new Shade(shell, blur: 44, drop: 16, strength: .42));
        _layers.Children.Add(new Shade(shell, blur: 12, drop: 4, strength: .30));
        Content = _layers;
        SourceInitialized += (_, _) =>
        {
            _h = new WindowInteropHelper(this).Handle;
            Native.SetExStyle(_h, Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW, true);
        };
    }

    internal FrameworkElement Picture => _layers;

    /// Covers what the notch's window covers and a margin round it, just beneath it.
    public void Follow(IntPtr notch, int px, int py, double width, double height, double scale)
    {
        if (_h == IntPtr.Zero) return;
        var pad = (int)Math.Round(Pad * scale);
        Native.Put(_h, px - pad, py - pad, (int)Math.Round(width * scale) + 2 * pad, (int)Math.Round(height * scale) + 2 * pad);
        Lift(notch);
    }

    /// Back just beneath the notch, after the notch was brought to the top again.
    public void Lift(IntPtr notch) { if (_h != IntPtr.Zero) Native.Below(_h, notch); }

    bool _shown;
    /// The shadow is never redrawn while the notch moves: blurring a large window again on every frame slows every
    /// frame down. It goes as soon as a card starts closing, holds still while an open card changes size, and is
    /// drawn afresh and fades in once the card has come to rest.
    public void Update(bool open, bool moving)
    {
        var live = open && !moving;
        foreach (var s in _layers.Children.OfType<Shade>()) s.Live = live;
        var show = open && (_shown || !moving);
        if (show == _shown) return;
        _shown = show;
        if (!SystemParameters.ClientAreaAnimation) { _layers.BeginAnimation(OpacityProperty, null); _layers.Opacity = show ? 1 : 0; return; }
        _layers.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 160 : 70)));
    }

    /// The shape of the notch, blurred, a little away from the edge it hangs from. Only open cards get it: it fades in
    /// as the card grows past the size of the bar, so the thin lip and the bar never wear one.
    sealed class Shade : FrameworkElement
    {
        readonly Shell _shell;
        readonly double _drop, _strength;
        bool _live;

        /// Only follows the card while it is open or opening.
        public bool Live { get => _live; set { _live = value; if (value) InvalidateVisual(); } }

        public Shade(Shell shell, double blur, double drop, double strength)
        {
            _shell = shell; _drop = drop; _strength = strength;
            IsHitTestVisible = false;
            Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            shell.Refreshed += () => { if (_live) InvalidateVisual(); };
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_shell.Empty) return;
            var depth = _shell.Dock.Vertical ? _shell.W.Value : _shell.H.Value;
            var open = Math.Clamp((depth - 44) / 70, 0, 1);
            if (open < .01) return;
            var away = _shell.Dock.Side switch { Side.Top => new Vector(0, 1), Side.Bottom => new Vector(0, -1), Side.Left => new Vector(1, 0), _ => new Vector(-1, 0) };
            // Light falls from above, so the shadow always leans a little downwards.
            var shift = away * _drop + new Vector(0, _drop * .25);
            dc.PushTransform(new TranslateTransform(Pad + shift.X, Pad + shift.Y));
            dc.PushOpacity(_strength * open * open * (3 - 2 * open));
            dc.DrawGeometry(Brushes.Black, null, _shell.Shape());
            dc.Pop(); dc.Pop();
        }
    }
}

/// A fine light along the open edge of the bar that tells the agent's state without words: a soft light gliding to
/// and fro while it works, and the whole edge breathing amber while it waits for you.
sealed class EdgeLight : FrameworkElement
{
    static readonly Color Work = Color.FromRgb(0xD6, 0xE6, 0xFF);
    readonly Func<(bool Waiting, bool Working)> _state;
    readonly Side _side;
    readonly DispatcherTimer _clock = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    readonly DateTime _born = DateTime.UtcNow;
    double _need, _work;

    public EdgeLight(Func<(bool Waiting, bool Working)> state, Side side)
    {
        _state = state; _side = side;
        IsHitTestVisible = false;
        _clock.Tick += (_, _) => InvalidateVisual();
        // Layered windows pay for every redraw, so it only moves while it is on screen, and not at all if Windows asks for less motion.
        Loaded += (_, _) => { if (SystemParameters.ClientAreaAnimation) _clock.Start(); };
        Unloaded += (_, _) => _clock.Stop();
    }

    static Brush Along(Color c, double from, double mid, double to, double a)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), from));
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B), mid));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), to));
        return b;
    }

    /// Fades in from each end, with a flat middle.
    static readonly Brush Plateau = Frozen(new LinearGradientBrush(new GradientStopCollection
        { new(Colors.Transparent, 0), new(Colors.White, .3), new(Colors.White, .7), new(Colors.Transparent, 1) }, 0));
    static Brush Frozen(Brush b) { b.Freeze(); return b; }

    static Brush Rising(Color c, double a)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(.5, 1), EndPoint = new Point(.5, 0) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var t = (DateTime.UtcNow - _born).TotalSeconds;
        var (waiting, working) = _state();
        var still = !_clock.IsEnabled;
        // Each light fades in and out rather than switching.
        _need += ((waiting ? 1 : 0) - _need) * (still ? 1 : .12);
        _work += ((working && !waiting ? 1 : 0) - _work) * (still ? 1 : .12);

        // Drawn as if the open edge were at the bottom; other edges turn the picture round, as for the aurora.
        bool upright = _side is Side.Left or Side.Right;
        double W = upright ? h : w, H = upright ? w : h;
        dc.PushTransform(new MatrixTransform(_side switch
        {
            Side.Bottom => new Matrix(1, 0, 0, -1, 0, h), Side.Left => new Matrix(0, 1, 1, 0, 0, 0), Side.Right => new Matrix(0, 1, -1, 0, w, 0), _ => Matrix.Identity
        }));
        if (_need > .01)
        {
            var breath = still ? 1 : .5 + .5 * Math.Sin(t * 2 * Math.PI / 2.2);
            var a = _need * (.45 + .55 * breath);
            var c = Theme.NeedColor;
            dc.PushOpacityMask(Plateau);
            dc.DrawRectangle(Rising(c, .24 * a), null, new Rect(W * .04, H - 9, W * .92, 9));
            dc.Pop();
            dc.DrawRectangle(Along(c, .06, .5, .94, .95 * a), null, new Rect(0, H - 1.5, W, 1.5));
        }
        if (_work > .01)
        {
            // Glides slowly from one end to the other, easing at each end like a pendulum.
            var at = W * (.5 + .36 * Math.Sin(t * 2 * Math.PI / 3.6));
            var span = W * .34;
            var a = _work;
            dc.DrawRectangle(Along(Work, 0, .5, 1, .16 * a), null, new Rect(at - span * .7, H - 8, span * 1.4, 8));
            dc.PushOpacityMask(Rising(Colors.White, 1));
            dc.DrawRectangle(Along(Work, 0, .5, 1, .5 * a), null, new Rect(at - span * .7, H - 8, span * 1.4, 8));
            dc.Pop();
            dc.DrawRectangle(Along(Work, 0, .5, 1, .9 * a), null, new Rect(at - span / 2, H - 1.4, span, 1.4));
        }
        dc.Pop();
    }
}

/// Numbers that roll when they change, like the digits of a departures board, instead of swapping in place. A number
/// going up rolls in from below, one going down from above, so a countdown visibly counts down.
sealed class RollText : FrameworkElement
{
    const double Roll = 340, Each = 35;
    /// Slows the roll down for test pictures.
    internal static double Slow = 1;
    static double Ms => Roll * Slow;
    static double Stagger => Each * Slow;
    readonly double _size, _line;
    readonly Typeface _face = new(Theme.Mono, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    readonly Dictionary<char, FormattedText> _glyphs = [];
    string _text = "", _old = "";
    DateTime _changed = DateTime.MinValue;
    Brush _fg;
    bool _rolling;

    public RollText(Brush? fg = null, double size = 12, double? line = null)
    {
        _fg = fg ?? Theme.Text3; _size = size; _line = line ?? (size < 12 ? 16 : 18);
        VerticalAlignment = VerticalAlignment.Center;
        SnapsToDevicePixels = true;
        Unloaded += (_, _) => Stop();
    }

    public Brush Foreground { get => _fg; set { if (_fg == value) return; _fg = value; _glyphs.Clear(); InvalidateVisual(); } }

    public string Text
    {
        get => _text;
        set
        {
            value ??= "";
            if (value == _text) return;
            _old = _text; _text = value;
            if (_old.Length > 0 && SystemParameters.ClientAreaAnimation && IsLoaded)
            {
                _changed = DateTime.UtcNow;
                if (!_rolling) { _rolling = true; CompositionTarget.Rendering += Step; }
            }
            else _changed = DateTime.MinValue;
            InvalidateMeasure(); InvalidateVisual();
        }
    }

    void Step(object? o, EventArgs e) { InvalidateVisual(); if ((DateTime.UtcNow - _changed).TotalMilliseconds > Ms + Stagger * 8) Stop(); }
    void Stop() { if (_rolling) { _rolling = false; CompositionTarget.Rendering -= Step; InvalidateVisual(); } }

    FormattedText Glyph(char c)
    {
        if (_glyphs.TryGetValue(c, out var f)) return f;
        var dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return _glyphs[c] = new FormattedText(c.ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _face, _size, _fg, dip);
    }

    double Advance(char c) => Glyph(c).WidthIncludingTrailingWhitespace;
    double Width(string s) { double x = 0; foreach (var c in s) x += Advance(c); return x; }

    protected override Size MeasureOverride(Size available) => new(Math.Ceiling(Width(_text)), _line);

    protected override void OnRender(DrawingContext dc)
    {
        if (_text.Length == 0 && !_rolling) return;
        var since = (DateTime.UtcNow - _changed).TotalMilliseconds;
        var top = (_line - Glyph('0').Height) / 2;
        var lift = _line * .62;
        dc.PushClip(new RectangleGeometry(new Rect(-1, 0, Math.Max(ActualWidth, Width(_text)) + 2, _line)));
        // Paired from the right, where clocks change: 9:59 and 10:00 share the colon.
        int n = _text.Length, m = _old.Length;
        double x = 0, oldShift = Width(_text) - Width(_old);
        var oldX = new double[m];
        double ox = 0;
        for (var j = 0; j < m; j++) { oldX[j] = ox + oldShift; ox += Advance(_old[j]); }
        var order = 0;
        // The whole number moves one way, so a countdown drops and a clock counting up rises.
        var w = Math.Max(n, m);
        var dir = string.CompareOrdinal(_text.PadLeft(w), _old.PadLeft(w)) < 0 ? -1 : 1;
        for (var i = 0; i < n; i++)
        {
            var c = _text[i]; var j = i - (n - m);
            var had = j >= 0 && j < m ? _old[j] : (char?)null;
            if (!_rolling || had == c) { dc.DrawText(Glyph(c), new Point(x, top)); x += Advance(c); continue; }
            // Changed digits go one after another from the left, like a board settling.
            var k = Math.Clamp((since - Stagger * order++) / Ms, 0, 1);
            var e = 1 - Math.Pow(1 - k, 3);
            if (had is { } gone)
            {
                dc.PushOpacity(1 - e);
                dc.DrawText(Glyph(gone), new Point(oldX[j], top - dir * lift * e));
                dc.Pop();
            }
            dc.PushOpacity(e);
            dc.DrawText(Glyph(c), new Point(x, top + dir * lift * (1 - e)));
            dc.Pop();
            x += Advance(c);
        }
        // Characters that are no longer there, when the text got shorter.
        if (_rolling)
            for (var j = 0; j < m - n; j++)
            {
                var k = Math.Clamp(since / Ms, 0, 1);
                dc.PushOpacity(1 - k);
                dc.DrawText(Glyph(_old[j]), new Point(oldX[j], top));
                dc.Pop();
            }
        dc.Pop();
    }
}

/// Buttons that give a little under the finger and spring back, and light up softly instead of all at once.
static class Feel
{
    static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    static readonly IEasingFunction Spring = new ElasticEase { Oscillations = 1, Springiness = 5, EasingMode = EasingMode.EaseOut };

    static Color Of(Brush b) => b is SolidColorBrush s ? Color.FromArgb((byte)(s.Color.A * s.Opacity), s.Color.R, s.Color.G, s.Color.B) : Colors.Transparent;

    public static void Give(Button b, Brush back, Brush hover, Brush pressed)
    {
        var fill = new SolidColorBrush(Of(back));
        b.Background = fill;
        var scale = new ScaleTransform(1, 1);
        b.RenderTransform = scale; b.RenderTransformOrigin = new Point(.5, .5);
        void To(Brush target, double ms)
        {
            Color from = fill.Color, to = Of(target);
            // Fading from clear, the colour stays the same and only shows; otherwise it would pass through grey.
            if (from.A == 0) from = Color.FromArgb(0, to.R, to.G, to.B);
            if (to.A == 0) to = Color.FromArgb(0, from.R, from.G, from.B);
            if (!SystemParameters.ClientAreaAnimation) { fill.BeginAnimation(SolidColorBrush.ColorProperty, null); fill.Color = to; return; }
            fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Out });
        }
        void Scale(double to, double ms, IEasingFunction ease)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, a); scale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        var down = false;
        b.MouseEnter += (_, _) => To(hover, 140);
        b.MouseLeave += (_, _) => { To(back, 220); if (down) { down = false; Scale(1, 420, Spring); } };
        b.PreviewMouseLeftButtonDown += (_, _) =>
        {
            down = true;
            To(pressed, 60);
            // About 4 px smaller whatever its size, so a wide row gives as little as a small button.
            var size = Math.Max(b.ActualWidth, b.ActualHeight);
            Scale(Math.Max(.93, 1 - 5 / Math.Max(size, 1)), 90, Out);
        };
        b.PreviewMouseLeftButtonUp += (_, _) => { To(b.IsMouseOver ? hover : back, 160); if (down) { down = false; Scale(1, 420, Spring); } };
    }
}
