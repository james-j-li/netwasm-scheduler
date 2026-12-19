using System.Diagnostics;
using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// The rows are a view of the resources: filtered, sorted, grouped or folded into a tree. Every mapping
// between a y position and a resource goes through this list; the engine never sees it.
public sealed partial class TimelineModel
{
    // View row v shows resource _viewRes[v], or (when that is -1) the header of group _viewGroup[v].
    // _rowOfRes maps back: -1 for a resource that has no row (filtered out, or folded away).
    private int[] _viewRes = [];
    private int[] _viewGroup = [];
    private int[] _viewLevel = [];
    private int[] _viewCount = [];
    private bool[] _viewParent = [];
    private int[] _rowOfRes = [];

    // The resource rows only, in view order, and each resource's place among them (-1 without a row):
    // what moving up or down a row, and pasting rows apart, count in.
    private int[] _resOrder = [];
    private int[] _resPos = [];

    // Whether each resource passes the resource filter (a resource folded away still passes).
    private bool[] _resPass = [];
    private int _passCount;
    private int _rowsBuiltFor = -1;

    private readonly Dictionary<string, int> _groupIds = new(StringComparer.Ordinal);
    private readonly List<string> _groupNamesById = new();
    private readonly List<int> _shownGroups = new();
    private readonly HashSet<int> _collapsedGroups = new();
    private readonly HashSet<int> _collapsedNodes = new();
    private readonly Signal<int> _rowInputs = new(0);
    private string? _filterText;

    /// <summary>Touched when the row list was built again (a filter, a sort, a fold, grouping).</summary>
    public Signal<int> RowList { get; } = new(0);

    /// <summary>Resources for which this returns false have no row (and their events no bars). Null shows every resource.</summary>
    public Signal<Func<Resource, bool>?> ResourceFilter { get; } = new(null);

    /// <summary>Events for which this returns false are hidden or dimmed (<see cref="FilterMode"/>). Null shows every event.</summary>
    public Signal<Func<ScheduledEvent, bool>?> EventFilter { get; } = new(null);

    /// <summary>What <see cref="EventFilter"/> does to the events it filters out: hide them (the default) or draw them faint.</summary>
    public Signal<FilterMode> FilterMode { get; } = new(Timeline.FilterMode.Hide);

    /// <summary>Puts each resource under a group header with this name; null (the default) has no groups. <see cref="ParentOf"/> wins over it.</summary>
    public Signal<Func<Resource, string>?> GroupBy { get; }

    /// <summary>The resource each resource sits under in a tree (null at the top); null (the default) has no tree.</summary>
    public Signal<Func<Resource, int?>?> ParentOf { get; }

    /// <summary>The column the rows are sorted by (null: in resource order).</summary>
    public Signal<string?> SortColumn { get; } = new(null);

    /// <summary>The order of <see cref="SortColumn"/>.</summary>
    public Signal<SortDirection> SortDirection { get; } = new(Timeline.SortDirection.None);

    /// <summary>The resource text filter (<see cref="FilterResources"/>), or null.</summary>
    public string? FilterText => _filterText;

    /// <summary>How many rows the view has (resources and group headers).</summary>
    public int RowCount => _viewRes.Length;

    /// <summary>How many resources pass the filters (whether or not a fold hides them).</summary>
    public int MatchCount
    {
        get
        {
            _ = RowList.Value;
            return _passCount;
        }
    }

    /// <summary>"1,000 rows", or "120 of 1,000 rows" while a filter hides some: for the grid's corner.</summary>
    public string CountText
    {
        get
        {
            _ = RowList.Value;
            _ = _localeVersion.Value;
            var all = Schedule.ResourceCount;
            return _passCount == all
                ? P(TimelineText.Rows, all, TimeText.Thousands(all))
                : P(TimelineText.RowsOf, all, TimeText.Thousands(_passCount), TimeText.Thousands(all));
        }
    }

