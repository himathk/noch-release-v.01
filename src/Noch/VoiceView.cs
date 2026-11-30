using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Noch.Core;
using static Noch.Theme;
using Phase = Noch.VoiceService.Phase;

namespace Noch;

/// Talking to Noch: the bar while it listens, then what it heard.
sealed class VoiceView : View
{
    readonly VoiceService _v;
    readonly TextBlock? _clock, _percent, _answer, _summary;

    public VoiceView(IHost h) : base(h)
    {
        _v = h.S.Voice;
        switch (_v.Now)
        {
            case Phase.Listening or Phase.Working:
            {
                var aurora = new Aurora(() => _v.Level, h.Side) { Busy = _v.Now == Phase.Working };
                if (h.Vertical) { W = 44; Height = 120; Radius = 16; Ear = 8; Content = aurora; return; }
                // The same size as the everyday bar, so it does not jump about.
                W = 300; Height = 36; Radius = 14; Ear = 8;
                _clock = MonoText("", Text2);
                var bar = Bar(null, Label(_v.Now == Phase.Listening ? "Listening" : "Writing it down"), _v.Now == Phase.Listening ? _clock : null);
                bar.Margin = new Thickness(14, 0, 14, 0); bar.VerticalAlignment = VerticalAlignment.Center;
                var g = new Grid { Height = 36 };
                g.Children.Add(aurora); g.Children.Add(bar);
                Content = g;
                Tick();
                break;
            }
            case Phase.Said:
            {
                W = 440;
                var said = Label(_v.Text);
                said.TextWrapping = TextWrapping.Wrap; said.TextTrimming = TextTrimming.None;
                var col = Col(3);
                col.Children.Add(Caption("You said")); col.Children.Add(said);
                col.Margin = new Thickness(16, 11, 16, 12);
                Content = NoticeView.Tappable(h, col, "Clear", _v.Dismiss);
                break;
            }
            case Phase.Asking:
            {
                // What was asked, with the dots thinking beside it until the answer comes.
                W = 440;
                var asked = Label(_v.Question, Text2);
                asked.TextWrapping = TextWrapping.Wrap; asked.TextTrimming = TextTrimming.None;
                var col = Col(3);
                col.Children.Add(Caption("Asking " + _v.By)); col.Children.Add(asked);
                var bar = Bar(new DotMatrix(Dots.Think) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) }, col, null);
                bar.Margin = new Thickness(16, 11, 16, 12);
                Content = NoticeView.Tappable(h, bar, "Stop", _v.Dismiss);
                break;
            }
            case Phase.Answer:
            {
                W = 440;
                var asked = Caption(_v.Question);
                asked.TextWrapping = TextWrapping.Wrap; asked.TextTrimming = TextTrimming.None;
                var answer = _answer = Label(_v.Text);
                answer.TextWrapping = TextWrapping.Wrap; answer.TextTrimming = TextTrimming.None;
                var col = Col(6);
                col.Children.Add(asked);
                col.Children.Add(new ScrollViewer { Content = answer, MaxHeight = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
                col.Margin = new Thickness(16, 11, 16, 12);
                Content = NoticeView.Tappable(h, col, "Clear", _v.Dismiss);
                break;
            }
            case Phase.Summing:
            {
                W = 440;
                var col = Col(3);
                col.Children.Add(Caption("Asking " + _v.By));
                col.Children.Add(Label($"Summing up {MeetingNotes.Length(_v.Length)} of meeting", Text2));
                var bar = Bar(new DotMatrix(Dots.Think) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) }, col, null);
                bar.Margin = new Thickness(16, 11, 16, 12);
                Content = NoticeView.Tappable(h, bar, "Stop", _v.Dismiss);
                break;
            }
            case Phase.Summary:
            {
                // Not one big button like the other cards: a stray click must not throw the summary away.
                W = 460;
                var text = _summary = Label(_v.Text);
                text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.None;
                var copied = Strong("Copy");
                var copy = Theme.Button(copied, "Copy", () =>
                {
                    try { Clipboard.SetText(_v.Text); copied.Text = "Copied"; } catch (Exception e) { Program.Log(e); copied.Text = "Try again"; }
                });
                var buttons = Row(8);
                buttons.Children.Add(copy); buttons.Children.Add(NoticeView.Small("Clear", _v.Dismiss, quiet: true));
                var col = Col(8);
                col.Children.Add(Caption($"Meeting summary · {MeetingNotes.Length(_v.Length)}"));
                col.Children.Add(new ScrollViewer { Content = text, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
                col.Children.Add(buttons);
                col.Margin = new Thickness(16, 12, 16, 14);
                Content = new Border { Background = Brushes.Transparent, Child = col };
                break;
            }
            case Phase.NeedsModel:
            {
                W = 420;
                var col = Col(1);
                col.Children.Add(Label("Talking to Noch needs a speech file"));
                col.Children.Add(Caption($"{VoiceService.ModelMegabytes} MB, once. What you say stays on this PC."));
                var bar = Bar(null, col, TextButton("Get it", _v.Download, primary: true));
                bar.Margin = new Thickness(16, 11, 12, 11);
                Content = NoticeView.Tappable(h, bar, "Clear", _v.Dismiss);
                break;
            }
            case Phase.Downloading:
            {
                W = 300; Height = 36; Radius = 14; Ear = 8;
                _percent = MonoText("", Text2);
                var bar = Bar(null, Label("Getting the speech file"), _percent);
                bar.Margin = new Thickness(14, 0, 14, 0); bar.VerticalAlignment = VerticalAlignment.Center;
                Content = new Border { Background = Brushes.Transparent, Height = 36, Child = bar };
                Update();
                break;
            }
            default:
            {
                W = 380;
                var said = Label(_v.Text);
                said.TextWrapping = TextWrapping.Wrap; said.TextTrimming = TextTrimming.None;
                said.Margin = new Thickness(16, 9, 16, 9);
                Content = NoticeView.Tappable(h, said, "Clear", _v.Dismiss);
                break;
            }
        }
    }

