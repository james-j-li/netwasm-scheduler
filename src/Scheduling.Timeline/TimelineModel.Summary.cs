using System.Diagnostics;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

/// <summary>What the summary row at the foot of the timeline counts: <see cref="TimelineOptions.Summary"/>.</summary>
public enum SummaryMode
{
    /// <summary>No summary row (the default).</summary>
    Off,

    /// <summary>How many events run in each tick of the header.</summary>
    Events,

    /// <summary>How many working hours the events book in each tick.</summary>
    Hours,
}

// The summary row (a count per header tick, across every row the filters leave) and the resource
// histograms (a row's booked time against its capacity, per bucket, under its bars).
public sealed partial class TimelineModel
{
    /// <summary>The summary row's height in pixels.</summary>
    public const int SummaryHeight = 30;

    private readonly HashSet<int> _histograms = new();
    private bool _auxPending;

    /// <summary>What the summary row counts, or Off (start value: <see cref="TimelineOptions.Summary"/>). Change it with <see cref="SetSummary"/>.</summary>
    public Signal<SummaryMode> SummaryMode { get; }

    /// <summary>Touched when a histogram is shown or hidden.</summary>
    public Signal<int> Histograms { get; } = new(0);

    /// <summary>What working out the summary row and the histograms on screen took last, in milliseconds.</summary>
    public double AuxMs { get; private set; }

    /// <summary>Shows the summary row counting events or hours, or hides it.</summary>
    public void SetSummary(SummaryMode mode)
    {
        if (SummaryMode.Peek() != mode)
        {
            SummaryMode.Value = mode;
        }
    }

    // ---- histograms ---------------------------------------------------------------------------------

    /// <summary>A histogram's height under the bars: 32 px at the Default density, scaled with it.</summary>
    public int HistogramHeight => (int)Math.Round(32.0 * _metrics.Row / RowHeight);

    /// <summary>Whether the resource's row shows its histogram.</summary>
    public bool HasHistogram(int resourceId) => _histograms.Contains(resourceId);

    /// <summary>How many rows show a histogram.</summary>
    public int HistogramCount => _histograms.Count;

    /// <summary>Shows the resource's histogram if hidden, else hides it. Returns whether it shows now.</summary>
    public bool ToggleHistogram(int resourceId)
    {
        var show = !HasHistogram(resourceId);
        ShowHistogram(resourceId, show);
        return show;
    }

    /// <summary>
    /// Shows or hides a resource's histogram: its row grows by <see cref="HistogramHeight"/> and draws, per
    /// bucket (the header's tick, an hour when ticks are finer than a day), the time its events book against
    /// the time its calendar has, the part over it in the conflict colour.
    /// </summary>
    public void ShowHistogram(int resourceId, bool show)
    {
        if ((uint)resourceId >= (uint)Schedule.Resources.Count || (show ? !_histograms.Add(resourceId) : !_histograms.Remove(resourceId)))
        {
            return;
        }

        HistogramsChanged(show ? $"Histogram of {Schedule.Resources[resourceId].Name} shown (H on its row hides it)." : $"Histogram of {Schedule.Resources[resourceId].Name} hidden.");
    }

    /// <summary>Shows (or hides) the histogram of every resource.</summary>
    public void ShowAllHistograms(bool show)
    {
        if (show)
        {
            for (var r = 0; r < Schedule.Resources.Count; r++)
            {
                _histograms.Add(r);
            }
        }
        else
        {
            _histograms.Clear();
        }

        HistogramsChanged(show ? "Every histogram shown." : "Every histogram hidden.");
    }

