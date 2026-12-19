using System;
using System.Collections.Generic;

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
    /// 0.7.0: taken away (<see cref="Schedule.RemoveResource"/>). Its slot stays so ids stay dense and stable, like a removed
    /// event's; a removed resource has no events and gets none, and a timeline shows no row for it.
    /// </summary>
    public bool IsRemoved { get; internal set; }

    /// <summary>
    /// When this resource works, if not on the schedule's calendar (a night shift, a crew that works
    /// Saturdays). Its events' work and the lag before them are counted in it.
    /// </summary>
    public WorkCalendar? Calendar { get; }

    // 0.9.4: its few events far longer than the rest, in start order (null: none), kept apart from the window queries' search
    // (Schedule.SortResource).
    internal ScheduledEvent[]? Apart;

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
        Span = work;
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

    /// <summary>
    /// How much of its primary resource (<see cref="ResourceId"/>) it takes while it runs: 1 is full time, 0.5 half
    /// (<see cref="Schedule.SetUnits"/>). Two events of 0.5 at once on one row do not overlap.
    /// </summary>
    public double Units { get; internal set; } = 1;

    // The assignments after the primary one (null: none), with each one's lane and overlap on its row.
    internal Assignment[]? Extra;
    internal int[]? ExtraLane;
    internal bool[]? ExtraConflict;

    // The primary row's own overlap flag (Conflict is this or any other row's).
    internal bool PrimaryConflict;

    /// <summary>
    /// Every resource it is assigned to, the primary one (<see cref="ResourceId"/>, <see cref="Units"/>) first
    /// (<see cref="Schedule.AddAssignment"/>). It has a bar on each of their rows and counts in each one's overlaps and load.
    /// </summary>
    public IReadOnlyList<Assignment> Assignments
    {
        get
        {
            var n = Extra?.Length ?? 0;
            var all = new Assignment[n + 1];
            all[0] = new Assignment(ResourceId, Units);
            for (var i = 0; i < n; i++)
            {
                all[i + 1] = Extra![i];
            }

            return all;
        }
    }

    /// <summary>How many resources it is assigned to (1 with none but the primary).</summary>
    public int AssignmentCount => 1 + (Extra?.Length ?? 0);

    /// <summary>Its units on every resource added up.</summary>
    public double TotalUnits => TotalOf(Units, Extra);

    internal static double TotalOf(double units, Assignment[]? extra)
    {
        if (extra is not null)
        {
            foreach (var a in extra)
            {
                units += a.Units;
            }
        }

        return units;
    }

    // Which assignment is on a row: -1 the primary, 0.. the others, -2 none.
    internal int SlotOn(int resourceId)
    {
        if (resourceId == ResourceId)
        {
            return -1;
        }

        if (Extra is { } extra)
        {
            for (var i = 0; i < extra.Length; i++)
            {
                if (extra[i].ResourceId == resourceId)
                {
                    return i;
                }
            }
        }

        return -2;
    }

    /// <summary>Whether it is assigned to <paramref name="resourceId"/>, primary or not.</summary>
    public bool IsAssignedTo(int resourceId) => SlotOn(resourceId) != -2;

    /// <summary>Its units on <paramref name="resourceId"/> (0 if it is not assigned there).</summary>
    public double UnitsOn(int resourceId)
    {
        var slot = SlotOn(resourceId);
        return slot == -1 ? Units : slot >= 0 ? Extra![slot].Units : 0;
    }

    /// <summary>Its lane on <paramref name="resourceId"/>'s row (as <see cref="Lane"/> is on the primary's).</summary>
    public int LaneOn(int resourceId)
    {
        var slot = SlotOn(resourceId);
        return slot >= 0 ? ExtraLane![slot] : Lane;
    }

    /// <summary>Whether it overlaps something on <paramref name="resourceId"/>'s row (more than full time there, counting units).</summary>
    public bool ConflictOn(int resourceId)
    {
        var slot = SlotOn(resourceId);
        return slot >= 0 ? ExtraConflict![slot] : slot == -1 && PrimaryConflict;
    }

    /// <summary>
    /// Effort-driven (<see cref="Schedule.SetEffortDriven"/>; off by default): <see cref="Work"/> is effort shared by
    /// its resources, so it runs for Work over <see cref="TotalUnits"/>: a second full-time resource halves it.
    /// </summary>
    public bool EffortDriven { get; internal set; }

    /// <summary>
    /// The working time it runs, gaps of a split left out: <see cref="Work"/>, or Work over
    /// <see cref="TotalUnits"/> when <see cref="EffortDriven"/> (to the minute, at least one).
    /// </summary>
    public TimeSpan Duration => DurationOf(Work, EffortDriven, Units, Extra);

    internal static TimeSpan DurationOf(TimeSpan work, bool effortDriven, double units, Assignment[]? extra)
    {
        if (!effortDriven || work <= TimeSpan.Zero)
        {
            return work;
        }

        var minutes = Math.Round(work.TotalMinutes / TotalOf(units, extra));
        return TimeSpan.FromMinutes(minutes < 1 ? 1 : minutes);
    }

    internal EventSplit[]? SplitList;

    /// <summary>
    /// Where it stops and starts again (<see cref="Schedule.Split"/>), in order: each a point in its
    /// <see cref="Duration"/> and the working time it pauses there. The pauses are free time on its rows.
    /// </summary>
    public IReadOnlyList<EventSplit> Splits => SplitList ?? (IReadOnlyList<EventSplit>)Array.Empty<EventSplit>();

    /// <summary>Working time kept free before it on its rows (set-up; <see cref="Schedule.SetBuffers"/>): counts for overlaps, not links.</summary>
    public TimeSpan BufferBefore { get; internal set; }

    /// <summary>Working time kept free after it on its rows (clean-up): counts for overlaps, not links.</summary>
    public TimeSpan BufferAfter { get; internal set; }

    /// <summary>
    /// From 0 to 1,000, 500 by default (<see cref="Schedule.SetPriority"/>): levelling with
    /// <see cref="LevelOptions.RespectPriority"/> books a higher one first, so it keeps its place.
    /// </summary>
    public int Priority { get; internal set; } = 500;

    // ---- 0.7.0: what a user may do to it (Schedule.SetEditFlags, Schedule.SetConstrainTo); null: the timeline's default ----

    /// <summary>0.7.0: may it be changed at all from the timeline (false: nothing, a lock shows); null: the timeline's default.</summary>
    public bool? Editable { get; internal set; }

    /// <summary>0.7.0: may its start move (a drag, the start edge, the arrow keys); null: the default.</summary>
    public bool? StartEditable { get; internal set; }

    /// <summary>0.7.0: may its work change (the end edge, + and -); null: the default.</summary>
    public bool? DurationEditable { get; internal set; }

    /// <summary>0.7.0: may it move to another resource; null: the default.</summary>
    public bool? ResourceEditable { get; internal set; }

    /// <summary>0.7.0: may it be dropped over another event on its row (false: such a drop is refused); null: the default.</summary>
    public bool? AllowOverlap { get; internal set; }

    /// <summary>0.7.0: where it may be dropped or resized to (a time window, resources, a calendar); null: anywhere.</summary>
    public EventArea? ConstrainTo { get; internal set; }

    /// <summary>The five flags together (<see cref="Schedule.SetEditFlags"/>).</summary>
    public EventEditFlags EditFlags => new()
    {
        Editable = Editable,
        StartEditable = StartEditable,
        DurationEditable = DurationEditable,
        ResourceEditable = ResourceEditable,
        AllowOverlap = AllowOverlap,
    };

    // Working time from Start to End: the duration and the split pauses.
    internal TimeSpan Span;

    internal void UpdateSpan() => Span = SpanOf(Duration, SplitList);

    // The duration and the pauses inside it (a pause at or past the end, after the duration shrank, counts for nothing).
    internal static TimeSpan SpanOf(TimeSpan duration, EventSplit[]? splits)
    {
        var span = duration;
        if (splits is not null)
        {
            foreach (var s in splits)
            {
                if (s.Offset > TimeSpan.Zero && s.Offset < duration)
                {
                    span += s.Gap;
                }
            }
        }

        return span;
    }

    // ---- computed by the engine -------------------------------------------------------------------

    public DateTime Start { get; internal set; }

    public DateTime End { get; internal set; }

    /// <summary>
    /// Overlaps another event on one of its resources (more than full time there, counting units). The engine
    /// flags; it does not level. <see cref="ConflictOn"/> tells which row.
    /// </summary>
    public bool Conflict { get; internal set; }

    /// <summary>Where its set-up buffer starts (<see cref="Start"/> with none): what its rows keep busy, with <see cref="BufferEnd"/>.</summary>
    public DateTime BufferStart { get; internal set; }

    /// <summary>Where its clean-up buffer ends (<see cref="End"/> with none).</summary>
    public DateTime BufferEnd { get; internal set; }

    // Split: start and end of each part, in pairs (null: one part, Start to End).
    internal DateTime[]? Parts;

    /// <summary>How many parts it runs in: 1, or one more than its <see cref="Splits"/>.</summary>
    public int SegmentCount => Parts is null ? 1 : Parts.Length / 2;

    /// <summary>Where part <paramref name="index"/> starts (part 0 at <see cref="Start"/>).</summary>
    public DateTime SegmentStart(int index) => Parts is null ? Start : Parts[index * 2];

    /// <summary>Where part <paramref name="index"/> ends (the last at <see cref="End"/>).</summary>
    public DateTime SegmentEnd(int index) => Parts is null ? End : Parts[index * 2 + 1];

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

    /// <summary>0.7.0 part 3: the repeating series this event is an occurrence of (Scheduling.Recurrence), or null.</summary>
    public string? SeriesId { get; internal set; }

    /// <summary>0.7.0 part 3: the series' name, for the hover card.</summary>
    public string? SeriesName { get; internal set; }

    /// <summary>0.7.0 part 3: which occurrence of its series this is (the start the rule gives it, before any change).</summary>
    public DateTime? OccurrenceDate { get; internal set; }

    public override string ToString() => "#" + Id.ToString() + " " + Name + " r" + ResourceId.ToString() + " " + Invariant.Date(Start, true) + "-" + Invariant.Date(End, true);
}

