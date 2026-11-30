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
    readonly TextBlock? _clock, _percent, _answer;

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
    }
    public override void Tick() { if (_clock != null) _clock.Text = Clock(DateTime.UtcNow - _v.Started); }
}

/// Soft coloured light rising from the open side of the bar, swelling with the voice.
sealed class Aurora : FrameworkElement
{
    static readonly Color[] Voice = [.. new[] { "#36E2C8", "#4D7CFF", "#A15CFF", "#FF5FA8" }.Select(x => (Color)ColorConverter.ConvertFromString(x))];
    readonly Func<double> _level;
    readonly Side _side;
    readonly double _strength;
    readonly DispatcherTimer _clock = new(DispatcherPriority.Render);
    readonly DateTime _born = DateTime.UtcNow;
    Brush[] _glows = [];
    double _smooth;

    /// Writing it down: no voice to follow, so it drifts.
    public bool Busy { get; set; }

    /// `strength` below 1 keeps it behind text; `frame` is the time between redraws.
    public Aurora(Func<double> level, Side side, IReadOnlyList<Color>? colours = null, double strength = 1, int frame = 33)
    {
        _level = level; _side = side; _strength = strength;
        _clock.Interval = TimeSpan.FromMilliseconds(frame);
        Colours = colours;
        IsHitTestVisible = false;
        _clock.Tick += (_, _) => InvalidateVisual();
        // Layered windows pay for every redraw, so it only moves while it is on screen.
        Loaded += (_, _) => { if (SystemParameters.ClientAreaAnimation) _clock.Start(); };
        Unloaded += (_, _) => _clock.Stop();
    }

    /// New colours for a new track. Fewer than two falls back to the voice colours.
    public IReadOnlyList<Color>? Colours
    {
        set
        {
            var list = value is { Count: >= 2 } ? value : Voice;
            // Four lights look richest; short palettes take a second turn.
            _glows = [.. Enumerable.Range(0, 4).Select(i => Glow(list[i % list.Count]))];
            InvalidateVisual();
        }
    }

    static Brush Glow(Color c)
    {
        var b = new RadialGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(235, c.R, c.G, c.B), 0), new(Color.FromArgb(110, c.R, c.G, c.B), .5), new(Color.FromArgb(0, c.R, c.G, c.B), 1)
        });
        b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var t = (DateTime.UtcNow - _born).TotalSeconds;
        var want = Busy ? .18 + .1 * Math.Sin(t * 2.6) : _level();
        // Quick to rise with a word, slower to settle after it.
        _smooth += (want - _smooth) * (want > _smooth ? .55 : .14);
        var lv = Math.Clamp(_smooth, 0, 1);
        var pace = Busy ? 1.8 : 1;
        bool upright = _side is Side.Left or Side.Right;
        double along = upright ? h : w, depth = upright ? w : h;
        for (var i = 0; i < _glows.Length; i++)
        {
            var at = along * (.5 + .42 * Math.Sin(t * (.35 + .13 * i) * pace + i * 1.7));
            var spread = along * (.26 + .06 * Math.Sin(t * .9 + i * 2.1));
            var reach = depth * (.45 + 1.25 * lv * (.75 + .25 * Math.Sin(t * 4.3 + i * 1.3)));
            // Centred on the side away from the screen edge, so the light comes up out of it.
            var centre = _side switch
            {
                Side.Bottom => new Point(at, 0), Side.Left => new Point(w, at), Side.Right => new Point(0, at), _ => new Point(at, h)
            };
            dc.PushOpacity((.3 + .7 * lv) * _strength);
            dc.DrawEllipse(_glows[i], null, centre, upright ? reach : spread, upright ? spread : reach);
            dc.Pop();
        }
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
