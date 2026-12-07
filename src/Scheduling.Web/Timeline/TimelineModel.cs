using System.Diagnostics;
using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Web.Timeline;

/// <summary>A zoom level: how many pixels an hour is, and what the header's two rows count in.</summary>
public sealed record Zoom(string Name, double PxPerHour, TickUnit Minor, TickUnit Major);

public enum TickUnit { Hour, Day, Week, Month }

/// <summary>The rendered window: rows [RowStart, RowEnd) and body pixels [X0, X1). Quantized, so equal most frames.</summary>
public readonly record struct RenderWindow(int RowStart, int RowEnd, double X0, double X1);

/// <summary>One bar on screen. The key is everything visible about it, so it changes exactly when the bar must.</summary>
public sealed record Bar(string Key, int Id, double X, double Y, double Width, string Classes);

public sealed record Tick(string Key, double X, double Width, string Label, bool Major);

/// <summary>
/// What the timeline shows, in C#: zoom, the rendered window, the selection, and the geometry that
/// turns events into bars. The view renders from it; timeline.mjs feeds it scroll positions and drops.
/// </summary>
public sealed class TimelineModel
{
    public const int RowHeight = 36;
    public const int HeaderHeight = 52;
    public const int LabelWidth = 220;
    public const int SnapMinutes = 15;

    // The window moves in chunks and keeps one chunk of margin on each side: scrolling inside it changes
    // nothing, so most scroll reports cost a comparison and no DOM work.
    private const int RowChunk = 16;
    private const double XChunk = 600;

    public static readonly Zoom[] Zooms =
    [
        new("Hours", 40, TickUnit.Hour, TickUnit.Day),
        new("Days", 6, TickUnit.Day, TickUnit.Week),
        new("Weeks", 1.25, TickUnit.Week, TickUnit.Month),
    ];

    private readonly List<ScheduledEvent> _hits = new();

    // NetWasm.UI's Each re-renders an item whose instance changed, even under the same key with equal
    // values. So the same bar (or tick) is handed back as the same object for as long as nothing about
    // it changed: a recompute then builds DOM only for what is new. Fresh records every time rebuilt
    // every bar on every scroll chunk (bench/README.md, "What the spike found").
    private Dictionary<string, Bar> _bars = new(), _nextBars = new();
    private Dictionary<string, Tick> _ticks = new(), _nextTicks = new();
    private (double Left, double Top, double Width, double Height) _viewport;

    public TimelineModel(Schedule schedule)
    {
        Schedule = schedule;
        Origin = schedule.ProjectStart.Date;
        // The axis runs to a week past the end, whole weeks; moves can push the end later, so it grows.
        Horizon = new Signal<DateTime>(AxisEnd(schedule.ProjectEnd));
    }

    public Schedule Schedule { get; }

    /// <summary>Time at x = 0.</summary>
    public DateTime Origin { get; }

    public Signal<DateTime> Horizon { get; }

    public Signal<int> ZoomIndex { get; } = new(1);

    public Signal<RenderWindow> Rendered { get; } = new(default);

    /// <summary>Touched after the engine changes events: everything that reads it recomputes.</summary>
    public Signal<int> Revision { get; } = new(0);

    public Signal<int?> Selected { get; } = new(null);

    public Signal<bool> ShowCritical { get; } = new(false);

    public Signal<string> LastAction { get; } = new("Drag a bar to move it (up and down changes the resource), drag its right edge to change its work.");

    public Zoom Zoom => Zooms[ZoomIndex.Value];

    public double PxPerHour => Zoom.PxPerHour;

    public double Width => (Horizon.Value - Origin).TotalHours * PxPerHour;

    public double Height => Schedule.Resources.Count * RowHeight;

    public double X(DateTime t) => (t - Origin).TotalHours * PxPerHour;

    // ---- the rendered window ----------------------------------------------------------------------

    /// <summary>"left,top,width,height" of the scroll box, from timeline.mjs on every scroll.</summary>
    public void OnScrollMessage(string message)
    {
        var p = message.Split(',');
        OnScroll(Num(p[0]), Num(p[1]), Num(p[2]), Num(p[3]));
    }

