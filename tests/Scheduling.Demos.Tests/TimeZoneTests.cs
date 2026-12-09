using Scheduling.Timeline;
using Scheduling.TimeZones;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 3: zone rules on daylight saving days, calendars in a zone, and the header of a schedule kept in UTC.</summary>
public class TimeZoneTests
{
    private static TimeZoneRules Zone(string id) => TimeZones.TimeZones.Find(id) ?? throw new InvalidOperationException("No zone " + id);

    [Theory]
    [InlineData("Europe/Stockholm", 2027, 3, 28, 23)]
    [InlineData("Europe/Stockholm", 2027, 10, 31, 25)]
    [InlineData("America/New_York", 2027, 3, 14, 23)]
    [InlineData("America/New_York", 2027, 11, 7, 25)]
    [InlineData("Australia/Sydney", 2027, 4, 4, 25)]
    [InlineData("Australia/Sydney", 2027, 10, 3, 23)]
    [InlineData("Europe/Stockholm", 2027, 6, 1, 24)]
    public void Daylight_saving_days_have_their_true_length(string id, int y, int m, int d, int hours)
    {
        Assert.True(TimeZones.TimeZones.RuntimeHasZoneData);
        Assert.Equal(TimeSpan.FromHours(hours), Zone(id).DayLength(new DateTime(y, m, d)));
    }

    [Fact]
    public void A_skipped_time_lands_after_the_change_and_a_repeated_one_on_its_first_instant()
    {
        var z = Zone("Europe/Stockholm");
        var skipped = new DateTime(2027, 3, 28, 2, 30, 0);
        Assert.True(z.IsSkipped(skipped));
        Assert.Equal(new DateTime(2027, 3, 28, 1, 30, 0), z.ToUtc(skipped));
        Assert.Equal(new DateTime(2027, 3, 28, 3, 30, 0), z.ToLocal(z.ToUtc(skipped)));
        // 02:30 on 31 October is shown twice: the first is 00:30 UTC (summer time).
        Assert.Equal(new DateTime(2027, 10, 31, 0, 30, 0), z.ToUtc(new DateTime(2027, 10, 31, 2, 30, 0)));
        var ny = Zone("America/New_York");
        Assert.Equal(new DateTime(2027, 3, 14, 7, 30, 0), ny.ToUtc(new DateTime(2027, 3, 14, 2, 30, 0)));
        Assert.Equal(TimeSpan.FromHours(10), Zone("Australia/Sydney").OffsetAt(new DateTime(2027, 6, 1)));
    }

    [Fact]
    public void A_calendar_in_a_zone_works_its_wall_clock_hours_across_the_change()
    {
        var z = Zone("Europe/Stockholm");
        var cal = WorkCalendar.Standard();
        cal.TimeZone = z;
        // Friday 26 March 2027 08:00 in Stockholm is 07:00 UTC (winter); Monday 29 March 08:00 is 06:00 UTC (summer).
        Assert.Equal(new DateTime(2027, 3, 26, 7, 0, 0), cal.NextWorkingInstant(new DateTime(2027, 3, 26, 5, 0, 0)));
        Assert.Equal(new DateTime(2027, 3, 29, 6, 0, 0), cal.NextWorkingInstant(new DateTime(2027, 3, 26, 16, 0, 0)));
        // Ten hours of work from Friday 08:00: nine on Friday, one on Monday (ends 09:00 local, 07:00 UTC).
        Assert.Equal(new DateTime(2027, 3, 29, 7, 0, 0), cal.AddWork(new DateTime(2027, 3, 26, 7, 0, 0), TimeSpan.FromHours(10)));
        Assert.Equal(TimeSpan.FromHours(10), cal.WorkBetween(new DateTime(2027, 3, 26, 7, 0, 0), new DateTime(2027, 3, 29, 7, 0, 0)));
        Assert.Equal(new DateTime(2027, 3, 26, 7, 0, 0), cal.SubtractWork(new DateTime(2027, 3, 29, 7, 0, 0), TimeSpan.FromHours(10)));

        // New York and Sydney: the same hours by their own clocks.
        var ny = WorkCalendar.Standard();
        ny.TimeZone = Zone("America/New_York");
        Assert.Equal(new DateTime(2027, 3, 12, 13, 0, 0), ny.NextWorkingInstant(new DateTime(2027, 3, 12, 10, 0, 0)));
        Assert.Equal(new DateTime(2027, 3, 15, 12, 0, 0), ny.NextWorkingInstant(new DateTime(2027, 3, 13, 0, 0, 0)));
        var syd = WorkCalendar.Standard();
        syd.TimeZone = Zone("Australia/Sydney");
        // Friday 2 April 2027 08:00 in Sydney is 21:00 UTC the day before (AEDT, +11); Monday 5 April 08:00 is 22:00 UTC (AEST, +10).
        Assert.Equal(new DateTime(2027, 4, 1, 21, 0, 0), syd.NextWorkingInstant(new DateTime(2027, 4, 1, 12, 0, 0)));
        Assert.Equal(new DateTime(2027, 4, 4, 22, 0, 0), syd.NextWorkingInstant(new DateTime(2027, 4, 2, 7, 0, 0)));
    }

