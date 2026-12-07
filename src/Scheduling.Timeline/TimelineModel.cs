using System.Diagnostics;
using System.Globalization;
using System.Text;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

/// <summary>A zoom level: how many pixels an hour is, and what the header's two rows count in.</summary>
public sealed record Zoom(string Name, double PxPerHour, TickUnit Minor, TickUnit Major);

public enum TickUnit { Hour, Day, Week, Month }

/// <summary>The rendered window: rows [RowStart, RowEnd) and body pixels [X0, X1). Quantized, so equal most frames.</summary>
public readonly record struct RenderWindow(int RowStart, int RowEnd, double X0, double X1);

/// <summary>
/// One bar on screen, positioned inside its row. The key is everything visible about it, so it changes
/// exactly when the bar must; where the row itself is does not count, so a row that moves keeps its bars.
/// </summary>
public sealed record Bar(string Key, int Id, double X, double Y, double Width, string Classes);

/// <summary>
/// One resource row on screen. The same instance for as long as the row stays in the rendered window,
/// so its bars are not rebuilt when a row above it grows: only its position, a signal, changes.
/// </summary>
public sealed class Row(int index, int top, int height, int lanes)
{
    public int Index { get; } = index;

    public Signal<int> Top { get; } = new(top);

    public Signal<int> Height { get; } = new(height);

    public Signal<int> Lanes { get; } = new(lanes);

    internal Dictionary<string, Bar> Bars = new(), NextBars = new();
}

public sealed record Tick(string Key, double X, double Width, string Label, bool Major);

/// <summary>How a timeline shows its events.</summary>
public sealed class TimelineOptions
{
    /// <summary>
    /// Which of the four bar colours (0-3: the --tl-step-0 to --tl-step-3 tokens) an event takes; by
    /// default all take the first. A demo colours by step, an app perhaps by status or by project.
    /// </summary>
    public Func<ScheduledEvent, int> ColourOf { get; init; } = _ => 0;
}

/// <summary>
/// What the timeline shows, in C#: zoom, the rendered window, the selection, and the geometry that
/// turns events into bars. The view renders from it; timeline.mjs feeds it scroll positions and drops.
/// </summary>
public sealed class TimelineModel
{
    /// <summary>A row with one lane; each further lane adds <see cref="LaneHeight"/>.</summary>
    public const int RowHeight = 36;
    public const int LaneHeight = 28;
    private const int RowPadding = 6;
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
    private Dictionary<string, Tick> _ticks = new(), _nextTicks = new();
    private Dictionary<int, Row> _rows = new(), _nextRows = new();

    // Row r spans [_rowTop[r], _rowTop[r + 1]): rows grow with their lanes, so position is a prefix sum,
    // rebuilt when the engine says a lane count changed.
    private int[] _rowTop = [0];
    private int _layoutVersion = -1;
    private (double Left, double Top, double Width, double Height) _viewport;

    public TimelineModel(Schedule schedule, TimelineOptions? options = null)
    {
        Options = options ?? new TimelineOptions();
        Schedule = schedule;
        History = new EditHistory(schedule);
        Origin = schedule.ProjectStart.Date;
        // The axis runs to a week past the end, whole weeks; moves can push the end later, so it grows.
        Horizon = new Signal<DateTime>(AxisEnd(schedule.ProjectEnd));
        EnsureLayout();
    }

    public Schedule Schedule { get; }

    public TimelineOptions Options { get; }

    /// <summary>Every drop goes through it, so it can be undone.</summary>
    public EditHistory History { get; }

    /// <summary>Time at x = 0.</summary>
    public DateTime Origin { get; }

    public Signal<DateTime> Horizon { get; }

    public Signal<int> ZoomIndex { get; } = new(1);

    public Signal<RenderWindow> Rendered { get; } = new(default);

    /// <summary>Touched after the engine changes events: everything that reads it recomputes.</summary>
    public Signal<int> Revision { get; } = new(0);

    /// <summary>Touched when row heights change (a resource gained or lost a lane).</summary>
    public Signal<int> Layout { get; } = new(0);

    public Signal<int?> Selected { get; } = new(null);

    public Signal<bool> ShowCritical { get; } = new(false);

    public Signal<bool> ShowDependencies { get; } = new(true);

    public Signal<string> LastAction { get; } = new("Drag a bar to move it (up and down changes the resource), drag its right edge to change its work.");

    public Zoom Zoom => Zooms[ZoomIndex.Value];

    public double PxPerHour => Zoom.PxPerHour;

    public double Width => (Horizon.Value - Origin).TotalHours * PxPerHour;

    public double Height
    {
        get
        {
            _ = Layout.Value;
            return _rowTop[^1];
        }
    }

