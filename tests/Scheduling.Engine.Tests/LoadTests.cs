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

/// <summary><see cref="Schedule.LoadSeries(int, DateTime, TimeSpan, int, TimeSpan[], TimeSpan[])"/> against <see cref="Schedule.LoadOf"/> per bucket, and against counting.</summary>
public class LoadSeriesTests
{
    [Theory]
    [InlineData(false, 1.0, 60)]
    [InlineData(false, 24.0, 30)]
    [InlineData(true, 6.0, 40)]
    [InlineData(true, 168.0, 6)]
    [InlineData(true, 0.25, 200)]
    public void Each_bucket_matches_LoadOf(bool shifts, double bucketHours, int count)
    {
        var s = DemoProject.Create(resources: 10, eventsPerResource: 12, weeks: 4, seed: 11, shifts: shifts);
        s.ScheduleAll();
        // Overlaps and a milestone on purpose.
        s.Move(5, s.ProjectStart.AddDays(3), 1);
        s.Move(17, s.ProjectStart.AddDays(3), 1);
        s.AddEvent("Gate", 1, TimeSpan.Zero, s.ProjectStart.AddDays(3).AddHours(2));
        var bucket = TimeSpan.FromHours(bucketHours);
        var from = s.ProjectStart.AddHours(-7.5);
        var booked = new TimeSpan[count];
        var available = new TimeSpan[count];
        for (var r = 0; r < s.Resources.Count; r++)
        {
            s.LoadSeries(r, from, bucket, count, booked, available);
            for (var i = 0; i < count; i++)
            {
                var load = s.LoadOf(r, from + TimeSpan.FromTicks(bucket.Ticks * i), from + TimeSpan.FromTicks(bucket.Ticks * (i + 1)));
                Assert.Equal(load.Booked, booked[i]);
                Assert.Equal(load.Available, available[i]);
            }
        }
    }

    [Fact]
    public void Matches_a_minute_by_minute_count_in_buckets_of_any_length()
    {
        var s = DemoProject.Create(resources: 4, eventsPerResource: 6, weeks: 2, seed: 3, shifts: true);
        s.ScheduleAll();
        s.Move(2, s.ProjectStart.AddDays(1), 0);
        var start = s.ProjectStart.Date;
        // Uneven buckets: half a day, a day, two days, five hours...
        var edges = new[] { start, start.AddHours(12), start.AddDays(1), start.AddDays(3), start.AddDays(3).AddHours(5), start.AddDays(6), start.AddDays(9) };
        var count = edges.Length - 1;
        var booked = new TimeSpan[count];
        var available = new TimeSpan[count];
        for (var r = 0; r < s.Resources.Count; r++)
        {
            s.LoadSeries(r, edges, count, booked, available);
            var calendar = s.Resources[r].Calendar ?? s.Calendar;
            for (var i = 0; i < count; i++)
            {
                long b = 0, a = 0;
                for (var t = edges[i]; t < edges[i + 1]; t = t.AddMinutes(1))
                {
                    if (calendar.WorkBetween(t, t.AddMinutes(1)) != TimeSpan.FromMinutes(1))
                    {
                        continue;
                    }

                    a++;
                    foreach (var e in s.Events)
                    {
                        if (!e.IsRemoved && e.ResourceId == r && e.Start <= t && t < e.End)
                        {
                            b++;
                        }
                    }
                }

                Assert.Equal(TimeSpan.FromMinutes(a), available[i]);
                Assert.Equal(TimeSpan.FromMinutes(b), booked[i]);
            }
        }
    }