    public void OnScroll(double left, double top, double width, double height)
    {
        _viewport = (left, top, width, height);
        // Both edges come from the same chunk index, so they move together: one re-render per chunk
        // crossed, not one for each edge.
        var rows = Schedule.Resources.Count;
        var rowChunk = (int)(top / RowHeight) / RowChunk;
        var visibleRows = (int)Math.Ceiling(Math.Max(0, height - HeaderHeight) / RowHeight);
        var rowStart = Math.Max(0, (rowChunk - 1) * RowChunk);
        var rowEnd = Math.Min(rows, (rowChunk + 2 + visibleRows / RowChunk) * RowChunk);

        // The body starts after the sticky label column, so its visible x range is [left, left + width - labels).
        var xChunk = Math.Floor(left / XChunk);
        var visibleX = Math.Max(0, width - LabelWidth);
        var x0 = Math.Max(0, (xChunk - 1) * XChunk);
        var x1 = (xChunk + 2 + Math.Floor(visibleX / XChunk)) * XChunk;

        var window = new RenderWindow(rowStart, rowEnd, x0, x1);
        if (window != Rendered.Peek())
        {
            Rendered.Value = window;
        }
    }

    /// <summary>Changes the zoom keeping the time at the centre of the screen where it was. Returns the new scrollLeft.</summary>
    public double SetZoom(int index)
    {
        var (left, top, width, height) = _viewport;
        var centreX = left + (width - LabelWidth) / 2;
        var centre = Origin + TimeSpan.FromHours(centreX / Zooms[ZoomIndex.Peek()].PxPerHour);
        var newLeft = Math.Max(0, (centre - Origin).TotalHours * Zooms[index].PxPerHour - (width - LabelWidth) / 2);

        // Window first, at the new scale, so nothing renders at the old window's pixels.
        _viewport = (newLeft, top, width, height);
        ZoomIndex.Value = index;
        Rendered.Value = default;
        OnScroll(newLeft, top, width, height);
        return newLeft;
    }

    // ---- what is on screen ------------------------------------------------------------------------

    public IReadOnlyList<int> VisibleRows()
    {
        var w = Rendered.Value;
        var rows = new int[Math.Max(0, w.RowEnd - w.RowStart)];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = w.RowStart + i;
        }

