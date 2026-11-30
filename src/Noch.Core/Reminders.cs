namespace Noch.Core;

public enum Habit { Water, Walk, Stretch, Eyes }

/// Whether one reminder is switched on, and how often it comes.
public sealed class HabitSetting
{
    public bool On { get; set; }
    public int Minutes { get; set; }
}

/// Keeps the clocks for drinking, walking, stretching and resting the eyes, and says which one is due.
/// Time only counts while the PC is in use; a long enough break counts as having moved.
public sealed class Reminders
{
    public static readonly IReadOnlyList<(Habit Habit, string Title, string Detail, int Minutes)> All =
    [
        (Habit.Water, "Drink some water", "It keeps your head clear", 45),
        (Habit.Walk, "Get up and walk", "A few minutes on your feet", 60),
        (Habit.Stretch, "Stretch", "Shoulders, back and wrists", 90),
        (Habit.Eyes, "Rest your eyes", "Look far away for 20 seconds", 20),
    ];

    public static readonly int[] Choices = [20, 30, 45, 60, 90, 120];
    /// With no input for this long, nobody is there to remind.
    public static readonly TimeSpan Away = TimeSpan.FromMinutes(5);
    /// A break this long counts as having got up and rested the eyes.
    public static readonly TimeSpan Break = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Snooze = TimeSpan.FromMinutes(10);

    readonly Dictionary<Habit, double> _used = [];
    readonly Dictionary<Habit, DateTime> _until = [];
    DateTime? _last;

    /// How long it has been, in time spent at the PC.
    public TimeSpan Since(Habit h) => TimeSpan.FromSeconds(_used.GetValueOrDefault(h));

    /// Moves the clocks on and returns the reminder to show now, if any. `held` means something more
    /// important is going on, so nothing is shown but the clocks keep counting.
    public Habit? Tick(DateTime now, TimeSpan idle, bool held, Func<Habit, HabitSetting?> setting)
    {
        var dt = _last is { } l ? Math.Clamp((now - l).TotalSeconds, 0, 5) : 0;
        _last = now;
        if (idle >= Break) foreach (var h in new[] { Habit.Walk, Habit.Stretch, Habit.Eyes }) _used[h] = 0;
        if (idle < Away)
            foreach (var (h, _, _, _) in All)
                if (setting(h) is { On: true }) _used[h] = _used.GetValueOrDefault(h) + dt;
        if (held || idle >= Away) return null;
        // The most overdue first, so two that fall due together come one after the other.
        return All.Select(a => (a.Habit, s: setting(a.Habit)))
            .Where(x => x.s is { On: true, Minutes: > 0 } && Since(x.Habit).TotalMinutes >= x.s.Minutes && now >= _until.GetValueOrDefault(x.Habit))
            .OrderByDescending(x => Since(x.Habit).TotalMinutes / x.s!.Minutes)
            .Select(x => (Habit?)x.Habit).FirstOrDefault();
    }

    public void Done(Habit h) { _used[h] = 0; _until.Remove(h); }

    /// On screen until answered, so it is not due again in the meantime.
    public void Shown(Habit h) => _until[h] = DateTime.MaxValue;

    public void Later(Habit h, DateTime now) => _until[h] = now + Snooze;
}