    [Fact]
    public void The_group_overload_adds_up_the_resources_it_includes()
    {
        var s = DemoProject.Create(resources: 9, eventsPerResource: 8, weeks: 3, seed: 5, shifts: true);
        s.ScheduleAll();
        var from = s.ProjectStart.Date;
        var bucket = TimeSpan.FromDays(1);
        const int count = 21;
        var booked = new TimeSpan[count];
        var available = new TimeSpan[count];
        s.LoadSeries(r => r.Id % 3 == 1, from, bucket, count, booked, available);
        var one = new TimeSpan[count];
        var oneAvailable = new TimeSpan[count];
        var sumBooked = new TimeSpan[count];
        var sumAvailable = new TimeSpan[count];
        foreach (var r in s.Resources)
        {
            if (r.Id % 3 != 1)
            {
                continue;
            }

            s.LoadSeries(r.Id, from, bucket, count, one, oneAvailable);
            for (var i = 0; i < count; i++)
            {
                sumBooked[i] += one[i];
                sumAvailable[i] += oneAvailable[i];
            }
        }

        Assert.Equal(sumBooked, booked);
        Assert.Equal(sumAvailable, available);
        Assert.Contains(booked, b => b > TimeSpan.Zero);

        // All resources: null includes every one.
        s.LoadSeries((Func<Resource, bool>?)null, from, bucket, count, booked);
        var total = TimeSpan.Zero;
        foreach (var b in booked)
        {
            total += b;
        }

        var expected = TimeSpan.Zero;
        foreach (var r in s.Resources)
        {
            expected += s.LoadOf(r.Id, from, from + TimeSpan.FromDays(count)).Booked;
        }

        Assert.Equal(expected, total);
    }

    [Fact]
    public void A_series_after_random_edits_still_matches_LoadOf()
    {
        var s = DemoProject.Create(resources: 6, eventsPerResource: 10, weeks: 3, seed: 21, shifts: true);
        s.ScheduleAll();
        var history = new EditHistory(s);
        var random = new Random(4);
        for (var step = 0; step < 40; step++)
        {
            var id = random.Next(s.Events.Count);
            if (s.Events[id].IsRemoved)
            {
                continue;
            }

            switch (random.Next(3))
            {
                case 0:
                    history.Move(id, s.ProjectStart.AddHours(random.Next(0, 24 * 14)), random.Next(s.Resources.Count));
                    break;
                case 1:
                    history.SetWork(id, TimeSpan.FromMinutes(15 * random.Next(1, 40)));
                    break;
                default:
                    history.AddEvent("Extra", random.Next(s.Resources.Count), TimeSpan.FromHours(random.Next(1, 9)), s.ProjectStart.AddHours(random.Next(0, 24 * 10)));
                    break;
            }
        }

        var from = s.ProjectStart.Date;
        const int count = 60;
        var bucket = TimeSpan.FromHours(8);
        var booked = new TimeSpan[count];
        for (var r = 0; r < s.Resources.Count; r++)
        {
            s.LoadSeries(r, from, bucket, count, booked);
            for (var i = 0; i < count; i++)
            {
                Assert.Equal(s.LoadOf(r, from + TimeSpan.FromTicks(bucket.Ticks * i), from + TimeSpan.FromTicks(bucket.Ticks * (i + 1))).Booked, booked[i]);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Unloading_many_at_once_leaves_what_removing_them_one_by_one_leaves(int seed)
    {
        // 0.9.1: Unload places what is left once; the result is the same as an event at a time.
        var a = DemoProject.Create(resources: 20, eventsPerResource: 15, weeks: 4, seed: seed);
        a.ScheduleAll();
        var b = a.Copy();
        var rng = new Random(seed);
        var ids = Enumerable.Range(0, a.Events.Count).Where(_ => rng.NextDouble() < 0.3).ToList();
        var changed = a.Unload(ids);
        foreach (var id in ids)
        {
            b.RemoveEvent(id);
        }

        Assert.All(ids, id => Assert.Contains(id, changed));
        string State(Schedule s) => string.Join("\n", s.Events.Where(e => !e.IsRemoved).Select(e =>
            $"{e.Id} {e.Start:O} {e.End:O} {e.Lane} {e.Conflict} {e.Critical}"));
        Assert.Equal(State(b), State(a));
        Assert.Equal((b.ConflictCount, b.ProjectEnd, b.EventCount), (a.ConflictCount, a.ProjectEnd, a.EventCount));
    }
}
