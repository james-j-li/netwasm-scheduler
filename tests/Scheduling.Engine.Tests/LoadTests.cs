using Scheduling;

namespace Scheduling.Tests;

/// <summary><see cref="Schedule.LoadOf"/> against counting minute by minute.</summary>
public class LoadTests
{
    [Theory]
    [InlineData(false, 0, 14)]
    [InlineData(false, 3, 2)]
    [InlineData(true, 1, 9)]
    [InlineData(true, 5, 1)]
    public void Load_matches_a_minute_by_minute_count(bool shifts, int fromDay, int days)
    {
        var s = DemoProject.Create(resources: 12, eventsPerResource: 8, weeks: 3, seed: 7, shifts: shifts);
        s.ScheduleAll();
        // Overlaps on purpose: two events moved on top of others.
        s.Move(3, s.ProjectStart.AddDays(2), 0);
        s.Move(11, s.ProjectStart.AddDays(2), 0);
        var from = s.ProjectStart.AddDays(fromDay).AddHours(5.5);
        var to = from.AddDays(days);
        for (var r = 0; r < s.Resources.Count; r++)
        {
            var load = s.LoadOf(r, from, to);
            var calendar = s.Resources[r].Calendar ?? s.Calendar;
            long booked = 0, available = 0;
            for (var t = from; t < to; t = t.AddMinutes(1))
            {
                if (calendar.WorkBetween(t, t.AddMinutes(1)) != TimeSpan.FromMinutes(1))
                {
                    continue;
                }

                available++;
                foreach (var e in s.Events)
                {
                    if (!e.IsRemoved && e.ResourceId == r && e.Start <= t && t < e.End)
                    {
                        booked++;
                    }
                }
            }

            Assert.Equal(TimeSpan.FromMinutes(available), load.Available);
            Assert.Equal(TimeSpan.FromMinutes(booked), load.Booked);
        }
    }

    [Fact]
    public void An_empty_range_has_no_load()
    {
        var s = DemoProject.Create(resources: 2, eventsPerResource: 3);
        s.ScheduleAll();
        var load = s.LoadOf(0, s.ProjectStart.AddDays(2), s.ProjectStart.AddDays(1));
        Assert.Equal(TimeSpan.Zero, load.Booked);
        Assert.Equal(0, load.Ratio);
    }
}
