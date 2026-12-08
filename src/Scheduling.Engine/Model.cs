using System;

namespace Scheduling;

/// <summary>Who or what does the work: a person, a crew, a machine, a room.</summary>
public sealed class Resource
{
    internal Resource(int id, string name, WorkCalendar? calendar)
    {
        Id = id;
        Name = name;
        Calendar = calendar;
    }

    /// <summary>Dense: 0, 1, 2, ... in the order resources were added.</summary>
    public int Id { get; }

    public string Name { get; set; }

    /// <summary>
    /// When this resource works, if not on the schedule's calendar (a night shift, a crew that works
    /// Saturdays). Its events' work and the lag before them are counted in it.
    /// </summary>
    public WorkCalendar? Calendar { get; }

    /// <summary>
    /// The host's own data for this resource (a department, a person record, an avatar colour): the engine
    /// never reads it. A timeline's columns, filter and grouping can (see TimelineColumn in the timeline).
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>
    /// How many lanes its events need so that none overlaps another in the same lane: 1 when nothing
    /// overlaps (and when it has no events). What a timeline needs to give the row its height.
    /// </summary>
    public int LaneCount { get; internal set; } = 1;

    /// <summary>
    /// How many of its events overlap another of its events (what a timeline shows as a count beside
    /// the resource's name). Kept current by every edit, like <see cref="Schedule.ConflictCount"/>.
    /// </summary>
    public int ConflictCount { get; internal set; }
}

/// <summary>
/// Work booked on a resource over a range (<see cref="Schedule.LoadOf"/>) and the working time its
/// calendar has there. <see cref="Ratio"/> above 1 is over-booked.
/// </summary>
public readonly struct ResourceLoad(TimeSpan booked, TimeSpan available)
{
    /// <summary>The working time of every event's part inside the range, overlaps counted once per event.</summary>
    public TimeSpan Booked { get; } = booked;

    /// <summary>The resource calendar's working time in the range.</summary>
    public TimeSpan Available { get; } = available;

    /// <summary>Booked over available: 0 with no working time.</summary>
    public double Ratio => Available.Ticks > 0 ? (double)Booked.Ticks / Available.Ticks : 0;
}

/// <summary>
/// A piece of work on one resource. You set the inputs (<see cref="ResourceId"/>, <see cref="Work"/>,
/// <see cref="NotBefore"/>); the engine computes the rest when it schedules.
/// </summary>
public sealed class ScheduledEvent
{
    internal ScheduledEvent(int id, string name, int resourceId, TimeSpan work, DateTime? notBefore)
    {
        Id = id;
        Name = name;
        ResourceId = resourceId;
        Work = work;
        NotBefore = notBefore;
    }

    /// <summary>
    /// Dense: 0, 1, 2, ... in the order events were added. Stable for the life of the schedule: removing
    /// an event keeps its slot (<see cref="IsRemoved"/>), so no other event's id changes.
    /// </summary>
    public int Id { get; }

    /// <summary>What it is called. <see cref="Schedule.Rename"/> (or <see cref="EditHistory.Rename"/>, to undo it) changes it.</summary>
    public string Name { get; set; }

    /// <summary>
    /// Removed by <see cref="Schedule.RemoveEvent"/>: the slot stays so ids stay stable, but the event is
    /// on no resource, has no dependencies and counts in nothing (lanes, conflicts, the project end, the
    /// critical path, levelling). An undo (<see cref="EditHistory.Undo"/>) can bring it back.
    /// </summary>
    public bool IsRemoved { get; internal set; }

    // ---- inputs -----------------------------------------------------------------------------------

    public int ResourceId { get; internal set; }

    /// <summary>How much working time it takes (see <see cref="WorkCalendar"/>). Zero makes it a milestone (<see cref="IsMilestone"/>).</summary>
    public TimeSpan Work { get; internal set; }

    /// <summary>
    /// No work: an instant. Its start and end are the same time (where it may start, or the end of the
    /// working day it waits for), it keeps no lane busy, never overlaps anything, levelling leaves it
    /// alone, and on the critical path it is a node of no length.
    /// </summary>
    public bool IsMilestone => Work == TimeSpan.Zero;

    /// <summary>
    /// How much of it is done, from 0 to 1 (<see cref="Schedule.SetPercentDone"/>). Shown, not scheduled:
    /// it moves nothing.
    /// </summary>
    public double PercentDone { get; internal set; }

    internal static double ClampPercent(double value) => double.IsNaN(value) ? 0 : Math.Max(0, Math.Min(1, value));

    /// <summary>A "start no earlier than" constraint; null means as soon as its predecessors allow.</summary>
    public DateTime? NotBefore { get; internal set; }

    // ---- computed by the engine -------------------------------------------------------------------

    public DateTime Start { get; internal set; }

    public DateTime End { get; internal set; }

    /// <summary>Overlaps another event on the same resource. The engine flags; it does not level.</summary>
    public bool Conflict { get; internal set; }

    /// <summary>
    /// Its lane on the resource, from 0: events in one lane never overlap. Assigned in start order, each
    /// to the lowest lane free at its start, so an event with no overlap is in lane 0.
    /// </summary>
    public int Lane { get; internal set; }

    /// <summary>Latest start that does not delay the project (after <see cref="Schedule.ComputeCriticalPath"/>).</summary>
    public DateTime LateStart { get; internal set; }

    /// <summary>Working time this event can slip without delaying the project.</summary>
    public TimeSpan Slack { get; internal set; }

    /// <summary>On the critical path: zero slack.</summary>
    public bool Critical { get; internal set; }

    public override string ToString() => "#" + Id.ToString() + " " + Name + " r" + ResourceId.ToString() + " " + Invariant.Date(Start, true) + "-" + Invariant.Date(End, true);
}

/// <summary>Finish-to-start: <see cref="To"/> starts after <see cref="From"/> finishes, plus a working-time lag.</summary>
public readonly struct Dependency
{
    public Dependency(int from, int to, TimeSpan lag)
    {
        From = from;
        To = to;
        Lag = lag;
    }

    public int From { get; }

    public int To { get; }

    public TimeSpan Lag { get; }
}

/// <summary>Dependencies that loop back on themselves have no schedule.</summary>
public sealed class DependencyCycleException : InvalidOperationException
{
    public DependencyCycleException(int[] eventIds)
        : base("The dependencies form a cycle through events " + string.Join(", ", eventIds) + ".")
    {
        EventIds = eventIds;
    }

    /// <summary>Events that are on, or wait behind, a cycle.</summary>
    public int[] EventIds { get; }
}