    /// <summary>The resource on view row <paramref name="row"/>, or null on a group header (or out of range).</summary>
    public int? ResourceOfRow(int row) => (uint)row < (uint)_viewRes.Length && _viewRes[row] >= 0 ? _viewRes[row] : null;

    /// <summary>0.7.0 part 2 (exports): the name of the group whose header is row <paramref name="row"/>, or null for a resource row.</summary>
    public string? GroupOfRow(int row) => (uint)row < (uint)_viewRes.Length && _viewRes[row] < 0 ? _groupNamesById[_viewGroup[row]] : null;

    /// <summary>0.7.0 part 2 (exports): the depth of row <paramref name="row"/> in a tree (0 at the top).</summary>
    public int LevelOfRow(int row) => (uint)row < (uint)_viewLevel.Length ? _viewLevel[row] : 0;

    /// <summary>0.7.0 part 2 (exports): where row <paramref name="row"/> (in the order shown) is, in body pixels.</summary>
    public (int Top, int Height) RowSpan(int row) => (uint)row < (uint)_viewRes.Length ? (_rowTop[row], _rowTop[row + 1] - _rowTop[row]) : (0, 0);

    /// <summary>The view row of a resource, or -1 when it has no row (filtered out or folded away).</summary>
    public int RowOf(int resourceId) => (uint)resourceId < (uint)_rowOfRes.Length ? _rowOfRes[resourceId] : -1;

    /// <summary>Whether a resource has a row on the timeline now.</summary>
    public bool HasRow(int resourceId) => RowOf(resourceId) >= 0;

    /// <summary>The resource under body y, or null over a group header (or below the last row).</summary>
    public int? ResourceAt(double y) => _viewRes.Length == 0 || y >= _rowTop[^1] ? null : ResourceOfRow(RowAt(y));

    /// <summary>Hides every resource whose name and text cells (Text, Badge and Avatar columns) do not contain <paramref name="text"/>, ignoring case; null or empty shows them all.</summary>
    public void FilterResources(string? text)
    {
        text = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (string.Equals(text, _filterText, StringComparison.Ordinal))
        {
            return;
        }

        _filterText = text;
        _rowInputs.Value = _rowInputs.Peek() + 1;
    }

    /// <summary>Sorts the rows by a column (siblings in a tree, members in a group); <see cref="Timeline.SortDirection.None"/> or an unknown column puts them back in resource order.</summary>
    public void Sort(string? columnId, SortDirection direction)
    {
        if (columnId is null || direction == Timeline.SortDirection.None || ColumnById(columnId) is not { CanSort: true })
        {
            (columnId, direction) = (null, Timeline.SortDirection.None);
        }

        if (SortColumn.Peek() == columnId && SortDirection.Peek() == direction)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        _inRowBatch = true;
        SortColumn.Value = columnId;
        SortDirection.Value = direction;
        _inRowBatch = false;
        RebuildRows(animate: true);
        LastSortMs = sw.Elapsed.TotalMilliseconds;
        TimelineJs.Report("{\"lastSortMs\":" + Fmt(LastSortMs) + "}");
    }

    /// <summary>What the last <see cref="Sort"/> took in C#, building the row list again (milliseconds).</summary>
    public double LastSortMs { get; private set; }

    /// <summary>The next sort for a header click: ascending, descending, then off.</summary>
    public void CycleSort(string columnId)
    {
        var next = SortColumn.Peek() != columnId ? Timeline.SortDirection.Ascending
            : SortDirection.Peek() switch
            {
                Timeline.SortDirection.Ascending => Timeline.SortDirection.Descending,
                Timeline.SortDirection.Descending => Timeline.SortDirection.None,
                _ => Timeline.SortDirection.Ascending,
            };
        Sort(columnId, next);
        var column = ColumnById(columnId);
        LastAction.Value = next == Timeline.SortDirection.None
            ? T(TimelineText.RowsOwnOrder)
            : F(next == Timeline.SortDirection.Ascending ? TimelineText.SortedAscending : TimelineText.SortedDescending, column?.Header == "Resource" ? T(TimelineText.Resource) : column?.Header ?? columnId);
    }

