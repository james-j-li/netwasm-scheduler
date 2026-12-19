using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>
/// What has happened in a demo, counted from <see cref="Schedule.Changed"/>, the history and the timeline's
/// hooks, so that a step's predicate is one comparison ("p.LinksAdded > 0"). The catalog keeps it: a demo
/// only reads it.
/// </summary>
public sealed class DemoProbe
{
    private readonly List<ChangeSet> _pending = new();
    private TimelineModel? _model;
    private string[] _names = [];
    private DateTime[] _starts = [];
    private int[] _resources = [];
    private TimeSpan[] _work = [];
    private double[] _done = [];
    private int _undoCount, _redoCount;

    /// <summary>Bumped when a hook is called or a refusal is counted (they change no schedule).</summary>
    public Signal<int> Version { get; } = new(0);

    public int EventsAdded { get; private set; }

    public int EventsRemoved { get; private set; }

    public int LinksAdded { get; private set; }

    public int LinksRemoved { get; private set; }

    /// <summary>Links whose lag changed.</summary>
    public int LagsChanged { get; private set; }

    /// <summary>Edits that changed an event's start (including what was rescheduled after it).</summary>
    public int Moved { get; private set; }

    /// <summary>Events that changed resource.</summary>
    public int Reassigned { get; private set; }

    /// <summary>Events whose work changed.</summary>
    public int Resized { get; private set; }

    public int Renamed { get; private set; }

    public int ProgressChanged { get; private set; }

    /// <summary>Change sets raised (one per edit, undo, redo or batch).</summary>
    public int ChangeSets { get; private set; }

    /// <summary>The last change set, if any.</summary>
    public ChangeSet? LastChange { get; private set; }

    public int Undos { get; private set; }

    public int Redos { get; private set; }

    /// <summary>Edits <see cref="TimelineOptions.CanEdit"/> refused.</summary>
    public int Refused { get; private set; }

    /// <summary>Edits the user tried (asked of <see cref="TimelineOptions.CanEdit"/>), by kind.</summary>
    public int Tried(EditKind kind) => (uint)kind < (uint)_tried.Length ? _tried[(int)kind] : 0;

    private readonly int[] _tried = new int[16];

    /// <summary>The last edit the user tried, if any.</summary>
    public EditRequest? LastRequest { get; private set; }

    public int ContextMenus { get; private set; }

    /// <summary>The last arguments of each hook, for a demo to echo.</summary>
    public ContextMenuArgs? LastMenu { get; private set; }

    public EditRequestArgs? LastEdit { get; private set; }

    public DependencyRequestArgs? LastLink { get; private set; }

    /// <summary>Calls of <see cref="TimelineOptions.OnRowContextMenu"/> (a right-click on a grid row or a group header).</summary>
    public int RowMenus { get; private set; }

    public RowContextMenuArgs? LastRowMenu { get; private set; }

    public int EditRequests { get; private set; }

    public int DependencyRequests { get; private set; }

    private readonly Dictionary<string, int> _marks = new();

    /// <summary>
    /// Counts something the demo itself saw (a control pressed, a box switched to dark), for a step to
    /// check with <see cref="Count"/>. Called from a demo's controls.
    /// </summary>
    public void Mark(string what)
    {
        _marks[what] = Count(what) + 1;
        Bump();
    }

    /// <summary>How many times <see cref="Mark"/> was called with <paramref name="what"/>.</summary>
    public int Count(string what) => _marks.TryGetValue(what, out var n) ? n : 0;

    /// <summary>The scale (px an hour) when the demo started.</summary>
    public double InitialScale { get; private set; }