    public override bool ClickThrough => _v.Now is Phase.Listening or Phase.Working;
    public override void Update()
    {
        if (_percent != null) _percent.Text = (int)(_v.Progress * 100) + "%";
        // The answer grows in place as it streams in.
        if (_answer != null && _v.Now == Phase.Answer) _answer.Text = _v.Text;
        if (_summary != null && _v.Now == Phase.Summary) _summary.Text = _v.Text;
    }
    public override void Tick() { if (_clock != null) _clock.Text = Clock(DateTime.UtcNow - _v.Started); }
}

/// Soft coloured light rising from the open side of the bar: a bed of colour along the edge, slow lights drifting
/// over it, and a fine bright line on the edge itself. It swells with the voice, or with the music.
sealed class Aurora : FrameworkElement
{
    static readonly Color[] Voice = [.. new[] { "#36E2C8", "#4D7CFF", "#A15CFF", "#FF5FA8" }.Select(Hex)];
    /// For covers with no colour to speak of: cool silver light.
    static readonly Color[] Silver = [.. new[] { "#8FB4FF", "#C3A8FF", "#7FDCFF", "#E3E8FF" }.Select(Hex)];
    readonly Func<double> _level;
    readonly Side _side;
    readonly double _strength;
    readonly bool _calm;
    readonly DispatcherTimer _clock = new(DispatcherPriority.Render);
    readonly DateTime _born = DateTime.UtcNow;
    Color[] _colours = Voice;
    Brush[] _glows = [];
    double _smooth;

    /// Writing it down: no voice to follow, so it drifts.
    public bool Busy { get; set; }