    /// <summary>Groups the rows under headers by <paramref name="groupBy"/>; null takes the groups away.</summary>
    public void SetGroupBy(Func<Resource, string>? groupBy)
    {
        if (GroupBy.Peek() != groupBy)
        {
            GroupBy.Value = groupBy;
        }
    }

    /// <summary>Folds a group (its header stays).</summary>
    public void Collapse(string group) => Fold(group, true);

    /// <summary>Unfolds a group.</summary>
    public void Expand(string group) => Fold(group, false);

    /// <summary>Folds a resource's descendants in the tree (<see cref="ParentOf"/>).</summary>
    public void Collapse(int resourceId) => FoldNode(resourceId, true);

    /// <summary>Unfolds a resource's descendants in the tree.</summary>
    public void Expand(int resourceId) => FoldNode(resourceId, false);

    /// <summary>Whether a group is folded.</summary>
    public bool IsCollapsed(string group) => _groupIds.TryGetValue(group, out var gid) && _collapsedGroups.Contains(gid);

    /// <summary>Whether a resource's descendants are folded in the tree.</summary>
    public bool IsCollapsed(int resourceId) => _collapsedNodes.Contains(resourceId);

    /// <summary>Folds every group, or in a tree every resource with children.</summary>
    public void CollapseAll()
    {
        if (ParentOf.Peek() is { } parentOf)
        {
            foreach (var r in Schedule.Resources)
            {
                if (ParentIndex(parentOf, r) is int p)
                {
                    _collapsedNodes.Add(p);
                }
            }
        }
        else
        {
            foreach (var gid in _shownGroups)
            {
                _collapsedGroups.Add(gid);
            }
        }

        RebuildRows(animate: true);
    }

    /// <summary>Unfolds every group and every resource.</summary>
    public void ExpandAll()
    {
        _collapsedGroups.Clear();
        _collapsedNodes.Clear();
        RebuildRows(animate: true);
    }

    private void Fold(string group, bool collapse)
    {
        if (collapse ? _collapsedGroups.Add(GroupId(group)) : _collapsedGroups.Remove(GroupId(group)))
        {
            RebuildRows(animate: true);
        }
    }

    private void FoldNode(int resourceId, bool collapse)
    {
        if (collapse ? _collapsedNodes.Add(resourceId) : _collapsedNodes.Remove(resourceId))
        {
            RebuildRows(animate: true);
        }
    }

    /// <summary>A row's chevron: fold or unfold it.</summary>
    public void ToggleRow(Row row)
    {
        if (row.Kind == RowKind.Group && row.Group is { } g)
        {
            var folding = !_collapsedGroups.Contains(row.GroupId);
            Fold(g, folding);
            LastAction.Value = F(folding ? TimelineText.FoldedGroup : TimelineText.UnfoldedGroup, g, TimeText.Thousands(row.Count.Peek()), Fmt(LastFoldMs));
        }
        else if (row.HasChildren)
        {
            FoldNode(row.Index, !_collapsedNodes.Contains(row.Index));
            LastAction.Value = F(_collapsedNodes.Contains(row.Index) ? TimelineText.FoldedRow : TimelineText.UnfoldedRow, Schedule.Resources[row.Index].Name, Fmt(LastFoldMs));
        }
    }

    /// <summary>Folds or unfolds the row with this key (a resource id, or below zero a group header).</summary>
    public void ToggleRowByKey(int key)
    {
        if (_rows.TryGetValue(key, out var row))
        {
            ToggleRow(row);
        }
    }

    /// <summary>What the last fold, filter or sort took to build the row list again (milliseconds, C#).</summary>
    public double LastFoldMs { get; private set; }