    /// <summary>
    /// <paramref name="options"/> with <c>CanEdit</c> and the three hooks wrapped so that they are counted;
    /// the demo's own still decide and still run. (<see cref="DemoContext.Model"/> does it.)
    /// </summary>
    public TimelineOptions Wrap(TimelineOptions options)
    {
        var canEdit = options.CanEdit;
        var menu = options.OnContextMenu;
        var edit = options.OnEditRequest;
        var link = options.OnDependencyRequest;
        var rowMenu = options.OnRowContextMenu;
        return DemoOptions.Copy(
            options,
            canEdit: r =>
            {
                LastRequest = r;
                if ((uint)r.Kind < (uint)_tried.Length)
                {
                    _tried[(int)r.Kind]++;
                }

                var ok = canEdit is null || canEdit(r);
                if (!ok)
                {
                    Refused++;
                    Bump();
                }

                return ok;
            },
            onContextMenu: menu is null ? null : a =>
            {
                ContextMenus++;
                LastMenu = a;
                Bump();
                menu(a);
            },
            onEditRequest: edit is null ? null : a =>
            {
                EditRequests++;
                LastEdit = a;
                Bump();
                edit(a);
            },
            onDependencyRequest: link is null ? null : a =>
            {
                DependencyRequests++;
                LastLink = a;
                Bump();
                link(a);
            },
            onRowContextMenu: rowMenu is null ? null : a =>
            {
                RowMenus++;
                LastRowMenu = a;
                Bump();
                rowMenu(a);
            });
    }

    /// <summary>Starts watching <paramref name="model"/>'s schedule (done by <see cref="FeatureDemo.Start"/>).</summary>
    public void Attach(TimelineModel model)
    {
        _model = model;
        InitialScale = model.Scale.Peek();
        Remember();
        model.Schedule.Changed += set =>
        {
            if (set.IsLoad)
            {
                // 0.7.0 part 2: data a loader brought in or dropped is not something the user did: its events are remembered
                // as they are now, at once (a loader refreshes rows without a new revision, so a sync may be far off).
                Grow(model.Schedule.Events.Count);
                RememberOnly(set.EventsAdded);
                RememberOnly(set.EventsUpdated);
                return;
            }

            _pending.Add(set);
        };
    }

    /// <summary>Counts the change sets raised since the last call. <see cref="DemoInstance.IsDone"/> calls it.</summary>
    public void Sync()
    {
        if (_model is not { } m)
        {
            return;
        }

        var s = m.Schedule;
        foreach (var set in _pending)
        {
            ChangeSets++;
            LastChange = set;
            EventsAdded += set.EventsAdded.Count;
            EventsRemoved += set.EventsRemoved.Count;
            LinksAdded += set.DependenciesAdded.Count;
            LinksRemoved += set.DependenciesRemoved.Count;
            LagsChanged += set.DependenciesUpdated.Count;
            Grow(s.Events.Count);
            foreach (var id in set.EventsUpdated)
            {
                var e = s.Events[id];
                if (e.IsRemoved)
                {
                    continue;
                }

                Renamed += e.Name != _names[id] ? 1 : 0;
                Moved += e.Start != _starts[id] ? 1 : 0;
                Reassigned += e.ResourceId != _resources[id] ? 1 : 0;
                Resized += e.Work != _work[id] ? 1 : 0;
                ProgressChanged += e.PercentDone != _done[id] ? 1 : 0;
            }

            Remember();
        }

        _pending.Clear();

        // The history: an undo takes a step from the undo list to the redo list; a redo does the
        // opposite (a new edit also adds an undo step, but clears the redo list).
        var h = m.History;
        if (h.UndoCount < _undoCount && h.RedoCount > _redoCount)
        {
            Undos++;
        }
        else if (h.RedoCount < _redoCount && h.UndoCount > _undoCount && h.RedoCount == _redoCount - 1)
        {
            Redos++;
        }

        (_undoCount, _redoCount) = (h.UndoCount, h.RedoCount);
    }

    private void Bump() => Version.Value = Version.Peek() + 1;

    private void Grow(int count)
    {
        if (_names.Length >= count)
        {
            return;
        }

        var old = _names.Length;
        Array.Resize(ref _names, count);
        Array.Resize(ref _starts, count);
        Array.Resize(ref _resources, count);
        Array.Resize(ref _work, count);
        Array.Resize(ref _done, count);
        for (var i = old; i < count; i++)
        {
            _names[i] = "";
        }
    }

    private void RememberOnly(IEnumerable<int> ids)
    {
        var events = _model!.Schedule.Events;
        foreach (var id in ids)
        {
            var e = events[id];
            (_names[id], _starts[id], _resources[id], _work[id], _done[id]) = (e.Name, e.Start, e.ResourceId, e.Work, e.PercentDone);
        }
    }

