namespace Scheduling.Timeline;

// 0.7.0 part 2: what data in and out needs from the timeline, kept small: a refresh after the schedule changed outside the
// timeline (an event source loading and dropping events), and a key that finds this timeline's element on the page. The
// loaders, the external drag, iCalendar and the exports live in their own assemblies (Scheduling.Sources, Scheduling.Ics,
// Scheduling.Export); an app that does not call these carries none of them.
public sealed partial class TimelineModel
{
#if NETWASM
    private static int _instances;

    /// <summary>
    /// 0.7.0 part 2: this timeline's number on the page (its viewport's <c>data-tl</c> attribute), for code outside the
    /// timeline that finds its element: a loader's shimmer, an export, a second timeline.
    /// </summary>
    public int InstanceKey { get; } = ++_instances;
#else
    // 0.10.0: on a server, one count per render (NwUi's RenderLocal), so that two renders at once never share it and each
    // page's numbers start where the browser's first render starts them (hydration keeps data-tl as it is).
    private static readonly NetWasm.UI.RenderLocal<int[]> s_instances = new(() => new int[1]);

    /// <summary>
    /// 0.7.0 part 2: this timeline's number on the page (its viewport's <c>data-tl</c> attribute), for code outside the
    /// timeline that finds its element: a loader's shimmer, an export, a second timeline.
    /// </summary>
    public int InstanceKey { get; } = ++s_instances.Value[0];
#endif

    // 0.9.2: the key timeline.mjs finds this timeline by (its viewport's data-tl), for the calls that must reach it.
    internal string JsKey => _jsKey ??= TimeText.Int(InstanceKey);

    private string? _jsKey;

    /// <summary>
    /// 0.7.0 part 2: the schedule changed outside the timeline (events added, rescheduled or unloaded by an event source, or
    /// by code that called the engine directly): rows, lanes, the axis end, the conflict counts and the bars on screen are
    /// brought up to date, without an animation, a status line or an undo step. The selection loses events that are gone.
    /// </summary>
    public void Refresh() => Refresh(null);

    /// <summary>
    /// 0.7.0 part 2: <see cref="Refresh()"/> when only the events of <paramref name="resources"/> changed (a loader's frame):
    /// only those rows draw their bars again, unless the rows moved or the chart is drawn as an overview.
    /// </summary>
    public void Refresh(IReadOnlyCollection<int>? resources)
    {
        var horizon = AxisEnd(Schedule.ProjectEnd);
        if (horizon > Horizon.Peek())
        {
            Horizon.Value = horizon;
        }

        var moved = EnsureLayout();
        if (moved)
        {
            Rewindow(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
            Layout.Value = Layout.Peek() + 1;
        }

        foreach (var row in _rows.Values)
        {
            if (row.Kind == RowKind.Resource)
            {
                SetIfChanged(row.Conflicts, Schedule.Resources[row.Index].ConflictCount);
            }
        }

        if (Selected.Peek() is int id && ((uint)id >= (uint)Schedule.Events.Count || Schedule.Events[id].IsRemoved))
        {
            ClearSelection();
        }

        if (Schedule.ProjectEnd != _endSeen)
        {
            _endSeen = Schedule.ProjectEnd;
            _ends.Value = _ends.Peek() + 1;
        }

        if (resources is null || moved || OverviewMode)
        {
            Revision.Value = Revision.Peek() + 1;
            return;
        }

        foreach (var r in resources)
        {
            if (_rows.TryGetValue(r, out var row))
            {
                row.Refresh.Value = row.Refresh.Peek() + 1;
            }
        }
    }

    private DateTime _endSeen;

    /// <summary>0.7.0 part 2: the time at body x, snapped as a drag snaps it (to the zoom's step, or the folded axis's).</summary>
    public DateTime SnappedTimeAt(double x) => SnapTime(x);

    /// <summary>0.7.0 part 2: a resource's row in body pixels (its top and height), or (-1, 0) when it has no row.</summary>
    public (int Top, int Height) RowBounds(int resourceId)
    {
        var v = RowOf(resourceId);
        return v < 0 ? (-1, 0) : (_rowTop[v], _rowTop[v + 1] - _rowTop[v]);
    }

    /// <summary>0.7.0 part 2: the time across the screen now (the chart's left and right edges), as last scrolled or zoomed.</summary>
    public (DateTime Start, DateTime End) VisibleTime
    {
        get
        {
            var (left, _, width, _) = _viewport;
            return (TimeAt(left), TimeAt(left + Math.Max(0, width - GridWidth.Peek())));
        }
    }

    /// <summary>0.7.0 part 2: the time the rendered window covers (the screen and a margin of up to a chunk each side), as last rendered.</summary>
    public (DateTime Start, DateTime End) RenderedTime
    {
        get
        {
            var w = Rendered.Peek();
            return (TimeAt(w.X0), TimeAt(w.X1));
        }
    }
}
