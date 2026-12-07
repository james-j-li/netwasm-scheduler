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
}
