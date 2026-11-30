using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Noch.Core;
using Velopack;
using Velopack.Sources;
using Forms = System.Windows.Forms;

namespace Noch;

static class Program
{
    /// Debug copies can run beside an installed one without sharing anything.
#if DEBUG
    public static readonly string Name = Environment.GetEnvironmentVariable("NOCH_DEV") is { Length: > 0 } ? "Noch-dev" : "Noch";
#else
    public const string Name = "Noch";
#endif

    [STAThread]
    static void Main(string[] args)
    {
        VelopackApp.Build().OnBeforeUninstallFastCallback(_ => Cleanup()).OnBeforeUpdateFastCallback(_ => AskRunningToQuit()).Run();
#if DEBUG
        if (args is ["--shots", var dir]) { Shots.Run(dir); return; }
        if (args is ["--check", var report]) { Checks.Run(report); return; }
        if (args is ["--icon", var ico]) { Shots.Icon(ico); return; }
#endif
        using var only = new Mutex(true, @"Local\" + Name, out var first);
        // Opening Noch a second time shows the one that is already running.
        if (!first) { Show.Set(); return; }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log(e.Exception); e.Handled = true; };
        app.Startup += (_, _) => new App().Start();
        app.Run();
        only.ReleaseMutex();
    }

    static readonly EventWaitHandle Show = new(false, EventResetMode.AutoReset, @"Local\" + Name + "-show"), Leave = new(false, EventResetMode.AutoReset, @"Local\" + Name + "-quit");

    static void AskRunningToQuit()
    {
        using var only = new Mutex(false, @"Local\" + Name);
        Leave.Set();
        try { if (only.WaitOne(5000)) only.ReleaseMutex(); } catch (AbandonedMutexException) { }
        Leave.Reset();
    }

    /// Runs while uninstalling: leave the agents' config files as we found them.
    static void Cleanup()
    {
        AskRunningToQuit();
        foreach (var c in new Connector[] { new ClaudeConnector(ClaudeConnector.DefaultDir, Settings.HookExe), new CursorConnector(CursorConnector.DefaultDir, Settings.HookExe), new CodexConnector(CodexConnector.DefaultDir, Settings.HookExe) })
            try { c.Disconnect(); } catch { }
        try { Settings.StartsWithWindows = false; } catch { }
        try { Directory.Delete(Settings.Folder, true); } catch { }
    }

    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var path = Path.Combine(Settings.Folder, "errors.log");
            if (File.Exists(path) && new FileInfo(path).Length > 200_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:s} {e}\n\n");
        }
        catch { }
    }

    /// Wires everything together and owns the tray icon.
    sealed class App : SettingsWindow.ISettingsActions
    {
        readonly Settings _settings = Settings.Load();
        readonly AgentHub _hub = new();
        readonly ClaudeConnector _claude;
        readonly Connector _cursor, _codex;
        AppServices _s = null!;
        SettingsWindow? _settingsWindow;
        HookServer? _server;
        MediaService? _media;
        NotchWindow? _window;
        Forms.NotifyIcon? _tray;
        UpdateManager? _updates;
        UpdateInfo? _ready;

        public App()
        {
            _claude = new ClaudeConnector(ClaudeConnector.DefaultDir, Settings.HookExe);
            _cursor = new CursorConnector(CursorConnector.DefaultDir, Settings.HookExe);
            _codex = new CodexConnector(CodexConnector.DefaultDir, Settings.HookExe);
        }