    private void HistogramsChanged(string what)
    {
        LayoutRows();
        OnScroll(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
        Histograms.Value = Histograms.Peek() + 1;
        Layout.Value = Layout.Peek() + 1;
        LastAction.Value = what;
    }

    // ---- working them out, after the frame ----------------------------------------------------------

    /// <summary>Asks for the summary row and the histograms to be worked out after the next frame (once).</summary>
    internal void QueueAux()
    {
        if (_auxPending || (SummaryMode.Peek() == Timeline.SummaryMode.Off && _histograms.Count == 0))
        {
            return;
        }

        _auxPending = true;
        TimelineJs.AfterPaint("aux");
    }

    /// <summary>
    /// After the view mounts: work queued before timeline.mjs could send commands back was dropped, so
    /// ask for it again.
    /// </summary>
    internal void QueueAfterMount()
    {
        _auxPending = false;
        _minimapPending = false;
        QueueAux();
        QueueMinimap();
    }

    private void SendAux()
    {
        _auxPending = false;
        var sw = Stopwatch.StartNew();
        var mode = SummaryMode.Peek();
        TimelineJs.SummarySet(mode == Timeline.SummaryMode.Off ? Array.Empty<double>() : SummaryCells(mode), mode == Timeline.SummaryMode.Hours ? 1 : 0);
        TimelineJs.HistogramSet(_histograms.Count == 0 ? Array.Empty<double>() : HistogramStrips());
        AuxMs = sw.Elapsed.TotalMilliseconds;
        TimelineJs.Report("{\"auxMs\":" + Fmt(AuxMs) + "}");
    }

    /// <summary>The header's minor ticks across the rendered window (at most 400), as edges.</summary>
    private int TickEdges(TickUnit unit, List<DateTime> edges)
    {
        var w = Rendered.Peek();
        edges.Clear();
        edges.Add(Floor(TimeAt(w.X0), unit));
        var to = TimeAt(w.X1);
        while (edges.Count <= 400 && edges[^1] < to)
        {
            edges.Add(Next(edges[^1], unit));
        }

        return edges.Count - 1;
    }

    private readonly List<DateTime> _edges = new();

    /// <summary>
    /// The summary row's cells across the rendered window, three numbers each: x and width in body pixels,
    /// and the value: how many events run in the tick (<see cref="Timeline.SummaryMode.Events"/>; milestones
    /// not counted) or the working hours they book there (<see cref="Timeline.SummaryMode.Hours"/>), over the
    /// resources the resource filter leaves (folded ones too) and the events the event filter passes.
    /// </summary>
    public double[] SummaryCells(SummaryMode mode)
    {
        var cells = TickEdges(MinorUnit, _edges);
        var edges = _edges;
        var values = new double[cells];
        if (cells > 0)
        {
            var from = edges[0];
            var to = edges[cells];
            var hours = mode == Timeline.SummaryMode.Hours;
            for (var r = 0; r < _resPass.Length; r++)
            {
                if (!_resPass[r])
                {
                    continue;
                }

                var calendar = Schedule.Resources[r].Calendar ?? Schedule.Calendar;
                _hits.Clear();
                Schedule.EventsInWindow(r, from, to, _hits);
                foreach (var e in _hits)
                {
                    if (e.End <= e.Start || !PassesEventFilter(e))
                    {
                        continue;
                    }

                    int lo = 0, hi = cells - 1;
                    while (lo < hi)
                    {
                        var mid = (lo + hi) >> 1;
                        if (edges[mid + 1] <= e.Start)
                        {
                            lo = mid + 1;
                        }
                        else
                        {
                            hi = mid;
                        }
                    }

                    for (var i = lo; i < cells && edges[i] < e.End; i++)
                    {
                        if (!hours)
                        {
                            values[i]++;
                            continue;
                        }

                        var s = e.Start > edges[i] ? e.Start : edges[i];
                        var t = e.End < edges[i + 1] ? e.End : edges[i + 1];
                        if (t > s)
                        {
                            values[i] += calendar.WorkBetween(s, t).TotalHours;
                        }
                    }
                }
            }
        }

        var result = new double[3 * cells];
        for (var i = 0; i < cells; i++)
        {
            var x = F(X(edges[i]));
            result[3 * i] = x;
            result[3 * i + 1] = F(X(edges[i + 1])) - x;
            result[3 * i + 2] = values[i];
        }

        return result;
    }

    /// <summary>
    /// The histograms of the rows in the rendered window: per row its strip's top and height (body pixels) and
    /// bucket count, then per bucket x, width, booked hours and available hours
    /// (<see cref="Schedule.LoadSeries(int, IReadOnlyList{DateTime}, int, TimeSpan[], TimeSpan[])"/>). A bucket
    /// is the header's tick, or an hour when the ticks are finer than a day.
    /// </summary>
    public double[] HistogramStrips()
    {
        var w = Rendered.Peek();
        var minor = MinorUnit;
        var unit = minor is TickUnit.FiveMinutes or TickUnit.QuarterHour or TickUnit.ThreeHours or TickUnit.SixHours ? TickUnit.Hour : minor;
        var cells = TickEdges(unit, _edges);
        var result = new List<double>();
        if (cells <= 0)
        {
            return [];
        }

        var booked = new TimeSpan[cells];
        var available = new TimeSpan[cells];
        var xs = new int[cells + 1];
        for (var i = 0; i <= cells; i++)
        {
            xs[i] = F(X(_edges[i]));
        }

        var height = HistogramHeight;
        var end = Math.Min(w.RowEnd, _viewRes.Length);
        for (var v = w.RowStart; v < end; v++)
        {
            var r = _viewRes[v];
            if (r < 0 || !_histograms.Contains(r))
            {
                continue;
            }

            Schedule.LoadSeries(r, _edges, cells, booked, available);
            result.Add(_rowTop[v + 1] - height);
            result.Add(height);
            result.Add(cells);
            for (var i = 0; i < cells; i++)
            {
                result.Add(xs[i]);
                result.Add(xs[i + 1] - xs[i]);
                result.Add(booked[i].TotalHours);
                result.Add(available[i].TotalHours);
            }
        }

        return result.ToArray();
    }
}
