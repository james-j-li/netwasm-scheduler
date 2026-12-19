using System.Diagnostics;
using System.Reflection;
using Scheduling;
using Xunit.Abstractions;

namespace Scheduling.Tests;

/// <summary>
/// 0.9.4: the window queries (<see cref="Schedule.EventsInWindow"/>, <see cref="Schedule.LoadOf"/>,
/// <see cref="Schedule.LoadSeries(int, IReadOnlyList{DateTime}, int, TimeSpan[], TimeSpan[])"/>) on rows where a few events
/// are far longer than the rest. Until 0.9.4 a query started from the window's start minus the row's longest event, so one
/// year-long booking beside thousands of short ones made every query on that row read everything after it. Checked here
/// against a full scan of the events after random edits through every path that keeps the rows (add, remove, move, resize,
/// assignments, buffers, splits, load, unload, undo and redo); the timing is printed, never asserted.
/// </summary>
public class WindowQueryTests(ITestOutputHelper output)
{
    private static DateTime D(int day, int hour) => new DateTime(2027, 1, 4, 0, 0, 0).AddDays(day - 4).AddHours(hour); // day 4 is a Monday

    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    [Fact]
    public void One_long_event_does_not_slow_the_queries_on_its_row()
    {
        // One resource, 50,000 short events over about a year and a half, and one event almost two years long from the start;
        // the same row without it for comparison.
        var (withLong, longOne) = Row(withLong: true);
        var (without, _) = Row(withLong: false);
        var (window, load, series, found) = Measure(withLong);
        var (window0, load0, series0, _) = Measure(without);
        output.WriteLine($"{withLong.EventCount:N0} events on one row, one of them {(longOne!.End - longOne.Start).TotalDays:N0} days long " +
            $"(a week near the end: {found} hits): EventsInWindow {window:F1} µs a query, LoadOf {load:F1} µs, LoadSeries of 7 days {series:F1} µs; " +
            $"without the long event: {window0:F1} µs, {load0:F1} µs, {series0:F1} µs");

        var hits = new List<ScheduledEvent>();
        var last = withLong.EventsOn(0)[withLong.EventsOn(0).Count - 1].Start;
        withLong.EventsInWindow(0, last.AddDays(-30), last.AddDays(-23), hits);
        Assert.Contains(longOne, hits);
        Assert.True(found > 100);
    }

    private static (Schedule, ScheduledEvent?) Row(bool withLong)
    {
        var s = new Schedule(WorkCalendar.Standard(), D(4, 8));
        s.AddResource("Crew");
        var longOne = withLong ? s.AddEvent("Year-long booking", 0, H(2 * 52 * 40)) : null;
        for (var i = 0; i < 50_000; i++)
        {
            s.AddEvent("Job " + i, 0, H(1 + i % 3), D(4, 8).AddMinutes(i * 18));
        }

        s.ScheduleAll();
        return (s, longOne);
    }

    // Windows of a week near the end of the row, as a timeline scrolled there asks for every time it re-renders: microseconds a
    // query (best of three rounds).
    private static (double Window, double Load, double Series, int Found) Measure(Schedule s)
    {
        const int Queries = 2000;
        var last = s.EventsOn(0)[s.EventsOn(0).Count - 1].Start;
        var hits = new List<ScheduledEvent>();
        var booked = new TimeSpan[7];
        var edges = new DateTime[8];
        double window = double.MaxValue, load = double.MaxValue, series = double.MaxValue;
        var found = 0;
        for (var round = 0; round < 3; round++)
        {
            var sw = Stopwatch.StartNew();
            for (var q = 0; q < Queries; q++)
            {
                hits.Clear();
                var from = last.AddDays(-30 + q % 20);
                s.EventsInWindow(0, from, from.AddDays(7), hits);
                found = hits.Count;
            }

            window = Math.Min(window, sw.Elapsed.TotalMilliseconds * 1000 / Queries);
            sw.Restart();
            for (var q = 0; q < Queries; q++)
            {
                var from = last.AddDays(-30 + q % 20);
                s.LoadOf(0, from, from.AddDays(7));
            }

            load = Math.Min(load, sw.Elapsed.TotalMilliseconds * 1000 / Queries);
            sw.Restart();
            for (var q = 0; q < Queries / 10; q++)
            {
                var from = last.AddDays(-30 + q % 20);
                for (var k = 0; k < edges.Length; k++)
                {
                    edges[k] = from.AddDays(k);
                }

                s.LoadSeries(0, edges, 7, booked);
            }

            series = Math.Min(series, sw.Elapsed.TotalMilliseconds * 10000 / Queries);
        }

        return (window, load, series, found);
    }

