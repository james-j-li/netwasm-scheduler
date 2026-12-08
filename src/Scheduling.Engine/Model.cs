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
        if (notBefore is not null)
        {
            Constraint = ConstraintType.StartNoEarlierThan;
            ConstraintDate = notBefore;
        }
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

    /// <summary>
    /// The date of a "start no earlier than" constraint (<see cref="ConstraintType.StartNoEarlierThan"/>),
    /// else null: what dragging a bar sets. Another kind of constraint, or none, reads as null here; see
    /// <see cref="Constraint"/> and <see cref="ConstraintDate"/> for all of them.
    /// </summary>
    public DateTime? NotBefore => Constraint == ConstraintType.StartNoEarlierThan ? ConstraintDate : null;

    /// <summary>
    /// The rule for its date (<see cref="Schedule.SetConstraint"/>): as soon as possible (the default), a date it
    /// may not start or finish before or after, a date it must start or finish on, or as late as possible.
    /// Links win over a rule that cannot be met: the event goes where its links allow and
    /// <see cref="ConstraintViolated"/> is set.
    /// </summary>
    public ConstraintType Constraint { get; internal set; }

    /// <summary>The date of <see cref="Constraint"/> (null for as soon or as late as possible).</summary>
    public DateTime? ConstraintDate { get; internal set; }

    /// <summary>
    /// A soft date it should finish by (<see cref="Schedule.SetDeadline"/>): shown, not scheduled. Past it,
    /// <see cref="MissesDeadline"/> is true.
    /// </summary>
    public DateTime? Deadline { get; internal set; }

    /// <summary>
    /// Where it is pinned (<see cref="Schedule.Pin"/>), or null: a pinned event starts there whatever its links
    /// and constraint say, and the engine schedules everything else around it. A link it breaks reports by how
    /// much (<see cref="Schedule.LinkSlip"/>).
    /// </summary>
    public DateTime? PinnedStart { get; internal set; }

    /// <summary>Pinned: its start is fixed (<see cref="PinnedStart"/>).</summary>
    public bool IsPinned => PinnedStart is not null;

    /// <summary>
    /// Its own working calendar (<see cref="Schedule.SetCalendar"/>), or null to work on its resource's (and that, if
    /// none, on the schedule's): a job that runs nights on a day crew's row. Its work and the lag before it count in it.
    /// </summary>
    public WorkCalendar? Calendar { get; internal set; }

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

    /// <summary>
    /// Its <see cref="Constraint"/> could not be met: its links (or its pin) put it elsewhere. The engine keeps
    /// the links and flags the rule; it never breaks a link to keep a date.
    /// </summary>
    public bool ConstraintViolated { get; internal set; }

    /// <summary>It ends after its <see cref="Deadline"/>.</summary>
    public bool MissesDeadline => Deadline is DateTime d && End > d;

    // Where the forward pass put it before an "as late as possible" event moved later (equal to Start and End
    // for every other event); successors are scheduled from these. In a backward project: the earliest it
    // could start without moving the project's start, for its slack.
    internal DateTime EarlyStart;
    internal DateTime EarlyEnd;

    public override string ToString() => "#" + Id.ToString() + " " + Name + " r" + ResourceId.ToString() + " " + Invariant.Date(Start, true) + "-" + Invariant.Date(End, true);
}

/// <summary>
/// <see cref="To"/> waits for <see cref="From"/>: by default it starts after From finishes (finish to start),
/// plus a working-time lag (negative: a lead, an overlap). <see cref="Type"/> names which ends are tied.
/// </summary>
public readonly struct Dependency
{
    public Dependency(int from, int to, TimeSpan lag)
    {
        From = from;
        To = to;
        Lag = lag;
        Type = DependencyType.FinishToStart;
    }

    public Dependency(int from, int to, TimeSpan lag, DependencyType type)
    {
        From = from;
        To = to;
        Lag = lag;
        Type = type;
    }

    public int From { get; }

    public int To { get; }

    /// <summary>Working time, counted in <see cref="To"/>'s calendar; negative is a lead.</summary>
    public TimeSpan Lag { get; }

    public DependencyType Type { get; }
}