    /// <summary>Unfolds whatever hides a resource's row (its group, its ancestors). Returns whether it has a row now.</summary>
    private bool EnsureShown(int resourceId)
    {
        if (HasRow(resourceId))
        {
            return true;
        }

        if ((uint)resourceId >= (uint)_resPass.Length || !_resPass[resourceId])
        {
            return false;
        }

        var changed = false;
        if (ParentOf.Peek() is { } parentOf)
        {
            var seen = 0;
            for (var p = ParentIndex(parentOf, Schedule.Resources[resourceId]); p is int at && seen < 64; p = ParentIndex(parentOf, Schedule.Resources[at]), seen++)
            {
                changed |= _collapsedNodes.Remove(at);
            }
        }
        else if (GroupBy.Peek() is { } groupBy)
        {
            changed |= _collapsedGroups.Remove(GroupId(groupBy(Schedule.Resources[resourceId]) ?? ""));
        }

        if (changed)
        {
            RebuildRows(animate: false);
        }

        return HasRow(resourceId);
    }

    private int? ParentIndex(Func<Resource, int?> parentOf, Resource r) =>
        parentOf(r) is int p && p != r.Id && (uint)p < (uint)Schedule.Resources.Count ? p : null;

    // While Sort sets its two signals the watcher below must not build the rows twice.
    private bool _inRowBatch;

    /// <summary>Builds the rows again whenever one of the signals they come from changes.</summary>
    private void WatchRowInputs()
    {
        var first = true;
        _ = new Effect(() =>
        {
            _ = ResourceFilter.Value;
            _ = GroupBy.Value;
            _ = ParentOf.Value;
            _ = SortColumn.Value;
            _ = SortDirection.Value;
            _ = _rowInputs.Value;
            if (first || _inRowBatch)
            {
                first = false;
                return;
            }

            // Everything RebuildRows reads it peeks at, so this effect follows only the signals above.
            RebuildRows(animate: true);
        });
        _ = new Effect(() =>
        {
            _ = EventFilter.Value;
            _ = FilterMode.Value;
            if (!first)
            {
                Revision.Value = Revision.Peek() + 1;
            }
        });
    }