    /// `strength` below 1 keeps it behind text; `calm` is for music, which plays for hours, so it moves less;
    /// `frame` is the time between redraws.
    public Aurora(Func<double> level, Side side, IReadOnlyList<Color>? colours = null, double strength = 1, int frame = 33, bool calm = false)
    {
        _level = level; _side = side; _strength = strength; _calm = calm;
        _clock.Interval = TimeSpan.FromMilliseconds(frame);
        Colours = colours;
        IsHitTestVisible = false;
        _clock.Tick += (_, _) => InvalidateVisual();
        // Layered windows pay for every redraw, so it only moves while it is on screen.
        Loaded += (_, _) => { if (SystemParameters.ClientAreaAnimation) _clock.Start(); };
        Unloaded += (_, _) => _clock.Stop();
    }

    static Color Hex(string x) => (Color)ColorConverter.ConvertFromString(x);

    /// New colours for a new track, made vivid enough to glow on black.
    public IReadOnlyList<Color>? Colours
    {
        set
        {
            _colours = value is { Count: >= 1 } ? Richer(value) : Voice;
            // Four lights look richest; short palettes take a second turn.
            _glows = [.. Enumerable.Range(0, 4).Select(i => Glow(_colours[i % _colours.Length]))];
            InvalidateVisual();
        }
    }

    /// Covers are often muted, and muted colour on black looks like mud. Each colour keeps its hue but gains
    /// saturation and brightness, and a palette of nearly one hue gets two neighbours so the light still shifts.
    static Color[] Richer(IReadOnlyList<Color> list)
    {
        var hsv = list.Select(Hsv).ToList();
        if (hsv.Max(c => c.S) < .12) return Silver;
        var vivid = hsv.Where(c => c.S >= .12).Select(c => (H: Clean(c.H), S: Math.Clamp(c.S * 1.6, .55, .85), V: 1.0)).ToList();
        var span = vivid.Max(c => Gap(c.H, vivid[0].H));
        if (span < 35)
        {
            var h = vivid[0].H;
            vivid.Add((Clean((h + 14) % 360), vivid[0].S * .9, 1)); vivid.Add((Clean((h + 338) % 360), Math.Min(.9, vivid[0].S * 1.1), .95));
        }
        return [.. vivid.Take(4).Select(c => Rgb(c.H, c.S, c.V))];
    }

    /// Yellow fading into black turns olive, so yellows lean to amber instead.
    static double Clean(double h) => h is > 42 and < 85 ? 38 : h;

    static double Gap(double a, double b) { var d = Math.Abs(a - b) % 360; return Math.Min(d, 360 - d); }

    static (double H, double S, double V) Hsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        var h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    static Color Rgb(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0.0) : h < 120 ? (x, c, 0.0) : h < 180 ? (0.0, c, x) : h < 240 ? (0.0, x, c) : h < 300 ? (x, 0.0, c) : (c, 0.0, x);
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    /// Fades like a soft lamp, with no edge anywhere.
    static Brush Glow(Color c)
    {
        var stops = new GradientStopCollection();
        foreach (var at in new[] { 0, .12, .25, .38, .5, .62, .75, .88 })
            stops.Add(new GradientStop(Color.FromArgb((byte)(255 * Math.Exp(-4.2 * at * at)), c.R, c.G, c.B), at));
        stops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        var b = new RadialGradientBrush(stops);
        b.Freeze();
        return b;
    }

