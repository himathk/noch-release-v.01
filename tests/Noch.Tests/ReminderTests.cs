using Noch.Core;
using Xunit;

namespace Noch.Tests;

public class ReminderTests
{
    static readonly DateTime T0 = new(2026, 11, 30, 9, 0, 0);
    readonly Dictionary<Habit, HabitSetting> _on = new() { [Habit.Water] = new() { On = true, Minutes = 45 }, [Habit.Walk] = new() { On = true, Minutes = 60 } };
    HabitSetting? Get(Habit h) => _on.GetValueOrDefault(h);

    /// Runs the clock a second at a time.
    Habit? Run(Reminders r, ref DateTime t, TimeSpan span, TimeSpan? idle = null, bool held = false)
    {
        Habit? last = null;
        for (var end = t + span; t < end; t = t.AddSeconds(1)) last = r.Tick(t, idle ?? TimeSpan.Zero, held, Get);
        return last;
    }

    [Fact]
    public void Water_comes_after_45_minutes_at_the_pc()
    {
        var r = new Reminders(); var t = T0;
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(44)));
        Assert.Equal(Habit.Water, Run(r, ref t, TimeSpan.FromMinutes(2)));
    }

    [Fact]
    public void Switched_off_reminders_never_come()
    {
        var r = new Reminders(); var t = T0;
        Assert.DoesNotContain(Habit.Stretch, Enumerable.Range(0, 1).Select(_ => Run(r, ref t, TimeSpan.FromHours(3))));
        Assert.Equal(TimeSpan.Zero, r.Since(Habit.Eyes));
    }

    [Fact]
    public void Time_away_does_not_count_and_a_long_break_counts_as_a_walk()
    {
        var r = new Reminders(); var t = T0;
        Run(r, ref t, TimeSpan.FromMinutes(40));
        // Away from the keyboard: nothing counts and nothing shows.
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(30), idle: TimeSpan.FromMinutes(12)));
        Assert.InRange(r.Since(Habit.Water).TotalMinutes, 39.9, 40.1);
        Assert.Equal(TimeSpan.Zero, r.Since(Habit.Walk));
    }

    [Fact]
    public void Held_reminders_wait_and_then_come()
    {
        var r = new Reminders(); var t = T0;
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(50), held: true));
        Assert.Equal(Habit.Water, r.Tick(t, TimeSpan.Zero, false, Get));
    }

    [Fact]
    public void Later_waits_ten_minutes_and_done_starts_the_clock_again()
    {
        _on.Remove(Habit.Walk);
        var r = new Reminders(); var t = T0;
        Run(r, ref t, TimeSpan.FromMinutes(46));
        r.Later(Habit.Water, t);
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(9)));
        Assert.Equal(Habit.Water, Run(r, ref t, TimeSpan.FromMinutes(2)));
        r.Done(Habit.Water);
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Two_due_together_come_most_overdue_first()
    {
        var r = new Reminders(); var t = T0;
        var first = Run(r, ref t, TimeSpan.FromMinutes(70), held: true);
        Assert.Null(first);
        // Water is 70/45 overdue, walking 70/60.
        Assert.Equal(Habit.Water, r.Tick(t, TimeSpan.Zero, false, Get));
        r.Done(Habit.Water);
        Assert.Equal(Habit.Walk, r.Tick(t.AddSeconds(1), TimeSpan.Zero, false, Get));
    }

    [Fact]
    public void One_on_screen_is_not_due_again_but_others_still_come()
    {
        var r = new Reminders(); var t = T0;
        Assert.Equal(Habit.Water, Run(r, ref t, TimeSpan.FromMinutes(46)));
        r.Shown(Habit.Water);
        // Left unanswered: water does not come again, but walking joins it when due.
        Assert.Equal(Habit.Walk, Run(r, ref t, TimeSpan.FromMinutes(15)));
        r.Shown(Habit.Walk);
        Assert.Null(Run(r, ref t, TimeSpan.FromMinutes(60)));
        r.Later(Habit.Water, t);
        Assert.Equal(Habit.Water, Run(r, ref t, TimeSpan.FromMinutes(11)));
    }
}