        public void Start()
        {
            Settings.InstallHook();
            _media = new MediaService();
            var notices = new Notices();
            var sounds = new Sounds(_settings);
            var voice = new VoiceService(_settings);
            _s = new AppServices
            {
                Settings = _settings, Hub = _hub, Media = _media, Notices = notices, Sounds = sounds, Usage = new Usage(), Timer = new FocusTimer(_settings.Focus),
                Shelf = new Shelf(Path.Combine(Settings.Folder, "shelf.json")), Stats = new Stats(Path.Combine(Settings.Folder, "stats.json")),
                Calendar = new CalendarService(_settings, notices, sounds), Notifications = new NotificationService(_settings, notices), Voice = voice, Listen = new ListenIn(_settings, voice), Habits = new HabitService(_settings, sounds), OpenSettings = OpenSettings
            };
            _hub.Hidden = Assistant.Folder;
            _server = new HookServer(_hub, Name == "Noch" ? null : "noch-dev", _s.Usage);
            _server.Start();
            Wire();
            _window = new NotchWindow(_s) { SetupItems = SetupItems };
            _window.Show();
            _s.Calendar.Start();
            _ = _s.Notifications.Start();
            _ = new PowerWatch(notices, () => _settings.PowerAlerts);
            WhatsNew();
#if DEBUG
            // Test pictures must not show what is really playing.
            if (Environment.GetEnvironmentVariable("NOCH_NO_MEDIA") is null)
#endif
            _media.Start();
            Tray();
            if (!_settings.Welcomed) { _settings.Welcomed = true; _settings.Save(); _window.Welcome(); }
            Listen(Show, _window.Welcome);
            Listen(Leave, Quit);
#if DEBUG
            if (Environment.GetEnvironmentVariable("NOCH_DEMO") is { Length: > 0 })
            {
                var step = 0;
                var mode = Environment.GetEnvironmentVariable("NOCH_DEMO");
                if (mode == "polish2")
                {
                    // An agent working, then waiting; the bar swelling under the pointer; the open card with its shadow;
                    // a button held down; the focus clock rolling. Pictures are drawn from the windows.
                    var dir = Environment.GetEnvironmentVariable("NOCH_VOICE_SHOTS")!;
                    var cwd = @"D:\Work\portfolio";
                    long t = 1;
                    HookEvent E(string name, string extra = "") => new("claude", t++, [], (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse($"{{\"session_id\":\"demo\",\"cwd\":\"{cwd.Replace("\\", "\\\\")}\",\"hook_event_name\":\"{name}\"{(extra.Length > 0 ? "," + extra : "")}}}")!);
                    var n = 0; var label = "work"; var gap = 120; var last = DateTime.MinValue; var shadow = false;
                    void Shoot(object? o, EventArgs e)
                    {
                        if (DateTime.UtcNow - last < TimeSpan.FromMilliseconds(gap)) return;
                        Shots.Save(_window, Path.Combine(dir, $"p2-{n++:000}-{label}.png"), shadow ? 64 : 20, shadow);
                        // Counted from when the picture is done, so the app has time between pictures to do its work.
                        last = DateTime.UtcNow;
                        if (n > 300) CompositionTarget.Rendering -= Shoot;
                    }
                    var at = 0;
                    Action[] steps = [
                        () => { if (_s.Notices.Current is { } c) _s.Notices.Dismiss(c.Id); },
                        () => { _ = _s.Hub.HandleAsync(E("UserPromptSubmit")); _ = _s.Hub.HandleAsync(E("PreToolUse", "\"tool_name\":\"Edit\",\"tool_input\":{\"file_path\":\"src/auth.ts\"}")); CompositionTarget.Rendering += Shoot; },
                        () => { },
                        () => { label = "wait"; _ = _s.Hub.HandleAsync(E("PermissionRequest", "\"tool_name\":\"ExitPlanMode\"")); },
                        () => { },
                        () => { label = "swell"; gap = 30; _window.SwellForTest(true); },
                        () => { label = "unswell"; _window.SwellForTest(false); },
                        () => { label = "peek"; gap = 40; shadow = true; _window.OpenPinned(Noch.Core.Panel.Peek); },
                        () => { gap = 300; },
                        () => { label = "focus"; gap = 150; RollText.Slow = 5; _s.Timer.Start(TimeSpan.FromMinutes(25), false, DateTime.UtcNow); _window.OpenPinned(Noch.Core.Panel.Focus); },
                        () => { },
                        () => { label = "press"; gap = 60; _window.HoldForTest("Pause", true); },
                        () => { label = "release"; _window.HoldForTest("Pause", false); },
                        () => { label = "roll"; _window.PressForTest("+5 min"); },
                        () => { label = "close"; _window.Dismiss(); },
                        () => CompositionTarget.Rendering -= Shoot];
                    // Above the drawing in priority, or taking pictures every frame would hold the steps back.
                    var next = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1.5) };
                    next.Tick += (_, _) => { if (at < steps.Length) steps[at++](); else next.Stop(); };
                    next.Start();
                }
                else if (mode == "polish")
                {
                    // A track playing, the player opened and closed again, then a reminder answered; pictures drawn from the windows.
                    var art = Shots.Art();
                    typeof(MediaService).GetProperty("Current")!.SetValue(_media, new NowPlaying
                    {
                        Title = "Low Tide", Artist = "Mara Vell", Source = "Spotify", Playing = true, Position = TimeSpan.FromSeconds(96), Duration = TimeSpan.FromSeconds(241),
                        At = DateTimeOffset.Now, CanNext = true, CanPrevious = true, CanSeek = true, Art = art, Tint = MediaService.TintOf(art),
                        Palette = Environment.GetEnvironmentVariable("NOCH_TEST_PALETTE") == "muted" ? [Color.FromRgb(0xE6, 0xC8, 0xB4), Color.FromRgb(0xC9, 0xA9, 0x94), Color.FromRgb(0xF1, 0xE7, 0xDF)] : MediaService.PaletteOf(art)
                    });
                    DotMatrix.MusicPlaying = true;
                    Loudness.Fake = () => .55 + .45 * Math.Sin(DateTime.UtcNow.TimeOfDay.TotalSeconds * 5);
                    var dir = Environment.GetEnvironmentVariable("NOCH_VOICE_SHOTS")!;
                    var n = 0; var label = "bar"; var fast = false; var last = DateTime.MinValue;
                    void Shoot(object? o, EventArgs e)
                    {
                        if (DateTime.UtcNow - last < TimeSpan.FromMilliseconds(fast ? 40 : 400)) return;
                        last = DateTime.UtcNow;
                        Shots.Save(_window, Path.Combine(dir, $"polish-{n++:000}-{label}.png"));
                        if (n > 400) CompositionTarget.Rendering -= Shoot;
                    }
                    CompositionTarget.Rendering += Shoot;
                    var at = 0;
                    Action[] steps = [() => _window.Sync(), () => { label = "open"; fast = true; _window.OpenPinned(Noch.Core.Panel.Player); }, () => { fast = false; label = "player"; },
                        () => { label = "close"; fast = true; _window.Dismiss(); }, () => { fast = false; label = "bar2"; },
                        () => { label = "reminder"; _s.Habits.Show(Habit.Water); _s.Habits.Show(Habit.Walk); },
                        () => { label = "done"; fast = true; _window.PressForTest("Done"); }, () => { fast = false; label = "after"; }, () => CompositionTarget.Rendering -= Shoot];
                    var next = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                    next.Tick += (_, _) => { if (at < steps.Length) steps[at++](); else next.Stop(); };
                    next.Start();
                }
                else if (mode == "habits")
                {
                    // Two due, a third joins them, then each is answered in turn; pictures are drawn from the window.
                    var n = 0; var at = 0;
                    Action[] steps = [() => { _s.Habits.Show(Habit.Water); _s.Habits.Show(Habit.Walk); }, () => _s.Habits.Show(Habit.Eyes), () => _s.Habits.Done(Habit.Water),
                        () => _s.Habits.Later(Habit.Walk), () => _s.Habits.Done(Habit.Eyes)];
                    var next = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                    next.Tick += (_, _) => { if (at < steps.Length) steps[at++](); else next.Stop(); };
                    next.Start();
                    if (Environment.GetEnvironmentVariable("NOCH_VOICE_SHOTS") is { } dir)
                    {
                        var shoot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                        shoot.Tick += (_, _) => { Shots.Save(_window, Path.Combine(dir, $"habit-{n++:000}-{at}-{_window.State}-{_s.Habits.Showing.Count}.png")); if (n > 120) shoot.Stop(); };
                        shoot.Start();
                    }
                }
                else if (mode == "listen" && Environment.GetEnvironmentVariable("NOCH_VOICE_FILE") is { } meeting)
                {
                    var go = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    go.Tick += (_, _) => { go.Stop(); _s.Listen.DemoStart(meeting); };
                    go.Start();
                    if (Environment.GetEnvironmentVariable("NOCH_VOICE_SHOTS") is { } dir)
                    {
                        var n = 0;
                        var shoot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                        shoot.Tick += (_, _) => { Shots.Save(_window, Path.Combine(dir, $"listen-{n++:000}-{_window.State}-{_s.Voice.Now}.png")); if (n > 200) shoot.Stop(); };
                        shoot.Start();
                    }
                }
                else if (mode == "voice" && Environment.GetEnvironmentVariable("NOCH_VOICE_FILE") is { } wav)
                {
                    var talk = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    talk.Tick += (_, _) => { talk.Stop(); _s.Voice.DemoTalk(wav); };
                    talk.Start();
                    // Pictures of the bar as it goes, drawn from the window itself rather than the screen.
                    if (Environment.GetEnvironmentVariable("NOCH_VOICE_SHOTS") is { } dir)
                    {
                        var n = 0;
                        var shoot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                        shoot.Tick += (_, _) => { if (_s.Voice.Showing) Shots.Save(_window, Path.Combine(dir, $"voice-{n++:00}-{_s.Voice.Now}.png")); if (n > 60) shoot.Stop(); };
                        shoot.Start();
                    }
                }
                else
                {
                bool snap = mode == "snap", across = mode is "screens" or "shared";
                var demo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(snap ? 2 : 3.5) };
                demo.Tick += (_, _) =>
                {
                    var screens = Native.Screens();
                    var main = Screens.Pick(screens, null);
                    double w = main.Width, h = main.Height;
                    // Points on a screen, in its own units, turned into real pixels.
                    static (double, double, double) On(ScreenInfo s, double t, double x, double y) { var p = s.ToPx(x, y); return (t, p.X, p.Y); }
                    (double, double, double) At(double t, double x, double y) => On(main, t, x, y);
                    // Hard, fast pulls off the same spot, to shake out drawing that lags behind.
                    if (snap) { _window.DemoDrag(At(0, w / 4, 18), At(.16, w / 4, 420 + step++ % 3 * 60), At(.5, w / 4, 480), At(.9, w / 4, 20)); return; }
                    if (across)
                    {
                        // Over to the other screen's top, then home again.
                        if (screens.FirstOrDefault(s => !s.Primary) is not { } o) { demo.Stop(); return; }
                        // From the edge the two screens share, straight through it.
                        if (mode == "shared") { if (step++ == 0) _window.DemoDrag(At(0, w - 10, h / 2), At(.3, w - 2, h / 2 + 20), On(o, .8, 300, h / 2), On(o, 1.3, 300, 30)); return; }
                        if (step++ % 2 == 0) _window.DemoDrag(At(0, w / 2, 18), At(.4, w / 2, 260), At(.9, w - 40, 300), On(o, 1.4, o.Width * .3, 260), On(o, 1.8, o.Width * .3, 30));
                        else _window.DemoDrag(On(o, 0, o.Width * .3, 18), On(o, .4, o.Width * .3, 260), On(o, .9, 40, 300), At(1.4, w / 2, 260), At(1.8, w / 2, 30));
                        return;
                    }
                    switch (step++)
                    {
                        case 0: _window.DemoDrag(At(0, w / 2, 18), At(.5, w / 2, 260), At(1.1, w - 300, 500), At(1.4, w - 60, 520)); break;
                        case 1: _window.DemoDrag(At(0, w - 20, 520), At(.5, w - 260, 620), At(1.0, w / 2, h - 300), At(1.3, w / 2 + 30, h - 60)); break;
                        case 2: _window.DemoDrag(At(0, w / 2, h - 18), At(.4, w / 2, h - 220), At(1.0, 300, 300), At(1.3, 40, 30)); break;
                        case 3: _window.DemoDrag(At(0, 150, 18), At(.4, 200, 80)); break; // not far enough: springs back
                        case 4: demo.Stop(); break;
                    }
                };
                demo.Start();
                }
            }
#endif
            StartUpdates();
        }

        /// Turns what happens into sounds, messages and tallies.
        void Wire()
        {
            var ui = Application.Current.Dispatcher;
            _hub.Signalled += s => ui.BeginInvoke(() =>
            {
                if (s == Signal.Finished && _s.Timer.Quiet) return;
                _s.Sounds.Play(s switch { Signal.NeedsYou => Sounds.Tone.NeedsYou, Signal.Failed => Sounds.Tone.Failed, _ => Sounds.Tone.Finished });
            });
            _hub.TurnEnded += (_, t) => ui.BeginInvoke(() => _s.Stats.Turn(t, DateTime.Now));
            _hub.Answered += () => ui.BeginInvoke(() => _s.Stats.Answered(DateTime.Now));
            _hub.Collided += (path, a, b) => ui.BeginInvoke(() => _s.Notices.Post(new Notice("clash|" + path, NoticeKind.Warning, $"Two agents are editing {Path.GetFileName(path)}", a.Project == b.Project ? $"{a.Agent} and {b.Agent} in {a.Project}" : $"{a.Project} and {b.Project}")
            {
                ActionLabel = "Open", Action = () => Native.Focus(b.Pids), Life = TimeSpan.FromSeconds(12)
            }));
            _s.Timer.Finished += wasBreak =>
            {
                if (!wasBreak) _s.Stats.Focused((int)Math.Round(_s.Timer.LastLength.TotalMinutes), DateTime.Now);
                _s.Sounds.Play(Sounds.Tone.Timer);
                _s.Notices.Post(new Notice("timer", NoticeKind.Timer, wasBreak ? "Break over" : "Focus done", wasBreak ? "Ready for another?" : "Nice work.")
                {
                    ActionLabel = wasBreak ? $"Focus {_settings.FocusMinutes} min" : $"Break {_settings.BreakMinutes} min", Life = TimeSpan.FromSeconds(30),
                    Action = () => _s.Timer.Start(TimeSpan.FromMinutes(wasBreak ? _settings.FocusMinutes : _settings.BreakMinutes), !wasBreak, DateTime.UtcNow)
                });
            };
        }

        void WhatsNew()
        {
            var now = ((SettingsWindow.ISettingsActions)this).Version;
            if (_settings.LastVersion == now) return;
            var updated = _settings.LastVersion != null || _settings.Welcomed;
            _settings.LastVersion = now;
            _settings.Save();
            if (updated) _s.Notices.Post(new Notice("new", NoticeKind.Info, "Noch " + now, "Updated") { ActionLabel = Repo is null ? null : "What's new", Action = () => AppServices.Open(Repo + "/releases/latest"), Life = TimeSpan.FromSeconds(8) });
        }

        void OpenSettings()
        {
            if (_settingsWindow is null)
            {
                _settingsWindow = new SettingsWindow(_s, this);
                _settingsWindow.Closed += (_, _) => _settingsWindow = null;
                _settingsWindow.Show();
            }
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
        }

        // ---- settings window ----

        IReadOnlyList<(string, Connector)> SettingsWindow.ISettingsActions.Agents => [("Claude Code", _claude), ("Cursor", _cursor), ("Codex", _codex)];
        ClaudeConnector SettingsWindow.ISettingsActions.Claude => _claude;
        string? SettingsWindow.ISettingsActions.Try(Action a) { try { a(); return null; } catch (Exception e) { Log(e); return e.Message; } }
        void SettingsWindow.ISettingsActions.Refresh() { _window!.Shortcut(); _window.Sync(); }
        string SettingsWindow.ISettingsActions.Version => Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
        public string? Repo => Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "NochRepo")?.Value is { Length: > 0 } r ? r : null;

        async void SettingsWindow.ISettingsActions.CheckForUpdates(Action<string> tell)
        {
            if (_updates is null) { tell("This copy was not installed from GitHub, so it cannot update itself."); return; }
            try
            {
                if (_ready is null) await Check(quiet: false);
                tell(_ready is { } r ? $"{r.TargetFullRelease.Version} is ready. Right-click the tray icon and choose Restart to update." : "You have the newest version.");
            }
            catch { tell("Could not reach GitHub."); }
        }

        static void Listen(WaitHandle signal, Action run)
        {
            var ui = Application.Current.Dispatcher;
            ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => ui.BeginInvoke(run), null, Timeout.Infinite, false);
        }

        IReadOnlyList<SetupItem> SetupItems()
        {
            var list = new List<SetupItem>();
            if (_claude.AgentInstalled && !_claude.Connected) list.Add(new("Claude Code", "Show its work and answer it from here", "Connect", () => Toggle(_claude, "Claude Code")));
            if (_cursor.AgentInstalled && !_cursor.Connected) list.Add(new("Cursor", "Show what it is doing", "Connect", () => Toggle(_cursor, "Cursor")));
            if (_codex.AgentInstalled && !_codex.Connected) list.Add(new("Codex", "Show its work and answer it from here", "Connect", () => Toggle(_codex, "Codex")));
            return list;
        }

        void Toggle(Connector c, string name)
        {
            try
            {
                if (c.Connected) c.Disconnect(); else c.Connect();
                _window!.Sync();
            }
            catch (Exception e)
            {
                Log(e);
                MessageBox.Show(e.Message, "Noch could not update " + name, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        void Tray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Opening += (_, e) =>
            {
                menu.Items.Clear();
                Item("Open Noch", () => _window!.Welcome());
                menu.Items.Add(new Forms.ToolStripSeparator());
                Item("Focus timer", () => _window!.OpenPinned(Noch.Core.Panel.Focus));
                Item("Shelf", () => _window!.OpenPinned(Noch.Core.Panel.Shelf));
                Item("Listen in on a meeting   Ctrl Alt L", () => _s!.Listen.Toggle(), _s!.Listen.On, _settings.Voice);
                menu.Items.Add(new Forms.ToolStripSeparator());
                Item("Connect Claude Code", () => Toggle(_claude, "Claude Code"), _claude.Connected, _claude.AgentInstalled);
                Item("Connect Cursor", () => Toggle(_cursor, "Cursor"), _cursor.Connected, _cursor.AgentInstalled);
                if (_codex.AgentInstalled) Item("Connect Codex", () => Toggle(_codex, "Codex"), _codex.Connected);
                menu.Items.Add(new Forms.ToolStripSeparator());
                Item("Start with Windows", () => Settings.StartsWithWindows = !Settings.StartsWithWindows, Settings.StartsWithWindows);
                Item("Show the full bar over windows", () => { _settings.AlwaysFull = !_settings.AlwaysFull; _settings.Save(); _window!.Sync(); }, _settings.AlwaysFull);
                Item("Move back to the top of the main screen", () => _window!.BackToTop(), enabled: _window!.Moved);
                Item("Settings…", OpenSettings);
                menu.Items.Add(new Forms.ToolStripSeparator());
                if (_ready != null) Item("Restart to update", () => _updates!.ApplyUpdatesAndRestart(_ready));
                Item("Quit", Quit);
                e.Cancel = false;
            };
            void Item(string text, Action run, bool on = false, bool enabled = true) =>
                menu.Items.Add(new Forms.ToolStripMenuItem(text, null, (_, _) => Application.Current.Dispatcher.BeginInvoke(run)) { Checked = on, Enabled = enabled });

            using var icon = Application.GetResourceStream(new Uri("pack://application:,,,/noch.ico"))!.Stream;
            _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "Noch", Visible = true, ContextMenuStrip = menu };
            _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _window!.Welcome(); };
        }

        void Quit()
        {
            _tray!.Visible = false; _tray.Dispose();
            _server!.Dispose();
            Application.Current.Shutdown();
        }

        void StartUpdates()
        {
            if (Repo is not { } repo) return;
            try { _updates = new UpdateManager(new GithubSource(repo, null, false)); } catch { return; }
            if (!_updates.IsInstalled) { _updates = null; return; }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            timer.Tick += (_, _) => _ = Check();
            timer.Start();
            _ = Check();
        }

        async Task Check(bool quiet = true)
        {
            try
            {
                if (_ready != null || await _updates!.CheckForUpdatesAsync() is not { } found) return;
                await _updates.DownloadUpdatesAsync(found);
                _ready = found;
                _tray!.ShowBalloonTip(5000, "Noch " + found.TargetFullRelease.Version, "An update is ready. Right-click the tray icon to restart into it.", Forms.ToolTipIcon.None);
            }
            catch when (quiet) { /* offline is fine */ }
        }
    }
}
