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
public sealed partial class Schedule
{
    private readonly List<Resource> _resources = new();
    private int _removedResources;
    private readonly List<ScheduledEvent> _events = new();
    private readonly List<List<Dependency>> _successors = new();
    private readonly List<List<Dependency>> _predecessors = new();
    private readonly List<List<ScheduledEvent>> _byResource = new();
    // 0.9.4: per row, the longest span (start to buffer end) of its events outside _apartOnResource, and those few far longer
    // events, in start order (null when there are none). See SortResource.
    private readonly List<TimeSpan> _longestOnResource = new();
    private readonly List<ScheduledEvent[]?> _apartOnResource = new();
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

    /// <summary>
    /// 0.7.0 part 3: what this schedule's times are. <see cref="TimeKind.Local"/> (the default): wall-clock times, nothing
    /// converted. <see cref="TimeKind.Utc"/>: UTC instants, shown in <see cref="DisplayTimeZone"/>; give the calendars a
    /// <see cref="WorkCalendar.TimeZone"/> so their hours are a zone's wall clock.
    /// </summary>
    public TimeKind TimeKind { get; set; }

    /// <summary>
    /// 0.7.0 part 3: the zone a <see cref="TimeKind.Utc"/> schedule is shown in (the timeline's header, its labels, the
    /// exports); null shows UTC. TimelineModel.SetDisplayTimeZone changes it while the timeline runs.
    /// </summary>
    public TimeZoneRules? DisplayTimeZone { get; set; }

    /// <summary>0.7.0 part 3: a time of this schedule as the display zone shows it (as it is, for a <see cref="TimeKind.Local"/> schedule).</summary>
    public DateTime ToDisplay(DateTime t) => TimeKind == TimeKind.Utc && DisplayTimeZone is { } z ? z.ToLocal(t) : t;

    /// <summary>0.7.0 part 3: a time read in the display zone, as this schedule keeps it (as it is, for a <see cref="TimeKind.Local"/> schedule).</summary>
    public DateTime FromDisplay(DateTime t) => TimeKind == TimeKind.Utc && DisplayTimeZone is { } z ? z.ToUtc(t) : t;

    /// <summary>Events without a constraint or predecessors start here.</summary>
    public DateTime ProjectStart { get; }

    /// <summary>Every resource slot by id, <b>including removed ones</b> (<see cref="Resource.IsRemoved"/>).</summary>
    public IReadOnlyList<Resource> Resources => _resources;

    /// <summary>
    /// 0.7.0: what levelling takes an event whose <see cref="ScheduledEvent.Editable"/> and <see cref="ScheduledEvent.StartEditable"/>
    /// are null to be: movable (true, the default) or fixed. A timeline sets it from its own defaults (TimelineOptions.Editable and
    /// StartEditable). An event set to false is fixed whatever this says.
    /// </summary>
    public bool EditableByDefault { get; set; } = true;

    /// <summary>0.7.0: how many resources there are, not counting removed ones.</summary>
    public int ResourceCount => _resources.Count - _removedResources;

