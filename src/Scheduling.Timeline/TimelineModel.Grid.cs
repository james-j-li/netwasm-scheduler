using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// The resource grid on the left: its columns, their widths, the pane's width, and the Load cells.
public sealed partial class TimelineModel
{
    private const int MinGridWidth = 120;

    private readonly Dictionary<string, Signal<int>> _columnWidths = new(StringComparer.Ordinal);
    private EventLayout _eventLayout;

    /// <summary>The grid's columns: <see cref="TimelineOptions.Columns"/>, or the one Name column of 0.4.</summary>
    public IReadOnlyList<TimelineColumn> Columns { get; private set; } = [];

    /// <summary>The grid pane's width in pixels (the sum of the columns at first; dragging the pane's edge changes it).</summary>
    public Signal<int> GridWidth { get; } = new(LabelWidth);

    /// <summary>How rows place overlapping events; change it with <see cref="SetLayout"/>.</summary>
    public Signal<EventLayout> EventLayout { get; } = new(Timeline.EventLayout.Stack);

    /// <summary>Touched by <see cref="RefreshGrid"/>: the grid's cells read their values again.</summary>
    public Signal<int> GridRevision { get; } = new(0);

    private void InitGrid()
    {
        Columns = Options.Columns is { Count: > 0 } columns ? columns : [TimelineColumn.Name()];
        var total = 0;
        foreach (var c in Columns)
        {
            _columnWidths[c.Id] = new Signal<int>(Math.Max(c.MinWidth, c.Width));
            total += Math.Max(c.MinWidth, c.Width);
        }

        GridWidth.Value = total;
        _eventLayout = Options.Layout;
        EventLayout.Value = Options.Layout;
    }