    public int RowTop(int row) => _rowTop[row];

    /// <summary>The row at body y (clamped to the first and last row).</summary>
    public int RowAt(double y)
    {
        int lo = 0, hi = Schedule.Resources.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) >> 1;
            if (_rowTop[mid] <= y)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return Math.Max(0, lo);
    }

    /// <summary>Rebuilds row positions if a lane count changed. Returns whether it did.</summary>
    private bool EnsureLayout()
    {
        if (Schedule.LayoutVersion == _layoutVersion)
        {
            return false;
        }

        var resources = Schedule.Resources;
        var tops = new int[resources.Count + 1];
        for (var r = 0; r < resources.Count; r++)
        {
            tops[r + 1] = tops[r] + RowHeight + (resources[r].LaneCount - 1) * LaneHeight;
        }

        _rowTop = tops;
        _layoutVersion = Schedule.LayoutVersion;
        foreach (var row in _rows.Values)
        {
            SetIfChanged(row.Top, tops[row.Index]);
            SetIfChanged(row.Height, tops[row.Index + 1] - tops[row.Index]);
            SetIfChanged(row.Lanes, resources[row.Index].LaneCount);
        }

        return true;
    }

    private static void SetIfChanged(Signal<int> signal, int value)
    {
        if (signal.Peek() != value)
        {
            signal.Value = value;
        }
    }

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
        // Rows have their own heights, so the last visible row is looked up rather than counted.
        var rows = Schedule.Resources.Count;
        var rowChunk = RowAt(top) / RowChunk;
        var lastChunk = Math.Max(rowChunk, RowAt(top + Math.Max(0, height - HeaderHeight)) / RowChunk);
        var rowStart = Math.Max(0, (rowChunk - 1) * RowChunk);
        var rowEnd = Math.Min(rows, (lastChunk + 2) * RowChunk);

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

    private int Colour(ScheduledEvent e) => Options.ColourOf(e) & 3;

    /// <summary>Changes the zoom keeping the time at the centre of the screen where it was.</summary>
    public void ZoomTo(int index) => TimelineJs.ScrollToLeft(SetZoom(index));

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

    public IReadOnlyList<Row> VisibleRows()
    {
        var w = Rendered.Value;
        var rows = new List<Row>(Math.Max(0, w.RowEnd - w.RowStart));
        for (var r = w.RowStart; r < w.RowEnd; r++)
        {
            if (!_rows.TryGetValue(r, out var row))
            {
                row = new Row(r, _rowTop[r], _rowTop[r + 1] - _rowTop[r], Schedule.Resources[r].LaneCount);
            }

            _nextRows[r] = row;
            rows.Add(row);
        }

        (_rows, _nextRows) = (_nextRows, _rows);
        _nextRows.Clear();
        _windowCalls++;
        return rows;
    }

    /// <summary>
    /// Zoomed out to Weeks, about a thousand bars are on screen, too small to drag or read: they are
    /// drawn on a canvas (<see cref="OverviewRects"/>) instead of being elements.
    /// </summary>
    public bool OverviewMode => Zoom.PxPerHour < 6;

    /// <summary>The bars of one row inside the rendered window, y relative to the row.</summary>
    public IReadOnlyList<Bar> BarsIn(Row row)
    {
        var sw = Stopwatch.StartNew();
        var w = Rendered.Value;
        _ = Revision.Value;
        var zoom = ZoomIndex.Value;
        if (OverviewMode)
        {
            row.Bars.Clear();
            return Array.Empty<Bar>();
        }

        var pph = PxPerHour;
        var critical = ShowCritical.Value;
        var selected = Selected.Value;
        var from = Origin + TimeSpan.FromHours(w.X0 / pph);
        var to = Origin + TimeSpan.FromHours(w.X1 / pph);

        var bars = new List<Bar>();
        _hits.Clear();
        Schedule.EventsInWindow(row.Index, from, to, _hits);
        foreach (var e in _hits)
        {
            var x = X(e.Start);
            var width = Math.Max(3, (e.End - e.Start).TotalHours * pph);
            var y = RowPadding + e.Lane * LaneHeight;
            var classes = "bar step-" + Colour(e)
                + (e.Conflict ? " conflict" : "")
                + (critical ? (e.Critical ? " critical" : " noncritical") : "")
                + (selected == e.Id ? " selected" : "");
            var key = string.Concat(e.Id.ToString(CultureInfo.InvariantCulture), "|", Fmt(x), "|", Fmt(y), "|", Fmt(width), "|", classes, "|", zoom.ToString(CultureInfo.InvariantCulture));
            if (!row.Bars.TryGetValue(key, out var bar))
            {
                bar = new Bar(key, e.Id, x, y, width, classes);
            }

            row.NextBars[key] = bar;
            bars.Add(bar);
        }

        (row.Bars, row.NextBars) = (row.NextBars, row.Bars);
        row.NextBars.Clear();

        // For the benchmark: how many times the rendered window changed, and what building bars cost in C#.
        _barsMs += sw.Elapsed.TotalMilliseconds;
        TimelineJs.Report($"{{\"barsCalls\":{_windowCalls},\"barsMsTotal\":{Fmt(_barsMs)}}}");
        return bars;
    }

    private int _windowCalls;

    /// <summary>Flags in <see cref="OverviewRects"/>; the low two bits are the step colour.</summary>
    private const int FlagConflict = 4, FlagDimmed = 8, FlagCritical = 16, FlagSelected = 32;

    /// <summary>
    /// The rendered window's bars for the canvas, five numbers each: x, y (body pixels), width, flags,
    /// event id. Empty unless <see cref="OverviewMode"/>.
    /// </summary>
    public double[] OverviewRects()
    {
        var sw = Stopwatch.StartNew();
        var w = Rendered.Value;
        _ = Revision.Value;
        _ = ZoomIndex.Value;
        var critical = ShowCritical.Value;
        var selected = Selected.Value;
        if (!OverviewMode)
        {
            return Array.Empty<double>();
        }

        var pph = PxPerHour;
        var from = Origin + TimeSpan.FromHours(w.X0 / pph);
        var to = Origin + TimeSpan.FromHours(w.X1 / pph);
        var rects = new List<double>(5 * 1024);
        for (var r = w.RowStart; r < w.RowEnd; r++)
        {
            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                var flags = Colour(e)
                    | (e.Conflict ? FlagConflict : 0)
                    | (critical ? (e.Critical ? FlagCritical : FlagDimmed) : 0)
                    | (selected == e.Id ? FlagSelected : 0);
                rects.Add(Math.Round(X(e.Start)));
                rects.Add(_rowTop[r] + RowPadding + e.Lane * LaneHeight);
                rects.Add(Math.Max(2, Math.Round((e.End - e.Start).TotalHours * pph)));
                rects.Add(flags);
                rects.Add(e.Id);
            }
        }

        var result = rects.ToArray();
        _barsMs += sw.Elapsed.TotalMilliseconds;
        TimelineJs.Report($"{{\"barsCalls\":{_windowCalls},\"barsMsTotal\":{Fmt(_barsMs)}}}");
        return result;
    }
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

    // ---- dependency lines -------------------------------------------------------------------------

    private readonly HashSet<int> _visible = new();
    private readonly StringBuilder _path = new();

    /// <summary>
    /// One SVG path for every dependency with an end in the rendered window: from the end of the
    /// predecessor to the start of the successor, with an arrowhead. One element whatever the count, so
    /// the lines cost a string and an attribute, not a node each.
    /// </summary>
    public string DependencyPath()
    {
        // Revision, not Layout: an edit that changes the layout bumps both, Layout first, and reading
        // only the later one draws the lines once per edit instead of twice.
        var w = Rendered.Value;
        _ = Revision.Value;
        if (!DependenciesDrawn || w.RowEnd <= w.RowStart)
        {
            return "";
        }

        var from = Origin + TimeSpan.FromHours(w.X0 / PxPerHour);
        var to = Origin + TimeSpan.FromHours(w.X1 / PxPerHour);
        _visible.Clear();
        for (var r = w.RowStart; r < w.RowEnd; r++)
        {
            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                _visible.Add(e.Id);
            }
        }

        _path.Clear();
        foreach (var id in _visible)
        {
            foreach (var d in Schedule.SuccessorsOf(id))
            {
                AppendLink(_path, d.From, d.To);
            }

            foreach (var d in Schedule.PredecessorsOf(id))
            {
                if (!_visible.Contains(d.From))
                {
                    AppendLink(_path, d.From, d.To);
                }
            }
        }

        return _path.ToString();
    }

    /// <summary>The selected event's own dependencies, drawn again on top in the accent colour.</summary>
    public string SelectedDependencyPath()
    {
        _ = Revision.Value;
        if (Selected.Value is not int id || !DependenciesDrawn)
        {
            return "";
        }

        var path = new StringBuilder();
        foreach (var d in Schedule.PredecessorsOf(id))
        {
            AppendLink(path, d.From, d.To);
        }

        foreach (var d in Schedule.SuccessorsOf(id))
        {
            AppendLink(path, d.From, d.To);
        }

        return path.ToString();
    }

    /// <summary>
    /// At Weeks zoom about a thousand bars are on screen and their lines are a grey wash that costs
    /// frames to repaint; they are drawn from Days zoom in.
    /// </summary>
    public bool DependenciesDrawn => ShowDependencies.Value && Zoom.PxPerHour >= 6;

    private double MiddleY(ScheduledEvent e) => _rowTop[e.ResourceId] + RowPadding + e.Lane * LaneHeight + 12;

    private void AppendLink(StringBuilder path, int fromId, int toId)
    {
        var a = Schedule.Events[fromId];
        var b = Schedule.Events[toId];
        var (x1, y1) = (X(a.End), MiddleY(a));
        var (x2, y2) = (X(b.Start), MiddleY(b));
        const double stub = 8;
        if (x2 - x1 >= 2 * stub)
        {
            // Out of the end, down (or up) beside it, along to the start.
            path.Append('M').Append(F(x1)).Append(',').Append(F(y1))
                .Append('H').Append(F(x1 + stub))
                .Append('V').Append(F(y2))
                .Append('H').Append(F(x2));
        }
        else
        {
            // The successor starts too soon after (or before) the end to turn in between: go round, through
            // the gap between the two bars' lanes.
            var between = y2 >= y1 ? y1 + LaneHeight / 2.0 : y1 - LaneHeight / 2.0;
            path.Append('M').Append(F(x1)).Append(',').Append(F(y1))
                .Append('h').Append(F(stub))
                .Append('V').Append(F(between))
                .Append('H').Append(F(x2 - stub))
                .Append('V').Append(F(y2))
                .Append('H').Append(F(x2));
        }

        path.Append('M').Append(F(x2 - 5)).Append(',').Append(F(y2 - 4))
            .Append('L').Append(F(x2)).Append(',').Append(F(y2))
            .Append('L').Append(F(x2 - 5)).Append(',').Append(F(y2 + 4));
    }

    // Whole pixels: formatting doubles was most of the cost of the path.
    private static int F(double v) => (int)Math.Round(v);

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
            var work = Schedule.CalendarOf(e).WorkBetween(e.Start, end);
            work = TimeSpan.FromMinutes(Math.Max(SnapMinutes, Math.Round(work.TotalMinutes / SnapMinutes) * SnapMinutes));
            changed = History.SetWork(id, work);
            what = $"Resized “{e.Name}” to {work.TotalHours:0.##} h of work";
        }
        else
        {
            // The row under the middle of the bar where it was let go.
            var middle = _rowTop[e.ResourceId] + RowPadding + e.Lane * LaneHeight + 12 + dy;
            var row = RowAt(middle);
            changed = History.Move(id, e.Start + shift, row);
            what = $"Moved “{e.Name}” to {Schedule.Resources[row].Name}";
        }

        AfterEdit(changed, what, sw);
    }

    /// <summary>Delays events until none overlaps another on its resource; one undo takes it back.</summary>
    public void Level()
    {
        var sw = Stopwatch.StartNew();
        var endBefore = Schedule.ProjectEnd;
        var conflicts = Schedule.ConflictCount;
        var delayed = History.Level();
        var what = delayed.Count == 0
            ? "Nothing overlaps: nothing to level"
            : string.Create(CultureInfo.InvariantCulture,
                $"Levelled {conflicts:N0} overlapping events by delaying {delayed.Count:N0}; the project ends {Schedule.ProjectEnd:ddd d MMM HH:mm} (was {endBefore:ddd d MMM HH:mm})");
        AfterEdit(delayed, what, sw);
    }

    /// <summary>Undoes the last drop (Ctrl+Z).</summary>
    public void Undo()
    {
        var label = History.NextUndo;
        if (label is null)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        AfterEdit(History.Undo(), "Undid “" + label + "”", sw);
    }

    /// <summary>Applies again the last drop undone (Ctrl+Shift+Z or Ctrl+Y).</summary>
    public void Redo()
    {
        var label = History.NextRedo;
        if (label is null)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        AfterEdit(History.Redo(), "Redid “" + label + "”", sw);
    }

    /// <summary>A keyboard command from timeline.mjs.</summary>
    public void Command(string command)
    {
        switch (command)
        {
            case "undo":
                Undo();
                break;
            case "redo":
                Redo();
                break;
        }
    }

    /// <summary>After the engine changed events: grow the axis, lay rows out again if lanes changed, re-render.</summary>
    private void AfterEdit(IReadOnlyCollection<int> changed, string what, Stopwatch sw)
    {
        var engineMs = sw.Elapsed.TotalMilliseconds;
        var horizon = AxisEnd(Schedule.ProjectEnd);
        if (horizon > Horizon.Peek())
        {
            Horizon.Value = horizon;
        }

        if (EnsureLayout())
        {
            // Rows below a grown row moved: the rows on screen are found again at the new heights.
            OnScroll(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
            Layout.Value = Layout.Peek() + 1;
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