        return rows;
    }

    public IReadOnlyList<Bar> VisibleBars()
    {
        var sw = Stopwatch.StartNew();
        var w = Rendered.Value;
        _ = Revision.Value;
        var zoom = ZoomIndex.Value;
        var pph = PxPerHour;
        var critical = ShowCritical.Value;
        var selected = Selected.Value;
        var from = Origin + TimeSpan.FromHours(w.X0 / pph);
        var to = Origin + TimeSpan.FromHours(w.X1 / pph);

        var bars = new List<Bar>(256);
        for (var r = w.RowStart; r < w.RowEnd; r++)
        {
            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                var x = X(e.Start);
                var width = Math.Max(3, (e.End - e.Start).TotalHours * pph);
                var y = r * RowHeight + 6;
                var classes = "bar step-" + (e.Id % 4) // the demo's jobs are four steps; colour by step
                    + (e.Conflict ? " conflict" : "")
                    + (critical ? (e.Critical ? " critical" : " noncritical") : "")
                    + (selected == e.Id ? " selected" : "");
                var key = string.Concat(e.Id.ToString(CultureInfo.InvariantCulture), "|", Fmt(x), "|", Fmt(y), "|", Fmt(width), "|", classes, "|", zoom.ToString(CultureInfo.InvariantCulture));
                if (!_bars.TryGetValue(key, out var bar))
                {
                    bar = new Bar(key, e.Id, x, y, width, classes);
                }

                _nextBars[key] = bar;
                bars.Add(bar);
            }
        }

        (_bars, _nextBars) = (_nextBars, _bars);
        _nextBars.Clear();

        // For the benchmark: how often the bar list is rebuilt, and what that costs in C#.
        _barsCalls++;
        _barsMs += sw.Elapsed.TotalMilliseconds;
        TimelineJs.Report($"{{\"barsCalls\":{_barsCalls},\"barsMsTotal\":{Fmt(_barsMs)},\"barsOnScreen\":{bars.Count}}}");
        return bars;
    }

    private int _barsCalls;
    private double _barsMs;

    public IReadOnlyList<Tick> VisibleTicks()
    {
        var w = Rendered.Value;
        var zoom = Zoom;
        var pph = zoom.PxPerHour;
        var from = Origin + TimeSpan.FromHours(w.X0 / pph);
        var to = Origin + TimeSpan.FromHours(w.X1 / pph);
        var ticks = new List<Tick>();
        AddTicks(ticks, zoom.Major, true, from, to, pph);
        AddTicks(ticks, zoom.Minor, false, from, to, pph);
        (_ticks, _nextTicks) = (_nextTicks, _ticks);
        _nextTicks.Clear();
        return ticks;
    }

    private void AddTicks(List<Tick> ticks, TickUnit unit, bool major, DateTime from, DateTime to, double pph)
    {
        for (var t = Floor(from, unit); t < to; t = Next(t, unit))
        {
            var next = Next(t, unit);
            var x = (t - Origin).TotalHours * pph;
            var label = unit switch
            {
                TickUnit.Hour => t.ToString("HH", CultureInfo.InvariantCulture),
                TickUnit.Day => t.ToString(major ? "dddd d MMMM" : "ddd d", CultureInfo.InvariantCulture),
                TickUnit.Week => (major ? "Week of " : "") + t.ToString("d MMM", CultureInfo.InvariantCulture),
                _ => t.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            };
            var key = (major ? "M" : "m") + t.Ticks.ToString(CultureInfo.InvariantCulture) + "|" + ZoomIndex.Peek();
            if (!_ticks.TryGetValue(key, out var tick))
            {
                tick = new Tick(key, x, (next - t).TotalHours * pph, label, major);
            }

            _nextTicks[key] = tick;
            ticks.Add(tick);
        }
    }

    private static DateTime Floor(DateTime t, TickUnit unit) => unit switch
    {
        TickUnit.Hour => new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0),
        TickUnit.Day => t.Date,
        TickUnit.Week => t.Date.AddDays(-(((int)t.DayOfWeek + 6) % 7)),
        _ => new DateTime(t.Year, t.Month, 1),
    };

    private static DateTime Next(DateTime t, TickUnit unit) => unit switch
    {
        TickUnit.Hour => t.AddHours(1),
        TickUnit.Day => t.AddDays(1),
        TickUnit.Week => t.AddDays(7),
        _ => t.AddMonths(1),
    };

    // ---- changing the schedule --------------------------------------------------------------------

    /// <summary>"id,move|resize,dx,dy" from timeline.mjs: the bar's snapped pixel offset when it was dropped.</summary>
    public void Drop(string message)
    {
        var p = message.Split(',');
        var id = int.Parse(p[0], CultureInfo.InvariantCulture);
        var dx = Num(p[2]);
        var dy = Num(p[3]);
        var e = Schedule.Events[id];
        var shift = TimeSpan.FromMinutes(Math.Round(dx / PxPerHour * 60 / SnapMinutes) * SnapMinutes);

        var sw = Stopwatch.StartNew();
        IReadOnlyCollection<int> changed;
        string what;
        if (p[1] == "resize")
        {
            var end = e.End + shift;
            var work = Schedule.Calendar.WorkBetween(e.Start, end);
            work = TimeSpan.FromMinutes(Math.Max(SnapMinutes, Math.Round(work.TotalMinutes / SnapMinutes) * SnapMinutes));
            changed = Schedule.SetWork(id, work);
            what = $"Resized “{e.Name}” to {work.TotalHours:0.##} h of work";
        }
        else
        {
            var row = Math.Clamp(e.ResourceId + (int)Math.Round(dy / RowHeight), 0, Schedule.Resources.Count - 1);
            changed = Schedule.Move(id, e.Start + shift, row);
            what = $"Moved “{e.Name}” to {Schedule.Resources[row].Name}";
        }

        var engineMs = sw.Elapsed.TotalMilliseconds;
        var horizon = AxisEnd(Schedule.ProjectEnd);
        if (horizon > Horizon.Peek())
        {
            Horizon.Value = horizon;
        }

        Revision.Value = Revision.Peek() + 1;
        var totalMs = sw.Elapsed.TotalMilliseconds;

        LastAction.Value = $"{what}: {changed.Count} event{(changed.Count == 1 ? "" : "s")} changed. Engine {engineMs:0.0} ms, re-render {totalMs - engineMs:0.0} ms.";
        TimelineJs.Report($"{{\"lastEngineMs\":{Fmt(engineMs)},\"lastRenderMs\":{Fmt(totalMs - engineMs)},\"lastChanged\":{changed.Count}}}");
    }

    public void Select(string id) => Selected.Value = int.Parse(id, CultureInfo.InvariantCulture);

    /// <summary>
    /// Shows or hides the critical path. Showing it computes it once (a pass over every event, timed);
    /// while it shows, the engine keeps it current through each drop at the cost of what the drop touched.
    /// </summary>
    public double ToggleCritical()
    {
        var sw = Stopwatch.StartNew();
        var show = !ShowCritical.Peek();
        Schedule.TrackCriticalPath = show;
        var ms = sw.Elapsed.TotalMilliseconds;
        ShowCritical.Value = show;
        return ms;
    }

    private static DateTime AxisEnd(DateTime end)
    {
        var d = end.Date.AddDays(7);
        return d.AddDays((8 - (int)d.DayOfWeek) % 7);
    }

    private static double Num(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    public static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