    /// <summary>The column with this id, or null.</summary>
    public TimelineColumn? ColumnById(string id)
    {
        foreach (var c in Columns)
        {
            if (c.Id == id)
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>A column's width in pixels (a signal: set it through <see cref="SetColumnWidth"/>).</summary>
    public Signal<int> ColumnWidth(string id) => _columnWidths.TryGetValue(id, out var w) ? w : new Signal<int>(0);

    /// <summary>
    /// Sets a column's width (not below its <see cref="TimelineColumn.MinWidth"/>). The pane grows or
    /// shrinks by the same amount, within its limits.
    /// </summary>
    public void SetColumnWidth(string id, int px)
    {
        if (ColumnById(id) is not { } column)
        {
            return;
        }

        var width = _columnWidths[id];
        px = Math.Max(column.MinWidth, px);
        var delta = px - width.Peek();
        if (delta == 0)
        {
            return;
        }

        width.Value = px;
        SetGridWidth(GridWidth.Peek() + delta);
    }

    /// <summary>Sets the grid pane's width: at least 120 px, at most 60% of the timeline's width on screen.</summary>
    public void SetGridWidth(int px)
    {
        var max = _viewport.Width > 0 ? (int)(_viewport.Width * 0.6) : int.MaxValue;
        px = Math.Max(MinGridWidth, Math.Min(px, Math.Max(MinGridWidth, max)));
        if (px != GridWidth.Peek())
        {
            GridWidth.Value = px;
            OnScroll(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
        }
    }

    /// <summary>The grid's cells read their values again (after the data behind a column changed), and the rows are filtered and sorted again.</summary>
    public void RefreshGrid()
    {
        GridRevision.Value = GridRevision.Peek() + 1;
        RebuildRows(animate: false);
    }

    /// <summary>Changes how rows place overlapping events; rows are laid out again.</summary>
    public void SetLayout(EventLayout layout)
    {
        if (layout == _eventLayout)
        {
            return;
        }

        _eventLayout = layout;
        EventLayout.Value = layout;
        LayoutRows();
        OnScroll(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
        Layout.Value = Layout.Peek() + 1;
        Revision.Value = Revision.Peek() + 1;
    }

    // ---- Load cells -----------------------------------------------------------------------------------

    private RenderWindow _loadWindow;
    private int _loadRevision = -1;
    private readonly Dictionary<int, ResourceLoad> _loads = new();

    /// <summary>
    /// A resource's load over the rendered time range: the work booked against the working time there.
    /// Computed only for the rows asked (those on screen), again when the window moves a chunk or the
    /// schedule changes.
    /// </summary>
    public ResourceLoad LoadIn(int resourceId)
    {
        var w = Rendered.Value;
        var revision = Revision.Value;
        if (revision != _loadRevision || w.RowStart != _loadWindow.RowStart || w.X0 != _loadWindow.X0 || w.X1 != _loadWindow.X1)
        {
            _loads.Clear();
            (_loadWindow, _loadRevision) = (w, revision);
        }

        if (!_loads.TryGetValue(resourceId, out var load))
        {
            // The visible part of the window, not its margins: what the reader sees is what is counted.
            var left = Math.Max(w.X0, _viewport.Left);
            var right = Math.Min(w.X1, _viewport.Left + Math.Max(0, _viewport.Width - GridWidth.Peek()));
            if (right <= left)
            {
                (left, right) = (w.X0, w.X1);
            }

            _loads[resourceId] = load = Schedule.LoadOf(resourceId, TimeAt(left), TimeAt(right));
        }

        return load;
    }

    /// <summary>A Load cell's numbers: booked within the available part (0-100), the over-booked part (0-100 of the track), and the label.</summary>
    public (int Fill, int Over, string Label) LoadCell(int resourceId)
    {
        var load = LoadIn(resourceId);
        if (load.Available.Ticks == 0)
        {
            return (0, 0, load.Booked.Ticks > 0 ? "off" : "–");
        }

        var ratio = load.Ratio;
        var pct = (int)Math.Round(ratio * 100);
        // The track is 100% wide at full load; past it, the over part takes the end of the track.
        if (ratio <= 1)
        {
            return (pct, 0, pct.ToString(CultureInfo.InvariantCulture) + "%");
        }

        var over = (int)Math.Round(100 * (ratio - 1) / ratio);
        return (100 - over, over, pct.ToString(CultureInfo.InvariantCulture) + "%");
    }

    // ---- group load strips --------------------------------------------------------------------------

    private readonly Dictionary<int, string> _groupLoads = new();
    private RenderWindow _groupLoadWindow;
    private int _groupLoadRevision = -1, _groupLoadRows = -1;

    /// <summary>
    /// A group header's load strip: one cell per minor tick across the rendered window, its shade the
    /// group's booked work over its available time there (over-booked in the conflict tint). One element
    /// with a gradient, not an element per cell.
    /// </summary>
    public string GroupLoadStyle(Row row)
    {
        var w = Rendered.Value;
        var revision = Revision.Value;
        var rows = RowList.Value;
        if (OverviewMode || row.Kind != RowKind.Group || GroupBy.Peek() is not { } groupBy)
        {
            return "display:none";
        }

        if (revision != _groupLoadRevision || rows != _groupLoadRows || w.X0 != _groupLoadWindow.X0 || w.X1 != _groupLoadWindow.X1)
        {
            _groupLoads.Clear();
            (_groupLoadWindow, _groupLoadRevision, _groupLoadRows) = (w, revision, rows);
        }

        if (_groupLoads.TryGetValue(row.GroupId, out var style))
        {
            return style;
        }

        // Cell boundaries: one per minor tick (at most 400).
        var unit = Zoom.Minor;
        var from = Floor(TimeAt(w.X0), unit);
        var to = TimeAt(w.X1);
        var edges = new DateTime[401];
        var cells = 0;
        edges[0] = from;
        while (cells < 400 && edges[cells] < to)
        {
            edges[cells + 1] = Next(edges[cells], unit);
            cells++;
        }

        // Booked and available hours per cell over the group's resources that pass the filters (folded or
        // not). Available time is worked out once per calendar.
        var booked = new double[cells];
        var available = new double[cells];
        var standard = new double[cells];
        var standardDone = false;
        var own = new double[cells];
        for (var r = 0; r < _resPass.Length; r++)
        {
            if (!_resPass[r] || !string.Equals(groupBy(Schedule.Resources[r]) ?? "", row.Group, StringComparison.Ordinal))
            {
                continue;
            }

            var calendar = Schedule.Resources[r].Calendar ?? Schedule.Calendar;
            var avail = own;
            if (calendar == Schedule.Calendar)
            {
                avail = standard;
                if (!standardDone)
                {
                    FillAvailable(calendar, edges, standard);
                    standardDone = true;
                }
            }
            else
            {
                FillAvailable(calendar, edges, own);
            }

            for (var i = 0; i < cells; i++)
            {
                available[i] += avail[i];
            }

            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                if (e.End <= e.Start)
                {
                    continue;
                }

                // The first cell the event touches, by search; then along while it lasts.
                int lo = 0, hi = cells;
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
                    booked[i] += calendar.WorkBetween(e.Start > edges[i] ? e.Start : edges[i], e.End < edges[i + 1] ? e.End : edges[i + 1]).TotalHours;
                }
            }
        }

        var x0 = F(X(from));
        var sb = new System.Text.StringBuilder("left:").Append(x0).Append("px;width:")
            .Append(F(X(edges[cells])) - x0).Append("px;background-image:linear-gradient(to right");
        var shaded = false;
        for (var i = 0; i < cells; i++)
        {
            var level = LoadLevel(booked[i], available[i]);
            var a = F(X(edges[i])) - x0;
            // Neighbouring cells of the same shade make one stop pair, so a quiet range costs little.
            while (i + 1 < cells && LoadLevel(booked[i + 1], available[i + 1]) == level)
            {
                i++;
            }

            shaded |= level > 0;
            sb.Append(level == 0 ? ",transparent " : level == 5 ? ",var(--tl-load-over) " : ",var(--tl-load-" + level.ToString(CultureInfo.InvariantCulture) + ") ")
                .Append(a).Append("px ").Append(F(X(edges[i + 1])) - x0).Append("px");
        }

        style = shaded ? sb.Append(')').ToString() : "display:none";
        _groupLoads[row.GroupId] = style;
        return style;
    }

    private static void FillAvailable(WorkCalendar calendar, DateTime[] edges, double[] into)
    {
        for (var i = 0; i < into.Length; i++)
        {
            into[i] = calendar.WorkBetween(edges[i], edges[i + 1]).TotalHours;
        }
    }

    /// <summary>0 for nothing booked, 1-4 by quarters of the time available, 5 over-booked.</summary>
    private static int LoadLevel(double booked, double available) =>
        booked <= 0 ? 0 : available <= 0 || booked > available * 1.0001 ? 5 : Math.Max(1, (int)Math.Ceiling(4 * booked / available));
}
