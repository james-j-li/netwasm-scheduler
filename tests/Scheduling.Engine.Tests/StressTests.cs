using System.Diagnostics;
using Scheduling;
using Xunit.Abstractions;

namespace Scheduling.Tests;

/// <summary>
/// The benchmark's project size (1,000 resources, 20,000 events) on native .NET: correctness at that
/// size, and timings printed for comparison with the same code in WebAssembly (bench/README).
/// No timing is asserted: a shared CI runner is not a stopwatch.
/// </summary>
public class StressTests(ITestOutputHelper output)
{
    [Fact]
    public void A_twenty_thousand_event_project_schedules_and_moves()
    {
        var sw = Stopwatch.StartNew();
        var s = DemoProject.Create(resources: 1000, eventsPerResource: 20);
        var create = sw.Elapsed;

        sw.Restart();
        s.ScheduleAll();
        var scheduleAll = sw.Elapsed;

        sw.Restart();
        s.ComputeCriticalPath();
        var critical = sw.Elapsed;

        sw.Restart();
        var moved = 0;
        for (var i = 0; i < 200; i++)
        {
            var id = i * 97 % s.Events.Count;
            moved += s.Move(id, s.ProjectStart.AddDays(i % 60), i * 13 % 1000).Count;
        }

        var moves = sw.Elapsed;

        // The same moves again with the critical path kept current: most leave the project end alone
        // and cost only the slack of what moved.
        s.TrackCriticalPath = true;
        sw.Restart();
        for (var i = 0; i < 200; i++)
        {
            var id = (i * 89 + 5) % s.Events.Count;
            s.Move(id, s.ProjectStart.AddDays(i % 60), i * 7 % 1000);
            s.SetWork(id, TimeSpan.FromHours(2 + i % 10));
        }

        var trackedMoves = sw.Elapsed;

        sw.Restart();
        var hits = new List<ScheduledEvent>();
        for (var r = 0; r < 1000; r++)
        {
            s.EventsInWindow(r, s.ProjectStart.AddDays(20), s.ProjectStart.AddDays(27), hits);
        }

        var window = sw.Elapsed;

        var conflictsBefore = s.ConflictCount;
        var endBefore = s.ProjectEnd;
        sw.Restart();
        var delayed = s.Level();
        var level = sw.Elapsed;
        Assert.Equal(0, s.ConflictCount);

        Assert.Equal(20000, s.Events.Count);
        Assert.Equal(15000, s.DependencyCount);
        Assert.Contains(s.Events, e => e.Critical);
        Assert.NotEmpty(hits);
        output.WriteLine($"create+schedule {create.TotalMilliseconds:F1} ms, ScheduleAll {scheduleAll.TotalMilliseconds:F1} ms, " +
            $"critical path {critical.TotalMilliseconds:F1} ms, 200 moves {moves.TotalMilliseconds:F1} ms ({moved} changes), " +
            $"200 moves + 200 resizes with the critical path tracked {trackedMoves.TotalMilliseconds:F1} ms, " +
            $"1000-row window query {window.TotalMilliseconds:F2} ms ({hits.Count} hits), conflicts {conflictsBefore}, " +
            $"levelled in {level.TotalMilliseconds:F1} ms ({delayed.Count} events delayed, project end {endBefore:d MMM} to {s.ProjectEnd:d MMM})");
    }
}
