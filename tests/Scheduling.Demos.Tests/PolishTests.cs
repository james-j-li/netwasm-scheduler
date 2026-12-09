using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 1, step 5: a conflict check inside History.Batch, range names in the header, the wide compact grid.</summary>
public class PolishTests
{
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);

    // Foundations → Frame (must start Tuesday 08:00); Hoist test on the crane, free.
    private static (Schedule S, TimelineModel M, List<ConflictArgs> Asked) Site()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var crew = s.AddResource("Crew");
        var crane = s.AddResource("Crane");
        var foundations = s.AddEvent("Foundations", crew.Id, TimeSpan.FromHours(9));
        var frame = s.AddEvent("Frame", crew.Id, TimeSpan.FromHours(6));
        s.SetConstraint(frame.Id, ConstraintType.MustStartOn, Monday.AddDays(1));
        s.AddEvent("Hoist test", crane.Id, TimeSpan.FromHours(7));
        s.AddDependency(foundations.Id, frame.Id);
        s.ScheduleAll();
        var asked = new List<ConflictArgs>();
        var m = new TimelineModel(s, new TimelineOptions { OnConflict = asked.Add });
        m.OnScroll(0, 0, 1400, 400);
        return (s, m, asked);
    }

    [Fact]
    public void A_conflict_inside_a_batch_is_raised_once_at_its_end()
    {
        var (s, m, asked) = Site();
        m.History.Batch("Two moves", () =>
        {
            // Foundations later: Frame can no longer start on Tuesday. Then the crane's test moves too.
            m.Move(0, Monday.AddDays(1), 0);
            Assert.Empty(asked);
            m.Move(2, Monday.AddDays(2), 1);
            Assert.Empty(asked);
        });
        Assert.Single(asked);
        Assert.Equal(ConflictKind.Constraint, asked[0].Kind);
        Assert.Equal(1, asked[0].EventId);
        // Its fixes belong to the batch's one undo step.
        Assert.Equal(1, m.History.UndoCount);
        asked[0].Fixes[0].Apply();
        Assert.False(s.Events[1].ConstraintViolated);

        // Outside a batch: at once, as before.
        var (_, m2, asked2) = Site();
        m2.Move(0, Monday.AddDays(1), 0);
        Assert.Single(asked2);
    }

    [Fact]
    public void Range_names_go_into_the_header_without_groups_and_under_it_with_them()
    {
        var (_, m, _) = Site();
        m.AddRange(new TimeRange("r", "Shutdown", Monday.AddHours(2), Monday.AddHours(10)));
        Assert.Contains(m.RangeLabels(), b => b.Classes.Contains("in-head", StringComparison.Ordinal));
        m.SetGroupBy(r => r.Name);
        Assert.DoesNotContain(m.RangeLabels(), b => b.Classes.Contains("in-head", StringComparison.Ordinal));
    }

    [Fact]
    public void The_compact_grid_hears_how_far_its_columns_scroll()
    {
        var (_, m, _) = Site();
        Assert.Equal(0, m.GridScroll.Peek());
        m.Command("gridx:120");
        Assert.Equal(120, m.GridScroll.Peek());
    }
}
