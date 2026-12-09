using Scheduling;

namespace Scheduling.Tests;

public class WorkCalendarTests
{
    private static readonly WorkCalendar Cal = WorkCalendar.Standard(); // 08-17, Mon-Fri

    // 2027-01-04 is a Monday.
    private static DateTime D(int day, int hour, int minute = 0) => new(2027, 1, day, hour, minute, 0);

    [Fact]
    public void Work_that_fits_in_the_day_ends_the_same_day()
    {
        Assert.Equal(D(4, 12), Cal.AddWork(D(4, 9), TimeSpan.FromHours(3)));
    }

    [Fact]
    public void Work_ending_exactly_at_close_ends_that_evening_not_next_morning()
    {
        Assert.Equal(D(4, 17), Cal.AddWork(D(4, 8), TimeSpan.FromHours(9)));
    }

    [Fact]
    public void Work_carries_over_the_weekend()
    {
        // Friday 15:00 + 10h: 2h on Friday, 8h on Monday -> Monday 16:00.
        Assert.Equal(D(11, 16), Cal.AddWork(D(8, 15), TimeSpan.FromHours(10)));
    }

    [Fact]
    public void Work_started_outside_hours_starts_at_the_next_opening()
    {
        Assert.Equal(D(4, 10), Cal.AddWork(D(4, 6), TimeSpan.FromHours(2)));
        Assert.Equal(D(5, 10), Cal.AddWork(D(4, 17), TimeSpan.FromHours(2)));
        Assert.Equal(D(11, 10), Cal.AddWork(D(9, 12), TimeSpan.FromHours(2))); // Saturday
    }

    [Fact]
    public void Holidays_are_skipped()
    {
        var cal = WorkCalendar.Standard();
        cal.AddHoliday(D(5, 0));
        Assert.Equal(D(6, 10), cal.AddWork(D(4, 16), TimeSpan.FromHours(3)));
    }

    [Fact]
    public void SubtractWork_is_the_inverse_of_AddWork()
    {
        var starts = new[] { D(4, 8), D(4, 13, 30), D(8, 16), D(11, 9) };
        var works = new[] { 0.5, 3, 9, 10, 31, 47.25 };
        foreach (var s in starts)
        {
            foreach (var h in works)
            {
                var work = TimeSpan.FromHours(h);
                var end = Cal.AddWork(s, work);
                Assert.Equal(s, Cal.SubtractWork(end, work));
                Assert.Equal(work, Cal.WorkBetween(s, end));
            }
        }
    }

    [Fact]
    public void WorkBetween_counts_only_working_hours()
    {
        Assert.Equal(TimeSpan.FromHours(45), Cal.WorkBetween(D(4, 0), D(11, 0))); // one full week
        Assert.Equal(TimeSpan.FromHours(-3), Cal.WorkBetween(D(4, 12), D(4, 9)));
    }

    [Fact]
    public void A_calendar_needs_a_working_day_and_a_working_window()
    {
        Assert.Throws<ArgumentException>(() => new WorkCalendar(TimeSpan.FromHours(8), TimeSpan.FromHours(17)));
        Assert.Throws<ArgumentException>(() => new WorkCalendar(TimeSpan.FromHours(17), TimeSpan.FromHours(8), DayOfWeek.Monday));
    }

    // ---- 0.6 part 2: several stretches a day, exceptions by date range ----------------------------------

    private static readonly DayOfWeek[] Weekdays = { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };

    private static WorkCalendar Lunch() => new(new[] { new WorkInterval(TimeSpan.FromHours(8), TimeSpan.FromHours(12)), new WorkInterval(TimeSpan.FromHours(13), TimeSpan.FromHours(17)) }, Weekdays);

    [Fact]
    public void Lunch_is_not_working_time()
    {
        var cal = Lunch();
        Assert.Equal(TimeSpan.FromHours(8), cal.WorkPerDay);
        Assert.Equal((TimeSpan.FromHours(8), TimeSpan.FromHours(17)), (cal.DayStart, cal.DayEnd));
        Assert.Equal(D(4, 14), cal.AddWork(D(4, 10), TimeSpan.FromHours(3)));      // 10-12, 13-14
        Assert.Equal(D(4, 12), cal.AddWork(D(4, 10), TimeSpan.FromHours(2)));      // ends at the break
        Assert.Equal(D(4, 13), cal.NextWorkingInstant(D(4, 12, 30)));
        Assert.Equal(D(4, 12), cal.PreviousWorkingInstant(D(4, 12, 30)));
        Assert.Equal(D(4, 11), cal.SubtractWork(D(4, 14), TimeSpan.FromHours(2)));
        Assert.Equal(TimeSpan.FromHours(4), cal.WorkBetween(D(4, 10), D(4, 15)));
    }

