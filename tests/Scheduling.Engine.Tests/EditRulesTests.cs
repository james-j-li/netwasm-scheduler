using Scheduling;

namespace Scheduling.Tests;

/// <summary>0.7.0: per-event edit flags and areas in the engine: kept, undone, and respected by levelling.</summary>
public class EditRulesTests
{
    private static readonly DateTime Monday = new(2027, 1, 4, 8, 0, 0);

    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    [Fact]
    public void Flags_and_areas_are_one_undo_each_and_change_no_dates()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        s.AddResource("A");
        var e = s.AddEvent("e", 0, H(4));
        s.ScheduleAll();
        var history = new EditHistory(s);
        var revision = s.Revision;
        history.SetEditFlags(e.Id, new EventEditFlags { Editable = false, AllowOverlap = false });
        Assert.True(s.Revision > revision);
        Assert.Equal((false, (bool?)null, false), (e.Editable, e.StartEditable, e.AllowOverlap));
        var area = new EventArea { From = Monday, To = Monday.AddDays(2), ResourceIds = [0] };
        history.SetConstrainTo(e.Id, area);
        Assert.Same(area, e.ConstrainTo);
        Assert.Equal(Monday, e.Start);
        history.Undo();
        Assert.Null(e.ConstrainTo);
        history.Undo();
        Assert.Null(e.Editable);
        Assert.Null(e.AllowOverlap);
        history.Redo();
        Assert.False(e.Editable);
    }

    [Fact]
    public void An_area_allows_its_window_its_resources_and_its_calendars_working_time()
    {
        var area = new EventArea { From = Monday, To = Monday.AddDays(1), ResourceIds = [1, 2], Calendar = WorkCalendar.Standard() };
        Assert.True(area.Allows(Monday, Monday.AddHours(4), 1));
        Assert.False(area.Allows(Monday.AddHours(-1), Monday.AddHours(4), 1));      // before the window
        Assert.False(area.Allows(Monday.AddHours(20), Monday.AddHours(26), 1));     // after it, and at night
        Assert.False(area.Allows(Monday, Monday.AddHours(4), 0));                   // another resource
        Assert.False(new EventArea { Calendar = WorkCalendar.Standard() }.Allows(Monday.AddHours(-2), Monday.AddHours(2), 0));
        Assert.True(new EventArea().Allows(DateTime.MinValue, DateTime.MaxValue, 99));
    }

    [Fact]
    public void Levelling_works_round_locked_events_and_a_locking_default()
    {
        Schedule Build(out ScheduledEvent locked, out ScheduledEvent free)
        {
            var s = new Schedule(WorkCalendar.Standard(), Monday);
            s.AddResource("A");
            free = s.AddEvent("free", 0, H(4));
            locked = s.AddEvent("locked", 0, H(4));
            s.SetPriority(free.Id, 900); // without the lock, the free one would keep its place
            s.ScheduleAll();
            return s;
        }

        var s1 = Build(out var l1, out var f1);
        s1.SetEditFlags(l1.Id, new EventEditFlags { Editable = false });
        s1.Level(new LevelOptions());
        Assert.Equal(Monday, l1.Start);
        Assert.Equal(Monday.AddHours(4), f1.Start);

        // StartEditable false holds it too, with or without options.
        var s2 = Build(out var l2, out var f2);
        s2.SetEditFlags(l2.Id, new EventEditFlags { StartEditable = false });
        s2.Level();
        Assert.Equal(Monday, l2.Start);

        // A default that locks: only the event set editable moves.
        var s3 = Build(out var l3, out var f3);
        s3.SetEditFlags(l3.Id, new EventEditFlags { Editable = true });
        s3.EditableByDefault = false;
        s3.Level();
        Assert.Equal(Monday, f3.Start);
        Assert.Equal(Monday.AddHours(4), l3.Start);
    }
}
