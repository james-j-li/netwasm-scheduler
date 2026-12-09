using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0: ValidRange, HiddenDays and VisibleHours: the folded axis, the seam marks, the limits on the view.</summary>
public class RangeLimitTests
{
    // Monday 15 March 2027, 08:00.
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);

    private static (Schedule S, TimelineModel M) Week(TimelineOptions? options = null)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var everyDay = new WorkCalendar(TimeSpan.FromHours(8), TimeSpan.FromHours(17),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday);
        s.AddResource("A");
        s.AddResource("Vans", everyDay);
        s.AddEvent("Mon", 0, TimeSpan.FromHours(4));
        s.AddEvent("Sat", 1, TimeSpan.FromHours(4), Monday.AddDays(5));
        s.AddEvent("Next week", 0, TimeSpan.FromHours(4), Monday.AddDays(14));
        s.ScheduleAll();
        var m = new TimelineModel(s, options);
        m.OnScroll(0, 0, 1400, 400);
        return (s, m);
    }

    private static Bar? BarOf(TimelineModel m, int id)
    {
        foreach (var row in m.VisibleRows())
        {
            foreach (var bar in m.BarsIn(row))
            {
                if (bar.Id == id)
                {
                    return bar;
                }
            }
        }

        return null;
    }

    [Fact]
    public void Nothing_set_keeps_the_plain_axis()
    {
        var (_, m) = Week();
        Assert.Equal(6 * 24, m.X(Monday.Date.AddDays(1)), 6);
        Assert.Equal(Monday.Date.AddHours(30), m.TimeAt(30 * 6));
        Assert.Null(m.FoldAttr);
        Assert.Null(m.ValidAttr);
        Assert.Equal("display:none", m.OutOfRangeStyle);
    }

    [Fact]
    public void Hidden_days_have_no_width_and_round_trip_everywhere_else()
    {
        var (s, m) = Week(new TimelineOptions { HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday] });
        var day = 24 * 6.0;
        // Saturday and Sunday: the x of Monday next week is five days on, and the whole weekend sits on it.
        Assert.Equal(5 * day, m.X(Monday.Date.AddDays(7)), 6);
        Assert.Equal(5 * day, m.X(Monday.Date.AddDays(5).AddHours(13)), 6);
        Assert.Equal(m.X(Monday.Date.AddDays(7)) - m.X(Monday.Date.AddDays(4)), day, 6);
        // Every visible time comes back from its x, over months.
        for (var t = Monday.Date; t < Monday.Date.AddDays(90); t = t.AddHours(5))
        {
            if (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            Assert.Equal(t, m.TimeAt(m.X(t)));
        }

        // The event on Saturday is a seam mark; the others are bars.
        Assert.Contains("seam", BarOf(m, 1)!.Classes, StringComparison.Ordinal);
        Assert.DoesNotContain("seam", BarOf(m, 0)!.Classes, StringComparison.Ordinal);
        Assert.Equal("1,65,0,24", m.FoldAttr);
        Assert.Equal(2, m.HiddenDays!.Count);
        // The width of the body: the weekends are gone from it.
        Assert.True(m.Width < (m.Horizon.Peek() - m.Origin).TotalHours * 6);
        _ = s;
    }

    [Fact]
    public void Visible_hours_fold_at_Days_and_closer_and_not_further_out()
    {
        var (_, m) = Week(new TimelineOptions { VisibleHours = new HourRange(8, 18) });
        // Days (6 px an hour): a day keeps its 144 px, its ten hours stretched over them; 08:00 is its start, 18:00 to the next
        // 08:00 one point.
        Assert.Equal(144, m.X(Monday.Date.AddDays(1).AddHours(8)), 6);
        Assert.Equal(m.X(Monday.Date.AddHours(18)), m.X(Monday.Date.AddDays(1).AddHours(7)), 6);
        Assert.Equal(Monday.Date.AddHours(13), m.TimeAt(72));
        Assert.Equal(m.Width, (m.Horizon.Peek() - m.Origin).TotalHours * 6, 6);
        // Weeks: every hour shows again.
        m.ZoomToPreset("Weeks");
        Assert.Equal(24 * 1.25, m.X(Monday.Date.AddDays(1)), 6);
        Assert.Throws<ArgumentOutOfRangeException>(() => new HourRange(18, 8));
    }

    [Fact]
    public void A_drop_across_the_fold_lands_on_the_other_side()
    {
        var (s, m) = Week(new TimelineOptions { HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday] });
        var fri = s.AddEvent("Fri", 0, TimeSpan.FromHours(2), Monday.AddDays(4).AddHours(1));
        s.ScheduleAll();
        // One day to the right of Friday 09:00 is Monday 09:00, not Saturday.
        m.Drop(fri.Id + ",move," + (24 * 6).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0");
        Assert.Equal(DayOfWeek.Monday, s.Events[fri.Id].Start.DayOfWeek);
        Assert.Equal(9, s.Events[fri.Id].Start.Hour);
    }

    [Fact]
    public void The_valid_range_stops_GoTo_Today_and_the_zoom_and_shows_its_ends()
    {
        var from = Monday.Date.AddDays(7);
        var to = Monday.Date.AddDays(12);
        var (_, m) = Week(new TimelineOptions { ValidRange = new TimeWindow { Start = from, End = to }, Now = () => Monday });
        Assert.Equal("--tl-x0:" + (int)m.X(from) + "px;--tl-x1:" + (int)m.X(to) + "px", m.OutOfRangeStyle);
        Assert.NotNull(m.ValidAttr);
        m.GoToToday();
        Assert.Contains("outside the valid range", m.LastAction.Peek(), StringComparison.Ordinal);
        // Zooming out stops where the five days fill the 1,180 px of body (1400 less the grid).
        m.SetScale(0.1);
        var body = 1400 - m.GridWidth.Peek();
        Assert.Equal(body / (5 * 24.0), m.Scale.Peek(), 3);
        // The setter keeps the middle of the screen (the open end lets the zoom go further).
        m.SetValidRange(new TimeWindow { Start = from });
        Assert.Null(m.ValidRange!.End);
        m.SetScale(0.1);
        Assert.Equal(0.1, m.Scale.Peek(), 6);
        m.SetValidRange(null);
        Assert.Null(m.ValidAttr);
    }

    [Fact]
    public void Setters_keep_the_time_in_the_middle_of_the_screen()
    {
        var (_, m) = Week();
        var body = 1400 - m.GridWidth.Peek();
        m.OnScroll(1500, 0, 1400, 400);
        var centre = m.TimeAt(1500 + body / 2);
        m.SetHiddenDays(new[] { DayOfWeek.Saturday, DayOfWeek.Sunday });
        Assert.Equal(centre, m.TimeAt(TimelineJs.LastScrollLeft + body / 2), TimeSpan.FromMinutes(1));
        m.SetVisibleHours(new HourRange(6, 20));
        Assert.Equal(6, m.VisibleHours!.Value.From);
        Assert.Equal(centre, m.TimeAt(TimelineJs.LastScrollLeft + body / 2), TimeSpan.FromMinutes(1));
        Assert.Throws<ArgumentException>(() => m.SetHiddenDays([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday]));
    }
}
