using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// A set of resources, events and finish-to-start dependencies on one <see cref="WorkCalendar"/>.
/// <see cref="ScheduleAll"/> computes every event's start and end; <see cref="Move"/>,
/// <see cref="SetWork"/>, <see cref="Update"/>, <see cref="Reschedule"/> (after an
/// <see cref="AddEvent"/>) and <see cref="RemoveEvent"/> change one event and recompute only what
/// depends on it.
/// </summary>
/// <remarks>
/// <para>Scheduling is "as soon as possible": an event starts at the latest of its constraint's date
/// (<see cref="ScheduledEvent.NotBefore"/>, else the project start) and what each link allows (by default a
/// predecessor's end plus lag; see <see cref="DependencyType"/>), moved to the next working instant of its
/// resource's calendar. A constraint that cannot be met is flagged (<see cref="ScheduledEvent.ConstraintViolated"/>),
/// never kept at the cost of a link; a pinned event (<see cref="Pin"/>) stays put and the rest is scheduled
/// around it; an "as late as possible" event uses its slack; and a backward project
/// (<see cref="SetDirection"/>) places every event as late as what waits for it allows. Resource capacity is not levelled as
/// you edit: two events on one resource may overlap, and both are flagged as
/// <see cref="ScheduledEvent.Conflict"/>; <see cref="Level"/> resolves them on request.</para>
/// <para>Not thread-safe. Pure .NET with no browser in it: the same class schedules in the
/// WebAssembly timeline and on a server, with identical results.</para>
/// </remarks>
public sealed class Schedule
{
    private readonly List<Resource> _resources = new();
    private readonly List<ScheduledEvent> _events = new();
    private readonly List<List<Dependency>> _successors = new();
    private readonly List<List<Dependency>> _predecessors = new();
    private readonly List<List<ScheduledEvent>> _byResource = new();
    private readonly List<TimeSpan> _longestOnResource = new();
    private int[]? _topoOrder;
    private int[]? _topoIndex;
    private int _dependencyCount;
    private int _removedCount;
    private bool _trackCritical;
    // How many events are (or were, if removed) as late as possible, and pinned: a pass skips its work for
    // them while there are none.
    private int _alapCount;
    private int _pinnedCount;

    public Schedule(WorkCalendar calendar, DateTime projectStart)
    {
        Calendar = calendar;
        ProjectStart = projectStart;
    }

    public WorkCalendar Calendar { get; }

    /// <summary>Events without a constraint or predecessors start here.</summary>
    public DateTime ProjectStart { get; }

    public IReadOnlyList<Resource> Resources => _resources;

    /// <summary>
    /// Every event slot by id, <c>Events[id]</c>, <b>including removed ones</b>
    /// (<see cref="ScheduledEvent.IsRemoved"/>): removing an event keeps its slot so that ids stay stable.
    /// Skip removed events when you iterate; <see cref="EventCount"/> counts the live ones.
    /// </summary>
    public IReadOnlyList<ScheduledEvent> Events => _events;

    /// <summary>How many events there are, not counting removed ones (<c>Events.Count</c> counts every slot).</summary>
    public int EventCount => _events.Count - _removedCount;

    public int DependencyCount => _dependencyCount;

    /// <summary>How many events currently overlap another on their resource.</summary>
    public int ConflictCount { get; private set; }

    /// <summary>
    /// Goes up whenever a resource's <see cref="Resource.LaneCount"/> changes: a timeline that sizes rows
    /// by their lanes compares it to know when to lay the rows out again.
    /// </summary>
    public int LayoutVersion { get; private set; }

    /// <summary>The latest end of any event (after scheduling).</summary>
    public DateTime ProjectEnd { get; private set; }

    /// <summary>
    /// The earliest start of any event (after scheduling): in a backward project, when the project has to
    /// begin. With no events, the project's start (or its deadline, backward).
    /// </summary>
    public DateTime FirstStart { get; private set; }

    /// <summary>Forward (the default) from <see cref="ProjectStart"/>, or backward from <see cref="ProjectDeadline"/>.</summary>
    public ScheduleDirection Direction { get; private set; }

    /// <summary>Where a backward project ends: every event finishes by it, as late as its successors allow. Null while forward.</summary>
    public DateTime? ProjectDeadline { get; private set; }

    /// <summary>
    /// Schedules forward from <see cref="ProjectStart"/> (each event as soon as it can) or backward from
    /// <paramref name="deadline"/> (each as late as it can, finishing by it), and reschedules everything. In a
    /// backward project a drag sets "start no later than" (<see cref="Update"/>), and
    /// <see cref="ConstraintType.AsLateAsPossible"/> is what every event does anyway.
    /// </summary>
    /// <exception cref="ArgumentException">Backward without a deadline.</exception>
    public void SetDirection(ScheduleDirection direction, DateTime? deadline = null)
    {
        if (direction == ScheduleDirection.Backward && deadline is null)
        {
            throw new ArgumentException("A backward project needs a deadline.", nameof(deadline));
        }

        Direction = direction;
        ProjectDeadline = direction == ScheduleDirection.Backward ? deadline : null;
        ScheduleAll();
    }

    // ---- the change log ----------------------------------------------------------------------------

    private ChangeTracker? _tracker;
    private int _changeDepth;

    /// <summary>
    /// Raised after every edit with what it changed (<see cref="ChangeSet"/>): one set per call, per
    /// <see cref="EditHistory"/> edit, undo or redo, and per <see cref="EditHistory.Batch(string)"/>. Costs
    /// nothing while nobody listens. Raised inside the edit's call: do not edit the schedule from the handler.
    /// </summary>
    public event Action<ChangeSet>? Changed;

    /// <summary>Goes up with every edit (every <see cref="Changed"/> set carries it); never goes down, also on undo.</summary>
    public long Revision { get; private set; }

    /// <summary>Opens a change: edits until the matching <see cref="EndChanges"/> raise one set. Nests.</summary>
    internal void BeginChanges()
    {
        if (_changeDepth++ == 0 && Changed is not null)
        {
            _tracker = new ChangeTracker();
        }
    }

    internal void EndChanges()
    {
        if (--_changeDepth > 0)
        {
            return;
        }

        Revision++;
        var tracker = _tracker;
        _tracker = null;
        if (tracker is not null && Changed is { } handler)
        {
            var set = tracker.Build(this, Revision);
            if (!set.IsEmpty)
            {
                handler(set);
            }
        }
    }

    /// <summary>Before an event changes: notes whether it was live (only while someone listens).</summary>
    private void TouchEvent(int id) => _tracker?.Event(id, !_events[id].IsRemoved);

    /// <summary>Before a dependency changes: notes its lag and type, or that there was none.</summary>
    private void TouchDependency(int from, int to) => _tracker?.Dependency(from, to, DependencyOf(from, to));

    private void TouchDependenciesOf(int id)
    {
        if (_tracker is not { } tracker)
        {
            return;
        }

        foreach (var d in _successors[id])
        {
            tracker.Dependency(d.From, d.To, d);
        }

        foreach (var d in _predecessors[id])
        {
            tracker.Dependency(d.From, d.To, d);
        }
    }

    /// <summary>What a full pass computes, per event: to tell afterwards which ones it changed.</summary>
    private (DateTime Start, DateTime End, int Lane, bool Conflict, bool Critical)[] Results()
    {
        var results = new (DateTime, DateTime, int, bool, bool)[_events.Count];
        for (var i = 0; i < results.Length; i++)
        {
            var e = _events[i];
            results[i] = (e.Start, e.End, e.Lane, e.Conflict, e.Critical);
        }

        return results;
    }

    private void TouchChangedResults((DateTime Start, DateTime End, int Lane, bool Conflict, bool Critical)[]? before)
    {
        if (before is null || _tracker is not { } tracker)
        {
            return;
        }

        for (var i = 0; i < before.Length; i++)
        {
            var e = _events[i];
            if (!e.IsRemoved && before[i] != (e.Start, e.End, e.Lane, e.Conflict, e.Critical))
            {
                tracker.Event(i, wasLive: true);
            }
        }
    }

    // ---- building ---------------------------------------------------------------------------------

    /// <param name="calendar">When it works; null for the schedule's <see cref="Calendar"/>.</param>
    public Resource AddResource(string name, WorkCalendar? calendar = null)
    {
        var r = new Resource(_resources.Count, name, calendar);
        _resources.Add(r);
        _byResource.Add(new List<ScheduledEvent>());
        _longestOnResource.Add(TimeSpan.Zero);
        return r;
    }

    /// <summary>
    /// Adds an event. It has no start or end until the next <see cref="ScheduleAll"/>, or until
    /// <see cref="Reschedule"/> places it (and only it) in a schedule that is already scheduled.
    /// </summary>
    public ScheduledEvent AddEvent(string name, int resourceId, TimeSpan work, DateTime? notBefore = null)
    {
        CheckResource(resourceId);
        if (work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(work), "Work cannot be negative.");
        }

        var e = new ScheduledEvent(_events.Count, name ?? throw new ArgumentNullException(nameof(name)), resourceId, work, notBefore);
        BeginChanges();
        _events.Add(e);
        _tracker?.Event(e.Id, wasLive: false);
        _successors.Add(new List<Dependency>());
        _predecessors.Add(new List<Dependency>());
        _byResource[resourceId].Add(e);
        if (_topoOrder is { } order && _topoIndex is { } index)
        {
            // A new event has no dependencies yet: it can go last in the order, and the order stays valid.
            Array.Resize(ref order, order.Length + 1);
            Array.Resize(ref index, index.Length + 1);
            order[order.Length - 1] = e.Id;
            index[e.Id] = order.Length - 1;
            (_topoOrder, _topoIndex) = (order, index);
        }