    public static TheoryData<int> Seeds() => new() { 1, 2, 3, 4, 5, 6 };

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_keep_the_window_queries_equal_to_a_full_scan(int seed)
    {
        var rng = new Random(seed);
        var s = new Schedule(WorkCalendar.Standard(), D(4, 8));
        for (var r = 0; r < 4; r++)
        {
            s.AddResource("R" + r);
        }

        for (var i = 0; i < 100; i++)
        {
            s.AddEvent("e" + i, rng.Next(4), Work(rng), rng.Next(2) == 0 ? Date(rng) : null);
        }

        s.ScheduleAll();
        var h = new EditHistory(s, limit: 1000);
        var apart = 0;
        for (var step = 0; step < 250; step++)
        {
            var what = Edit(s, h, rng);
            apart += Check(s, rng, $"seed {seed}, edit {step} ({what})");
        }

        Assert.True(apart > 100, $"rows with long events kept apart: {apart}");

        while (h.CanUndo)
        {
            h.Undo();
        }

        Check(s, rng, $"seed {seed}, after undoing everything");
        for (var i = 0; i < 40 && h.CanRedo; i++)
        {
            h.Redo();
            Check(s, rng, $"seed {seed}, redo {i}");
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Loading_and_unloading_keep_the_window_queries_equal_to_a_full_scan(int seed)
    {
        // As a SourceLoader does: slices added in a load and placed, others unloaded (their slots taken again).
        var rng = new Random(seed * 7 + 1);
        var s = new Schedule(WorkCalendar.Standard(), D(4, 8));
        for (var r = 0; r < 3; r++)
        {
            s.AddResource("R" + r);
        }

        s.ScheduleAll();
        var live = new List<int>();
        var apart = 0;
        for (var round = 0; round < 60; round++)
        {
            s.BeginLoad();
            if (rng.Next(3) > 0 || live.Count == 0)
            {
                var placed = new List<int>();
                for (var k = rng.Next(1, 12); k > 0; k--)
                {
                    var e = s.AddLoaded("l" + round + "." + k, rng.Next(3), Work(rng), Date(rng));
                    placed.Add(e.Id);
                    live.Add(e.Id);
                }

                s.Reschedule(placed);
            }
            else
            {
                var drop = new List<int>();
                for (var k = rng.Next(1, Math.Min(10, live.Count) + 1); k > 0; k--)
                {
                    var at = rng.Next(live.Count);
                    drop.Add(live[at]);
                    live.RemoveAt(at);
                }

                s.Unload(drop);
            }

            s.EndLoad();
            apart += Check(s, rng, $"seed {seed}, round {round}");
        }

        Assert.True(apart > 20, $"rows with long events kept apart: {apart}");
    }

    // Mostly short work, now and then very long (weeks to a year), sometimes none (a milestone).
    private static TimeSpan Work(Random rng) => rng.Next(10) switch
    {
        0 => TimeSpan.Zero,
        1 => H(rng.Next(80, 2000)),
        _ => H(rng.Next(1, 12)),
    };

    private static DateTime Date(Random rng) => D(4, 0).AddDays(rng.Next(200)).AddHours(rng.Next(24));

    private static string Edit(Schedule s, EditHistory h, Random rng)
    {
        var id = Live(s, rng);
        var r = rng.Next(s.Resources.Count);
        switch (rng.Next(13))
        {
            case 0:
            case 1:
                h.Move(id, rng.Next(4) == 0 ? null : Date(rng), s.Events[id].IsAssignedTo(r) ? s.Events[id].ResourceId : r);
                return "move " + id;
            case 2:
            case 3:
                h.SetWork(id, Work(rng));
                return "resize " + id;
            case 4:
                if (s.EventCount > 20)
                {
                    h.RemoveEvent(id);
                    return "remove " + id;
                }

                goto case 5;
            case 5:
                var added = h.AddEvent("n" + s.Events.Count, r, Work(rng), rng.Next(2) == 0 ? Date(rng) : null);
                return "add " + added.Id;
            case 6:
                if (s.Events[id].IsAssignedTo(r))
                {
                    if (s.Events[id].AssignmentCount > 1)
                    {
                        h.RemoveAssignment(id, r);
                        return "unassign " + id;
                    }

                    return "nothing";
                }

                if (rng.Next(2) == 0)
                {
                    h.AddAssignment(id, r, rng.Next(2) == 0 ? 0.5 : 1);
                    return "assign " + id;
                }

                h.Reassign(id, s.Events[id].ResourceId, r);
                return "reassign " + id;
            case 7:
                h.SetBuffers(id, rng.Next(2) == 0 ? TimeSpan.Zero : H(rng.Next(1, 300)), rng.Next(2) == 0 ? TimeSpan.Zero : H(rng.Next(1, 300)));
                return "buffers " + id;
            case 8:
                h.SetSplits(id, rng.Next(3) == 0 ? null : new[] { new EventSplit(H(rng.Next(1, 6)), H(rng.Next(8, 400))) });
                return "splits " + id;
            case 9:
                var other = Live(s, rng);
                if (other == id)
                {
                    return "nothing";
                }

                h.MoveMany([(id, Date(rng), s.Events[id].ResourceId), (other, Date(rng), s.Events[other].ResourceId)]);
                return "move many " + id + "," + other;
            case 10:
                if (h.CanRedo)
                {
                    h.Redo();
                    return "redo";
                }

                goto default;
            default:
                if (h.CanUndo)
                {
                    h.Undo();
                    return "undo";
                }

                return "nothing";
        }
    }

    private static int Live(Schedule s, Random rng)
    {
        while (true)
        {
            var id = rng.Next(s.Events.Count);
            if (!s.Events[id].IsRemoved)
            {
                return id;
            }
        }
    }

    private static readonly MethodInfo BookedIn = typeof(Schedule).GetMethod("BookedIn", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly FieldInfo Apart = typeof(Schedule).GetField("_apartOnResource", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>
    /// Every row against a full scan: windows at random, and around the start and end of each long event. Returns how many rows
    /// keep long events apart, so that a test can tell that it reached that path.
    /// </summary>
    private static int Check(Schedule s, Random rng, string where)
    {
        var windows = new List<(DateTime, DateTime)>();
        for (var k = 0; k < 6; k++)
        {
            var from = Date(rng);
            windows.Add((from, from.AddHours(rng.Next(1, 24 * 21))));
        }

        foreach (var e in s.Events)
        {
            if (!e.IsRemoved && e.BufferEnd - e.Start > H(100) && rng.Next(3) == 0)
            {
                windows.Add((e.BufferEnd.AddHours(-1), e.BufferEnd.AddHours(30)));
                windows.Add((e.BufferEnd, e.BufferEnd.AddDays(2)));
                windows.Add((e.Start.AddHours(-5), e.Start.AddHours(1)));
            }
        }

        var hits = new List<ScheduledEvent>();
        for (var r = 0; r < s.Resources.Count; r++)
        {
            // The row's events as a full scan finds them, in the row's order (start, end, id).
            var row = s.Events.Where(e => !e.IsRemoved && e.IsAssignedTo(r)).OrderBy(e => e.Start).ThenBy(e => e.End).ThenBy(e => e.Id).ToList();
            foreach (var (from, to) in windows)
            {
                hits.Clear();
                s.EventsInWindow(r, from, to, hits);
                var expected = row.Where(e => e.Start < to && (e.BufferEnd > from || e.End == e.Start && e.Start >= from)).Select(e => e.Id);
                Assert.True(expected.SequenceEqual(hits.Select(e => e.Id)),
                    $"{where}: row {r}, {from:g} to {to:g}: expected [{string.Join(",", expected)}], got [{string.Join(",", hits.Select(e => e.Id))}]");

                var booked = TimeSpan.Zero;
                foreach (var e in row)
                {
                    if (e.Start < to && e.End > from && e.End > e.Start)
                    {
                        booked += (TimeSpan)BookedIn.Invoke(s, [e, r, from, to])!;
                    }
                }

                Assert.True(booked == s.LoadOf(r, from, to).Booked, $"{where}: load of row {r}, {from:g} to {to:g}: expected {booked}, got {s.LoadOf(r, from, to).Booked}");
                var series = new TimeSpan[1];
                s.LoadSeries(r, [from, to], 1, series);
                Assert.True(booked == series[0], $"{where}: load series of row {r}, {from:g} to {to:g}: expected {booked}, got {series[0]}");
            }
        }

        return ((List<ScheduledEvent[]?>)Apart.GetValue(s)!).Count(a => a is not null);
    }
}