    private void Remember()
    {
        var events = _model!.Schedule.Events;
        Grow(events.Count);
        foreach (var e in events)
        {
            _names[e.Id] = e.Name;
            _starts[e.Id] = e.Start;
            _resources[e.Id] = e.ResourceId;
            _work[e.Id] = e.Work;
            _done[e.Id] = e.PercentDone;
        }
    }
}

/// <summary>Copies <see cref="TimelineOptions"/> (they are init-only) with some members replaced.</summary>
public static class DemoOptions
{
    /// <summary>
    /// A copy of <paramref name="o"/> with the given hooks in place of its own (null keeps none: pass the
    /// old one to keep it). Every other member is copied as it is.
    /// </summary>
    public static TimelineOptions Copy(
        TimelineOptions o,
        Func<EditRequest, bool>? canEdit,
        Action<ContextMenuArgs>? onContextMenu,
        Action<EditRequestArgs>? onEditRequest,
        Action<DependencyRequestArgs>? onDependencyRequest) => Copy(o, canEdit, onContextMenu, onEditRequest, onDependencyRequest, o.OnRowContextMenu);

    /// <summary>As the overload above, with the row menu hook (<see cref="TimelineOptions.OnRowContextMenu"/>) replaced too.</summary>
    public static TimelineOptions Copy(
        TimelineOptions o,
        Func<EditRequest, bool>? canEdit,
        Action<ContextMenuArgs>? onContextMenu,
        Action<EditRequestArgs>? onEditRequest,
        Action<DependencyRequestArgs>? onDependencyRequest,
        Action<RowContextMenuArgs>? onRowContextMenu) => new()
        {
            OnRowContextMenu = onRowContextMenu,
            ColourOf = o.ColourOf,
            Now = o.Now,
            Locale = o.Locale,
            Animate = o.Animate,
            ReadOnly = o.ReadOnly,
            CanEdit = canEdit,
            OnContextMenu = onContextMenu,
            OnEditRequest = onEditRequest,
            EditOnDoubleClick = o.EditOnDoubleClick,
            Density = o.Density,
            BarStyle = o.BarStyle,
            Zebra = o.Zebra,
            DependencyMode = o.DependencyMode,
            OnDependencyRequest = onDependencyRequest,
            OnConflict = o.OnConflict,
            BarContent = o.BarContent,
            Columns = o.Columns,
            GroupBy = o.GroupBy,
            ParentOf = o.ParentOf,
            Layout = o.Layout,
            Minimap = o.Minimap,
            Summary = o.Summary,
            LongPressDelay = o.LongPressDelay,
            EventLongPressDelay = o.EventLongPressDelay,
            SelectLongPressDelay = o.SelectLongPressDelay,
            CompactBelow = o.CompactBelow,
            InitialViewport = o.InitialViewport,
            // 0.7.0: set only when the demo sets them, so a demo without callbacks carries none of their code paths.
            OnEventClick = o.OnEventClick,
            OnEventDoubleClick = o.OnEventDoubleClick,
            OnEventHover = o.OnEventHover,
            OnDateClick = o.OnDateClick,
            SelectMode = o.SelectMode,
            CanSelect = o.CanSelect,
            OnSelect = o.OnSelect,
            OnUnselect = o.OnUnselect,
            OnDragStart = o.OnDragStart,
            OnDragMove = o.OnDragMove,
            OnDragEnd = o.OnDragEnd,
            OnResizeStart = o.OnResizeStart,
            OnResizeMove = o.OnResizeMove,
            OnResizeEnd = o.OnResizeEnd,
            OnSelectionChanged = o.OnSelectionChanged,
            OnVisibleRangeChanged = o.OnVisibleRangeChanged,
            OnResourceAdded = o.OnResourceAdded,
            OnResourceChanged = o.OnResourceChanged,
            OnResourceRemoved = o.OnResourceRemoved,
            Editable = o.Editable,
            StartEditable = o.StartEditable,
            DurationEditable = o.DurationEditable,
            ResourceEditable = o.ResourceEditable,
            AllowOverlap = o.AllowOverlap,
            ValidRange = o.ValidRange,
            HiddenDays = o.HiddenDays,
            VisibleHours = o.VisibleHours,
            AllowEventTransfer = o.AllowEventTransfer,
            OnEventLeave = o.OnEventLeave,
            OnEventReceive = o.OnEventReceive,
            OnExport = o.OnExport,
        };
}