    /// <summary>
    /// 0.7.0: goes up whenever a resource is added, removed, restored or renamed: a timeline compares it to know when
    /// to build its rows again.
    /// </summary>
    public int ResourceVersion { get; private set; }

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
            set.IsLoad = IsLoading;
            set.Keys = EventKeys;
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
        _apartOnResource.Add(null);
        ResourceVersion++;
        return r;
    }

    /// <summary>0.7.0: renames a resource (<see cref="EditHistory.RenameResource"/> remembers it).</summary>
    public void RenameResource(int resourceId, string name)
    {
        CheckResource(resourceId);
        _resources[resourceId].Name = name ?? throw new ArgumentNullException(nameof(name));
        ResourceVersion++;
    }

    /// <summary>
    /// 0.7.0: takes a resource away. It must have no events (move them first: <see cref="EditHistory.RemoveResource"/> can);
    /// its slot stays, so ids do not change, and <see cref="RestoreResource"/> brings it back.
    /// </summary>
    /// <exception cref="InvalidOperationException">Events are still on it.</exception>
    public void RemoveResource(int resourceId)
    {
        CheckResource(resourceId);
        if (_byResource[resourceId].Count > 0)
        {
            throw new InvalidOperationException(_resources[resourceId].Name + " still has events: move them first.");
        }

        _resources[resourceId].IsRemoved = true;
        _removedResources++;
        ResourceVersion++;
    }

    /// <summary>0.7.0: brings back a removed resource (what undoing its removal does).</summary>
    public void RestoreResource(int resourceId)
    {
        if ((uint)resourceId >= (uint)_resources.Count || !_resources[resourceId].IsRemoved)
        {
            return;
        }

        _resources[resourceId].IsRemoved = false;
        _removedResources--;
        ResourceVersion++;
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

        var resources = new HashSet<int>();
        AddRows(resources, e);
        foreach (var r in resources)
        {
            _byResource[r].Remove(e);
        }

        if (e.Conflict)
        {
            e.Conflict = false;
            ConflictCount--;
        }

        e.PrimaryConflict = false;
        if (e.ExtraConflict is { } flags)
        {
            Array.Clear(flags, 0, flags.Length);
        }

        e.IsRemoved = true;
        e.Critical = false;
        e.Lane = 0;
        _removedCount++;

        var changed = new HashSet<int> { eventId };
        // What waited for it may start earlier; what it waited for has one successor fewer, so its late
        // start may be later.
        Propagate(successors, changed, resources, predecessors);
        return changed;
    }

    // 0.9.1: RemoveEventCore without its Propagate, for Unload: what the event touched is added to the lists, and Unload places
    // what is left once, not once an event (which re-sorted a row for each). Kept in step with RemoveEventCore by hand: sharing
    // it would grow every app that removes events (the performance demo by 154 bytes) for a loader's sake.
    private void Detach(int eventId, List<int> successors, List<int> predecessors, HashSet<int> rows, HashSet<int> resources, HashSet<int> changed)
    {
        var e = _events[eventId];
        TouchEvent(eventId);
        TouchDependenciesOf(eventId);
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

        rows.Clear();
        AddRows(rows, e);
        foreach (var r in rows)
        {
            _byResource[r].Remove(e);
            resources.Add(r);
        }

        if (e.Conflict)
        {
            e.Conflict = false;
            ConflictCount--;
        }

        e.PrimaryConflict = false;
        if (e.ExtraConflict is { } flags)
        {
            Array.Clear(flags, 0, flags.Length);
        }

        e.IsRemoved = true;
        e.Critical = false;
        e.Lane = 0;
        _removedCount++;
        changed.Add(eventId);
    }

    /// <summary>
    /// 0.7.0 part 2: adds an event as <see cref="AddEvent"/> does, in a slot that <see cref="Unload"/> gave up when there is
    /// one (a new event under a reused id), so that a loader that keeps loading and dropping data keeps its memory bounded.
    /// </summary>
    public ScheduledEvent AddLoaded(string name, int resourceId, TimeSpan work, DateTime? notBefore = null)
    {
        CheckResource(resourceId);
        if (work < TimeSpan.Zero)
        {
            return AddEvent(name, resourceId, work, notBefore);
        }

        var free = _free ??= new List<int>();
        if (free.Count == 0)
        {
            Reserve(Math.Max(64, _events.Count / 2), resourceId);
        }

        // A slot that Unload gave up (never one an undo may bring back) takes the new event.
        var slot = free[free.Count - 1];
        free.RemoveAt(free.Count - 1);
        var reused = new ScheduledEvent(slot, name ?? throw new ArgumentNullException(nameof(name)), resourceId, work, notBefore);
        BeginChanges();
        _events[slot] = reused;
        _removedCount--;
        _tracker?.Event(slot, wasLive: false);
        _byResource[resourceId].Add(reused);
        EndChanges();
        return reused;
    }

    // 0.7.0 part 2: empty slots for AddLoaded, made many at a time (the order of events grows once, not once an event).
    private void Reserve(int count, int resourceId)
    {
        var first = _events.Count;
        for (var k = 0; k < count; k++)
        {
            _events.Add(new ScheduledEvent(first + k, "", resourceId, TimeSpan.Zero, null) { IsRemoved = true });
            _successors.Add(new List<Dependency>());
            _predecessors.Add(new List<Dependency>());
        }

        _removedCount += count;
        if (_topoOrder is { } order && _topoIndex is { } index)
        {
            // Empty slots have no dependencies: they go last in the order, and the order stays valid.
            var at = order.Length;
            Array.Resize(ref order, at + count);
            Array.Resize(ref index, at + count);
            for (var k = 0; k < count; k++)
            {
                order[at + k] = first + k;
                index[first + k] = at + k;
            }

            (_topoOrder, _topoIndex) = (order, index);
        }

        for (var k = count - 1; k >= 0; k--)
        {
            _free!.Add(first + k);
        }
    }

    // 0.7.0 part 2: slots given up by Unload or made by Reserve, taken again by AddLoaded.
    private List<int>? _free;

    /// <summary>
    /// 0.7.0 part 2: takes events out of the schedule as <see cref="RemoveEvent"/> does (one <see cref="Changed"/> set for
    /// all of them), and gives their slots up: a later <see cref="AddLoaded"/> may take a slot again, with a new event under
    /// the same id. For data that a loader holds for a while and drops again (an event source, <c>SourceLoader</c>), so
    /// that memory stays bounded. Never unload an event that an <see cref="EditHistory"/> step refers to: its undo would
    /// reach the new event in that slot.
    /// </summary>
    /// <returns>Ids of the events whose start, end, lane or conflict flag changed (the unloaded ones included).</returns>
    public IReadOnlyCollection<int> Unload(IReadOnlyList<int> eventIds)
    {
        if (eventIds is null)
        {
            throw new ArgumentNullException(nameof(eventIds));
        }

        var changed = new HashSet<int>();
        BeginChanges();
        try
        {
            _free ??= new List<int>();
            var successors = new List<int>();
            var predecessors = new List<int>();
            var resources = new HashSet<int>();
            var rows = new HashSet<int>();
            foreach (var id in eventIds)
            {
                if ((uint)id >= (uint)_events.Count || _events[id].IsRemoved)
                {
                    continue;
                }

                // 0.9.1: while loading, the end only grows (Propagate): letting go of the last event (or the first) leaves
                // it to be found again, once, when the load closes.
                var e = _events[id];
                _endsStale |= _loadDepth > 0 && (e.EarlyEnd >= ProjectEnd || e.EarlyStart <= FirstStart);
                Detach(id, successors, predecessors, rows, resources, changed);
                _free.Add(id);
            }

            // 0.9.1: what is left is placed once, and each row sorted and checked once (it was once an event).
            successors.RemoveAll(id => _events[id].IsRemoved);
            predecessors.RemoveAll(id => _events[id].IsRemoved);
            if (changed.Count > 0)
            {
                Propagate(successors, changed, resources, predecessors);
            }
        }
        finally
        {
            EndChanges();
        }

        return changed;
    }

    /// <summary>
    /// 0.7.0 part 2: opens a load: what is added, placed and unloaded until <see cref="EndLoad"/> is raised as one
    /// <see cref="Changed"/> set with <see cref="ChangeSet.IsLoad"/>, data loaded rather than an edit to save. Nests.
    /// </summary>
    public void BeginLoad()
    {
        if (_loadDepth++ == 0)
        {
            BeginChanges();
        }
    }

    /// <summary>0.7.0 part 2: closes <see cref="BeginLoad"/>.</summary>
    public void EndLoad()
    {
        if (_loadDepth == 0)
        {
            return;
        }

        try
        {
            if (_loadDepth == 1)
            {
                if (_endsStale)
                {
                    _endsStale = false;
                    RecomputeProjectEnd();
                }

                // Still loading while the set is built, so it is marked as a load.
                EndChanges();
            }
        }
        finally
        {
            _loadDepth--;
        }
    }

    private int _loadDepth;
    private bool _endsStale;

    /// <summary>0.7.0 part 2: whether a <see cref="BeginLoad"/> is open.</summary>
    public bool IsLoading => _loadDepth > 0;

    /// <summary>
    /// 0.7.0 part 2: the outside ids of events that came from elsewhere (an event source's own ids), handed to every
    /// <see cref="ChangeSet"/> (<see cref="ChangeSet.KeyOf"/>) so a save can use them. Set by a loader; null by default.
    /// </summary>
    public IEventKeys? EventKeys { get; set; }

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
        var resources = new HashSet<int>();
        AddRows(resources, e);
        foreach (var r in resources)
        {
            _byResource[r].Add(e);
        }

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
    /// 0.7.0 part 2: <see cref="Reschedule(int)"/> for many events at once (a loader's batch): each resource touched is sorted
    /// and checked for conflicts once, not once an event.
    /// </summary>
    public IReadOnlyCollection<int> Reschedule(IReadOnlyList<int> eventIds)
    {
        var roots = new List<int>(eventIds.Count);
        var changed = new HashSet<int>();
        var resources = new HashSet<int>();
        foreach (var id in eventIds)
        {
            CheckLive(id);
            roots.Add(id);
            changed.Add(id);
            resources.Add(_events[id].ResourceId);
        }

        BeginChanges();
        try
        {
            foreach (var id in roots)
            {
                TouchEvent(id);
            }

            Propagate(roots, changed, resources, new List<int>(roots));
            if (_loadDepth > 0 && Direction == ScheduleDirection.Forward && _alapCount == 0)
            {
                foreach (var id in changed)
                {
                    var e = _events[id];
                    ProjectEnd = e.EarlyEnd > ProjectEnd ? e.EarlyEnd : ProjectEnd;
                    FirstStart = e.EarlyStart < FirstStart ? e.EarlyStart : FirstStart;
                }
            }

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
        var bound = Place(calendar, s, LinkStartBound(d, p.Start, p.End, calendar, s.Span));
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
            e.PrimaryConflict = false;
            if (e.ExtraConflict is { } flags)
            {
                Array.Clear(flags, 0, flags.Length);
            }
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
            var inputs = Moved(_events[eventId], notBefore, resourceId, work);
            CheckInputs(inputs);
            return UpdateCore(eventId, inputs);
        }
        finally
        {
            EndChanges();
        }
    }

    /// <summary>What a move to <paramref name="notBefore"/> means for an event's inputs (see <see cref="Move"/>).</summary>
    internal EventInputs Moved(ScheduledEvent e, DateTime? notBefore, int resourceId, TimeSpan work) =>
        Moved(EventInputs.Of(e).With(resourceId, work), e, notBefore);

    /// <summary><paramref name="inputs"/> (the event's, changed) with the event moved to <paramref name="notBefore"/>.</summary>
    internal EventInputs Moved(EventInputs inputs, ScheduledEvent e, DateTime? notBefore)
    {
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

    /// <summary>
    /// Assigns the event to another resource as well, with <paramref name="units"/> of it (1 is full time): it has a bar
    /// on that row too and counts in its overlaps and load. Effort-driven, it gets shorter. Reschedules it and what depends on it.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Move"/>.</returns>
    public IReadOnlyCollection<int> AddAssignment(int eventId, int resourceId, double units = 1)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, WithAssignment(_events[eventId], resourceId, units));
    }

    /// <summary>
    /// Takes the event off one of its resources. Off its primary one, the next assignment becomes the primary; its
    /// only resource cannot be taken away (move it instead).
    /// </summary>
    public IReadOnlyCollection<int> RemoveAssignment(int eventId, int resourceId)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, WithoutAssignment(_events[eventId], resourceId));
    }

    /// <summary>Changes how much of a resource the event takes there (it must be assigned to it).</summary>
    public IReadOnlyCollection<int> SetUnits(int eventId, int resourceId, double units)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, WithUnits(_events[eventId], resourceId, units));
    }

    /// <summary>
    /// Moves one of the event's assignments from one resource to another (its units with it), the rest staying: what
    /// dropping one of its bars on another row means.
    /// </summary>
    public IReadOnlyCollection<int> Reassign(int eventId, int fromResourceId, int toResourceId)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, Reassigned(_events[eventId], fromResourceId, toResourceId));
    }

    /// <summary>Effort-driven or not (<see cref="ScheduledEvent.EffortDriven"/>): with it, more units make it shorter.</summary>
    public IReadOnlyCollection<int> SetEffortDriven(int eventId, bool effortDriven)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithEffortDriven(effortDriven));
    }

    /// <summary>
    /// Splits the event at <paramref name="at"/> (a time inside it): it stops there and goes on after
    /// <paramref name="gap"/> of working time, and what follows it moves by as much. The pause is free time on its rows.
    /// A time in an existing pause lengthens that pause.
    /// </summary>
    public IReadOnlyCollection<int> Split(int eventId, DateTime at, TimeSpan gap)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithSplits(SplitAt(_events[eventId], at, gap)));
    }

    /// <summary>Sets every pause of the event at once (null or empty: in one piece again). Offsets past its duration count for nothing.</summary>
    public IReadOnlyCollection<int> SetSplits(int eventId, IReadOnlyList<EventSplit>? splits)
    {
        CheckLive(eventId);
        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithSplits(NormalSplits(splits)));
    }

    /// <summary>
    /// Working time kept free on its rows before and after it (set-up and clean-up): drawn as thin tails, counted for
    /// overlaps and levelling, not for links.
    /// </summary>
    public IReadOnlyCollection<int> SetBuffers(int eventId, TimeSpan before, TimeSpan after)
    {
        CheckLive(eventId);
        if (before < TimeSpan.Zero || after < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(before), "A buffer cannot be negative.");
        }

        return ApplyInputs(eventId, EventInputs.Of(_events[eventId]).WithBuffers(before, after));
    }

    /// <summary>
    /// 0.7.0: sets the event's edit flags (<see cref="ScheduledEvent.Editable"/> and the others). They change what a user may do
    /// on a timeline, not the schedule, so nothing is rescheduled; levelling keeps a locked event where it is.
    /// </summary>
    public void SetEditFlags(int eventId, EventEditFlags flags)
    {
        CheckLive(eventId);
        BeginChanges();
        TouchEvent(eventId);
        var e = _events[eventId];
        e.Editable = flags.Editable;
        e.StartEditable = flags.StartEditable;
        e.DurationEditable = flags.DurationEditable;
        e.ResourceEditable = flags.ResourceEditable;
        e.AllowOverlap = flags.AllowOverlap;
        RulesInUse();
        EndChanges();
    }

    /// <summary>
    /// 0.9.0: an independent copy with the same ids, inputs (resources and their calendars, work, rules, links, flags, areas,
    /// progress, names) and results, for trying an edit out ("what if") without touching this one. Calendars are shared,
    /// not copied; the copy has no listeners, keys or history.
    /// </summary>
    public Schedule Copy()
    {
        var c = new Schedule(Calendar, ProjectStart)
        {
            TimeKind = TimeKind,
            DisplayTimeZone = DisplayTimeZone,
            EditableByDefault = EditableByDefault,
        };
        foreach (var r in _resources)
        {
            c.AddResource(r.Name, r.Calendar).Tag = r.Tag;
        }

        foreach (var e in _events)
        {
            var copy = c.AddEvent(e.Name, e.ResourceId, e.Work);
            c.SetInputsCore(copy, EventInputs.Of(e));
            copy.PercentDone = e.PercentDone;
            copy.Editable = e.Editable;
            copy.StartEditable = e.StartEditable;
            copy.DurationEditable = e.DurationEditable;
            copy.ResourceEditable = e.ResourceEditable;
            copy.AllowOverlap = e.AllowOverlap;
            copy.ConstrainTo = e.ConstrainTo;
            copy.SeriesId = e.SeriesId;
            copy.SeriesName = e.SeriesName;
            copy.OccurrenceDate = e.OccurrenceDate;
        }

        foreach (var e in _events)
        {
            if (!e.IsRemoved)
            {
                foreach (var d in _successors[e.Id])
                {
                    c.AddDependency(d.From, d.To, d.Lag, d.Type);
                }
            }
        }

        if (Direction == ScheduleDirection.Backward)
        {
            c.Direction = Direction;
            c.ProjectDeadline = ProjectDeadline;
        }

        if (_rulesMark is not null)
        {
            c.RulesInUse();
        }

        c.ScheduleAll();
        foreach (var e in _events)
        {
            if (e.IsRemoved)
            {
                c.RemoveEvent(e.Id);
            }
        }

        foreach (var r in _resources)
        {
            if (r.IsRemoved)
            {
                c.RemoveResource(r.Id);
            }
        }

        c.TrackCriticalPath = TrackCriticalPath;
        return c;
    }

    /// <summary>0.7.0: where the event may be dropped or resized to (null: anywhere). Nothing is rescheduled.</summary>
    public void SetConstrainTo(int eventId, EventArea? area)
    {
        CheckLive(eventId);
        BeginChanges();
        TouchEvent(eventId);
        _events[eventId].ConstrainTo = area;
        RulesInUse();
        EndChanges();
    }

    // 0.7.0: the first event with flags or an area leaves a mark, and the timelines watching are told then (or as they start
    // to watch). Through a virtual call on the mark, so that a timeline's rule checks are not in a download that sets no rules.
    private RulesMark? _rulesMark;
    private List<IRulesWatcher>? _rulesWatchers;

    internal void WatchRules(IRulesWatcher watcher)
    {
        (_rulesWatchers ??= new List<IRulesWatcher>()).Add(watcher);
        _rulesMark?.Tell(watcher);
    }

    private void RulesInUse()
    {
        if (_rulesMark is null)
        {
            _rulesMark = new RulesSet();
            foreach (var w in _rulesWatchers ?? new List<IRulesWatcher>())
            {
                _rulesMark.Tell(w);
            }
        }
    }

    private abstract class RulesMark
    {
        public abstract void Tell(IRulesWatcher watcher);
    }

    private sealed class RulesSet : RulesMark
    {
        public override void Tell(IRulesWatcher watcher) => watcher.RulesInUse();
    }

    /// <summary>Its priority, 0 to 1,000 (500 by default): levelling books the higher first. Nothing moves now.</summary>
    public void SetPriority(int eventId, int priority)
    {
        CheckLive(eventId);
        BeginChanges();
        TouchEvent(eventId);
        _events[eventId].Priority = CheckPriority(priority);
        EndChanges();
    }

    internal static int CheckPriority(int priority) =>
        priority is >= 0 and <= 1000 ? priority : throw new ArgumentOutOfRangeException(nameof(priority), "Priority is from 0 to 1,000.");

    internal EventInputs WithAssignment(ScheduledEvent e, int resourceId, double units)
    {
        CheckResource(resourceId);
        var add = new Assignment(resourceId, units);
        if (e.IsAssignedTo(resourceId))
        {
            throw new InvalidOperationException(e.Name + " is already on resource " + resourceId + ".");
        }

        var was = e.Extra ?? Array.Empty<Assignment>();
        var extra = new Assignment[was.Length + 1];
        Array.Copy(was, extra, was.Length);
        extra[was.Length] = add;
        return EventInputs.Of(e).WithAssignments(e.ResourceId, e.Units, extra);
    }

    internal EventInputs WithoutAssignment(ScheduledEvent e, int resourceId)
    {
        var slot = e.SlotOn(resourceId);
        if (slot == -2)
        {
            throw new InvalidOperationException(e.Name + " is not on resource " + resourceId + ".");
        }

        var was = e.Extra ?? Array.Empty<Assignment>();
        if (slot == -1)
        {
            if (was.Length == 0)
            {
                throw new InvalidOperationException(e.Name + " has no other resource.");
            }

            return EventInputs.Of(e).WithAssignments(was[0].ResourceId, was[0].Units, Without(was, 0));
        }

        return EventInputs.Of(e).WithAssignments(e.ResourceId, e.Units, Without(was, slot));
    }

    internal EventInputs WithUnits(ScheduledEvent e, int resourceId, double units)
    {
        var slot = e.SlotOn(resourceId);
        var a = new Assignment(resourceId, units);
        if (slot == -2)
        {
            throw new InvalidOperationException(e.Name + " is not on resource " + resourceId + ".");
        }

        if (slot == -1)
        {
            return EventInputs.Of(e).WithAssignments(e.ResourceId, units, e.Extra);
        }

        var extra = (Assignment[])e.Extra!.Clone();
        extra[slot] = a;
        return EventInputs.Of(e).WithAssignments(e.ResourceId, e.Units, extra);
    }

    internal EventInputs Reassigned(ScheduledEvent e, int from, int to)
    {
        CheckResource(to);
        var slot = e.SlotOn(from);
        if (slot == -2)
        {
            throw new InvalidOperationException(e.Name + " is not on resource " + from + ".");
        }

        if (from == to)
        {
            return EventInputs.Of(e);
        }

        if (e.IsAssignedTo(to))
        {
            throw new InvalidOperationException(e.Name + " is already on resource " + to + ".");
        }

        if (slot == -1)
        {
            return EventInputs.Of(e).WithAssignments(to, e.Units, e.Extra);
        }

        var extra = (Assignment[])e.Extra!.Clone();
        extra[slot] = new Assignment(to, extra[slot].Units);
        return EventInputs.Of(e).WithAssignments(e.ResourceId, e.Units, extra);
    }

    private static Assignment[]? Without(Assignment[] list, int index)
    {
        if (list.Length <= 1)
        {
            return null;
        }

        var rest = new Assignment[list.Length - 1];
        for (int i = 0, j = 0; i < list.Length; i++)
        {
            if (i != index)
            {
                rest[j++] = list[i];
            }
        }

        return rest;
    }

    /// <summary>The event's pauses with one more at <paramref name="at"/> (or, inside a pause, that pause longer).</summary>
    internal EventSplit[]? SplitAt(ScheduledEvent e, DateTime at, TimeSpan gap)
    {
        if (gap <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(gap), "A pause needs a length.");
        }

        if (e.IsMilestone || at <= e.Start || at >= e.End)
        {
            throw new ArgumentOutOfRangeException(nameof(at), "A split goes inside the event.");
        }

        // How much of its duration is done at that time: its work up to there, the pauses before it left out.
        var calendar = CalendarOf(e);
        var done = TimeSpan.Zero;
        var parts = e.SegmentCount;
        for (var k = 0; k < parts; k++)
        {
            var s = e.SegmentStart(k);
            var t = e.SegmentEnd(k);
            if (at <= s)
            {
                // In the pause before part k: that pause gets longer.
                var list = (EventSplit[])e.SplitList!.Clone();
                var index = IndexOfOffset(list, done);
                list[index] = new EventSplit(list[index].Offset, list[index].Gap + gap);
                return list;
            }

            if (at < t)
            {
                done += calendar.WorkBetween(s, at);
                break;
            }

            done += calendar.WorkBetween(s, t);
        }

        if (done <= TimeSpan.Zero || done >= e.Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(at), "A split goes inside the event's work.");
        }

        var was = e.SplitList ?? Array.Empty<EventSplit>();
        var all = new EventSplit[was.Length + 1];
        Array.Copy(was, all, was.Length);
        all[was.Length] = new EventSplit(done, gap);
        return NormalSplits(all);
    }

    private static int IndexOfOffset(EventSplit[] list, TimeSpan offset)
    {
        for (var i = 0; i < list.Length; i++)
        {
            if (list[i].Offset == offset)
            {
                return i;
            }
        }

        return list.Length - 1;
    }

    /// <summary>Pauses in order of offset, empty and repeated ones merged; null for none.</summary>
    internal static EventSplit[]? NormalSplits(IReadOnlyList<EventSplit>? splits)
    {
        var n = splits?.Count ?? 0;
        var list = new EventSplit[n];
        var count = 0;
        for (var i = 0; i < n; i++)
        {
            var s = splits![i];
            if (s.Offset <= TimeSpan.Zero || s.Gap <= TimeSpan.Zero)
            {
                continue;
            }

            // In order of offset (by insertion: a few at most); one at an offset already there adds its pause to it.
            var at = count;
            while (at > 0 && list[at - 1].Offset > s.Offset)
            {
                at--;
            }

            if (at > 0 && list[at - 1].Offset == s.Offset)
            {
                list[at - 1] = new EventSplit(s.Offset, list[at - 1].Gap + s.Gap);
                continue;
            }

            Array.Copy(list, at, list, at + 1, count - at);
            list[at] = s;
            count++;
        }

        if (count == 0)
        {
            return null;
        }

        Array.Resize(ref list, count);
        return list;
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
        CheckInputs(inputs);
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
            CheckInputs(inputs);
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
                AddRows(resources, e);
                AddRows(resources, inputs);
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

    /// <summary>Every resource there, none twice.</summary>
    private void CheckInputs(EventInputs inputs)
    {
        CheckResource(inputs.ResourceId);
        if (inputs.Extra is not { } extra)
        {
            return;
        }

        for (var i = 0; i < extra.Length; i++)
        {
            CheckResource(extra[i].ResourceId);
            if (extra[i].ResourceId == inputs.ResourceId)
            {
                throw new InvalidOperationException("Resource " + inputs.ResourceId + " is assigned twice.");
            }

            for (var j = 0; j < i; j++)
            {
                if (extra[j].ResourceId == extra[i].ResourceId)
                {
                    throw new InvalidOperationException("Resource " + extra[i].ResourceId + " is assigned twice.");
                }
            }
        }
    }

    private IReadOnlyCollection<int> UpdateCore(int eventId, EventInputs inputs)
    {
        var e = _events[eventId];
        TouchEvent(eventId);
        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int>();
        AddRows(resources, e);
        AddRows(resources, inputs);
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
        || e.Span != inputs.Span
        || e.Constraint != inputs.Constraint
        || e.ConstraintDate != inputs.ConstraintDate
        || e.PinnedStart != inputs.PinnedStart;

    /// <summary>Sets an event's inputs (its resource list too), keeping the late and pinned counts. Nothing is rescheduled.</summary>
    private void SetInputsCore(ScheduledEvent e, EventInputs inputs)
    {
        if (e.ResourceId != inputs.ResourceId || e.Extra != inputs.Extra)
        {
            // Off the rows it leaves, onto the rows it joins; a row it keeps keeps it.
            var live = !e.IsRemoved;
            if (live)
            {
                if (!Has(inputs, e.ResourceId))
                {
                    _byResource[e.ResourceId].Remove(e);
                }

                if (e.Extra is { } was)
                {
                    foreach (var a in was)
                    {
                        if (!Has(inputs, a.ResourceId))
                        {
                            _byResource[a.ResourceId].Remove(e);
                        }
                    }
                }

                if (!e.IsAssignedTo(inputs.ResourceId))
                {
                    _byResource[inputs.ResourceId].Add(e);
                }

                if (inputs.Extra is { } now)
                {
                    foreach (var a in now)
                    {
                        if (!e.IsAssignedTo(a.ResourceId))
                        {
                            _byResource[a.ResourceId].Add(e);
                        }
                    }
                }
            }

            // Its overlap flags start again from none on every row (the rows are recounted).
            if (e.Conflict)
            {
                e.Conflict = false;
                ConflictCount--;
            }

            e.PrimaryConflict = false;
            e.ResourceId = inputs.ResourceId;
            e.Extra = inputs.Extra;
            var n = inputs.Extra?.Length ?? 0;
            e.ExtraLane = n == 0 ? null : new int[n];
            e.ExtraConflict = n == 0 ? null : new bool[n];
        }

        e.Units = inputs.Units;
        e.EffortDriven = inputs.EffortDriven;
        e.SplitList = inputs.Splits;
        e.BufferBefore = inputs.BufferBefore;
        e.BufferAfter = inputs.BufferAfter;
        e.Priority = inputs.Priority;

        _alapCount += (inputs.Constraint == ConstraintType.AsLateAsPossible ? 1 : 0) - (e.Constraint == ConstraintType.AsLateAsPossible ? 1 : 0);
        _pinnedCount += (inputs.PinnedStart is null ? 0 : 1) - (e.PinnedStart is null ? 0 : 1);
        e.Work = inputs.Work;
        e.Constraint = inputs.Constraint;
        e.ConstraintDate = inputs.ConstraintDate;
        e.Deadline = inputs.Deadline;
        e.PinnedStart = inputs.PinnedStart;
        e.Calendar = inputs.Calendar;
        e.UpdateSpan();
    }

    private static bool Has(EventInputs inputs, int resourceId)
    {
        if (inputs.ResourceId == resourceId)
        {
            return true;
        }

        if (inputs.Extra is { } extra)
        {
            foreach (var a in extra)
            {
                if (a.ResourceId == resourceId)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Adds every row the event is on.</summary>
    private static void AddRows(HashSet<int> into, ScheduledEvent e)
    {
        into.Add(e.ResourceId);
        if (e.Extra is { } extra)
        {
            foreach (var a in extra)
            {
                into.Add(a.ResourceId);
            }
        }
    }

    /// <summary>Adds every row these inputs put an event on.</summary>
    private static void AddRows(HashSet<int> into, EventInputs inputs)
    {
        into.Add(inputs.ResourceId);
        if (inputs.Extra is { } extra)
        {
            foreach (var a in extra)
            {
                into.Add(a.ResourceId);
            }
        }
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
            e.UpdateSpan();
            var changed = new HashSet<int> { eventId };
            var resources = new HashSet<int>();
            AddRows(resources, e);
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
    public IReadOnlyList<int> Level() => Level(null).Delayed;

    /// <summary>
    /// <see cref="Level()"/> with options (<see cref="LevelOptions"/>): only some dates, resources or events may move;
    /// higher <see cref="ScheduledEvent.Priority"/> is booked first; events may be split around what is in the way;
    /// none is delayed more than a limit. Null options level as <see cref="Level()"/> does.
    /// </summary>
    /// <returns>What it delayed or split, and every event that moved and by how much.</returns>
    public LevelResult Level(LevelOptions? options)
    {
        if (Direction == ScheduleDirection.Backward)
        {
            // Levelling delays events; a backward project has nowhere later to put them.
            return new LevelResult(Array.Empty<int>(), Array.Empty<LevelMove>());
        }

        BeginChanges();
        try
        {
            var before = _tracker is null ? null : Results();
            var result = LevelCore(options);
            foreach (var id in result.Delayed)
            {
                TouchEvent(id);
            }

            TouchChangedResults(before);
            return result;
        }
        finally
        {
            EndChanges();
        }
    }

    // A stretch of a row's time and how much of the row is taken there (levelling's bookings: sorted, not overlapping).
    private sealed class Use(DateTime start, DateTime end, double units)
    {
        public DateTime Start = start;
        public DateTime End = end;
        public double Units = units;
    }

    private static readonly TimeSpan MinPiece = TimeSpan.FromHours(1);

    private LevelResult LevelCore(LevelOptions? options)
    {
        EnsureTopology();
        ComputeCriticalPath(); // slack for the tie-break
        var n = _events.Count;
        var waiting = new int[n];
        var earliest = new DateTime[n];
        var wasStart = new DateTime[n];
        var rows = new List<Use>[_resources.Count];
        for (var r = 0; r < rows.Length; r++)
        {
            rows[r] = new List<Use>();
        }

        HashSet<int>? onlyEvents = options?.Events is { } evs ? new HashSet<int>(evs) : null;
        HashSet<int>? onlyRows = options?.Resources is { } rs ? new HashSet<int>(rs) : null;
        var byPriority = options is { RespectPriority: true };

        // The next event to place: (the higher priority first, with the option, then) earliest, least slack, lower id.
        var ready = new IntHeap((a, b) =>
        {
            int c;
            if (byPriority)
            {
                c = _events[b].Priority.CompareTo(_events[a].Priority);
                if (c != 0)
                {
                    return c;
                }
            }

            c = earliest[a].CompareTo(earliest[b]);
            if (c == 0)
            {
                c = _events[a].Slack.CompareTo(_events[b].Slack);
            }

            return c != 0 ? c : a.CompareTo(b);
        });
        foreach (var e in _events)
        {
            wasStart[e.Id] = e.Start;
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
        var placed = new DateTime[n];
        var splitBy = new Dictionary<int, EventSplit[]>();
        var pieces = new List<DateTime>();

        // What may not move is booked first, where it is, so what may move is fitted around it whatever the order.
        var fixedNow = new bool[n];
        foreach (var e in _events)
        {
            if (!e.IsRemoved && !e.IsMilestone && e.End != default && (e.PinnedStart is not null || !Movable(e, options, onlyEvents, onlyRows)))
            {
                fixedNow[e.Id] = true;
                Book(e, CalendarOf(e), e.Start, e.Span, null, rows);
            }
        }
        while (ready.Count > 0)
        {
            var e = _events[ready.Pop()];
            var calendar = CalendarOf(e);
            var first = Place(calendar, e, earliest[e.Id]);
            var start = first;
            var span = e.Span;
            EventSplit[]? split = null;
            if (!e.IsMilestone && e.PinnedStart is null && !fixedNow[e.Id] && Movable(e, options, onlyEvents, onlyRows))
            {
                start = FirstFit(e, calendar, start, span, null, rows);
                if (options is { MaxDelay: { } most } && calendar.WorkBetween(first, start) > most)
                {
                    start = first; // too far: it stays, overlapping
                }
                else if (options is { AllowSplits: true } && start > first && e.SplitList is null
                    && e.BufferBefore == TimeSpan.Zero && e.BufferAfter == TimeSpan.Zero
                    && SplitFit(e, calendar, first, rows, pieces) is { } parts
                    && parts.End < calendar.AddWork(start, span))
                {
                    start = parts.Start;
                    split = parts.Splits;
                    span = e.Duration;
                    foreach (var g in split)
                    {
                        span += g.Gap;
                    }
                }
            }

            var end = e.IsMilestone ? start : calendar.AddWork(start, span);
            if (!e.IsMilestone && !fixedNow[e.Id])
            {
                Book(e, calendar, start, span, split, rows);
            }

            placed[e.Id] = start;
            if (split is not null)
            {
                splitBy[e.Id] = split;
            }

            if (!e.IsMilestone && e.PinnedStart is null && (start > calendar.NextWorkingInstant(earliest[e.Id]) || split is not null))
            {
                delayed.Add(e.Id);
            }

            foreach (var d in _successors[e.Id])
            {
                var successor = _events[d.To];
                var t = LinkStartBound(d, start, end, CalendarOf(successor), successor.Span);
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
            var inputs = EventInputs.Of(e).WithConstraint(ConstraintType.StartNoEarlierThan, placed[id]);
            if (splitBy.TryGetValue(id, out var split))
            {
                inputs = inputs.WithSplits(split);
            }

            SetInputsCore(e, inputs);
        }

        ScheduleAllCore();
        var moves = new List<LevelMove>();
        foreach (var e in _events)
        {
            if (!e.IsRemoved && (e.Start != wasStart[e.Id] || splitBy.ContainsKey(e.Id)))
            {
                moves.Add(new LevelMove(e.Id, wasStart[e.Id], e.Start, splitBy.ContainsKey(e.Id)));
            }
        }

        return new LevelResult(delayed, moves);
    }

    private bool Movable(ScheduledEvent e, LevelOptions? options, HashSet<int>? onlyEvents, HashSet<int>? onlyRows)
    {
        // 0.7.0: a locked event (or one whose start is) stays where it is; the others are levelled around it.
        if ((e.Editable ?? e.StartEditable ?? EditableByDefault) == false || e.StartEditable == false)
        {
            return false;
        }

        if (options is null)
        {
            return true;
        }

        if (onlyEvents is not null && !onlyEvents.Contains(e.Id))
        {
            return false;
        }

        if (onlyRows is not null)
        {
            var any = onlyRows.Contains(e.ResourceId);
            if (!any && e.Extra is { } extra)
            {
                foreach (var a in extra)
                {
                    any |= onlyRows.Contains(a.ResourceId);
                }
            }

            if (!any)
            {
                return false;
            }
        }

        return (options.From is not { } from || e.Start >= from) && (options.To is not { } to || e.Start < to);
    }

    /// <summary>
    /// The busy pieces an event of <paramref name="span"/> starting at <paramref name="start"/> would have: its parts
    /// (by <paramref name="splits"/>, else its own), the buffers on the first and last. In pairs into <paramref name="into"/>.
    /// </summary>
    private static void PiecesAt(ScheduledEvent e, WorkCalendar calendar, DateTime start, TimeSpan span, EventSplit[]? splits, List<DateTime> into)
    {
        into.Clear();
        var end = calendar.AddWork(start, span);
        splits ??= e.SplitList;
        var t = start;
        if (splits is not null)
        {
            var duration = e.Duration;
            var done = TimeSpan.Zero;
            foreach (var split in splits)
            {
                if (split.Offset <= done || split.Offset >= duration)
                {
                    continue;
                }

                var stop = calendar.AddWork(t, split.Offset - done);
                into.Add(t);
                into.Add(stop);
                t = calendar.NextWorkingInstant(calendar.AddWork(stop, split.Gap));
                done = split.Offset;
            }
        }

        into.Add(t);
        into.Add(end);
        if (e.BufferBefore > TimeSpan.Zero)
        {
            into[0] = calendar.SubtractWork(start, e.BufferBefore);
        }

        if (e.BufferAfter > TimeSpan.Zero)
        {
            into[into.Count - 1] = calendar.AddWork(end, e.BufferAfter);
        }
    }

    private readonly List<DateTime> _pieces = new();

    /// <summary>The first start from <paramref name="start"/> at which every piece fits on every row of the event.</summary>
    private DateTime FirstFit(ScheduledEvent e, WorkCalendar calendar, DateTime start, TimeSpan span, EventSplit[]? splits, List<Use>[] rows)
    {
        for (var guard = 0; guard < 100_000; guard++)
        {
            PiecesAt(e, calendar, start, span, splits, _pieces);
            var shift = TimeSpan.Zero;
            for (var k = -1; k < (e.Extra?.Length ?? 0) && shift == TimeSpan.Zero; k++)
            {
                var (row, units) = k < 0 ? (e.ResourceId, e.Units) : (e.Extra![k].ResourceId, e.Extra[k].Units);
                for (var j = 0; j < _pieces.Count && shift == TimeSpan.Zero; j += 2)
                {
                    var blocked = Blocking(rows[row], _pieces[j], _pieces[j + 1], units);
                    if (blocked is { } use)
                    {
                        // Far enough that this piece starts where what is in the way ends.
                        shift = use.End - _pieces[j];
                    }
                }
            }

            if (shift == TimeSpan.Zero)
            {
                return start;
            }

            start = calendar.NextWorkingInstant(start + shift);
        }

        return start;
    }

    /// <summary>The first booking between two times that leaves too little of the row for <paramref name="units"/> more, or null.</summary>
    private static Use? Blocking(List<Use> row, DateTime from, DateTime to, double units)
    {
        for (var i = FirstEndingAfter(row, from); i < row.Count && row[i].Start < to; i++)
        {
            if (row[i].Units > 0 && row[i].Units + units > 1 + 1e-9)
            {
                return row[i];
            }
        }

        return null;
    }

    /// <summary>
    /// The event in parts from <paramref name="start"/>: as much work as fits before what is in the way (an hour
    /// at least), then on again after it. Null when that gives one part only.
    /// </summary>
    private (DateTime Start, DateTime End, EventSplit[] Splits)? SplitFit(ScheduledEvent e, WorkCalendar calendar, DateTime start, List<Use>[] rows, List<DateTime> parts)
    {
        parts.Clear();
        var duration = e.Duration;
        var done = TimeSpan.Zero;
        var t = start;
        for (var guard = 0; guard < 1000 && done < duration; guard++)
        {
            // The first booking at or after t that leaves too little of one of its rows.
            Use? block = null;
            for (var k = -1; k < (e.Extra?.Length ?? 0); k++)
            {
                var (row, units) = k < 0 ? (e.ResourceId, e.Units) : (e.Extra![k].ResourceId, e.Extra[k].Units);
                if (Blocking(rows[row], t, DateTime.MaxValue, units) is { } b && (block is null || b.Start < block.Start))
                {
                    block = b;
                }
            }

            var left = duration - done;
            var room = block is null ? TimeSpan.MaxValue : block.Start <= t ? TimeSpan.Zero : calendar.WorkBetween(t, block.Start);
            if (room >= left)
            {
                parts.Add(t);
                parts.Add(calendar.AddWork(t, left));
                done = duration;
                break;
            }

            if (room >= MinPiece && left - room >= MinPiece)
            {
                parts.Add(t);
                parts.Add(calendar.AddWork(t, room));
                done += room;
            }

            t = calendar.NextWorkingInstant(block!.End);
        }

        if (done < duration || parts.Count <= 2)
        {
            return null;
        }

        var splits = new EventSplit[parts.Count / 2 - 1];
        var offset = TimeSpan.Zero;
        for (var k = 0; k < splits.Length; k++)
        {
            offset += calendar.WorkBetween(parts[k * 2], parts[k * 2 + 1]);
            splits[k] = new EventSplit(offset, calendar.WorkBetween(parts[k * 2 + 1], parts[k * 2 + 2]));
        }

        return (parts[0], parts[parts.Count - 1], splits);
    }

    /// <summary>Books the event's pieces on each of its rows.</summary>
    private void Book(ScheduledEvent e, WorkCalendar calendar, DateTime start, TimeSpan span, EventSplit[]? splits, List<Use>[] rows)
    {
        PiecesAt(e, calendar, start, span, splits, _pieces);
        for (var k = -1; k < (e.Extra?.Length ?? 0); k++)
        {
            var (row, units) = k < 0 ? (e.ResourceId, e.Units) : (e.Extra![k].ResourceId, e.Extra[k].Units);
            for (var j = 0; j < _pieces.Count; j += 2)
            {
                if (_pieces[j + 1] > _pieces[j])
                {
                    Add(rows[row], _pieces[j], _pieces[j + 1], units);
                }
            }
        }
    }

    /// <summary>Adds <paramref name="units"/> over [from, to) to a row's bookings, cutting bookings at the edges.</summary>
    private static void Add(List<Use> row, DateTime from, DateTime to, double units)
    {
        var i = FirstEndingAfter(row, from);
        var t = from;
        while (t < to)
        {
            if (i >= row.Count || row[i].Start >= to)
            {
                row.Insert(i, new Use(t, to, units));
                return;
            }

            var use = row[i];
            if (use.Start > t)
            {
                row.Insert(i, new Use(t, use.Start, units));
                i++;
                t = use.Start;
                continue;
            }

            if (use.Start < t)
            {
                row.Insert(i, new Use(use.Start, t, use.Units));
                i++;
                use.Start = t;
            }

            if (use.End > to)
            {
                row.Insert(i + 1, new Use(to, use.End, use.Units));
                use.End = to;
            }

            use.Units += units;
            t = use.End;
            i++;
        }
    }

    /// <summary>Index of the first booking (sorted, not overlapping) that ends after <paramref name="t"/>.</summary>
    private static int FirstEndingAfter(List<Use> slots, DateTime t)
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
        var apart = _apartOnResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        for (int i = SearchFrom(list, earliest), k = 0; Next(list, ref i, apart, ref k, earliest, to) is { } e;)
        {
            // A milestone is an instant: it is in the window if it is at or after the window's start.
            if (e.BufferEnd > from || (e.End == e.Start && e.Start >= from))
            {
                into.Add(e);
            }
        }
    }

    // 0.9.4: where a window query starts in a row's start order: the first event that starts at or after `earliest` (the
    // window's start less the longest span outside the events kept apart).
    private static int SearchFrom(List<ScheduledEvent> list, DateTime earliest)
    {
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

        return lo;
    }

    // 0.9.4: the next event a window query reads, in the row's order: first the events kept apart that start before the
    // search's start (they come before it in that order, and may still reach the window), then the row from the search on,
    // while events start before `to`. Null at the end.
    private static ScheduledEvent? Next(List<ScheduledEvent> list, ref int i, ScheduledEvent[]? apart, ref int k, DateTime earliest, DateTime to)
    {
        if (apart is not null && k < apart.Length && apart[k].Start < earliest && apart[k].Start < to)
        {
            return apart[k++];
        }

        k = int.MaxValue;
        return i < list.Count && list[i].Start < to ? list[i++] : null;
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
        var apart = _apartOnResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        for (int i = SearchFrom(list, earliest), k = 0; Next(list, ref i, apart, ref k, earliest, to) is { } e;)
        {
            if (e.End > from && e.End > e.Start)
            {
                booked += BookedIn(e, resourceId, from, to);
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
        var apart = _apartOnResource[resourceId];
        var earliest = from - _longestOnResource[resourceId];
        for (int i = SearchFrom(list, earliest), k = 0; Next(list, ref i, apart, ref k, earliest, to) is { } e;)
        {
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

            var units = e.UnitsOn(resourceId);
            var calendar2 = CalendarOf(e);
            for (var b = a; b < count && edges[b] < e.End; b++)
            {
                var work = WorkIn(e, calendar2, edges[b], edges[b + 1]);
                if (work > TimeSpan.Zero)
                {
                    booked[b] += Scale(work, units);
                }
            }
        }
    }

    /// <summary>The working time an event books on a row between two times: its parts there, times its units on the row.</summary>
    private TimeSpan BookedIn(ScheduledEvent e, int resourceId, DateTime from, DateTime to) =>
        Scale(WorkIn(e, CalendarOf(e), from, to), e.UnitsOn(resourceId));

    /// <summary>The working time of an event's parts between two times (its pauses left out).</summary>
    private static TimeSpan WorkIn(ScheduledEvent e, WorkCalendar calendar, DateTime from, DateTime to)
    {
        var work = TimeSpan.Zero;
        var parts = e.SegmentCount;
        for (var k = 0; k < parts; k++)
        {
            var s = e.SegmentStart(k);
            var t = e.SegmentEnd(k);
            if (s < from)
            {
                s = from;
            }

            if (t > to)
            {
                t = to;
            }

            if (t > s)
            {
                work += calendar.WorkBetween(s, t);
            }
        }

        return work;
    }

    private static TimeSpan Scale(TimeSpan work, double units) =>
        units == 1 ? work : TimeSpan.FromTicks((long)Math.Round(work.Ticks * units));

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
                var t = CalendarOf(e).SubtractWork(date, e.Span);
                return t > ProjectStart ? t : ProjectStart;
            case ConstraintType.MustFinishOn:
                return CalendarOf(e).SubtractWork(date, e.Span);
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

                var t = LinkStartBound(d, p.EarlyStart, p.EarlyEnd, calendar, e.Span);
                if (t > earliest)
                {
                    earliest = t;
                }
            }
        }

        e.Start = e.EarlyStart = Place(calendar, e, earliest);
        e.End = e.EarlyEnd = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Span);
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
            var deadline = calendar.SubtractWork(ProjectDeadline!.Value, e.Span);
            latest = e.Constraint switch
            {
                ConstraintType.StartNoLaterThan or ConstraintType.MustStartOn => date,
                ConstraintType.FinishNoLaterThan => Min(deadline, calendar.SubtractWork(date, e.Span)),
                ConstraintType.MustFinishOn => calendar.SubtractWork(date, e.Span),
                _ => deadline,
            };
            if (links < latest)
            {
                latest = links;
            }
        }

        e.Start = e.EarlyStart = Place(calendar, e, latest);
        e.End = e.EarlyEnd = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Span);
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

            var t = LatestStartFor(d, s.Start, s.End, CalendarOf(s), calendar, e.Span);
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
            ConstraintType.FinishNoEarlierThan => e.Start < Place(calendar, e, calendar.SubtractWork(date, e.Span)),
            ConstraintType.FinishNoLaterThan => e.Start > Place(calendar, e, calendar.SubtractWork(date, e.Span)),
            ConstraintType.MustStartOn => e.Start != Place(calendar, e, date),
            ConstraintType.MustFinishOn => e.Start != Place(calendar, e, calendar.SubtractWork(date, e.Span)),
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
        var latest = calendar.SubtractWork(ProjectEnd, e.Span);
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
        e.End = e.IsMilestone ? e.Start : calendar.AddWork(e.Start, e.Span);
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
            Sorting.Ints(affected, (a, b) => index[b].CompareTo(index[a]));
        }
        else
        {
            Sorting.Ints(affected, (a, b) => index[a].CompareTo(index[b]));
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
        if (_loadDepth == 0 || backward || _alapCount > 0)
        {
            // 0.7.0 part 2: while a loader places events the end only grows, in Reschedule(list): no walk over every event.
            RecomputeProjectEnd();
        }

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
                AddRows(resources, e);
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
        var late = calendar.SubtractWork(ProjectEnd, e.Span);
        foreach (var d in _successors[e.Id])
        {
            var s = _events[d.To];
            var sc = CalendarOf(s);
            var t = LatestStartFor(d, s.LateStart, s.IsMilestone ? s.LateStart : sc.AddWork(s.LateStart, s.Span), sc, calendar, e.Span);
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
            var t = e.Constraint == ConstraintType.StartNoLaterThan ? date : calendar.SubtractWork(date, e.Span);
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
                var t = LinkStartBound(d, p.EarlyStart, p.EarlyEnd, calendar, e.Span);
                if (t > early)
                {
                    early = t;
                }
            }

            if (e.ConstraintDate is { } date && e.Constraint is ConstraintType.StartNoEarlierThan or ConstraintType.FinishNoEarlierThan)
            {
                var t = e.Constraint == ConstraintType.StartNoEarlierThan ? date : calendar.SubtractWork(date, e.Span);
                if (t > early)
                {
                    early = t;
                }
            }
        }

        early = Place(calendar, e, early);
        // Never later than where it is: its slack is then zero (and a broken rule is the constraint's flag).
        e.EarlyStart = early < e.Start ? early : e.Start;
        e.EarlyEnd = e.IsMilestone ? e.EarlyStart : calendar.AddWork(e.EarlyStart, e.Span);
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

    // 0.9.4: how many of a row's longest events may be kept apart from its window queries' search (see SortResource), and the
    // spans of the longest, longest first, while a row is sorted.
    private const int KeptApart = 16;
    private readonly long[] _longestSpans = new long[KeptApart + 1];

    private void SortResource(int r)
    {
        var list = _byResource[r];
        Sorting.Events(list, ByStart);
        var top = _longestSpans;
        var m = 0;
        foreach (var e in list)
        {
            Shape(e);
            var span = (e.BufferEnd - e.Start).Ticks;
            if (m <= KeptApart)
            {
                m++;
            }
            else if (span <= top[KeptApart])
            {
                continue;
            }

            var k = m - 1;
            for (; k > 0 && top[k - 1] < span; k--)
            {
                top[k] = top[k - 1];
            }

            top[k] = span;
        }

        // A window query searches by start from its window's start less the longest span on the row, then reads on. One
        // event far longer than the rest (a year-long booking beside thousands of short jobs) would make every query read
        // from far back; so when the longest few are more than twice as long as the next, they are kept apart (in start
        // order, read first by each query) and the search goes back only as far as the longest of the others.
        var longest = m == 0 ? 0 : top[0];
        ScheduledEvent[]? apart = null;
        var cut = m > KeptApart ? Math.Max(0, top[KeptApart]) : 0;
        if (m > KeptApart && longest / 2 > cut)
        {
            var n = 0;
            while (n < KeptApart && top[n] > cut)
            {
                n++;
            }

            apart = new ScheduledEvent[n];
            n = 0;
            foreach (var e in list)
            {
                if ((e.BufferEnd - e.Start).Ticks > cut)
                {
                    apart[n++] = e;
                }
            }

            longest = cut;
        }

        _longestOnResource[r] = TimeSpan.FromTicks(longest);
        _apartOnResource[r] = apart;
    }

    /// <summary>Where its buffers start and end, and where its parts are if it is split (from its start, end and calendar).</summary>
    private void Shape(ScheduledEvent e)
    {
        if (e.SplitList is null && e.BufferBefore == TimeSpan.Zero && e.BufferAfter == TimeSpan.Zero || e.IsMilestone || e.End == default)
        {
            e.BufferStart = e.Start;
            e.BufferEnd = e.End;
            e.Parts = null;
            return;
        }

        var calendar = CalendarOf(e);
        e.BufferStart = e.BufferBefore > TimeSpan.Zero ? calendar.SubtractWork(e.Start, e.BufferBefore) : e.Start;
        e.BufferEnd = e.BufferAfter > TimeSpan.Zero ? calendar.AddWork(e.End, e.BufferAfter) : e.End;
        e.Parts = null;
        if (e.SplitList is not { } splits)
        {
            return;
        }

        var duration = e.Duration;
        var parts = new DateTime[splits.Length * 2 + 2];
        var n = 0;
        var t = e.Start;
        var done = TimeSpan.Zero;
        foreach (var split in splits)
        {
            if (split.Offset <= done || split.Offset >= duration)
            {
                continue;
            }

            var end = calendar.AddWork(t, split.Offset - done);
            parts[n++] = t;
            parts[n++] = end;
            t = calendar.NextWorkingInstant(calendar.AddWork(end, split.Gap));
            done = split.Offset;
        }

        if (n > 0)
        {
            parts[n++] = t;
            parts[n++] = e.End;
            Array.Resize(ref parts, n);
            e.Parts = parts;
        }
    }

    /// <summary>
    /// One sweep in start order for overlaps and lanes. Each event is busy over its parts (its buffers
    /// with the first and last); while what is busy at once takes more than the row (its units added up above 1),
    /// each of those events overlaps. Lanes go by the whole of each event, buffers and pauses included: an
    /// event goes in the lowest lane whose last event has ended.
    /// </summary>
    private void RecomputeConflicts(int r, HashSet<int>? changed)
    {
        var list = _byResource[r];
        var n = list.Count;
        var slot = new int[n];
        var wasLane = new int[n];
        var wasFlag = new bool[n];
        var simple = true;
        var pieces = 0;
        for (var i = 0; i < n; i++)
        {
            var e = list[i];
            var k = e.SlotOn(r);
            slot[i] = k;
            if (k == -1)
            {
                wasLane[i] = e.Lane;
                wasFlag[i] = e.PrimaryConflict;
                e.PrimaryConflict = false;
            }
            else
            {
                wasLane[i] = e.ExtraLane![k];
                wasFlag[i] = e.ExtraConflict![k];
                e.ExtraConflict[k] = false;
            }

            if (e.Parts is not null || e.BufferStart != e.Start || e.BufferEnd != e.End)
            {
                simple = false;
            }

            pieces += e.Parts is null ? 1 : e.Parts.Length / 2;
        }

        // The busy pieces, in start order (the list's order unless buffers or parts change it).
        var from = new DateTime[pieces];
        var to = new DateTime[pieces];
        var owner = new int[pieces];
        var p = 0;
        for (var i = 0; i < n; i++)
        {
            var e = list[i];
            if (e.IsMilestone)
            {
                continue;
            }

            if (e.Parts is not { } parts)
            {
                (from[p], to[p], owner[p]) = (e.BufferStart, e.BufferEnd, i);
                p++;
                continue;
            }

            for (var j = 0; j < parts.Length; j += 2)
            {
                from[p] = j == 0 ? e.BufferStart : parts[j];
                to[p] = j == parts.Length - 2 ? e.BufferEnd : parts[j + 1];
                owner[p] = i;
                p++;
            }
        }

        var order = new int[p];
        for (var i = 0; i < p; i++)
        {
            order[i] = i;
        }

        if (!simple)
        {
            // Nearly in order already (the list is by start): an insertion sort, stable.
            for (var i = 1; i < p; i++)
            {
                var q = order[i];
                var j = i - 1;
                for (; j >= 0 && from[order[j]] > from[q]; j--)
                {
                    order[j + 1] = order[j];
                }

                order[j + 1] = q;
            }
        }

        // Overlaps: what is busy at each piece's start, units added up.
        var flag = new bool[n];
        _active.Clear();
        var load = 0.0;
        foreach (var q in order)
        {
            for (var a = _active.Count - 1; a >= 0; a--)
            {
                if (to[_active[a]] <= from[q])
                {
                    load -= UnitsAt(list[owner[_active[a]]], slot[owner[_active[a]]]);
                    _active.RemoveAt(a);
                }
            }

            _active.Add(q);
            load += UnitsAt(list[owner[q]], slot[owner[q]]);
            if (_active.Count > 1 && load > 1 + 1e-9)
            {
                foreach (var a in _active)
                {
                    flag[owner[a]] = true;
                }
            }
        }

        // Lanes: whole events, in the order their busy time starts (a job inside another's pause can share its lane).
        _laneEnds.Clear();
        int[]? byStart = null;
        if (!simple)
        {
            byStart = new int[n];
            for (var i = 0; i < n; i++)
            {
                var j = i - 1;
                for (; j >= 0 && list[byStart[j]].BufferStart > list[i].BufferStart; j--)
                {
                    byStart[j + 1] = byStart[j];
                }

                byStart[j + 1] = i;
            }
        }

        var conflicts = 0;
        for (var o = 0; o < n; o++)
        {
            var i = byStart is null ? o : byStart[o];
            var e = list[i];
            int lane;
            if (e.IsMilestone)
            {
                // An instant: it overlaps nothing and keeps no lane busy. It goes in the lowest lane free
                // at its time (lane 0 if none is), drawn over whatever is there.
                var free = 0;
                while (free < _laneEnds.Count && _laneEnds[free] > e.Start)
                {
                    free++;
                }

                lane = free < _laneEnds.Count ? free : 0;
            }
            else if (simple)
            {
                lane = 0;
                while (lane < _laneEnds.Count && _laneEnds[lane] > e.BufferStart)
                {
                    lane++;
                }

                if (lane == _laneEnds.Count)
                {
                    _laneEnds.Add(e.BufferEnd);
                }
                else
                {
                    _laneEnds[lane] = e.BufferEnd;
                }
            }
            else
            {
                lane = PausedLane(e);
            }

            var k = slot[i];
            if (k == -1)
            {
                e.Lane = lane;
                e.PrimaryConflict = flag[i];
            }
            else
            {
                e.ExtraLane![k] = lane;
                e.ExtraConflict![k] = flag[i];
            }

            if (flag[i])
            {
                conflicts++;
            }

            if (wasLane[i] != lane || wasFlag[i] != flag[i])
            {
                changed?.Add(e.Id);
            }

            var any = AnyConflict(e);
            if (any != e.Conflict)
            {
                e.Conflict = any;
                ConflictCount += any ? 1 : -1;
                changed?.Add(e.Id);
            }
        }

        var lanes = Math.Max(1, _laneEnds.Count);
        if (_resources[r].LaneCount != lanes)
        {
            _resources[r].LaneCount = lanes;
            LayoutVersion++;
        }

        _resources[r].ConflictCount = conflicts;
    }

    private readonly List<int> _active = new();

    // Per lane, while a row has split or buffered events: the events there that have not ended yet.
    private readonly List<List<ScheduledEvent>> _laneOpen = new();

    /// <summary>
    /// The lowest lane for <paramref name="e"/> on a row with split events: one whose events have all ended, or whose
    /// events still running leave a pause it fits in (a job in another's pause shares its lane).
    /// </summary>
    private int PausedLane(ScheduledEvent e)
    {
        var lane = 0;
        for (; lane < _laneEnds.Count; lane++)
        {
            var open = _laneOpen[lane];
            open.RemoveAll(x => x.BufferEnd <= e.BufferStart);
            var fits = true;
            foreach (var x in open)
            {
                fits &= !Overlap(x, e);
            }

            if (fits)
            {
                break;
            }
        }

        if (lane == _laneEnds.Count)
        {
            _laneEnds.Add(e.BufferEnd);
            if (_laneOpen.Count <= lane)
            {
                _laneOpen.Add(new List<ScheduledEvent>());
            }

            _laneOpen[lane].Clear();
        }
        else if (e.BufferEnd > _laneEnds[lane])
        {
            _laneEnds[lane] = e.BufferEnd;
        }

        _laneOpen[lane].Add(e);
        return lane;
    }

    /// <summary>Whether two events are busy at once: a part of one (its buffers with its first and last) over a part of the other.</summary>
    private static bool Overlap(ScheduledEvent a, ScheduledEvent b)
    {
        int na = a.SegmentCount, nb = b.SegmentCount, i = 0, j = 0;
        while (i < na && j < nb)
        {
            var (s1, e1) = (i == 0 ? a.BufferStart : a.SegmentStart(i), i == na - 1 ? a.BufferEnd : a.SegmentEnd(i));
            var (s2, e2) = (j == 0 ? b.BufferStart : b.SegmentStart(j), j == nb - 1 ? b.BufferEnd : b.SegmentEnd(j));
            if (s1 < e2 && s2 < e1)
            {
                return true;
            }

            if (e1 <= e2)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return false;
    }

    private static double UnitsAt(ScheduledEvent e, int slot) => slot == -1 ? e.Units : e.Extra![slot].Units;

    private static bool AnyConflict(ScheduledEvent e)
    {
        if (e.PrimaryConflict)
        {
            return true;
        }

        if (e.ExtraConflict is { } flags)
        {
            foreach (var f in flags)
            {
                if (f)
                {
                    return true;
                }
            }
        }

        return false;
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
        if ((uint)id >= (uint)_resources.Count || _resources[id].IsRemoved)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "No resource " + id + ".");
        }
    }
}
