using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Noch.Core;

namespace Noch;

/// Light in the colour of the album art, spilling out from under the notch while music plays and swelling a little
/// with it. It lives in its own window behind the notch, so the glow never catches a click meant for what is underneath.
sealed class GlowWindow : Window
{
    readonly Glow _glow;
    IntPtr _h;

    public GlowWindow(Func<Box> body, Func<Side> side)
    {
        Title = "Noch glow"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false; Focusable = false;
        Content = _glow = new Glow(body, side);
        SourceInitialized += (_, _) =>
        {
            _h = new WindowInteropHelper(this).Handle;
            Native.SetExStyle(_h, Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW, true);
        };
    }

    public bool On { get => _glow.On; set => _glow.On = value; }
    public Color Tint { get => _glow.Tint; set => _glow.Tint = value; }

    /// Covers exactly what the notch's window covers, just beneath it.
    public void Follow(IntPtr notch, int px, int py, int w, int h)
    {
        if (_h == IntPtr.Zero) return;
        Native.Put(_h, px, py, w, h);
        Native.Below(_h, notch);
        _glow.InvalidateVisual();
    }

    /// The notch moved or changed size; follow it now rather than at the next beat.
    public void Refresh() { if (_glow.On) _glow.InvalidateVisual(); }
}

sealed class Glow : FrameworkElement
{
    readonly Func<Box> _body;
    readonly Func<Side> _side;
    readonly DispatcherTimer _beat = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(66) };
    Brush _brush = Make(Theme.MediaColor);
    Color _tint = Theme.MediaColor;
    double _level, _loudest = .02, _shown;
    bool _on;

    public Glow(Func<Box> body, Func<Side> side)
    {
        _body = body; _side = side;
        IsHitTestVisible = false;
        _beat.Tick += (_, _) => Beat();
    }

    public Color Tint { get => _tint; set { if (_tint == value) return; _tint = value; _brush = Make(value); InvalidateVisual(); } }

    /// Only beats while it shows; layered windows pay for every redraw.
    public bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            if (value) _beat.Start();
            else if (_shown < .01) _beat.Stop();
        }
    }

    static Brush Make(Color c)
    {
        var b = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(210, c.R, c.G, c.B), 0), new(Color.FromArgb(110, c.R, c.G, c.B), .4), new(Color.FromArgb(0, c.R, c.G, c.B), 1)
        });
        b.Freeze();
        return b;
    }

    void Beat()
    {
        // Measured against the loudest recent moment, so quiet music still breathes.
        var peak = SystemParameters.ClientAreaAnimation ? AudioMeter.Peak() : .5f;
        _loudest = Math.Max(Math.Max(peak, .02), _loudest * .995);
        var want = Math.Clamp(peak / _loudest, 0, 1);
        _level += (want - _level) * (want > _level ? .45 : .12);
        // Fades in and out rather than switching.
        _shown += ((_on ? 1 : 0) - _shown) * .18;
        if (!_on && _shown < .01) { _shown = 0; _beat.Stop(); }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_shown <= 0) return;
        var b = _body();
        if (b.W < 2 || b.H < 2) return;
        var side = _side();
        bool upright = side is Side.Left or Side.Right;
        double along = upright ? b.H : b.W;
        // Spills out of the side away from the screen edge.
        var reach = 24 + 30 * _level;
        var spread = along * .55 + 16;
        var centre = side switch
        {
            Side.Bottom => new Point(b.CenterX, b.Y + 2), Side.Left => new Point(b.X + b.W - 2, b.CenterY),
            Side.Right => new Point(b.X + 2, b.CenterY), _ => new Point(b.CenterX, b.Y + b.H - 2)
        };
        dc.PushOpacity(_shown * (.7 + .3 * _level));
        dc.DrawEllipse(_brush, null, centre, upright ? reach : spread, upright ? spread : reach);
        dc.Pop();
    }
}