        EndChanges();
        return e;
    }

    /// <summary>
    /// Takes an event out of the schedule, with every dependency to and from it, and reschedules what
    /// waited for it (it may now start earlier). Its id is not reused and no other id changes: the slot
    /// stays in <see cref="Events"/>, marked <see cref="ScheduledEvent.IsRemoved"/>, and counts in nothing
    /// (<see cref="EventsOn"/>, <see cref="EventsInWindow"/>, lanes, conflicts, the project end, the
    /// critical path, <see cref="Level"/>, <see cref="EventCount"/>). Use <see cref="EditHistory.RemoveEvent"/>
    /// for a removal that an undo can take back.
    /// </summary>
    /// <returns>Ids of the events whose start, end, lane or conflict flag changed (the removed one
    /// included; and, while <see cref="TrackCriticalPath"/> is on, those whose critical flag changed).</returns>
    public IReadOnlyCollection<int> RemoveEvent(int eventId)
    {
        CheckLive(eventId);
        BeginChanges();
        try
        {
            return RemoveEventCore(eventId);
        }
        finally
        {
            EndChanges();
        }
    }

    private IReadOnlyCollection<int> RemoveEventCore(int eventId)
    {
        var e = _events[eventId];
        TouchEvent(eventId);
        TouchDependenciesOf(eventId);
        var successors = new List<int>();
        var predecessors = new List<int>();
        foreach (var d in _successors[eventId])
        {
            _predecessors[d.To].RemoveAll(p => p.From == eventId);
            successors.Add(d.To);
        }

        foreach (var d in _predecessors[eventId])
        {
            _successors[d.From].RemoveAll(x => x.To == eventId);
            predecessors.Add(d.From);
        }

        _dependencyCount -= _successors[eventId].Count + _predecessors[eventId].Count;
        _successors[eventId].Clear();
        _predecessors[eventId].Clear();
        // Fewer edges: the order stays valid, so it is kept.

        _byResource[e.ResourceId].Remove(e);
        if (e.Conflict)
        {
            e.Conflict = false;
            ConflictCount--;
        }

        e.IsRemoved = true;
        e.Critical = false;
        e.Lane = 0;
        _removedCount++;

        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId };
        // What waited for it may start earlier; what it waited for has one successor fewer, so its late
        // start may be later.
        Propagate(successors, changed, resources, predecessors);
        return changed;
    }

    /// <summary>
    /// Puts back an event that <see cref="RemoveEvent"/> took out, with the dependencies it had, and
    /// reschedules it and what waits for it. Its inputs (resource, work, not before) are as they were.
    /// </summary>
    internal IReadOnlyCollection<int> RestoreEvent(int eventId, IReadOnlyList<Dependency> dependencies)
    {
        CheckEvent(eventId);
        var e = _events[eventId];
        if (!e.IsRemoved)
        {
            throw new InvalidOperationException("Event " + eventId + " is not removed.");
        }

        BeginChanges();
        try
        {
            return RestoreEventCore(e, dependencies);
        }
        finally
        {
            EndChanges();
        }
    }

    private IReadOnlyCollection<int> RestoreEventCore(ScheduledEvent e, IReadOnlyList<Dependency> dependencies)
    {
        var eventId = e.Id;
        TouchEvent(eventId);
        foreach (var d in dependencies)
        {
            TouchDependency(d.From, d.To);
        }

        e.IsRemoved = false;
        _removedCount--;
        _byResource[e.ResourceId].Add(e);
        foreach (var d in dependencies)
        {
            _successors[d.From].Add(d);
            _predecessors[d.To].Add(d);
            _dependencyCount++;
        }

        if (dependencies.Count > 0)
        {
            _topoOrder = null;
        }

        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId };
        Propagate(new List<int> { eventId }, changed, resources, new List<int> { eventId });
        return changed;
    }

    /// <summary>Changes an event's name (nothing is rescheduled).</summary>
    public void Rename(int eventId, string name)
    {
        CheckLive(eventId);
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        BeginChanges();
        TouchEvent(eventId);
        _events[eventId].Name = name;
        EndChanges();
    }

    /// <summary>
    /// How much of an event is done, from 0 to 1 (clamped; NaN is 0). It is shown, not scheduled: nothing
    /// moves. Use <see cref="EditHistory.SetPercentDone"/> for a change that an undo can take back.
    /// </summary>
    public void SetPercentDone(int eventId, double percentDone)
    {
        CheckLive(eventId);
        BeginChanges();
        TouchEvent(eventId);
        _events[eventId].PercentDone = ScheduledEvent.ClampPercent(percentDone);
        EndChanges();
    }

    /// <summary>
    /// Schedules one event that was added (<see cref="AddEvent"/>) or given dependencies
    /// (<see cref="AddDependency"/>) after the schedule was scheduled, and everything after it, without a
    /// full <see cref="ScheduleAll"/>.
    /// </summary>
    /// <returns>Ids of the events whose start, end, lane or conflict flag changed (and, while
    /// <see cref="TrackCriticalPath"/> is on, whose critical flag changed).</returns>
    public IReadOnlyCollection<int> Reschedule(int eventId)
    {
        CheckLive(eventId);
        var e = _events[eventId];
        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId };
        BeginChanges();
        try
        {
            TouchEvent(eventId);
            // Its own late start is new, and so may be its predecessors'.
            Propagate(new List<int> { eventId }, changed, resources, new List<int> { eventId });
            return changed;
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>
    /// Takes away the dependency of <paramref name="to"/> on <paramref name="from"/> (every one, if there
    /// were several) and reschedules <paramref name="to"/> and what follows it.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>; empty if there was no such dependency.</returns>
    public IReadOnlyCollection<int> RemoveDependency(int from, int to)
    {
        CheckLive(from);
        CheckLive(to);
        if (LagOf(from, to) is null)
        {
            return Array.Empty<int>();
        }

        BeginChanges();
        try
        {
            TouchDependency(from, to);
            var removed = _successors[from].RemoveAll(d => d.To == to);
            _predecessors[to].RemoveAll(d => d.From == from);
            _dependencyCount -= removed;
            var changed = new HashSet<int> { to };
            var resources = new HashSet<int> { _events[to].ResourceId };
            Propagate(new List<int> { to }, changed, resources, new List<int> { from });
            return changed;
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>
    /// <paramref name="to"/> starts after <paramref name="from"/> ends, plus <paramref name="lag"/> of
    /// working time. A dependency that closes a cycle is found by the next scheduling call, which throws
    /// <see cref="DependencyCycleException"/>; <see cref="TryAddDependency"/> refuses one instead. Nothing is
    /// rescheduled: in a schedule that is already scheduled, call <see cref="Reschedule"/> on
    /// <paramref name="to"/> (or use <see cref="EditHistory.AddDependency"/>, which does both).
    /// </summary>
    public void AddDependency(int from, int to, TimeSpan lag = default) => AddDependency(from, to, lag, DependencyType.FinishToStart);

    /// <summary>
    /// <see cref="AddDependency(int, int, TimeSpan)"/> with a <paramref name="type"/>: which end of
    /// <paramref name="from"/> holds back which end of <paramref name="to"/> (finish to start, start to start,
    /// finish to finish, start to finish), plus <paramref name="lag"/> (negative: a lead).
    /// </summary>
    public void AddDependency(int from, int to, TimeSpan lag, DependencyType type)
    {
        CheckLive(from);
        CheckLive(to);
        if (from == to)
        {
            throw new ArgumentException("An event cannot depend on itself.");
        }

        AddDependencyCore(from, to, lag, type);
    }

    /// <summary>
    /// Adds the dependency of <paramref name="to"/> on <paramref name="from"/> unless it would close a loop:
    /// then it adds nothing, returns false, and <paramref name="cycle"/> holds the events on the loop
    /// (<paramref name="from"/>, <paramref name="to"/>, and the chain from <paramref name="to"/> back to
    /// <paramref name="from"/>). A search of what follows <paramref name="to"/>, not a reschedule; like
    /// <see cref="AddDependency"/>, it reschedules nothing.
    /// </summary>
    public bool TryAddDependency(int from, int to, TimeSpan lag, out int[] cycle) => TryAddDependency(from, to, lag, DependencyType.FinishToStart, out cycle);

    /// <summary><see cref="TryAddDependency(int, int, TimeSpan, out int[])"/> with a <paramref name="type"/>. A loop is a loop whatever the types on it.</summary>
    public bool TryAddDependency(int from, int to, TimeSpan lag, DependencyType type, out int[] cycle)
    {
        CheckLive(from);
        CheckLive(to);
        cycle = CycleIfLinked(from, to);
        if (cycle.Length > 0)
        {
            return false;
        }

        AddDependencyCore(from, to, lag, type);
        return true;
    }

    /// <summary>
    /// The loop that a dependency of <paramref name="to"/> on <paramref name="from"/> would close (from, to,
    /// then the chain back to from), or an empty array when it would close none.
    /// </summary>
    public int[] CycleIfLinked(int from, int to)
    {
        CheckEvent(from);
        CheckEvent(to);
        if (from == to)
        {
            return new[] { from };
        }

        // In a valid order, what comes after from cannot lead back to it.
        if (_topoOrder is not null && _topoIndex is { } index && index[from] < index[to])
        {
            return Array.Empty<int>();
        }

        // Breadth first from to along successors, looking for from.
        var parent = new Dictionary<int, int> { [to] = -1 };
        var queue = new Queue<int>();
        queue.Enqueue(to);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            foreach (var d in _successors[at])
            {
                if (parent.ContainsKey(d.To))
                {
                    continue;
                }

                parent[d.To] = at;
                if (d.To == from)
                {
                    var path = new List<int>();
                    for (var p = at; p != -1; p = parent[p])
                    {
                        path.Add(p);
                    }

                    path.Add(from);
                    path.Reverse(); // from, to, ..., the last before from
                    return path.ToArray();
                }

                queue.Enqueue(d.To);
            }
        }

        return Array.Empty<int>();
    }

    private void AddDependencyCore(int from, int to, TimeSpan lag, DependencyType type)
    {
        BeginChanges();
        TouchDependency(from, to);
        var d = new Dependency(from, to, lag, type);
        _successors[from].Add(d);
        _predecessors[to].Add(d);
        _dependencyCount++;
        // An edge forward in the current order keeps it valid; one backward needs a new order.
        if (_topoOrder is null || _topoIndex is not { } index || index[from] > index[to])
        {
            _topoOrder = null;
            _topoIndex = null;
        }

        EndChanges();
    }

    /// <summary>
    /// Changes the lag of the dependency of <paramref name="to"/> on <paramref name="from"/> (every one, if
    /// there are several) and reschedules <paramref name="to"/> and what follows it.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>; empty if there is no such dependency.</returns>
    public IReadOnlyCollection<int> SetLag(int from, int to, TimeSpan lag) =>
        DependencyOf(from, to) is { } d ? SetLink(from, to, lag, d.Type) : Array.Empty<int>();

    /// <summary>
    /// Changes the type of the dependency of <paramref name="to"/> on <paramref name="from"/> (its lag stays) and
    /// reschedules <paramref name="to"/> and what follows it.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>; empty if there is no such dependency.</returns>
    public IReadOnlyCollection<int> SetDependencyType(int from, int to, DependencyType type) =>
        DependencyOf(from, to) is { } d ? SetLink(from, to, d.Lag, type) : Array.Empty<int>();

    /// <summary>The lag and the type of a dependency at once (one reschedule).</summary>
    internal IReadOnlyCollection<int> SetLink(int from, int to, TimeSpan lag, DependencyType type)
    {
        CheckLive(from);
        CheckLive(to);
        if (LagOf(from, to) is null)
        {
            return Array.Empty<int>();
        }

        BeginChanges();
        try
        {
            TouchDependency(from, to);
            var successors = _successors[from];
            for (var i = 0; i < successors.Count; i++)
            {
                if (successors[i].To == to)
                {
                    successors[i] = new Dependency(from, to, lag, type);
                }
            }

            var predecessors = _predecessors[to];
            for (var i = 0; i < predecessors.Count; i++)
            {
                if (predecessors[i].From == from)
                {
                    predecessors[i] = new Dependency(from, to, lag, type);
                }
            }

            var changed = new HashSet<int> { to };
            var resources = new HashSet<int> { _events[to].ResourceId };
            Propagate(new List<int> { to }, changed, resources, new List<int> { to, from });
            return changed;
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>The lag of the dependency of <paramref name="to"/> on <paramref name="from"/>, or null if there is none.</summary>
    public TimeSpan? LagOf(int from, int to)
    {
        if ((uint)from >= (uint)_successors.Count)
        {
            return null;
        }

        foreach (var d in _successors[from])
        {
            if (d.To == to)
            {
                return d.Lag;
            }
        }

        return null;
    }

    /// <summary>The dependency of <paramref name="to"/> on <paramref name="from"/> (its lag and type), or null if there is none.</summary>
    public Dependency? DependencyOf(int from, int to)
    {
        if ((uint)from >= (uint)_successors.Count)
        {
            return null;
        }

        foreach (var d in _successors[from])
        {
            if (d.To == to)
            {
                return d;
            }
        }

        return null;
    }

    /// <summary>
    /// How much working time the dependency of <paramref name="to"/> on <paramref name="from"/> is broken by
    /// where the two events are: zero for a link that holds (or none). Only a pinned event can break a link.
    /// </summary>
    public TimeSpan LinkSlip(int from, int to)
    {
        if (DependencyOf(from, to) is not { } d || _events[from].IsRemoved || _events[to].IsRemoved)
        {
            return TimeSpan.Zero;
        }

        var (p, s) = (_events[from], _events[to]);
        var calendar = CalendarOf(s);
        var bound = Place(calendar, s, LinkStartBound(d, p.Start, p.End, calendar, s.Work));
        return bound > s.Start ? calendar.WorkBetween(s.Start, bound) : TimeSpan.Zero;
    }

    public IReadOnlyList<Dependency> SuccessorsOf(int eventId) => _successors[eventId];

    /// <summary>The calendar an event's work is counted in: its own, else its resource's, else the schedule's.</summary>
    public WorkCalendar CalendarOf(ScheduledEvent e) => e.Calendar ?? _resources[e.ResourceId].Calendar ?? Calendar;

    /// <summary>The calendar an event with these inputs would work on.</summary>
    private WorkCalendar CalendarOf(EventInputs inputs) => inputs.Calendar ?? _resources[inputs.ResourceId].Calendar ?? Calendar;

    public IReadOnlyList<Dependency> PredecessorsOf(int eventId) => _predecessors[eventId];

    // ---- scheduling -------------------------------------------------------------------------------

    /// <summary>Computes every event's start and end, and every resource's conflicts.</summary>
    public void ScheduleAll()
    {
        BeginChanges();
        try
        {
            var before = _tracker is null ? null : Results();
            ScheduleAllCore();
            TouchChangedResults(before);
        }
        finally
        {
            EndChanges();
        }
    }

    private void ScheduleAllCore()
    {
        var order = EnsureTopology();
        if (Direction == ScheduleDirection.Backward)
        {
            // Latest first: everything that waits for an event is placed before it.
            for (var i = order.Length - 1; i >= 0; i--)
            {
                if (!_events[order[i]].IsRemoved)
                {
                    Backward(_events[order[i]]);
                }
            }

            RecomputeProjectEnd();
        }
        else
        {
            foreach (var id in order)
            {
                if (!_events[id].IsRemoved)
                {
                    Forward(_events[id]);
                }
            }

            RecomputeProjectEnd();
            if (_alapCount > 0)
            {
                // As late as possible: against what waits for it, latest first, once every early place is known.
                for (var i = order.Length - 1; i >= 0; i--)
                {
                    var e = _events[order[i]];
                    if (IsLate(e))
                    {
                        PlaceLate(e);
                    }
                }
            }
        }

        // The recount adds and removes as flags change, so it starts from none, flags included.
        ConflictCount = 0;
        foreach (var e in _events)
        {
            e.Conflict = false;
        }

        for (var r = 0; r < _resources.Count; r++)
        {
            SortResource(r);
            RecomputeConflicts(r, null);
        }

        if (_trackCritical)
        {
            ComputeCriticalPath();
        }
    }

    /// <summary>
    /// Puts an event on <paramref name="resourceId"/> with a "not before" of <paramref name="notBefore"/>
    /// (what dragging a bar means; null takes the constraint away), then reschedules it and everything
    /// after it. Its predecessors still hold: dropped before one of them ends, it starts when that one ends.
    /// A pinned event is pinned at <paramref name="notBefore"/> instead (null unpins it); in a backward project
    /// the date becomes "start no later than". A date equal to <see cref="ScheduledEvent.NotBefore"/> keeps
    /// whatever constraint and pin the event has.
    /// </summary>
    /// <returns>Ids of the events whose start, end, resource, lane or conflict flag changed (and, while
    /// <see cref="TrackCriticalPath"/> is on, whose critical flag changed).</returns>
    public IReadOnlyCollection<int> Move(int eventId, DateTime? notBefore, int resourceId)
    {
        CheckLive(eventId);
        return Update(eventId, notBefore, resourceId, _events[eventId].Work);
    }

    /// <summary>
    /// Sets all three inputs of an event at once - its "not before", its resource and its work - and
    /// reschedules it and everything after it, as one change. What moving the start of a bar while
    /// keeping its end means: a new "not before" and the work between it and the old end.
    /// </summary>
    /// <returns>Ids of the events whose start, end, resource, lane or conflict flag changed (and, while
    /// <see cref="TrackCriticalPath"/> is on, whose critical flag changed).</returns>
    public IReadOnlyCollection<int> Update(int eventId, DateTime? notBefore, int resourceId, TimeSpan work)
    {
        CheckLive(eventId);
        CheckResource(resourceId);
        if (work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(work), "Work cannot be negative.");
        }

        BeginChanges();
        try
        {
            return UpdateCore(eventId, Moved(_events[eventId], notBefore, resourceId, work));
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>What a move to <paramref name="notBefore"/> means for an event's inputs (see <see cref="Move"/>).</summary>
    internal EventInputs Moved(ScheduledEvent e, DateTime? notBefore, int resourceId, TimeSpan work)
    {
        var inputs = EventInputs.Of(e).With(resourceId, work);
        if (notBefore == e.NotBefore)
        {
            return inputs;
        }

        if (e.PinnedStart is not null)
        {
            return notBefore is null ? inputs.WithPin(null).WithConstraint(ConstraintType.AsSoonAsPossible, null) : inputs.WithPin(notBefore);
        }

        return notBefore is null
            ? inputs.WithConstraint(ConstraintType.AsSoonAsPossible, null)
            : inputs.WithConstraint(Direction == ScheduleDirection.Backward ? ConstraintType.StartNoLaterThan : ConstraintType.StartNoEarlierThan, notBefore);
    }

    /// <summary>
    /// Sets the rule for an event's date - <see cref="ConstraintType.StartNoEarlierThan"/> (what
    /// <see cref="ScheduledEvent.NotBefore"/> is), no later than, finish no earlier or later than, must start or
    /// finish on, as soon or as late as possible - and reschedules it and what depends on it. A rule that cannot be
    /// met leaves the event where its links put it, with <see cref="ScheduledEvent.ConstraintViolated"/> set.
    /// </summary>
    /// <param name="date">Needed by the six kinds with a date; ignored by as soon and as late as possible.</param>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>.</returns>
    public IReadOnlyCollection<int> SetConstraint(int eventId, ConstraintType type, DateTime? date = null)
    {
        CheckLive(eventId);
        CheckConstraint(type, date);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithConstraint(type, date));
    }

    internal static void CheckConstraint(ConstraintType type, DateTime? date)
    {
        if (date is null && type is not (ConstraintType.AsSoonAsPossible or ConstraintType.AsLateAsPossible))
        {
            throw new ArgumentException(type + " needs a date.", nameof(date));
        }
    }

    /// <summary>
    /// A soft date an event should finish by, or null for none. Nothing is rescheduled: a timeline shows a
    /// flag there, and <see cref="ScheduledEvent.MissesDeadline"/> says whether it ends after it.
    /// </summary>
    public void SetDeadline(int eventId, DateTime? deadline)
    {
        CheckLive(eventId);
        BeginChanges();
        TouchEvent(eventId);
        _events[eventId].Deadline = deadline;
        EndChanges();
    }

    /// <summary>
    /// Pins an event's start at <paramref name="start"/> (null: where it is now, or the project's start if it
    /// was never scheduled). The engine never moves it
    /// again, schedules what depends on it from there, and a link it breaks is reported by
    /// <see cref="LinkSlip"/>. <see cref="Unpin"/> lets it go.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>.</returns>
    public IReadOnlyCollection<int> Pin(int eventId, DateTime? start = null)
    {
        CheckLive(eventId);
        var e = _events[eventId];
        return ApplyInputs(eventId, EventInputs.Of(e).WithPin(start ?? (e.End == default ? ProjectStart : e.Start)));
    }

    /// <summary>
    /// Gives an event a calendar of its own (null: back to its resource's): its work and the lag before it are counted
    /// in it, so a night job on a day crew's row runs at night. Reschedules it and what depends on it.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>.</returns>
    public IReadOnlyCollection<int> SetCalendar(int eventId, WorkCalendar? calendar)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithCalendar(calendar));
    }

    /// <summary>Lets a pinned event go: it is scheduled by its links and constraint again.</summary>
    public IReadOnlyCollection<int> Unpin(int eventId)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithPin(null));
    }

    /// <summary>Sets every input of an event and reschedules it and what depends on it, as one change.</summary>
    internal IReadOnlyCollection<int> ApplyInputs(int eventId, EventInputs inputs)
    {
        CheckLive(eventId);
        CheckResource(inputs.ResourceId);
        BeginChanges();
        try
        {
            return UpdateCore(eventId, inputs);
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>
    /// Sets the inputs of many events, then reschedules them and what follows them in one propagation
    /// (a group of bars dragged together), rather than one propagation each.
    /// </summary>
    internal IReadOnlyCollection<int> UpdateMany(IReadOnlyList<(int EventId, EventInputs Inputs)> updates)
    {
        foreach (var (id, inputs) in updates)
        {
            CheckLive(id);
            CheckResource(inputs.ResourceId);
            if (inputs.Work < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(updates), "Work cannot be negative.");
            }
        }

        BeginChanges();
        try
        {
            var changed = new HashSet<int>();
            var resources = new HashSet<int>();
            var roots = new List<int>(updates.Count);
            var lateSeeds = new List<int>();
            foreach (var (id, inputs) in updates)
            {
                var e = _events[id];
                TouchEvent(id);
                changed.Add(id);
                resources.Add(e.ResourceId);
                resources.Add(inputs.ResourceId);
                if (LateInputsDiffer(e, inputs))
                {
                    lateSeeds.Add(id);
                }

                SetInputsCore(e, inputs);
                roots.Add(id);
            }

            if (roots.Count > 0)
            {
                Propagate(roots, changed, resources, lateSeeds.Count > 0 ? lateSeeds : null);
            }

            return changed;
        }
        finally
        {
            EndChanges();
        }
    }

    private IReadOnlyCollection<int> UpdateCore(int eventId, EventInputs inputs)
    {
        var e = _events[eventId];
        TouchEvent(eventId);
        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId, inputs.ResourceId };
        // On another calendar the same work takes other hours, so late starts change as for a resize; so do
        // they for a new constraint or pin, which bound the late start.
        var late = LateInputsDiffer(e, inputs);
        SetInputsCore(e, inputs);
        Propagate(new List<int> { eventId }, changed, resources, late ? new List<int> { eventId } : null);
        return changed;
    }

    /// <summary>Whether new inputs change what the event's late start depends on (not only its place).</summary>
    private bool LateInputsDiffer(ScheduledEvent e, EventInputs inputs) =>
        CalendarOf(e) != CalendarOf(inputs)
        || e.Work != inputs.Work
        || e.Constraint != inputs.Constraint
        || e.ConstraintDate != inputs.ConstraintDate
        || e.PinnedStart != inputs.PinnedStart;

    /// <summary>Sets an event's inputs (its resource list too), keeping the late and pinned counts. Nothing is rescheduled.</summary>
    private void SetInputsCore(ScheduledEvent e, EventInputs inputs)
    {
        if (e.ResourceId != inputs.ResourceId)
        {
            _byResource[e.ResourceId].Remove(e);
            _byResource[inputs.ResourceId].Add(e);
            e.ResourceId = inputs.ResourceId;
        }

        _alapCount += (inputs.Constraint == ConstraintType.AsLateAsPossible ? 1 : 0) - (e.Constraint == ConstraintType.AsLateAsPossible ? 1 : 0);
        _pinnedCount += (inputs.PinnedStart is null ? 0 : 1) - (e.PinnedStart is null ? 0 : 1);
        e.Work = inputs.Work;
        e.Constraint = inputs.Constraint;
        e.ConstraintDate = inputs.ConstraintDate;
        e.Deadline = inputs.Deadline;
        e.PinnedStart = inputs.PinnedStart;
        e.Calendar = inputs.Calendar;
    }

    /// <summary>Changes how much work an event takes (what resizing a bar means), and reschedules.</summary>
    /// <returns>Ids of the events whose start, end, resource, lane or conflict flag changed (and, while
    /// <see cref="TrackCriticalPath"/> is on, whose critical flag changed).</returns>
    public IReadOnlyCollection<int> SetWork(int eventId, TimeSpan work)
    {
        CheckLive(eventId);
        if (work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(work), "Work cannot be negative.");
        }

        var e = _events[eventId];
        BeginChanges();
        try
        {
            TouchEvent(eventId);
            e.Work = work;
            var changed = new HashSet<int> { eventId };
            var resources = new HashSet<int> { e.ResourceId };
            Propagate(new List<int> { eventId }, changed, resources, new List<int> { eventId });
            return changed;
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>
    /// Late starts, slack and the critical path (the classic backward pass from <see cref="ProjectEnd"/>;
    /// resource conflicts are not taken into account). A pass over every event: to keep it current
    /// through moves and resizes at the cost of only what they touch, set
    /// <see cref="TrackCriticalPath"/> instead.
    /// </summary>
    public void ComputeCriticalPath()
    {
        var order = EnsureTopology();
        if (Direction == ScheduleDirection.Backward)
        {
            // The mirror: every event is as late as it can be already, so its late start is its start; how early
            // it could start without moving the project's first start is a forward pass from there.
            foreach (var id in order)
            {
                var e = _events[id];
                if (e.IsRemoved)
                {
                    continue;
                }

                EarlyOf(e);
                e.LateStart = e.Start;
                SetSlack(e);
            }

            _criticalEnd = FirstStart;
            return;
        }

        for (var i = order.Length - 1; i >= 0; i--)
        {
            var e = _events[order[i]];
            if (e.IsRemoved)
            {
                continue;
            }

            e.LateStart = LateStartOf(e);
            SetSlack(e);
        }

        _criticalEnd = ProjectEnd;
    }

    /// <summary>
    /// While true, <see cref="Move"/> and <see cref="SetWork"/> keep <see cref="ScheduledEvent.LateStart"/>,
    /// <see cref="ScheduledEvent.Slack"/> and <see cref="ScheduledEvent.Critical"/> current, and report the
    /// events whose <see cref="ScheduledEvent.Critical"/> flag changed. Turning it on computes the
    /// critical path once.
    /// </summary>
    /// <remarks>
    /// A late start depends only on the project end, the event's own work and its successors' late
    /// starts. So a move that leaves the project end where it was changes no late start at all, only the
    /// slack of the events that moved; a resize changes the late starts upstream of the resized event,
    /// and the walk stops where one comes out unchanged. Only a change of the project end itself, which
    /// moves every late start, costs the full pass.
    /// </remarks>
    public bool TrackCriticalPath
    {
        get => _trackCritical;
        set
        {
            if (value && !_trackCritical)
            {
                ComputeCriticalPath();
            }

            _trackCritical = value;
        }
    }

    private DateTime _criticalEnd;

    // ---- levelling --------------------------------------------------------------------------------

    /// <summary>
    /// Delays events so that no two on one resource overlap, keeping every dependency and calendar.
    /// The delays are made inputs: each delayed event gets a "not before" at its new start, so the result
    /// survives later edits and rescheduling, and an undo (<see cref="EditHistory.Level"/>) puts them back.
    /// </summary>
    /// <remarks>
    /// The serial method: events are placed one at a time, always the one that can start earliest among
    /// those whose predecessors are placed (ties: less slack first, so the critical path keeps its place,
    /// then by id), each into the first gap on its resource long enough for its work. Good, fast and
    /// deterministic; not optimal (no heuristic is, the problem is NP-hard).
    /// </remarks>
    /// <returns>Ids of the events it delayed.</returns>
    public IReadOnlyList<int> Level()
    {
        if (Direction == ScheduleDirection.Backward)
        {
            // Levelling delays events; a backward project has nowhere later to put them.
            return Array.Empty<int>();
        }

        BeginChanges();
        try
        {
            var before = _tracker is null ? null : Results();
            var delayed = LevelCore();
            foreach (var id in delayed)
            {
                TouchEvent(id);
            }

            TouchChangedResults(before);
            return delayed;
        }
        finally
        {
            EndChanges();
        }
    }

    private IReadOnlyList<int> LevelCore()
    {
        EnsureTopology();
        ComputeCriticalPath(); // slack for the tie-break
        var n = _events.Count;
        var placedStart = new DateTime[n];
        var placedEnd = new DateTime[n];
        var waiting = new int[n];
        var earliest = new DateTime[n];
        var booked = new List<List<(DateTime Start, DateTime End)>>(_resources.Count);
        for (var r = 0; r < _resources.Count; r++)
        {
            booked.Add(new List<(DateTime, DateTime)>());
        }

        // The next event to place: earliest first, then least slack, then the lower id.
        var ready = new IntHeap((a, b) =>
        {
            var c = earliest[a].CompareTo(earliest[b]);
            if (c == 0)
            {
                c = _events[a].Slack.CompareTo(_events[b].Slack);
            }

            return c != 0 ? c : a.CompareTo(b);
        });
        foreach (var e in _events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            waiting[e.Id] = _predecessors[e.Id].Count;
            earliest[e.Id] = e.PinnedStart ?? EarliestOf(e);
            if (waiting[e.Id] == 0)
            {
                ready.Push(e.Id);
            }
        }

        var delayed = new List<int>();
        while (ready.Count > 0)
        {
            var e = _events[ready.Pop()];
            var nextEarliest = earliest[e.Id];
            var calendar = CalendarOf(e);
            var start = Place(calendar, e, nextEarliest);
            var end = calendar.AddWork(start, e.Work);
            var slots = booked[e.ResourceId];
            if (e.PinnedStart is not null)
            {
                // Pinned: it stays where it is, and the others are fitted around it.
                if (end > start)
                {
                    slots.Insert(FirstEndingAfter(slots, start), (start, end));
                }
            }
            else if (end > start)
            {
                // The first booking that ends after the candidate start; while it starts before the
                // candidate ends, the candidate moves to its end and looks again.
                var i = FirstEndingAfter(slots, start);
                while (i < slots.Count && slots[i].Start < end)
                {
                    start = calendar.NextWorkingInstant(slots[i].End);
                    end = calendar.AddWork(start, e.Work);
                    i = FirstEndingAfter(slots, start);
                }

                slots.Insert(i, (start, end));
            }

            placedStart[e.Id] = start;
            placedEnd[e.Id] = end;
            if (!e.IsMilestone && e.PinnedStart is null && start > calendar.NextWorkingInstant(nextEarliest))
            {
                delayed.Add(e.Id);
            }

            foreach (var d in _successors[e.Id])
            {
                var successor = _events[d.To];
                var t = LinkStartBound(d, start, end, CalendarOf(successor), successor.Work);
                if (t > earliest[d.To] && successor.PinnedStart is null)
                {
                    earliest[d.To] = t;
                }

                if (--waiting[d.To] == 0)
                {
                    ready.Push(d.To);
                }
            }
        }

        // The delays become "start no earlier than" at the new start (in place of the rule each had).
        foreach (var id in delayed)
        {
            var e = _events[id];
            SetInputsCore(e, EventInputs.Of(e).WithConstraint(ConstraintType.StartNoEarlierThan, placedStart[id]));
        }

        ScheduleAllCore();
        return delayed;
    }

    /// <summary>Index of the first booking (sorted, not overlapping) that ends after <paramref name="t"/>.</summary>
    private static int FirstEndingAfter(List<(DateTime Start, DateTime End)> slots, DateTime t)
    {
        int lo = 0, hi = slots.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (slots[mid].End <= t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>Sets an event's inputs without rescheduling; for bulk changes followed by <see cref="ScheduleAll"/>.</summary>
    internal void SetInputs(int eventId, int resourceId, TimeSpan work, DateTime? notBefore) =>
        SetInputs(eventId, Moved(_events[eventId], notBefore, resourceId, work));

    /// <summary>Sets every input of an event without rescheduling; for bulk changes followed by <see cref="ScheduleAll"/>.</summary>
    internal void SetInputs(int eventId, EventInputs inputs)
    {
        TouchEvent(eventId);
        SetInputsCore(_events[eventId], inputs);
    }

    // ---- reading ----------------------------------------------------------------------------------

    /// <summary>The events on a resource, ordered by start (after scheduling).</summary>
    public IReadOnlyList<ScheduledEvent> EventsOn(int resourceId) => _byResource[resourceId];

    /// <summary>
    /// Adds to <paramref name="into"/> the events on <paramref name="resourceId"/> that overlap
    /// [<paramref name="from"/>, <paramref name="to"/>): a binary search, then only the hits. This is the
    /// query a virtualized timeline makes for every visible row on every scroll.
    /// </summary>
    public void EventsInWindow(int resourceId, DateTime from, DateTime to, List<ScheduledEvent> into)
    {
        var list = _byResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (list[mid].Start < earliest)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        for (var i = lo; i < list.Count && list[i].Start < to; i++)
        {
            // A milestone is an instant: it is in the window if it is at or after the window's start.
            if (list[i].End > from || (list[i].End == list[i].Start && list[i].Start >= from))
            {
                into.Add(list[i]);
            }
        }
    }

    /// <summary>
    /// How much work is booked on <paramref name="resourceId"/> between <paramref name="from"/> and
    /// <paramref name="to"/>, against how much working time its calendar has there. Each event counts the
    /// working time of its part inside the range, so overlapping events count once each (two at once book
    /// twice the time): booked above available is over-booked. Milestones book nothing.
    /// </summary>
    public ResourceLoad LoadOf(int resourceId, DateTime from, DateTime to)
    {
        if (to <= from)
        {
            return default;
        }

        var calendar = _resources[resourceId].Calendar ?? Calendar;
        var booked = TimeSpan.Zero;
        var list = _byResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (list[mid].Start < earliest)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        for (var i = lo; i < list.Count && list[i].Start < to; i++)
        {
            var e = list[i];
            if (e.End > from && e.End > e.Start)
            {
                booked += CalendarOf(e).WorkBetween(e.Start > from ? e.Start : from, e.End < to ? e.End : to);
            }
        }

        return new ResourceLoad(booked, calendar.WorkBetween(from, to));
    }

    /// <summary>
    /// The load of <paramref name="resourceId"/> in <paramref name="count"/> buckets of <paramref name="bucket"/>
    /// each from <paramref name="from"/>: <paramref name="booked"/>[i] gets the working time its events book in
    /// bucket i and <paramref name="available"/>[i] (if given) the calendar's working time there, exactly as
    /// <see cref="LoadOf"/> would give for each bucket. One sweep over the resource's events in start order.
    /// The arrays need <paramref name="count"/> entries; they are overwritten.
    /// </summary>
    public void LoadSeries(int resourceId, DateTime from, TimeSpan bucket, int count, TimeSpan[] booked, TimeSpan[]? available = null) =>
        LoadSeries(resourceId, UniformEdges(from, bucket, count), count, booked, available);

    /// <summary>
    /// <see cref="LoadSeries(int, DateTime, TimeSpan, int, TimeSpan[], TimeSpan[])"/> over buckets of any
    /// length: bucket i runs from <paramref name="edges"/>[i] to <paramref name="edges"/>[i + 1] (ascending;
    /// <paramref name="count"/> + 1 edges), so months and quarters can be buckets too.
    /// </summary>
    public void LoadSeries(int resourceId, IReadOnlyList<DateTime> edges, int count, TimeSpan[] booked, TimeSpan[]? available = null)
    {
        Array.Clear(booked, 0, count);
        if (available is not null)
        {
            Array.Clear(available, 0, count);
        }

        AddLoadSeries(resourceId, edges, count, booked, available, null);
    }

    /// <summary>
    /// The load of several resources added up (all of them, or those <paramref name="include"/> says yes to: a
    /// group, the rows a filter leaves), per bucket as in
    /// <see cref="LoadSeries(int, IReadOnlyList{DateTime}, int, TimeSpan[], TimeSpan[])"/>. The working time of
    /// each calendar is worked out once, however many resources share it.
    /// </summary>
    public void LoadSeries(Func<Resource, bool>? include, IReadOnlyList<DateTime> edges, int count, TimeSpan[] booked, TimeSpan[]? available = null)
    {
        Array.Clear(booked, 0, count);
        if (available is not null)
        {
            Array.Clear(available, 0, count);
        }

        var perCalendar = available is null ? null : new Dictionary<WorkCalendar, TimeSpan[]>();
        foreach (var r in _resources)
        {
            if (include is null || include(r))
            {
                AddLoadSeries(r.Id, edges, count, booked, available, perCalendar);
            }
        }
    }

    /// <summary>The load of several resources added up, in buckets of equal length (see the overload with edges).</summary>
    public void LoadSeries(Func<Resource, bool>? include, DateTime from, TimeSpan bucket, int count, TimeSpan[] booked, TimeSpan[]? available = null) =>
        LoadSeries(include, UniformEdges(from, bucket, count), count, booked, available);

    private static DateTime[] UniformEdges(DateTime from, TimeSpan bucket, int count)
    {
        if (bucket <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(bucket), "A bucket needs a length.");
        }

        var edges = new DateTime[count + 1];
        for (var i = 0; i <= count; i++)
        {
            edges[i] = from + TimeSpan.FromTicks(bucket.Ticks * i);
        }

        return edges;
    }

    private void AddLoadSeries(int resourceId, IReadOnlyList<DateTime> edges, int count, TimeSpan[] booked, TimeSpan[]? available, Dictionary<WorkCalendar, TimeSpan[]>? perCalendar)
    {
        if (count <= 0)
        {
            return;
        }

        var calendar = _resources[resourceId].Calendar ?? Calendar;
        if (available is not null)
        {
            if (perCalendar is null || !perCalendar.TryGetValue(calendar, out var avail))
            {
                avail = new TimeSpan[count];
                for (var i = 0; i < count; i++)
                {
                    avail[i] = edges[i + 1] > edges[i] ? calendar.WorkBetween(edges[i], edges[i + 1]) : TimeSpan.Zero;
                }

                perCalendar?.Add(calendar, avail);
            }

            for (var i = 0; i < count; i++)
            {
                available[i] += avail[i];
            }
        }

        // The first event that can reach the first bucket, by search (as EventsInWindow); then in start order,
        // each event adds its working time to the buckets it covers.
        var from = edges[0];
        var to = edges[count];
        var list = _byResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >> 1;
            if (list[mid].Start < earliest)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        for (var i = lo; i < list.Count && list[i].Start < to; i++)
        {
            var e = list[i];
            if (e.End <= from || e.End <= e.Start)
            {
                continue;
            }

            // The first bucket it touches, by search; then along while it lasts.
            int a = 0, z = count - 1;
            while (a < z)
            {
                var mid = (a + z) >> 1;
                if (edges[mid + 1] <= e.Start)
                {
                    a = mid + 1;
                }
                else
                {
                    z = mid;
                }
            }

            for (var b = a; b < count && edges[b] < e.End; b++)
            {
                var s = e.Start > edges[b] ? e.Start : edges[b];
                var t = e.End < edges[b + 1] ? e.End : edges[b + 1];
                if (t > s)
                {
                    booked[b] += CalendarOf(e).WorkBetween(s, t);
                }
            }
        }
    }

    // ---- internals --------------------------------------------------------------------------------

    /// <summary>Where an event may start by its constraint alone (forward): its links can only put it later.</summary>
    private DateTime EarliestOf(ScheduledEvent e)
    {
        var date = e.ConstraintDate ?? ProjectStart;
        switch (e.Constraint)
        {
            case ConstraintType.StartNoEarlierThan:
            case ConstraintType.MustStartOn:
                return date;
            case ConstraintType.FinishNoEarlierThan:
                var t = CalendarOf(e).SubtractWork(date, e.Work);
                return t > ProjectStart ? t : ProjectStart;
            case ConstraintType.MustFinishOn:
                return CalendarOf(e).SubtractWork(date, e.Work);
            default:
                return ProjectStart;
        }
    }

    private void Forward(ScheduledEvent e)
    {
        var calendar = CalendarOf(e);
        DateTime earliest;
        if (e.PinnedStart is { } pin)
        {
            earliest = pin;
        }
        else
        {
            earliest = EarliestOf(e);
            foreach (var d in _predecessors[e.Id])
            {
                // From where the predecessor is in the forward pass (an "as late as possible" one may sit later).
                var p = _events[d.From];
                if (p.EarlyEnd == default)
                {
                    continue; // added and not scheduled yet: it is when it is
                }

                var t = LinkStartBound(d, p.EarlyStart, p.EarlyEnd, calendar, e.Work);
                if (t > earliest)
                {
                    earliest = t;
                }
            }
        }

        e.Start = e.EarlyStart = Place(calendar, e, earliest);
        e.End = e.EarlyEnd = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Work);
        e.ConstraintViolated = Broken(e, calendar);
    }

    /// <summary>
    /// A backward project: as late as what waits for it allows (or the deadline), and earlier still for a
    /// "no later than" or "must" date; the links win over a date they cannot meet.
    /// </summary>
    private void Backward(ScheduledEvent e)
    {
        var calendar = CalendarOf(e);
        DateTime latest;
        if (e.PinnedStart is { } pin)
        {
            latest = pin;
        }
        else
        {
            var links = LatestByLinks(e, calendar);
            var date = e.ConstraintDate ?? default;
            var deadline = calendar.SubtractWork(ProjectDeadline!.Value, e.Work);
            latest = e.Constraint switch
            {
                ConstraintType.StartNoLaterThan or ConstraintType.MustStartOn => date,
                ConstraintType.FinishNoLaterThan => Min(deadline, calendar.SubtractWork(date, e.Work)),
                ConstraintType.MustFinishOn => calendar.SubtractWork(date, e.Work),
                _ => deadline,
            };
            if (links < latest)
            {
                latest = links;
            }
        }

        e.Start = e.EarlyStart = Place(calendar, e, latest);
        e.End = e.EarlyEnd = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Work);
        e.ConstraintViolated = Broken(e, calendar);
    }

    /// <summary>The latest an event may start so that every link to what waits for it holds (MaxValue: none waits).</summary>
    private DateTime LatestByLinks(ScheduledEvent e, WorkCalendar calendar)
    {
        var latest = DateTime.MaxValue;
        foreach (var d in _successors[e.Id])
        {
            var s = _events[d.To];
            if (s.End == default)
            {
                continue;
            }

            var t = LatestStartFor(d, s.Start, s.End, CalendarOf(s), calendar, e.Work);
            if (t < latest)
            {
                latest = t;
            }
        }

        return latest;
    }

    /// <summary>
    /// The latest start of a dependency's predecessor (of <paramref name="work"/>, on <paramref name="calendar"/>)
    /// that keeps it with its successor at <paramref name="start"/>-<paramref name="end"/> on <paramref name="successorCalendar"/>.
    /// </summary>
    private static DateTime LatestStartFor(Dependency d, DateTime start, DateTime end, WorkCalendar successorCalendar, WorkCalendar calendar, TimeSpan work)
    {
        // Back by the lag in the successor's calendar; without lag, to its previous working instant (an end at
        // 17:00 and one the next morning keep a successor that starts at 08:00 just the same).
        var t = successorCalendar.SubtractWork(d.Type is DependencyType.FinishToStart or DependencyType.StartToStart ? start : end, d.Lag);
        return d.Type is DependencyType.FinishToStart or DependencyType.FinishToFinish ? calendar.SubtractWork(t, work) : t;
    }

    /// <summary>
    /// The earliest start a dependency gives its successor (of <paramref name="work"/>, on <paramref name="calendar"/>),
    /// from its predecessor's <paramref name="start"/> and <paramref name="end"/>: by type, the predecessor's
    /// start or finish plus the lag, as the successor's start or finish.
    /// </summary>
    private static DateTime LinkStartBound(Dependency d, DateTime start, DateTime end, WorkCalendar calendar, TimeSpan work)
    {
        // Lag is waiting on the successor's side, so it counts in the successor's calendar. Without lag the
        // predecessor's time itself (a milestone can be there; anything else moves on to the next working
        // instant when placed).
        var t = Shift(calendar, d.Type is DependencyType.StartToStart or DependencyType.StartToFinish ? start : end, d.Lag);
        return d.Type is DependencyType.FinishToFinish or DependencyType.StartToFinish ? calendar.SubtractWork(t, work) : t;
    }

    /// <summary><paramref name="t"/> plus working time (minus, for a negative lag: a lead).</summary>
    private static DateTime Shift(WorkCalendar calendar, DateTime t, TimeSpan lag) => lag == TimeSpan.Zero ? t : calendar.AddWork(t, lag);

    /// <summary>Where an event that may start at <paramref name="t"/> starts: the next working instant (a milestone: <see cref="MilestoneTime"/>).</summary>
    private static DateTime Place(WorkCalendar calendar, ScheduledEvent e, DateTime t) =>
        e.IsMilestone ? MilestoneTime(calendar, t) : calendar.NextWorkingInstant(t);

    /// <summary>Whether an event, where it is, breaks the rule of its constraint (in working time).</summary>
    private static bool Broken(ScheduledEvent e, WorkCalendar calendar)
    {
        if (e.ConstraintDate is not { } date)
        {
            return false;
        }

        return e.Constraint switch
        {
            ConstraintType.StartNoEarlierThan => e.Start < Place(calendar, e, date),
            ConstraintType.StartNoLaterThan => e.Start > Place(calendar, e, date),
            ConstraintType.FinishNoEarlierThan => e.Start < Place(calendar, e, calendar.SubtractWork(date, e.Work)),
            ConstraintType.FinishNoLaterThan => e.Start > Place(calendar, e, calendar.SubtractWork(date, e.Work)),
            ConstraintType.MustStartOn => e.Start != Place(calendar, e, date),
            ConstraintType.MustFinishOn => e.Start != Place(calendar, e, calendar.SubtractWork(date, e.Work)),
            _ => false,
        };
    }

    /// <summary>"As late as possible" in a forward project, and not pinned.</summary>
    private static bool IsLate(ScheduledEvent e) => e.Constraint == ConstraintType.AsLateAsPossible && e.PinnedStart is null && !e.IsRemoved;

    /// <summary>
    /// Moves an "as late as possible" event from its forward place to the latest its successors (where they
    /// are) or the project's end allow. What waits for it was scheduled from its forward place, so nothing
    /// after it moves.
    /// </summary>
    private void PlaceLate(ScheduledEvent e)
    {
        var calendar = CalendarOf(e);
        var latest = calendar.SubtractWork(ProjectEnd, e.Work);
        var links = LatestByLinks(e, calendar);
        if (links < latest)
        {
            latest = links;
        }

        if (latest <= e.EarlyStart)
        {
            e.Start = e.EarlyStart;
            e.End = e.EarlyEnd;
            return;
        }

        e.Start = Place(calendar, e, latest);
        e.End = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Work);
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    /// <summary>
    /// Where a milestone (no work) goes: at <paramref name="t"/> itself if work can end or start then (so
    /// one that waits for an event ending at 17:00 is at 17:00, not the next morning), else at the next
    /// working instant.
    /// </summary>
    private static DateTime MilestoneTime(WorkCalendar calendar, DateTime t) =>
        calendar.PreviousWorkingInstant(t) == t ? t : calendar.NextWorkingInstant(t);

    /// <summary>
    /// Reschedules <paramref name="roots"/> and everything downstream of them, then the lanes and conflicts
    /// of every resource touched, the project end and (while tracked) the critical path.
    /// <paramref name="lateSeeds"/> are events whose late start may have changed for a reason other than
    /// a move (their work, their calendar or their successors changed): the late-start walk starts there.
    /// </summary>
    private void Propagate(List<int> roots, HashSet<int> changed, HashSet<int> resources, List<int>? lateSeeds)
    {
        var moved = new List<int>();
        EnsureTopology();
        var index = _topoIndex!;
        var backward = Direction == ScheduleDirection.Backward;
        if (backward && lateSeeds is not null)
        {
            // Backward, an event is placed from what waits for it: an event that lost or changed a successor
            // (a late seed) is placed again too.
            var all = new List<int>(roots.Count + lateSeeds.Count);
            foreach (var id in roots)
            {
                all.Add(id);
            }

            foreach (var id in lateSeeds)
            {
                all.Add(id);
            }

            roots = all;
        }

        // The events and everything downstream of them (upstream, backward), in the order they are placed.
        var seen = new HashSet<int>(roots);
        var affected = new List<int>(seen);
        for (var i = 0; i < affected.Count; i++)
        {
            foreach (var d in backward ? _predecessors[affected[i]] : _successors[affected[i]])
            {
                var next = backward ? d.From : d.To;
                if (seen.Add(next))
                {
                    affected.Add(next);
                }
            }
        }

        if (backward)
        {
            affected.Sort((a, b) => index[b].CompareTo(index[a]));
        }
        else
        {
            affected.Sort((a, b) => index[a].CompareTo(index[b]));
        }

        // Where each was, to tell what moved once "as late as possible" events have settled too.
        var touched = new List<int>(affected.Count);
        if (_wasMark.Length < _events.Count)
        {
            var n = _events.Count * 2;
            (_wasMark, _wasStart, _wasEnd, _wasGen) = (new int[n], new DateTime[n], new DateTime[n], 0);
        }

        _wasGen++;
        var early = new DateTime[affected.Count];
        for (var i = 0; i < affected.Count; i++)
        {
            var id = affected[i];
            var e = _events[id];
            Remember(id, touched);
            early[i] = e.EarlyStart;
            if (backward)
            {
                Backward(e);
            }
            else
            {
                Forward(e);
            }
        }

        var end = ProjectEnd;
        RecomputeProjectEnd();
        if (!backward && _alapCount > 0)
        {
            // Late events that may move: those just placed again, those whose successors were, and (with a new
            // project end) all of them. Latest first; one that moves may let its own late predecessors move.
            var pending = new IntHeap((a, b) => index[b].CompareTo(index[a]));
            var queued = new HashSet<int>();
            if (ProjectEnd != end)
            {
                foreach (var e in _events)
                {
                    QueueLate(e.Id, pending, queued);
                }
            }

            foreach (var id in affected)
            {
                QueueLate(id, pending, queued);
                QueuePredecessors(id, pending, queued);
            }

            if (lateSeeds is not null)
            {
                foreach (var id in lateSeeds)
                {
                    QueueLate(id, pending, queued);
                }
            }

            while (pending.Count > 0)
            {
                var e = _events[pending.Pop()];
                var (start, finish) = (e.Start, e.End);
                Remember(e.Id, touched);
                PlaceLate(e);
                if (e.Start != start || e.End != finish)
                {
                    QueuePredecessors(e.Id, pending, queued);
                }
            }
        }

        foreach (var id in touched)
        {
            var e = _events[id];
            if (e.Start != _wasStart[id] || e.End != _wasEnd[id])
            {
                changed.Add(e.Id);
                resources.Add(e.ResourceId);
                moved.Add(e.Id);
            }
        }

        foreach (var r in resources)
        {
            SortResource(r);
            RecomputeConflicts(r, changed);
        }

        if (_trackCritical)
        {
            // An "as late as possible" event can stay where it is while where it could start moves: its slack changes.
            for (var i = 0; i < affected.Count; i++)
            {
                var e = _events[affected[i]];
                if (e.EarlyStart != early[i] && e.Start == _wasStart[e.Id] && e.End == _wasEnd[e.Id])
                {
                    moved.Add(e.Id);
                }
            }

            UpdateCriticalPath(moved, lateSeeds, changed);
        }

        if (_tracker is { } tracker)
        {
            foreach (var id in changed)
            {
                tracker.Event(id, wasLive: true);
            }
        }
    }

    // Where each event was before a Propagate (by id; valid where _wasMark holds the current _wasGen).
    private int[] _wasMark = new int[0];
    private DateTime[] _wasStart = new DateTime[0];
    private DateTime[] _wasEnd = new DateTime[0];
    private int _wasGen;

    private void Remember(int id, List<int> touched)
    {
        if (_wasMark[id] != _wasGen)
        {
            var e = _events[id];
            (_wasMark[id], _wasStart[id], _wasEnd[id]) = (_wasGen, e.Start, e.End);
            touched.Add(id);
        }
    }

    private void QueueLate(int id, IntHeap pending, HashSet<int> queued)
    {
        if (IsLate(_events[id]) && queued.Add(id))
        {
            pending.Push(id);
        }
    }

    private void QueuePredecessors(int id, IntHeap pending, HashSet<int> queued)
    {
        foreach (var d in _predecessors[id])
        {
            QueueLate(d.From, pending, queued);
        }
    }

    private void UpdateCriticalPath(List<int> moved, List<int>? lateSeeds, HashSet<int> changed)
    {
        // Backward, slack runs from the project's first start, which any edit may move: a full pass. Forward,
        // a new project end moves every late start: the full pass too.
        if (Direction == ScheduleDirection.Backward || ProjectEnd != _criticalEnd)
        {
            var was = new bool[_events.Count];
            for (var i = 0; i < was.Length; i++)
            {
                was[i] = _events[i].Critical;
            }

            ComputeCriticalPath();
            for (var i = 0; i < was.Length; i++)
            {
                if (was[i] != _events[i].Critical)
                {
                    changed.Add(i);
                }
            }

            return;
        }

        // A pinned or "must" event's late start is its start: one that moved is a seed of the walk too.
        foreach (var id in moved)
        {
            if (FixedLate(_events[id]))
            {
                (lateSeeds ??= new List<int>()).Add(id);
            }
        }

        // Late starts: from the resized event upstream, latest in dependency order first, so every
        // successor is final before its predecessors read it. A late start that comes out unchanged
        // stops the walk on that branch.
        if (lateSeeds is { Count: > 0 })
        {
            var index = _topoIndex!;
            // Latest in dependency order first; an id is queued once at a time.
            var pending = new IntHeap((a, b) => index[b].CompareTo(index[a]));
            var queued = new HashSet<int>();
            var seeds = new HashSet<int>(lateSeeds);
            foreach (var seed in lateSeeds)
            {
                if (queued.Add(seed))
                {
                    pending.Push(seed);
                }
            }

            while (pending.Count > 0)
            {
                var id = pending.Pop();
                queued.Remove(id);
                var e = _events[id];
                if (e.IsRemoved)
                {
                    continue;
                }

                var late = LateStartOf(e);
                if (late == e.LateStart && !seeds.Contains(id))
                {
                    continue;
                }

                e.LateStart = late;
                if (SetSlack(e))
                {
                    changed.Add(id);
                }

                foreach (var d in _predecessors[id])
                {
                    if (queued.Add(d.From))
                    {
                        pending.Push(d.From);
                    }
                }
            }
        }

        // Slack is the distance from start to late start, so every event that moved has new slack.
        foreach (var id in moved)
        {
            if (SetSlack(_events[id]))
            {
                changed.Add(id);
            }
        }
    }

    /// <summary>Whether an event's late start is bound to where it is (pinned, or a "must" date).</summary>
    private static bool FixedLate(ScheduledEvent e) =>
        e.PinnedStart is not null || e.Constraint is ConstraintType.MustStartOn or ConstraintType.MustFinishOn;

    private DateTime LateStartOf(ScheduledEvent e)
    {
        var calendar = CalendarOf(e);
        var late = calendar.SubtractWork(ProjectEnd, e.Work);
        foreach (var d in _successors[e.Id])
        {
            var s = _events[d.To];
            var sc = CalendarOf(s);
            var t = LatestStartFor(d, s.LateStart, s.IsMilestone ? s.LateStart : sc.AddWork(s.LateStart, s.Work), sc, calendar, e.Work);
            if (t < late)
            {
                late = t;
            }
        }

        // A date it may not start or finish after, or a pin or a "must" date that holds it where it is.
        if (FixedLate(e) && e.Start < late)
        {
            late = e.Start;
        }
        else if (e.ConstraintDate is { } date && e.Constraint is ConstraintType.StartNoLaterThan or ConstraintType.FinishNoLaterThan)
        {
            var t = e.Constraint == ConstraintType.StartNoLaterThan ? date : calendar.SubtractWork(date, e.Work);
            if (t < late)
            {
                late = t;
            }
        }

        return late;
    }

    /// <summary>
    /// Backward: how early an event could start (in <see cref="ScheduledEvent.EarlyStart"/>) without moving the
    /// project's first start, from its predecessors' early places; a pin or a "must" date holds it where it is.
    /// </summary>
    private void EarlyOf(ScheduledEvent e)
    {
        var calendar = CalendarOf(e);
        var early = FirstStart;
        if (FixedLate(e))
        {
            early = e.Start;
        }
        else
        {
            foreach (var d in _predecessors[e.Id])
            {
                var p = _events[d.From];
                var t = LinkStartBound(d, p.EarlyStart, p.EarlyEnd, calendar, e.Work);
                if (t > early)
                {
                    early = t;
                }
            }

            if (e.ConstraintDate is { } date && e.Constraint is ConstraintType.StartNoEarlierThan or ConstraintType.FinishNoEarlierThan)
            {
                var t = e.Constraint == ConstraintType.StartNoEarlierThan ? date : calendar.SubtractWork(date, e.Work);
                if (t > early)
                {
                    early = t;
                }
            }
        }

        early = Place(calendar, e, early);
        // Never later than where it is: its slack is then zero (and a broken rule is the constraint's flag).
        e.EarlyStart = early < e.Start ? early : e.Start;
        e.EarlyEnd = e.IsMilestone ? e.EarlyStart : calendar.AddWork(e.EarlyStart, e.Work);
    }

    private static readonly TimeSpan CriticalTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Recomputes slack from the early start (the start, but for an "as late as possible" event its forward place;
    /// backward, how early it could start) to the late start. Returns whether the critical flag changed.
    /// </summary>
    private bool SetSlack(ScheduledEvent e)
    {
        var was = e.Critical;
        e.Slack = Direction == ScheduleDirection.Backward
            ? CalendarOf(e).WorkBetween(e.EarlyStart, e.Start)
            : CalendarOf(e).WorkBetween(e.EarlyStart, e.LateStart);
        e.Critical = e.Slack <= CriticalTolerance;
        return was != e.Critical;
    }

    private int[] EnsureTopology()
    {
        if (_topoOrder is { } done)
        {
            return done;
        }

        var n = _events.Count;
        var indegree = new int[n];
        for (var i = 0; i < n; i++)
        {
            indegree[i] = _predecessors[i].Count;
        }

        var order = new int[n];
        var count = 0;
        var queue = new Queue<int>();
        for (var i = 0; i < n; i++)
        {
            if (indegree[i] == 0)
            {
                queue.Enqueue(i);
            }
        }

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            order[count++] = id;
            foreach (var d in _successors[id])
            {
                if (--indegree[d.To] == 0)
                {
                    queue.Enqueue(d.To);
                }
            }
        }

        if (count < n)
        {
            var stuck = new List<int>();
            for (var i = 0; i < n; i++)
            {
                if (indegree[i] > 0)
                {
                    stuck.Add(i);
                }
            }

            throw new DependencyCycleException(stuck.ToArray());
        }

        var index = new int[n];
        for (var i = 0; i < n; i++)
        {
            index[order[i]] = i;
        }

        _topoIndex = index;
        return _topoOrder = order;
    }

    private static readonly Comparison<ScheduledEvent> ByStart = (a, b) =>
    {
        var c = a.Start.CompareTo(b.Start);
        if (c == 0)
        {
            c = a.End.CompareTo(b.End);
        }

        return c == 0 ? a.Id.CompareTo(b.Id) : c;
    };

    private void SortResource(int r)
    {
        var list = _byResource[r];
        list.Sort(ByStart);
        var longest = TimeSpan.Zero;
        foreach (var e in list)
        {
            var span = e.End - e.Start;
            if (span > longest)
            {
                longest = span;
            }
        }

        _longestOnResource[r] = longest;
    }

    /// <summary>
    /// One sweep in start order for conflicts and lanes. An event that starts before the furthest end so
    /// far overlaps that event; it goes in the lowest lane whose last event has ended.
    /// </summary>
    private void RecomputeConflicts(int r, HashSet<int>? changed)
    {
        var list = _byResource[r];
        var conflicts = 0;
        var was = new bool[list.Count];
        var wasLane = new int[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            was[i] = list[i].Conflict;
            wasLane[i] = list[i].Lane;
            list[i].Conflict = false;
        }

        _laneEnds.Clear();
        var furthestEnd = DateTime.MinValue;
        var furthest = -1;
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
            if (e.IsMilestone)
            {
                // An instant: it overlaps nothing and keeps no lane busy. It goes in the lowest lane free
                // at its time (lane 0 if none is), drawn over whatever is there.
                var free = 0;
                while (free < _laneEnds.Count && _laneEnds[free] > e.Start)
                {
                    free++;
                }

                e.Lane = free < _laneEnds.Count ? free : 0;
                continue;
            }

            if (e.Start < furthestEnd)
            {
                e.Conflict = true;
                list[furthest].Conflict = true;
            }

            if (e.End > furthestEnd)
            {
                furthestEnd = e.End;
                furthest = i;
            }

            var lane = 0;
            while (lane < _laneEnds.Count && _laneEnds[lane] > e.Start)
            {
                lane++;
            }

            if (lane == _laneEnds.Count)
            {
                _laneEnds.Add(e.End);
            }
            else
            {
                _laneEnds[lane] = e.End;
            }

            e.Lane = lane;
        }

        var lanes = Math.Max(1, _laneEnds.Count);
        if (_resources[r].LaneCount != lanes)
        {
            _resources[r].LaneCount = lanes;
            LayoutVersion++;
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (wasLane[i] != list[i].Lane)
            {
                changed?.Add(list[i].Id);
            }

            if (list[i].Conflict)
            {
                conflicts++;
            }

            if (was[i] == list[i].Conflict)
            {
                continue;
            }

            ConflictCount += list[i].Conflict ? 1 : -1;
            changed?.Add(list[i].Id);
        }

        _resources[r].ConflictCount = conflicts;
    }

    private readonly List<DateTime> _laneEnds = new();

    /// <summary>
    /// The project's end and first start. Forward, from the events' forward places (an "as late as possible"
    /// event never ends later than its own forward place or what follows it, so the end is the same).
    /// </summary>
    private void RecomputeProjectEnd()
    {
        var backward = Direction == ScheduleDirection.Backward;
        var anchor = backward ? ProjectDeadline!.Value : ProjectStart;
        var end = backward ? DateTime.MinValue : ProjectStart;
        var first = DateTime.MaxValue;
        foreach (var e in _events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            // Backward, EarlyStart holds the slack's early bound: the places are Start and End.
            var (s0, e0) = backward ? (e.Start, e.End) : (e.EarlyStart, e.EarlyEnd);
            if (e0 > end)
            {
                end = e0;
            }

            if (s0 < first)
            {
                first = s0;
            }
        }

        ProjectEnd = end == DateTime.MinValue ? anchor : end;
        FirstStart = first == DateTime.MaxValue ? anchor : first;
    }

    private void CheckEvent(int id)
    {
        if ((uint)id >= (uint)_events.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "No event " + id + ".");
        }
    }

    /// <summary>An event that exists and is not removed: the ones that can be edited.</summary>
    private void CheckLive(int id)
    {
        CheckEvent(id);
        if (_events[id].IsRemoved)
        {
            throw new InvalidOperationException("Event " + id + " has been removed.");
        }
    }

    private void CheckResource(int id)
    {
        if ((uint)id >= (uint)_resources.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "No resource " + id + ".");
        }
    }
}
