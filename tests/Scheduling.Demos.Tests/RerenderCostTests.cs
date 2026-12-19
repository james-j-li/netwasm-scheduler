using System.Diagnostics;
using Scheduling.Timeline;
using Xunit.Abstractions;

namespace Scheduling.Demos.Tests;

/// <summary>
/// 0.9.4: what a re-render of the bars costs the model (<see cref="TimelineModel.BarsIn"/> for every row on screen) while a
/// timeline of 100,000 events is scrolled, on plain .NET: the time and the bytes allocated per re-render, printed for
/// comparison between versions (bench/timeline.mjs measures the same in the browser). Nothing is timed in the asserts; they
/// check that a re-render returns the bars it kept as the same instances.
/// </summary>
public class RerenderCostTests(ITestOutputHelper output)
{
    [Fact]
    public void Scrolling_through_a_large_project_reuses_its_bars_and_reports_its_cost()
    {
        var m = new TimelineModel(DemoProject.Create(5000, 20, start: new DateTime(2027, 3, 15, 8, 0, 0)), new TimelineOptions());
        m.OnScroll(0, 0, 1440, 900);
        Render(m);

        // As bench/timeline.mjs scrolls at Days: down 60 px a frame, right 80, then diagonally; a re-render only when the
        // rendered window changes, as the view does.
        var steps = new List<(double X, double Y)>();
        for (var i = 1; i <= 240; i++)
        {
            steps.Add((0, i * 60));
        }

        for (var i = 1; i <= 240; i++)
        {
            steps.Add((i * 80, 0));
        }

        for (var i = 1; i <= 240; i++)
        {
            steps.Add((i * 40, 2000 + i * 50));
        }

        // Once to warm the JIT up, then measured.
        Run(m, steps);
        var (renders, ms, bytes, bars, kept) = Run(m, steps);
        Assert.True(renders > 50);
        Assert.True(kept > bars / 2, $"{kept} of {bars} bars kept");
        output.WriteLine($"{renders} re-renders over {steps.Count} scroll steps: {ms / renders:F3} ms and {bytes / renders:N0} bytes allocated a re-render, " +
            $"{bars / renders} bars a re-render ({100.0 * kept / bars:F0}% kept as the same instance)");

        // A re-render of the same window again (a row's refresh, the selection elsewhere): what does nothing cost?
        var sw = Stopwatch.StartNew();
        var before = GC.GetAllocatedBytesForCurrentThread();
        const int Again = 200;
        for (var i = 0; i < Again; i++)
        {
            Render(m);
        }

        output.WriteLine($"the same window again: {sw.Elapsed.TotalMilliseconds / Again:F3} ms and {(GC.GetAllocatedBytesForCurrentThread() - before) / Again:N0} bytes a re-render");
    }

    private static (int Renders, double Ms, long Bytes, int Bars, int Kept) Run(TimelineModel m, List<(double X, double Y)> steps)
    {
        int renders = 0, bars = 0, kept = 0;
        double ms = 0;
        long bytes = 0;
        var rows = new List<(int, IReadOnlyList<Bar>)>(1000);
        m.OnScroll(0, 0, 1440, 900);
        Render(m);
        foreach (var (x, y) in steps)
        {
            var window = m.Rendered.Peek();
            m.OnScroll(x, y, 1440, 900);
            if (m.Rendered.Peek().Equals(window))
            {
                continue;
            }

            var last = new Dictionary<int, Bar>();
            foreach (var row in m.VisibleRows())
            {
                foreach (var (id, bar) in row.Bars)
                {
                    last[id * 8192 + row.Index] = bar;
                }
            }

            rows.Clear();
            var sw = Stopwatch.StartNew();
            var at = GC.GetAllocatedBytesForCurrentThread();
            foreach (var row in m.VisibleRows())
            {
                rows.Add((row.Index, m.BarsIn(row)));
            }

            bytes += GC.GetAllocatedBytesForCurrentThread() - at;
            ms += sw.Elapsed.TotalMilliseconds;
            renders++;
            foreach (var (row, drawn) in rows)
            {
                foreach (var bar in drawn)
                {
                    bars++;
                    if (last.TryGetValue(bar.Id * 8192 + row, out var was) && ReferenceEquals(was, bar))
                    {
                        kept++;
                    }
                }
            }
        }

        return (renders, ms, bytes, bars, kept);
    }

    private static List<(int Row, Bar Bar)> Render(TimelineModel m)
    {
        var drawn = new List<(int, Bar)>();
        foreach (var row in m.VisibleRows())
        {
            foreach (var bar in m.BarsIn(row))
            {
                drawn.Add((row.Index, bar));
            }
        }

        return drawn;
    }
}