    static readonly Brush Upward = Freeze(new LinearGradientBrush(new GradientStopCollection
        { new(Colors.Transparent, 0), new(Color.FromArgb(90, 255, 255, 255), .55), new(Color.FromArgb(235, 255, 255, 255), 1) }, 90));
    static readonly Brush Middle = Freeze(new LinearGradientBrush(new GradientStopCollection
        { new(Colors.Transparent, 0), new(Colors.White, .3), new(Colors.White, .7), new(Colors.Transparent, 1) }, 0));
    static Brush Freeze(Brush b) { b.Freeze(); return b; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var t = (DateTime.UtcNow - _born).TotalSeconds;
        var want = Busy ? .18 + .1 * Math.Sin(t * 2.6) : _level();
        // Quick to rise, slow to settle; music more gently than a voice.
        _smooth += (want - _smooth) * (want > _smooth ? (_calm ? .3 : .55) : (_calm ? .07 : .14));
        var lv = Math.Clamp(_smooth, 0, 1);
        var pace = (Busy ? 1.8 : 1) * (_calm ? .6 : 1);

        // Everything is drawn as if the light rose from the bottom; other edges turn the picture round.
        bool upright = _side is Side.Left or Side.Right;
        double W = upright ? h : w, H = upright ? w : h;
        dc.PushTransform(new MatrixTransform(_side switch
        {
            Side.Bottom => new Matrix(1, 0, 0, -1, 0, h), Side.Left => new Matrix(0, 1, 1, 0, 0, 0), Side.Right => new Matrix(0, 1, -1, 0, w, 0), _ => Matrix.Identity
        }));

        // The bed: the colours laid side by side along the edge, slowly sliding, fading upwards.
        var bed = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        for (var k = 0; k < _colours.Length; k++)
        {
            var at = (_colours.Length == 1 ? .5 : k / (double)(_colours.Length - 1)) + .12 * Math.Sin(t * .22 * pace + k * 1.9);
            bed.GradientStops.Add(new GradientStop(_colours[k], Math.Clamp(at, 0, 1)));
        }
        var tall = H * (_calm ? .75 + .25 * lv : .7 + .5 * lv);
        var bedArea = new Rect(0, H - tall, W, tall);
        dc.PushOpacityMask(Upward);
        dc.PushOpacity(_strength * (_calm ? .42 + .2 * lv : .35 + .3 * lv));
        dc.DrawRectangle(bed, null, bedArea);
        dc.Pop(); dc.Pop();

        // The lights: soft, drifting, swelling with the sound.
        for (var i = 0; i < _glows.Length; i++)
        {
            var at = W * (.5 + .4 * Math.Sin(t * (.3 + .11 * i) * pace + i * 1.7));
            var spread = W * (.24 + .07 * Math.Sin(t * .6 * pace + i * 2.1));
            var swell = .75 + .25 * Math.Sin(t * (_calm ? 1.3 : 4.3) + i * 1.3);
            var reach = H * (_calm ? .6 + .55 * lv * swell : .5 + 1.2 * lv * swell);
            dc.PushOpacity(_strength * (_calm ? .45 + .35 * lv : .3 + .7 * lv));
            dc.DrawEllipse(_glows[i], null, new Point(at, H + reach * .15), spread, reach);
            dc.Pop();
        }

        // The edge itself catches the light: a hairline in the same colours, brightest in the middle.
        var line = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        for (var k = 0; k < _colours.Length; k++)
            line.GradientStops.Add(new GradientStop(_colours[(k + 1) % _colours.Length], _colours.Length == 1 ? .5 : k / (double)(_colours.Length - 1)));
        dc.PushOpacityMask(Middle);
        dc.PushOpacity(_strength * (.35 + .45 * lv));
        dc.DrawRectangle(line, null, new Rect(W * .08, H - 1.4, W * .84, 1.4));
        dc.Pop(); dc.Pop();
        dc.Pop();
    }
}

/// How loud the music is, 0 to 1, against the loudest recent moment so quiet tracks still move.
static class Loudness
{
    static double _loudest = .02, _last;
    static DateTime _at;
#if DEBUG
    /// Music without music, for test pictures.
    public static Func<double>? Fake;
#endif

    public static double Now()
    {
#if DEBUG
        if (Fake != null) return Fake();
#endif
        // Shared by everything on screen, so the speakers are only asked once per frame.
        if (DateTime.UtcNow - _at < TimeSpan.FromMilliseconds(20)) return _last;
        _at = DateTime.UtcNow;
        var peak = AudioMeter.Peak();
        _loudest = Math.Max(Math.Max(peak, .02), _loudest * .995);
        return _last = Math.Clamp(peak / _loudest, 0, 1);
    }
}
