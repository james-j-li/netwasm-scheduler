using System.Globalization;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 2, step 0: the fixes carried from part 1's report.</summary>
public class CarriedFixTests
{
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);

    [Fact]
    public void The_axis_limits_are_reactive_reads()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        s.AddEvent("One", s.AddResource("A").Id, TimeSpan.FromHours(10));
        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions());
        m.OnScroll(0, 0, 1400, 400);
        var runs = 0;
        var seen = new Computed<string>(() =>
        {
            runs++;
            return (m.HiddenDays?.Count ?? 0) + "/" + (m.VisibleHours?.From ?? -1) + "/" + (m.ValidRange is null ? "open" : "valid");
        });
        Assert.Equal("0/-1/open", seen.Value);
        m.SetHiddenDays([DayOfWeek.Saturday, DayOfWeek.Sunday]);
        Assert.Equal("2/-1/open", seen.Value);
        m.SetVisibleHours(new HourRange(7, 19));
        Assert.Equal("2/7/open", seen.Value);
        m.SetValidRange(new TimeWindow { Start = Monday.Date, End = Monday.Date.AddDays(60) });
        Assert.Equal("2/7/valid", seen.Value);
        Assert.True(runs >= 4);
        Assert.True(m.AxisRevision.Peek() >= 3);
    }

    [Fact]
    public void A_quiet_batch_raises_no_conflict_prompt()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var crew = s.AddResource("Crew");
        var foundations = s.AddEvent("Foundations", crew.Id, TimeSpan.FromHours(9));
        var frame = s.AddEvent("Frame", crew.Id, TimeSpan.FromHours(6));
        s.SetConstraint(frame.Id, ConstraintType.MustStartOn, Monday.AddDays(1));
        s.AddDependency(foundations.Id, frame.Id);
        s.ScheduleAll();
        var asked = new List<ConflictArgs>();
        var m = new TimelineModel(s, new TimelineOptions { OnConflict = asked.Add });
        m.OnScroll(0, 0, 1400, 400);
        using (m.History.Batch("Host's own fix", quiet: true))
        {
            Assert.True(m.History.IsQuiet);
            m.Move(0, Monday.AddDays(1), 0);
        }

        Assert.Empty(asked);
        Assert.False(m.History.IsQuiet);
        Assert.Equal(1, m.History.UndoCount);

        // Undone, the same edit in a batch that is not quiet is asked about as before.
        m.Undo();
        m.History.Batch("Again", () => m.Move(0, Monday.AddDays(1), 0));
        Assert.Single(asked);
    }

    [Fact]
    public void A_range_drawn_over_time_off_says_where_a_new_event_would_start()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        s.AddEvent("One", s.AddResource("A").Id, TimeSpan.FromHours(10));
        s.ScheduleAll();
        var reported = new List<SelectArgs>();
        var m = new TimelineModel(s, new TimelineOptions { SelectMode = SelectMode.Report, OnSelect = reported.Add });
        m.OnScroll(0, 0, 1400, 400);
        string X(DateTime t) => m.X(t).ToString(CultureInfo.InvariantCulture);

        // Monday 18:00 to 23:00: all time off, so a new event would start on Tuesday at 08:00.
        m.Command($"h:sel:{X(Monday.Date.AddHours(18))}:{X(Monday.Date.AddHours(23))}:10:0:0:50:20:0");
        Assert.Single(reported);
        Assert.Equal(Monday.Date.AddHours(18), reported[0].Start);
        Assert.Equal(Monday.Date.AddDays(1).AddHours(8), reported[0].WorkingStart);

        // In working time: the start itself.
        m.Command($"h:sel:{X(Monday.Date.AddHours(9))}:{X(Monday.Date.AddHours(12))}:10:0:0:50:20:0");
        Assert.Equal(reported[1].Start, reported[1].WorkingStart);
    }
}