/// <summary>Which end of a dependency's two events is tied to which: "start" or "finish" of From, then of To.</summary>
public enum DependencyType
{
    /// <summary>To starts after From finishes (the default).</summary>
    FinishToStart,

    /// <summary>To starts after From starts.</summary>
    StartToStart,

    /// <summary>To finishes after From finishes.</summary>
    FinishToFinish,

    /// <summary>To finishes after From starts.</summary>
    StartToFinish,
}

/// <summary>The rule for an event's date (<see cref="ScheduledEvent.Constraint"/>). The four "no" kinds and the two "must" kinds have a date.</summary>
public enum ConstraintType
{
    /// <summary>No date: as soon as its links allow (as late as they allow, in a backward project).</summary>
    AsSoonAsPossible,

    /// <summary>Start at or after the date (what <see cref="ScheduledEvent.NotBefore"/> is).</summary>
    StartNoEarlierThan,

    /// <summary>Start at or before the date.</summary>
    StartNoLaterThan,

    /// <summary>Finish at or after the date.</summary>
    FinishNoEarlierThan,

    /// <summary>Finish at or before the date.</summary>
    FinishNoLaterThan,

    /// <summary>Start on the date, unless a link puts it later.</summary>
    MustStartOn,

    /// <summary>Finish on the date, unless a link puts it later.</summary>
    MustFinishOn,

    /// <summary>
    /// No date: in a forward project, as late as what waits for it allows (or the project's end), so it uses its
    /// slack; it never delays what follows it.
    /// </summary>
    AsLateAsPossible,
}

/// <summary>How a <see cref="Schedule"/> places its events (<see cref="Schedule.SetDirection"/>).</summary>
public enum ScheduleDirection
{
    /// <summary>From the project's start, each event as soon as its links allow.</summary>
    Forward,

    /// <summary>From a project deadline, each event as late as what waits for it allows.</summary>
    Backward,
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

/// <summary>Everything about an event that the engine schedules from: what an undo puts back. Never changed once made: each With copies.</summary>
internal sealed class EventInputs
{
    public EventInputs(int resourceId, TimeSpan work, ConstraintType constraint, DateTime? constraintDate, DateTime? deadline, DateTime? pinnedStart)
    {
        ResourceId = resourceId;
        Work = work;
        Constraint = constraint;
        ConstraintDate = constraint is ConstraintType.AsSoonAsPossible or ConstraintType.AsLateAsPossible ? null : constraintDate;
        Deadline = deadline;
        PinnedStart = pinnedStart;
    }

    public int ResourceId { get; private set; }

    public TimeSpan Work { get; private set; }

    public ConstraintType Constraint { get; private set; }

    public DateTime? ConstraintDate { get; private set; }

    public DateTime? Deadline { get; private set; }

    public DateTime? PinnedStart { get; private set; }

    /// <summary>Its own calendar (null: its resource's).</summary>
    public WorkCalendar? Calendar { get; private set; }

    public static EventInputs Of(ScheduledEvent e) => new(e.ResourceId, e.Work, e.Constraint, e.ConstraintDate, e.Deadline, e.PinnedStart)
    {
        Calendar = e.Calendar,
    };

    private EventInputs Copy() => (EventInputs)MemberwiseClone();

    public EventInputs With(int resourceId, TimeSpan work)
    {
        var c = Copy();
        c.ResourceId = resourceId;
        c.Work = work;
        return c;
    }

    public EventInputs WithConstraint(ConstraintType constraint, DateTime? date)
    {
        var c = Copy();
        c.Constraint = constraint;
        c.ConstraintDate = constraint is ConstraintType.AsSoonAsPossible or ConstraintType.AsLateAsPossible ? null : date;
        return c;
    }

    public EventInputs WithDeadline(DateTime? deadline)
    {
        var c = Copy();
        c.Deadline = deadline;
        return c;
    }

    public EventInputs WithPin(DateTime? pinnedStart)
    {
        var c = Copy();
        c.PinnedStart = pinnedStart;
        return c;
    }

    public EventInputs WithCalendar(WorkCalendar? calendar)
    {
        var c = Copy();
        c.Calendar = calendar;
        return c;
    }
}