    /// <summary>
    /// Builds the row list from the filter, the sort, the groups or the tree and the folds; then the row
    /// positions. One pass over the resources and one sort: under a frame for thousands of rows.
    /// </summary>
    private void BuildRows()
    {
        var resources = Schedule.Resources;
        var n = resources.Count;
        var filter = ResourceFilter.Peek();
        var text = _filterText;
        if (_resPass.Length != n)
        {
            _resPass = new bool[n];
            _resPos = new int[n];
            _rowOfRes = new int[n];
        }

        var pass = 0;
        for (var r = 0; r < n; r++)
        {
            var ok = !resources[r].IsRemoved && (filter is null || filter(resources[r])) && (text is null || TextMatches(resources[r], text));
            _resPass[r] = ok;
            pass += ok ? 1 : 0;
        }

        _passCount = pass;
        var order = SortedOrder(n);

        // At most one header per resource, so n * 2 rows is room enough; trimmed at the end.
        var cap = 2 * n;
        var viewRes = new int[cap];
        var viewGroup = new int[cap];
        var viewLevel = new int[cap];
        var viewCount = new int[cap];
        var viewParent = new bool[cap];
        var count = 0;
        _shownGroups.Clear();
        if (ParentOf.Peek() is { } parentOf)
        {
            var parents = new int[n];
            for (var r = 0; r < n; r++)
            {
                parents[r] = ParentIndex(parentOf, resources[r]) ?? -1;
            }

            // A cycle makes the resource that closes it a root.
            for (var r = 0; r < n; r++)
            {
                for (int p = parents[r], steps = 0; p >= 0; p = parents[p], steps++)
                {
                    if (p == r || steps > n)
                    {
                        parents[r] = -1;
                        break;
                    }
                }
            }

            // A resource shows if it passes the filter or a descendant does (the path to a match stays).
            var shows = new bool[n];
            for (var r = 0; r < n; r++)
            {
                for (var at = r; _resPass[r] && at >= 0 && !shows[at]; at = parents[at])
                {
                    shows[at] = true;
                }
            }

            // Children as linked lists in sorted order (built backwards so each list comes out in order).
            var firstChild = new int[n];
            var nextSibling = new int[n];
            Array.Fill(firstChild, -1);
            var rootHead = -1;
            for (var i = n - 1; i >= 0; i--)
            {
                var r = order[i];
                if (!shows[r])
                {
                    continue;
                }

                if (parents[r] < 0)
                {
                    nextSibling[r] = rootHead;
                    rootHead = r;
                }
                else
                {
                    nextSibling[r] = firstChild[parents[r]];
                    firstChild[parents[r]] = r;
                }
            }

            // Depth first, without recursion: a stack of resources and their levels.
            var stack = new int[n];
            var levels = new int[n];
            var top = 0;
            for (var r = rootHead; r >= 0; r = nextSibling[r])
            {
                stack[top] = r;
                top++;
            }

            // The roots went on in order; take them off in order by reversing that part.
            Array.Reverse(stack, 0, top);
            while (top > 0)
            {
                top--;
                var r = stack[top];
                var level = levels[top];
                var hasKids = firstChild[r] >= 0;
                viewRes[count] = r;
                viewGroup[count] = -1;
                viewLevel[count] = level;
                viewParent[count] = hasKids;
                count++;
                if (hasKids && !_collapsedNodes.Contains(r))
                {
                    var from = top;
                    for (var k = firstChild[r]; k >= 0; k = nextSibling[k])
                    {
                        stack[top] = k;
                        levels[top] = level + 1;
                        top++;
                    }

                    Array.Reverse(stack, from, top - from);
                }
            }
        }
        else if (GroupBy.Peek() is { } groupBy)
        {
            // Each resource's group id; the groups in name order; then the members, in sorted order, by a
            // counting pass per group.
            var groupOf = new int[n];
            var sizes = new List<int>();
            for (var r = 0; r < n; r++)
            {
                groupOf[r] = -1;
                if (_resPass[r])
                {
                    var gid = GroupId(groupBy(resources[r]) ?? "");
                    groupOf[r] = gid;
                    while (sizes.Count <= gid)
                    {
                        sizes.Add(0);
                    }

                    if (sizes[gid]++ == 0)
                    {
                        _shownGroups.Add(gid);
                    }
                }
            }

            SortGroups(_shownGroups);
            var startOf = new int[sizes.Count];
            var at = 0;
            foreach (var gid in _shownGroups)
            {
                var collapsed = _collapsedGroups.Contains(gid);
                viewRes[at] = -1;
                viewGroup[at] = gid;
                viewCount[at] = sizes[gid];
                viewParent[at] = true;
                at++;
                startOf[gid] = at;
                at += collapsed ? 0 : sizes[gid];
            }

            count = at;
            foreach (var r in order)
            {
                var gid = groupOf[r];
                if (gid >= 0 && !_collapsedGroups.Contains(gid))
                {
                    var v = startOf[gid]++;
                    viewRes[v] = r;
                    viewGroup[v] = gid;
                    viewLevel[v] = 1;
                }
            }
        }
        else
        {
            foreach (var r in order)
            {
                if (_resPass[r])
                {
                    viewRes[count] = r;
                    viewGroup[count] = -1;
                    count++;
                }
            }
        }

        Array.Resize(ref viewRes, count);
        Array.Resize(ref viewGroup, count);
        Array.Resize(ref viewLevel, count);
        Array.Resize(ref viewCount, count);
        Array.Resize(ref viewParent, count);
        (_viewRes, _viewGroup, _viewLevel, _viewCount, _viewParent) = (viewRes, viewGroup, viewLevel, viewCount, viewParent);
        Array.Fill(_rowOfRes, -1);
        Array.Fill(_resPos, -1);
        var resOrder = new int[count];
        var shown = 0;
        for (var v = 0; v < count; v++)
        {
            if (viewRes[v] >= 0)
            {
                _rowOfRes[viewRes[v]] = v;
                _resPos[viewRes[v]] = shown;
                resOrder[shown++] = viewRes[v];
            }
        }

        Array.Resize(ref resOrder, shown);
        _resOrder = resOrder;
        _rowsBuiltFor = Schedule.ResourceVersion;
    }

