using System.Diagnostics;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// The minimap: a strip under the timeline with the whole axis on it (how many events run at each moment,
// the over-booked part, ranges, now and the end) and the visible window as a frame to drag.
public sealed partial class TimelineModel
{
    /// <summary>The minimap strip's height in pixels.</summary>
    public const int MinimapHeight = 56;

    private bool _minimapPending;
    private int _minimapWidth;

    /// <summary>Whether the minimap strip shows under the timeline (start value: <see cref="TimelineOptions.Minimap"/>).</summary>
    public Signal<bool> ShowMinimap { get; }

    /// <summary>How long the last minimap density took to work out, in milliseconds.</summary>
    public double MinimapMs { get; private set; }

    /// <summary>
    /// How many events run in each of <paramref name="buckets"/> equal stretches of the axis (from
    /// <see cref="Origin"/> to <see cref="Horizon"/>), and how many of those overlap another on their resource
    /// (<see cref="ScheduledEvent.Conflict"/>). One sweep over the events into a difference array, then a
    /// running sum: linear in events plus buckets. Milestones and removed events are not counted.
    /// </summary>
    public (int[] Running, int[] Over) MinimapDensity(int buckets)
    {
        buckets = Math.Max(1, buckets);
        var running = new int[buckets + 1];
        var over = new int[buckets + 1];
        var from = Origin.Ticks;
        var k = buckets / (double)Math.Max(1, Horizon.Peek().Ticks - from);
        // 0.7.0: on a folded axis the strip follows the body's pixels, not the clock.
        var kx = _fold is null ? 0 : buckets / Math.Max(1, X(Horizon.Peek()));
        var events = Schedule.Events;
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.IsRemoved || e.End <= e.Start)
            {
                continue;
            }

            var b0 = _fold is null ? (int)((e.Start.Ticks - from) * k) : (int)(X(e.Start) * kx);
            var b1 = _fold is null ? (int)Math.Ceiling((e.End.Ticks - from) * k) : (int)Math.Ceiling(X(e.End) * kx);
            b0 = b0 < 0 ? 0 : b0 >= buckets ? buckets - 1 : b0;
            b1 = b1 <= b0 ? b0 + 1 : b1 > buckets ? buckets : b1;
            running[b0]++;
            running[b1]--;
            if (e.Conflict)
            {
                over[b0]++;
                over[b1]--;
            }
        }

        int r = 0, o = 0;
        for (var b = 0; b < buckets; b++)
        {
            r += running[b];
            o += over[b];
            running[b] = r;
            over[b] = o;
        }

        Array.Resize(ref running, buckets);
        Array.Resize(ref over, buckets);
        return (running, over);
    }

    /// <summary>Asks for the minimap to be drawn again after the next frame (once, however many changes come before it).</summary>
    internal void QueueMinimap()
    {
        if (_minimapPending || !ShowMinimap.Peek())
        {
            return;
        }

        _minimapPending = true;
        TimelineJs.AfterPaint(JsKey, "minimap");
    }

    /// <summary>
    /// Works the density out for a strip <paramref name="width"/> pixels wide (one bucket a pixel; the last
    /// width if 0) and hands it to timeline.mjs with the axis, now, the end and the ranges.
    /// </summary>
    private void SendMinimap(int width)
    {
        _minimapPending = false;
        if (width > 0)
        {
            _minimapWidth = width;
        }

        if (!ShowMinimap.Peek() || _minimapWidth <= 0)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        var (running, over) = MinimapDensity(Math.Min(4096, _minimapWidth));
        MinimapMs = sw.Elapsed.TotalMilliseconds;
        var data = new double[running.Length * 2];
        for (var i = 0; i < running.Length; i++)
        {
            data[2 * i] = running[i];
            data[2 * i + 1] = over[i];
        }

        // Global ranges, three numbers each: start and end in hours from the origin, and the tone.
        var ranges = new List<double>();
        if (ShowRanges.Peek())
        {
            foreach (var r in Ranges.Peek())
            {
                if (r.ResourceId is null && IsToneVisible(r.Tone))
                {
                    ranges.Add(Hours(r.Start));
                    ranges.Add(Hours(r.End));
                    ranges.Add((int)r.Tone);
                }
            }
        }

        // 0.7.0: outside the valid range, hatched.
        _limits?.MinimapRanges(ranges);

        var now = Options.Now is { } clock ? Hours(clock()) : -1;
        TimelineJs.MinimapSet(JsKey, data, Hours(Horizon.Peek()), now, Hours(Schedule.ProjectEnd), ranges.ToArray());
        TimelineJs.Report("{\"minimapMs\":" + Fmt(MinimapMs) + ",\"minimapBuckets\":" + TimeText.Int(running.Length) + "}");
    }

    // Hours from the origin for the strip; on a folded axis the body's pixels in hours at this scale, so the strip and the frame agree.
    private double Hours(DateTime t) => _fold is null ? (t - Origin).TotalHours : X(t) / _pph;

    /// <summary>Shows or hides the minimap.</summary>
    public void SetMinimap(bool show)
    {
        if (ShowMinimap.Peek() != show)
        {
            ShowMinimap.Value = show;
        }
    }

    /// <summary>The pixels at the foot of the timeline that its strips (the summary row, the minimap) cover.</summary>
    private int FootHeight => (ShowMinimap.Peek() ? MinimapHeight : 0) + (SummaryMode.Peek() == Timeline.SummaryMode.Off ? 0 : SummaryHeight);
}
