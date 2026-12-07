using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// A set of resources, events and finish-to-start dependencies on one <see cref="WorkCalendar"/>.
/// <see cref="ScheduleAll"/> computes every event's start and end; <see cref="Move"/> and
/// <see cref="SetWork"/> change one event and recompute only what depends on it.
/// </summary>
/// <remarks>
/// <para>Scheduling is "as soon as possible": an event starts at the latest of its
/// <see cref="ScheduledEvent.NotBefore"/> (else the project start) and each predecessor's end plus lag,
/// moved to the next working instant. Resource capacity is not levelled: two events on one resource
/// may overlap, and both are flagged as <see cref="ScheduledEvent.Conflict"/>.</para>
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

    public Schedule(WorkCalendar calendar, DateTime projectStart)
    {
        Calendar = calendar;
        ProjectStart = projectStart;
    }

    public WorkCalendar Calendar { get; }

    /// <summary>Events without a constraint or predecessors start here.</summary>
    public DateTime ProjectStart { get; }

    public IReadOnlyList<Resource> Resources => _resources;

    public IReadOnlyList<ScheduledEvent> Events => _events;

    public int DependencyCount => _dependencyCount;

    /// <summary>How many events currently overlap another on their resource.</summary>
    public int ConflictCount { get; private set; }

    /// <summary>The latest end of any event (after scheduling).</summary>
    public DateTime ProjectEnd { get; private set; }

    // ---- building ---------------------------------------------------------------------------------

    public Resource AddResource(string name)
    {
        var r = new Resource(_resources.Count, name);
        _resources.Add(r);
        _byResource.Add(new List<ScheduledEvent>());
        _longestOnResource.Add(TimeSpan.Zero);
        return r;
    }

    /// <summary>Adds an event. It has no start or end until the next <see cref="ScheduleAll"/>.</summary>
    public ScheduledEvent AddEvent(string name, int resourceId, TimeSpan work, DateTime? notBefore = null)
    {
        CheckResource(resourceId);
        if (work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(work), "Work cannot be negative.");
        }

        var e = new ScheduledEvent(_events.Count, name, resourceId, work, notBefore);
        _events.Add(e);
        _successors.Add(new List<Dependency>());
        _predecessors.Add(new List<Dependency>());
        _byResource[resourceId].Add(e);
        _topoOrder = null;
        return e;
    }

    /// <summary>
    /// <paramref name="to"/> starts after <paramref name="from"/> ends, plus <paramref name="lag"/> of
    /// working time. A dependency that closes a cycle is found by the next scheduling call, which throws
    /// <see cref="DependencyCycleException"/>.
    /// </summary>
    public void AddDependency(int from, int to, TimeSpan lag = default)
    {
        CheckEvent(from);
        CheckEvent(to);
        if (from == to)
        {
            throw new ArgumentException("An event cannot depend on itself.");
        }

        var d = new Dependency(from, to, lag);
        _successors[from].Add(d);
        _predecessors[to].Add(d);
        _dependencyCount++;
        _topoOrder = null;
    }

    public IReadOnlyList<Dependency> SuccessorsOf(int eventId) => _successors[eventId];

    public IReadOnlyList<Dependency> PredecessorsOf(int eventId) => _predecessors[eventId];

    // ---- scheduling -------------------------------------------------------------------------------

    /// <summary>Computes every event's start and end, and every resource's conflicts.</summary>
    public void ScheduleAll()
    {
        var order = EnsureTopology();
        foreach (var id in order)
        {
            Forward(_events[id]);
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

        RecomputeProjectEnd();
    }

    /// <summary>
    /// Puts an event on <paramref name="resourceId"/> with a "not before" of <paramref name="notBefore"/>
    /// (what dragging a bar means), then reschedules it and everything after it. Its predecessors still
    /// hold: dropped before one of them ends, it starts when that one ends.
    /// </summary>
    /// <returns>Ids of the events whose start, end, resource or conflict flag changed.</returns>
    public IReadOnlyCollection<int> Move(int eventId, DateTime notBefore, int resourceId)
    {
        CheckEvent(eventId);
        CheckResource(resourceId);
        var e = _events[eventId];
        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId, resourceId };
        if (e.ResourceId != resourceId)
        {
            _byResource[e.ResourceId].Remove(e);
            _byResource[resourceId].Add(e);
            e.ResourceId = resourceId;
        }

        e.NotBefore = notBefore;
        Propagate(eventId, changed, resources);
        return changed;
    }

    /// <summary>Changes how much work an event takes (what resizing a bar means), and reschedules.</summary>
    /// <returns>Ids of the events whose start, end, resource or conflict flag changed.</returns>
    public IReadOnlyCollection<int> SetWork(int eventId, TimeSpan work)
    {
        CheckEvent(eventId);
        if (work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(work), "Work cannot be negative.");
        }

        var e = _events[eventId];
        e.Work = work;
        var changed = new HashSet<int> { eventId };
        var resources = new HashSet<int> { e.ResourceId };
        Propagate(eventId, changed, resources);
        return changed;
    }

    /// <summary>
    /// Late starts, slack and the critical path (the classic backward pass from <see cref="ProjectEnd"/>;
    /// resource conflicts are not taken into account). Costs a pass over every event, so it is not
    /// redone on each move: call it when you want to show the critical path.
    /// </summary>
    public void ComputeCriticalPath()
    {
        var order = EnsureTopology();
        var tolerance = TimeSpan.FromMinutes(1);
        for (var i = order.Length - 1; i >= 0; i--)
        {
            var e = _events[order[i]];
            var lateFinish = ProjectEnd;
            foreach (var d in _successors[e.Id])
            {
                var t = Calendar.SubtractWork(_events[d.To].LateStart, d.Lag);
                if (t < lateFinish)
                {
                    lateFinish = t;
                }
            }

            e.LateStart = Calendar.SubtractWork(lateFinish, e.Work);
            e.Slack = Calendar.WorkBetween(e.Start, e.LateStart);
            e.Critical = e.Slack <= tolerance;
        }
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
            if (list[i].End > from)
            {
                into.Add(list[i]);
            }
        }
    }

    // ---- internals --------------------------------------------------------------------------------

    private void Forward(ScheduledEvent e)
    {
        var earliest = e.NotBefore ?? ProjectStart;
        foreach (var d in _predecessors[e.Id])
        {
            var t = Calendar.AddWork(_events[d.From].End, d.Lag);
            if (t > earliest)
            {
                earliest = t;
            }
        }

        e.Start = Calendar.NextWorkingInstant(earliest);
        e.End = Calendar.AddWork(e.Start, e.Work);
    }

    private void Propagate(int eventId, HashSet<int> changed, HashSet<int> resources)
    {
        EnsureTopology();
        var index = _topoIndex!;

        // The event and everything downstream of it, in dependency order.
        var affected = new List<int> { eventId };
        var seen = new HashSet<int> { eventId };
        for (var i = 0; i < affected.Count; i++)
        {
            foreach (var d in _successors[affected[i]])
            {
                if (seen.Add(d.To))
                {
                    affected.Add(d.To);
                }
            }
        }

        affected.Sort((a, b) => index[a].CompareTo(index[b]));
        foreach (var id in affected)
        {
            var e = _events[id];
            var (start, end) = (e.Start, e.End);
            Forward(e);
            if (e.Start != start || e.End != end)
            {
                changed.Add(id);
                resources.Add(e.ResourceId);
            }
        }

        foreach (var r in resources)
        {
            SortResource(r);
            RecomputeConflicts(r, changed);
        }

        RecomputeProjectEnd();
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

    /// <summary>Sweep in start order: an event that starts before the furthest end so far overlaps that event.</summary>
    private void RecomputeConflicts(int r, HashSet<int>? changed)
    {
        var list = _byResource[r];
        var was = new bool[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            was[i] = list[i].Conflict;
            list[i].Conflict = false;
        }

        var furthestEnd = DateTime.MinValue;
        var furthest = -1;
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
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
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (was[i] == list[i].Conflict)
            {
                continue;
            }

            ConflictCount += list[i].Conflict ? 1 : -1;
            changed?.Add(list[i].Id);
        }
    }

    private void RecomputeProjectEnd()
    {
        var end = ProjectStart;
        foreach (var e in _events)
        {
            if (e.End > end)
            {
                end = e.End;
            }
        }

        ProjectEnd = end;
    }

    private void CheckEvent(int id)
    {
        if ((uint)id >= (uint)_events.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "No event " + id + ".");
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