    /// <summary>A group's id, stable for as long as the model lives (rows and folds are kept by it).</summary>
    private int GroupId(string name)
    {
        if (!_groupIds.TryGetValue(name, out var gid))
        {
            _groupIds[name] = gid = _groupNamesById.Count;
            _groupNamesById.Add(name);
        }

        return gid;
    }

    /// <summary>Group ids by name, ignoring case (few groups: an insertion sort).</summary>
    private void SortGroups(List<int> ids)
    {
        for (var i = 1; i < ids.Count; i++)
        {
            var x = ids[i];
            var j = i - 1;
            while (j >= 0 && string.Compare(_groupNamesById[ids[j]], _groupNamesById[x], StringComparison.OrdinalIgnoreCase) > 0)
            {
                ids[j + 1] = ids[j];
                j--;
            }

            ids[j + 1] = x;
        }
    }

    /// <summary>Resource ids in the order of the sort (all of them, filtered or not).</summary>
    private int[] SortedOrder(int n)
    {
        var order = new int[n];
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
        }

        var direction = SortDirection.Peek();
        if (direction == Timeline.SortDirection.None || SortColumn.Peek() is not { } id || ColumnById(id) is not { } column)
        {
            return order;
        }

        var sign = direction == Timeline.SortDirection.Descending ? -1 : 1;
        var resources = Schedule.Resources;
        if (column.Compare is { } compare)
        {
            Sorting.By(order, order.Length, (a, b) =>
            {
                var c = compare(resources[a], resources[b]);
                return c != 0 ? sign * c : a.CompareTo(b);
            });
            return order;
        }

        // One key per resource, computed once: the comparisons read arrays.
        if (column.Kind == ColumnKind.Load)
        {
            // Booked over available on screen (the visible part of the rendered window); booked time with
            // none available sorts above every ratio, nothing at all below.
            var keys = new double[n];
            var w = Rendered.Peek();
            var left = Math.Max(w.X0, _viewport.Left);
            var right = Math.Min(w.X1, _viewport.Left + Math.Max(0, _viewport.Width - GridWidth.Peek()));
            if (right <= left)
            {
                (left, right) = (w.X0, Math.Max(w.X1, w.X0 + 1));
            }

            var (from, to) = (TimeAt(left), TimeAt(right));
            for (var i = 0; i < n; i++)
            {
                var load = Schedule.LoadOf(i, from, to);
                keys[i] = load.Available.Ticks > 0 ? load.Ratio : load.Booked.Ticks > 0 ? double.MaxValue : -1;
            }

            Sorting.By(order, order.Length, (a, b) =>
            {
                var c = keys[a].CompareTo(keys[b]);
                return c != 0 ? sign * c : a.CompareTo(b);
            });
        }
        else if (column.Kind == ColumnKind.Number)
        {
            var keys = new double[n];
            for (var i = 0; i < n; i++)
            {
                keys[i] = TimeText.TryNum(CellText(column, resources[i]), out var v) ? v : double.NegativeInfinity;
            }

            Sorting.By(order, order.Length, (a, b) =>
            {
                var c = keys[a].CompareTo(keys[b]);
                return c != 0 ? sign * c : a.CompareTo(b);
            });
        }
        else
        {
            var keys = new string[n];
            for (var i = 0; i < n; i++)
            {
                keys[i] = CellText(column, resources[i]);
            }

            Sorting.By(order, order.Length, (a, b) =>
            {
                var c = string.Compare(keys[a], keys[b], StringComparison.OrdinalIgnoreCase);
                return c != 0 ? sign * c : a.CompareTo(b);
            });
        }