/// <summary>One resource an event is assigned to, and how much of it the event takes (1 is full time).</summary>
public sealed class Assignment
{
    public Assignment(int resourceId, double units = 1)
    {
        if (!(units > 0 && units <= 100))
        {
            throw new ArgumentOutOfRangeException(nameof(units), "Units are above 0 and at most 100.");
        }

        ResourceId = resourceId;
        Units = units;
    }

    public int ResourceId { get; }

    /// <summary>1 is full time, 0.5 half; above 1 is more than one (a crew of two).</summary>
    public double Units { get; }
}

/// <summary>A pause in an event (<see cref="ScheduledEvent.Splits"/>): after <see cref="Offset"/> of its duration it stops for <see cref="Gap"/> of working time.</summary>
public sealed class EventSplit
{
    public EventSplit(TimeSpan offset, TimeSpan gap)
    {
        Offset = offset;
        Gap = gap;
    }

    /// <summary>How much of its duration is done when it pauses (working time from its start, earlier pauses left out).</summary>
    public TimeSpan Offset { get; }

    /// <summary>How long it pauses, in working time.</summary>
    public TimeSpan Gap { get; }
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
        : base("The dependencies form a cycle through events " + Ids(eventIds) + ".")
    {
        EventIds = eventIds;
    }

    // 0.9.4: the ids joined by hand: string.Join over numbers brings a formatting helper (about 3 KB) into a WebAssembly download.
    private static string Ids(int[] ids)
    {
        var text = "";
        for (var i = 0; i < ids.Length; i++)
        {
            text += (i == 0 ? "" : ", ") + ids[i].ToString();
        }

        return text;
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

    /// <summary>Units on the primary resource.</summary>
    public double Units { get; private set; } = 1;

    /// <summary>The other assignments (null: none).</summary>
    public Assignment[]? Extra { get; private set; }

    public bool EffortDriven { get; private set; }

    public EventSplit[]? Splits { get; private set; }

    public TimeSpan BufferBefore { get; private set; }

    public TimeSpan BufferAfter { get; private set; }

    public int Priority { get; private set; } = 500;

    public static EventInputs Of(ScheduledEvent e) => new(e.ResourceId, e.Work, e.Constraint, e.ConstraintDate, e.Deadline, e.PinnedStart)
    {
        Calendar = e.Calendar,
        Units = e.Units,
        Extra = e.Extra,
        EffortDriven = e.EffortDriven,
        Splits = e.SplitList,
        BufferBefore = e.BufferBefore,
        BufferAfter = e.BufferAfter,
        Priority = e.Priority,
    };

    /// <summary>The working time from start to end these inputs give (duration and pauses).</summary>
    public TimeSpan Span => ScheduledEvent.SpanOf(ScheduledEvent.DurationOf(Work, EffortDriven, Units, Extra), Splits);

    public EventInputs WithAssignments(int resourceId, double units, Assignment[]? extra)
    {
        var c = Copy();
        c.ResourceId = resourceId;
        c.Units = units;
        c.Extra = extra is { Length: > 0 } ? extra : null;
        return c;
    }

    public EventInputs WithEffortDriven(bool on)
    {
        var c = Copy();
        c.EffortDriven = on;
        return c;
    }

    public EventInputs WithSplits(EventSplit[]? splits)
    {
        var c = Copy();
        c.Splits = splits is { Length: > 0 } ? splits : null;
        return c;
    }

    public EventInputs WithBuffers(TimeSpan before, TimeSpan after)
    {
        var c = Copy();
        c.BufferBefore = before;
        c.BufferAfter = after;
        return c;
    }

    public EventInputs WithPriority(int priority)
    {
        var c = Copy();
        c.Priority = priority;
        return c;
    }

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

/// <summary>What <see cref="Schedule.Level(LevelOptions)"/> may do. Every member is optional: none levels as <see cref="Schedule.Level()"/> does, with priorities.</summary>
public sealed class LevelOptions
{
    /// <summary>Only events that start at or after this may move (the others stay and are worked around).</summary>
    public DateTime? From { get; set; }

    /// <summary>Only events that start before this may move.</summary>
    public DateTime? To { get; set; }

    /// <summary>Only events on these resources (on any of their rows) may move; null: all.</summary>
    public IEnumerable<int>? Resources { get; set; }

    /// <summary>Only these events may move; null: all.</summary>
    public IEnumerable<int>? Events { get; set; }

    /// <summary>Book the higher <see cref="ScheduledEvent.Priority"/> first, so it keeps its place (on by default).</summary>
    public bool RespectPriority { get; set; } = true;

    /// <summary>An event may be split around what is in the way when that ends it sooner (parts of an hour at least; not an event with buffers or splits of its own).</summary>
    public bool AllowSplits { get; set; }

    /// <summary>No event is delayed more than this working time; one that would be stays where it is, overlapping.</summary>
    public TimeSpan? MaxDelay { get; set; }

}

/// <summary>
/// 0.7.0: an event's edit flags (<see cref="ScheduledEvent.Editable"/> and the others), set together with
/// <see cref="Schedule.SetEditFlags"/>. Null leaves the choice to the timeline's default of the same name.
/// </summary>
public struct EventEditFlags
{
    public bool? Editable { get; set; }

    public bool? StartEditable { get; set; }

    public bool? DurationEditable { get; set; }

    public bool? ResourceEditable { get; set; }

    public bool? AllowOverlap { get; set; }

    internal readonly bool Same(EventEditFlags o) =>
        Editable == o.Editable && StartEditable == o.StartEditable && DurationEditable == o.DurationEditable
        && ResourceEditable == o.ResourceEditable && AllowOverlap == o.AllowOverlap;
}

/// <summary>
/// 0.7.0: where an event may go (<see cref="ScheduledEvent.ConstrainTo"/>): inside a time window, on some resources, inside a
/// calendar's working time. Every part is optional; all that are set must hold.
/// </summary>
public sealed class EventArea
{
    /// <summary>It may not start before this.</summary>
    public DateTime? From { get; init; }

    /// <summary>It may not end after this.</summary>
    public DateTime? To { get; init; }

    /// <summary>Only these resources; null: any.</summary>
    public IReadOnlyList<int>? ResourceIds { get; init; }

    /// <summary>It must start and end in this calendar's working time (a shift, opening hours); null: any time.</summary>
    public WorkCalendar? Calendar { get; init; }

    /// <summary>Whether an event from <paramref name="start"/> to <paramref name="end"/> on <paramref name="resourceId"/> is inside.</summary>
    public bool Allows(DateTime start, DateTime end, int resourceId) =>
        (From is not DateTime from || start >= from)
        && (To is not DateTime to || end <= to)
        && AllowsResource(resourceId)
        && (Calendar is not { } c || (c.NextWorkingInstant(start) == start && (end <= start || c.PreviousWorkingInstant(end) == end)));

    /// <summary>Whether <paramref name="resourceId"/> is one of <see cref="ResourceIds"/> (or none are named).</summary>
    public bool AllowsResource(int resourceId)
    {
        if (ResourceIds is not { } ids)
        {
            return true;
        }

        foreach (var id in ids)
        {
            if (id == resourceId)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>What levelling did (<see cref="Schedule.Level(LevelOptions)"/>).</summary>
public sealed class LevelResult
{
    internal LevelResult(IReadOnlyList<int> delayed, IReadOnlyList<LevelMove> moves)
    {
        Delayed = delayed;
        Moves = moves;
    }

    /// <summary>The events it delayed or split (each now starts no earlier than its new start).</summary>
    public IReadOnlyList<int> Delayed { get; }

    /// <summary>Every event that moved or was split, those that followed a delayed one included, in id order.</summary>
    public IReadOnlyList<LevelMove> Moves { get; }
}

/// <summary>One event levelling moved: from where to where.</summary>
public sealed class LevelMove
{
    internal LevelMove(int eventId, DateTime from, DateTime to, bool split)
    {
        EventId = eventId;
        From = from;
        To = to;
        Split = split;
    }

    public int EventId { get; }

    /// <summary>Its start before.</summary>
    public DateTime From { get; }

    /// <summary>Its start after.</summary>
    public DateTime To { get; }

    /// <summary>How much later it starts (calendar time).</summary>
    public TimeSpan Delay => To - From;

    /// <summary>Levelling split it around what was in the way.</summary>
    public bool Split { get; }
}

/// <summary>0.7.0: a view told when a schedule's events first get edit flags or an area (see <see cref="Schedule.SetEditFlags"/>).</summary>
internal interface IRulesWatcher
{
    void RulesInUse();
}