    [Fact]
    public void No_event_starts_in_the_missing_hour()
    {
        var z = Zone("Europe/Stockholm");
        var always = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromDays(1), (DayOfWeek[])Enum.GetValues(typeof(DayOfWeek))) { TimeZone = z };
        var s = new Schedule(always, new DateTime(2027, 3, 27)) { TimeKind = TimeKind.Utc, DisplayTimeZone = z };
        var r = s.AddResource("Night shift");
        var e = s.AddEvent("Check", r.Id, TimeSpan.FromHours(1), s.FromDisplay(new DateTime(2027, 3, 28, 2, 15, 0)));
        s.ScheduleAll();
        Assert.False(z.IsSkipped(s.ToDisplay(e.Start)));
        Assert.Equal(new DateTime(2027, 3, 28, 3, 15, 0), s.ToDisplay(e.Start));
        Assert.Equal(TimeSpan.FromHours(1), e.End - e.Start);
    }

    private static (Schedule S, TimelineModel M) Utc(string zone, DateTime start)
    {
        var z = Zone(zone);
        var cal = WorkCalendar.Standard();
        cal.TimeZone = z;
        var s = new Schedule(cal, z.ToUtc(start)) { TimeKind = TimeKind.Utc, DisplayTimeZone = z };
        var r = s.AddResource("Crew");
        s.AddEvent("Job", r.Id, TimeSpan.FromHours(4));
        s.ScheduleAll();
        var m = new TimelineModel(s);
        m.SetScale(4);
        m.OnScroll(0, 0, 4000, 400);
        return (s, m);
    }

    [Theory]
    [InlineData("Europe/Stockholm", 2027, 3, 26, 28, 23)]
    [InlineData("America/New_York", 2027, 11, 5, 7, 25)]
    [InlineData("Australia/Sydney", 2027, 10, 1, 3, 23)]
    public void The_header_draws_a_daylight_saving_day_at_its_length_and_marks_it(string zone, int y, int m0, int d0, int dstDay, int hours)
    {
        var (_, m) = Utc(zone, new DateTime(y, m0, d0));
        var days = m.VisibleTicks().Where(t => !t.Major && t.Width > 40).ToList();
        var dst = Assert.Single(days, t => t.Mark is not null);
        Assert.Equal(hours + " h", dst.Mark);
        Assert.Equal(hours * m.PxPerHour, dst.Width, 3);
        Assert.Contains(TimeText.Int(dstDay), dst.Label);
        Assert.All(days.Where(t => t.Mark is null), t => Assert.Equal(24 * m.PxPerHour, t.Width, 3));
    }

    [Fact]
    public void Another_display_zone_keeps_the_time_in_the_middle_and_relabels_the_header()
    {
        var (s, m) = Utc("Europe/Stockholm", new DateTime(2027, 3, 26));
        m.SetScale(40);
        m.OnScroll(400, 0, 1200, 400);
        var centre = m.TimeAt(400 + (1200 - m.GridWidth.Peek()) / 2);
        var first = m.VisibleTicks().First(t => !t.Major);
        m.SetDisplayTimeZone(Zone("America/New_York"));
        Assert.Equal(centre, m.TimeAt(400 + (1200 - m.GridWidth.Peek()) / 2));
        var same = m.VisibleTicks().First(t => !t.Major && Math.Abs(t.X - first.X) < 0.5);
        Assert.NotEqual(first.Label, same.Label);
        Assert.Equal("America/New_York", s.DisplayTimeZone!.Id);

        // A second zone's row: the same places, Stockholm's hours.
        m.SetSecondaryTimeZone(Zone("Europe/Stockholm"));
        Assert.Equal(74, m.HeadHeight);
        var row = m.SecondaryTicks();
        Assert.NotEmpty(row);
        var tick = row[0];
        var shown = Zone("Europe/Stockholm").ToLocal(m.Origin.AddHours(tick.X / m.PxPerHour));
        Assert.StartsWith(TimeText.Two(shown.Hour), tick.Label);
        Assert.Equal("New York · Stockholm", m.ZoneNames);
        m.SetSecondaryTimeZone(null);
        Assert.Equal(52, m.HeadHeight);
    }

    [Fact]
    public void A_local_schedule_is_untouched()
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 3, 26));
        Assert.Equal(TimeKind.Local, s.TimeKind);
        var t = new DateTime(2027, 3, 28, 2, 30, 0);
        s.DisplayTimeZone = Zone("Europe/Stockholm");
        Assert.Equal(t, s.ToDisplay(t));
        Assert.Equal(t, s.FromDisplay(t));
        var m = new TimelineModel(s);
        Assert.Null(m.DisplayZone);
    }
}