    [Fact]
    public void A_shutdown_week_and_a_worked_Saturday_change_their_dates_only()
    {
        var cal = WorkCalendar.Standard();
        cal.AddException(new CalendarException("Shutdown", D(11, 0), D(15, 0)));
        cal.AddException(new CalendarException("Stocktake", D(9, 0), D(9, 0), working: true, new[] { new WorkInterval(TimeSpan.FromHours(9), TimeSpan.FromHours(13)) }));
        Assert.True(cal.IsHoliday(D(12, 0)));
        Assert.True(cal.IsWorkingDay(D(9, 0)));
        Assert.False(cal.IsWorkingDay(D(10, 0)));
        // Friday 16:00 + 6 h: 1 h on Friday, 4 h on the worked Saturday (09-13), the shutdown week skipped, 1 h on the 18th.
        Assert.Equal(D(18, 9), cal.AddWork(D(8, 16), TimeSpan.FromHours(6)));
        Assert.Equal(D(8, 16), cal.SubtractWork(D(18, 9), TimeSpan.FromHours(6)));
        Assert.Equal(2, cal.Exceptions.Count);
        Assert.Equal(TimeSpan.FromHours(4), cal.HoursOf(D(9, 0)).Sum(h => (h.End - h.Start).TotalHours) is var hours ? TimeSpan.FromHours(hours) : default);
    }

    [Fact]
    public void The_arithmetic_matches_a_count_of_every_minute_on_random_calendars()
    {
        var rng = new Random(61);
        for (var round = 0; round < 30; round++)
        {
            var cal = RandomCalendar(rng);
            for (var i = 0; i < 40; i++)
            {
                var start = D(4, 0).AddMinutes(rng.Next(14 * 24 * 4) * 15);
                var work = TimeSpan.FromMinutes(rng.Next(0, 40 * 4) * 15);
                var end = cal.AddWork(start, work);
                Assert.Equal(work, cal.WorkBetween(cal.NextWorkingInstant(start), end));
                Assert.Equal(work, Minutes(cal, start, end));
                Assert.Equal(cal.NextWorkingInstant(start), work == TimeSpan.Zero ? end : cal.SubtractWork(end, work));
                // Nothing working is skipped between start and its next working instant.
                Assert.Equal(TimeSpan.Zero, Minutes(cal, start, cal.NextWorkingInstant(start)));
            }
        }
    }

    private static WorkCalendar RandomCalendar(Random rng)
    {
        var hours = new List<WorkInterval>();
        var t = rng.Next(0, 8);
        while (t < 23 && hours.Count < 4)
        {
            var end = Math.Min(24, t + rng.Next(1, 6));
            hours.Add(new WorkInterval(TimeSpan.FromHours(t), TimeSpan.FromHours(end)));
            t = end + rng.Next(1, 3);
        }

        var days = Enumerable.Range(0, 7).Where(_ => rng.Next(3) > 0).Select(d => (DayOfWeek)d).ToArray();
        var cal = new WorkCalendar(hours, days.Length == 0 ? new[] { DayOfWeek.Monday } : days);
        for (var i = 0; i < 3; i++)
        {
            var first = D(4, 0).AddDays(rng.Next(14));
            cal.AddException(new CalendarException("x", first, first.AddDays(rng.Next(3)), working: rng.Next(2) == 0,
                rng.Next(2) == 0 ? null : new[] { new WorkInterval(TimeSpan.FromHours(10), TimeSpan.FromHours(10 + rng.Next(1, 8))) }));
        }

        return cal;
    }

    /// <summary>Working minutes between two instants, counted one minute at a time.</summary>
    private static TimeSpan Minutes(WorkCalendar cal, DateTime from, DateTime to)
    {
        var n = 0;
        for (var t = from; t < to; t = t.AddMinutes(1))
        {
            var tod = t.TimeOfDay;
            if (cal.HoursOf(t.Date).Any(h => tod >= h.Start && tod < h.End))
            {
                n++;
            }
        }

        return TimeSpan.FromMinutes(n);
    }
}