        return order;
    }

    private bool TextMatches(Resource r, string text)
    {
        if (r.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var c in Columns)
        {
            if (c.Kind is ColumnKind.Text or ColumnKind.Badge or ColumnKind.Avatar && c.Value is not null
                && CellText(c, r).Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A cell's text: the column's value, or for Name and Avatar the resource's name.</summary>
    internal static string CellText(TimelineColumn column, Resource r) =>
        column.Value?.Invoke(r) ?? (column.Kind is ColumnKind.Name or ColumnKind.Avatar ? r.Name : "");

    /// <summary>A group header's height: 28 px at the Default density, scaled with the row.</summary>
    private int GroupRowHeight => (int)Math.Round(28.0 * _metrics.Row / RowHeight);

    /// <summary>A resource row's height in the current layout: Stack grows with the lanes, Pack and Overlap keep one row.</summary>
    private int ResourceRowHeight(Resource r) =>
        (_eventLayout == Timeline.EventLayout.Stack ? _metrics.Row + (r.LaneCount - 1) * _metrics.Lane : _metrics.Row)
        + (_histograms.Count > 0 && _histograms.Contains(r.Id) ? HistogramHeight : 0);

    /// <summary>Row tops as prefix sums over the view rows.</summary>
    private void LayoutRows()
    {
        var resources = Schedule.Resources;
        var tops = new int[_viewRes.Length + 1];
        var header = GroupRowHeight;
        for (var v = 0; v < _viewRes.Length; v++)
        {
            tops[v + 1] = tops[v] + (_viewRes[v] >= 0 ? ResourceRowHeight(resources[_viewRes[v]]) : header);
        }

        _rowTop = tops;
        foreach (var row in _rows.Values)
        {
            UpdateRow(row);
        }
    }

    /// <summary>Brings a cached row's position, height and state up to date with the row list.</summary>
    private void UpdateRow(Row row)
    {
        var v = ViewIndexOf(row);
        if (v < 0)
        {
            return;
        }

        SetIfChanged(row.Top, _rowTop[v]);
        SetIfChanged(row.Height, _rowTop[v + 1] - _rowTop[v]);
        SetIfChanged(row.Position, v);
        if (row.Kind == RowKind.Resource)
        {
            SetIfChanged(row.Lanes, Schedule.Resources[row.Index].LaneCount);
            SetIfChanged(row.Expanded, _viewParent[v] && !_collapsedNodes.Contains(row.Index) ? 1 : 0);
        }
        else
        {
            SetIfChanged(row.Count, _viewCount[v]);
            SetIfChanged(row.Expanded, _collapsedGroups.Contains(row.GroupId) ? 0 : 1);
        }
    }

    private int ViewIndexOf(Row row) => row.Kind == RowKind.Resource
        ? RowOf(row.Index)
        : row.ViewHint < _viewRes.Length && _viewRes[row.ViewHint] < 0 && _viewGroup[row.ViewHint] == row.GroupId ? row.ViewHint : FindGroupRow(row);

    private int FindGroupRow(Row row)
    {
        for (var v = 0; v < _viewRes.Length; v++)
        {
            if (_viewRes[v] < 0 && _viewGroup[v] == row.GroupId)
            {
                row.ViewHint = v;
                return v;
            }
        }

        return -1;
    }

    /// <summary>The key of view row <paramref name="v"/>: the resource id, or below zero a group header.</summary>
    private int KeyOf(int v) => _viewRes[v] >= 0 ? _viewRes[v] : -(_viewGroup[v] + 1);

    /// <summary>A row for view row <paramref name="v"/>: the cached one while it still fits, else a new one.</summary>
    private Row RowFor(int v)
    {
        var key = KeyOf(v);
        if (_rows.TryGetValue(key, out var row) && row.Level == _viewLevel[v] && row.HasChildren == (_viewRes[v] >= 0 && _viewParent[v]))
        {
            row.ViewHint = v;
            return row;
        }

        var top = _rowTop[v];
        var height = _rowTop[v + 1] - top;
        if (_viewRes[v] >= 0)
        {
            var resource = Schedule.Resources[_viewRes[v]];
            row = new Row(_viewRes[v], top, height, resource.LaneCount)
            {
                Key = key,
                Level = _viewLevel[v],
                HasChildren = _viewParent[v],
            };
            row.Conflicts.Value = resource.ConflictCount;
            row.Expanded.Value = _viewParent[v] && !_collapsedNodes.Contains(resource.Id) ? 1 : 0;
        }
        else
        {
            var name = _groupNamesById[_viewGroup[v]];
            row = new Row(-1, top, height, 1)
            {
                Key = key,
                Kind = RowKind.Group,
                Group = name,
                GroupId = _viewGroup[v],
                Level = 0,
                HasChildren = true,
            };
            row.Count.Value = _viewCount[v];
            row.Expanded.Value = _collapsedGroups.Contains(_viewGroup[v]) ? 0 : 1;
        }

        row.Position.Value = v;
        row.ViewHint = v;
        return row;
    }

    /// <summary>Builds the row list and lays it out again; the rows on screen move to their new places (gliding, if <paramref name="animate"/>).</summary>
    private void RebuildRows(bool animate)
    {
        var sw = Stopwatch.StartNew();
        var flip = animate && Options.Animate && _pph >= CanvasBelow;
        if (flip)
        {
            TimelineJs.FlipRows(JsKey, true);
        }

        BuildRows();
        LayoutRows();
        _layoutVersion = Schedule.LayoutVersion;
        LastFoldMs = sw.Elapsed.TotalMilliseconds;
        Rewindow(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
        RowList.Value = RowList.Peek() + 1;
        Layout.Value = Layout.Peek() + 1;
        TimelineJs.Report("{\"lastRowsMs\":" + Fmt(LastFoldMs) + ",\"rowCount\":" + TimeText.Int(_viewRes.Length) + ",\"renderedRowsMs\":" + Fmt(sw.Elapsed.TotalMilliseconds) + "}");
        if (flip)
        {
            TimelineJs.FlipRows(JsKey, false);
        }
    }

    // ---- moving through rows ------------------------------------------------------------------------

    /// <summary>The resource <paramref name="steps"/> resource rows from <paramref name="resourceId"/> (clamped), skipping group headers; itself when it has no row.</summary>
    private int ResourceSteps(int resourceId, int steps)
    {
        var pos = (uint)resourceId < (uint)_resPos.Length ? _resPos[resourceId] : -1;
        if (pos < 0 || _resOrder.Length == 0)
        {
            return resourceId;
        }

        return _resOrder[Math.Min(Math.Max(pos + steps, 0), _resOrder.Length - 1)];
    }

    /// <summary>A resource's place among the resource rows, or -1 without a row.</summary>
    private int PositionOf(int resourceId) => (uint)resourceId < (uint)_resPos.Length ? _resPos[resourceId] : -1;

    /// <summary>Whether an event is drawn: its resource has a row and the event filter keeps it (or only dims it).</summary>
    private bool IsShown(ScheduledEvent e) => HasRow(e.ResourceId) && (EventFilter.Peek() is not { } f || FilterMode.Peek() == Timeline.FilterMode.Dim || f(e));

    /// <summary>Whether an event can be picked (by the rubber band, Find, the neighbour keys): shown and not dimmed.</summary>
    private bool IsPickable(ScheduledEvent e) => HasRow(e.ResourceId) && (EventFilter.Peek() is not { } f || f(e));

    /// <summary>Whether an event passes the event filter (shown in full).</summary>
    private bool PassesEventFilter(ScheduledEvent e) => EventFilter.Peek() is not { } f || f(e);
}
