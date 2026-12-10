using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>0.9.0: where an event stands. An event can be more than one (in progress and at risk, late and in progress).</summary>
[Flags]
public enum EventStatus
{
    None = 0,

    /// <summary>Starts after now and nothing is done yet.</summary>
    NotStarted = 1,

    /// <summary>Started (now is inside it) or partly done, and not done.</summary>
    InProgress = 2,

    /// <summary>100% done.</summary>
    Done = 4,

    /// <summary>Not done and should have ended by now, or ends after its deadline.</summary>
    Late = 8,

    /// <summary>Not done and not late, but ends within <see cref="AssistantOptions.AtRiskMargin"/> of its deadline, or is behind (done less than the time gone, by a quarter).</summary>
    AtRisk = 16,
}

/// <summary>0.9.0: the order of <see cref="ScheduleAssistant.FindEvents"/>'s answer.</summary>
public enum EventSort
{
    /// <summary>The earliest start first (the default).</summary>
    Start,

    /// <summary>The earliest end first.</summary>
    End,

    /// <summary>By name.</summary>
    Name,

    /// <summary>The longest first.</summary>
    Duration,

    /// <summary>The least slack first (computes the critical path once per revision).</summary>
    Slack,
}

/// <summary>0.9.0: what <see cref="ScheduleAssistant.FindEvents"/> looks for. Every condition set must hold; null or empty: any.</summary>
public sealed class EventQuery
{
    /// <summary>Words that must each start a word of the event's name, notes (<see cref="AssistantOptions.NotesOf"/>) or resource name; case and accents ignored.</summary>
    public string? Text { get; init; }

    /// <summary>Only events assigned to one of these resources (on any of their assignments).</summary>
    public IReadOnlyList<int>? ResourceIds { get; init; }

    /// <summary>Only events that overlap [From, To) (a milestone: that lies in it).</summary>
    public DateTime? From { get; init; }

    /// <summary>See <see cref="From"/>.</summary>
    public DateTime? To { get; init; }

    /// <summary>Only events with one of these statuses (flags: any of them).</summary>
    public EventStatus Status { get; init; }

    /// <summary>Only events that overlap another (true) or do not (false).</summary>
    public bool? HasConflict { get; init; }

    /// <summary>Only events on (true) or off (false) the critical path.</summary>
    public bool? IsCritical { get; init; }

    /// <summary>Only milestones (true) or only events with work (false).</summary>
    public bool? IsMilestone { get; init; }

    /// <summary>Only occurrences of a repeating series (true) or one-off events (false).</summary>
    public bool? Repeating { get; init; }

    /// <summary>Only events at least this long (from start to end).</summary>
    public TimeSpan? MinDuration { get; init; }

    /// <summary>Only events at most this long.</summary>
    public TimeSpan? MaxDuration { get; init; }

    /// <summary>A condition of the host's own.</summary>
    public Func<ScheduledEvent, bool>? Where { get; init; }

    public EventSort Sort { get; init; } = EventSort.Start;

    /// <summary>Reverse the order.</summary>
    public bool Descending { get; init; }

    /// <summary>At most this many in <see cref="EventResult.Events"/> (<see cref="EventResult.Total"/> counts them all). 0: the assistant's <see cref="AssistantOptions.MaxResults"/>.</summary>
    public int Limit { get; init; }

    /// <summary>Skip this many first (paging).</summary>
    public int Offset { get; init; }
}

/// <summary>0.9.0: what every answer carries: the events and resources it is about, for a host to select, scroll to or list, and one sentence.</summary>
public abstract class AssistantResult
{
    /// <summary>One line in the assistant's locale.</summary>
    public string Summary { get; internal set; } = "";

    /// <summary>The events the answer is about, in its order.</summary>
    public IReadOnlyList<int> EventIds { get; internal set; } = Array.Empty<int>();

    /// <summary>The resources the answer is about.</summary>
    public IReadOnlyList<int> ResourceIds { get; internal set; } = Array.Empty<int>();

    public override string ToString() => Summary;
}

/// <summary>0.9.0: one event found.</summary>
public sealed class EventMatch
{
    internal EventMatch(ScheduledEvent e, string resource, EventStatus status)
    {
        EventId = e.Id;
        Name = e.Name;
        ResourceId = e.ResourceId;
        Resource = resource;
        Start = e.Start;
        End = e.End;
        Status = status;
        PercentDone = e.PercentDone;
        Conflict = e.Conflict;
        IsMilestone = e.IsMilestone;
    }

    public int EventId { get; }

    public string Name { get; }

    public int ResourceId { get; }

    public string Resource { get; }

    /// <summary>In the schedule's own time (see <see cref="Schedule.ToDisplay"/> for the display zone).</summary>
    public DateTime Start { get; }

    public DateTime End { get; }

    public EventStatus Status { get; }

    public double PercentDone { get; }

    public bool Conflict { get; }

    public bool IsMilestone { get; }

    public override string ToString() => Name;
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.FindEvents"/>.</summary>
public sealed class EventResult : AssistantResult
{
    /// <summary>The page of events (<see cref="EventQuery.Offset"/>, <see cref="EventQuery.Limit"/>).</summary>
    public IReadOnlyList<EventMatch> Events { get; internal set; } = Array.Empty<EventMatch>();

    /// <summary>How many matched in all.</summary>
    public int Total { get; internal set; }
}

/// <summary>0.9.0: what <see cref="ScheduleAssistant.FindFreeTime"/> looks for.</summary>
public sealed class FreeTimeQuery
{
    /// <summary>The resources that must all be free together (one: that one's free time). Required.</summary>
    public IReadOnlyList<int> ResourceIds { get; init; } = Array.Empty<int>();

    /// <summary>The least length of a slot.</summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Where to look. Null: from now (or the project start, if later).</summary>
    public DateTime? From { get; init; }

    /// <summary>Null: four weeks after <see cref="From"/>.</summary>
    public DateTime? To { get; init; }

    /// <summary>Only inside working time of every resource's calendar (default true); false: any time they are not booked.</summary>
    public bool WorkingTimeOnly { get; init; } = true;

    /// <summary>Only within these hours of each day (e.g. 9 to 12), on top of working time.</summary>
    public HourRange? Hours { get; init; }

    /// <summary>At most this many slots. 0: 10.</summary>
    public int Limit { get; init; }
}

/// <summary>0.9.0: a stretch of time when every asked resource is free.</summary>
public sealed class FreeSlot
{
    internal FreeSlot(DateTime start, DateTime end, IReadOnlyList<int> resources)
    {
        Start = start;
        End = end;
        ResourceIds = resources;
    }

    public DateTime Start { get; }

    public DateTime End { get; }

    public TimeSpan Length => End - Start;

    public IReadOnlyList<int> ResourceIds { get; }

    public override string ToString() => Words.Iso(Start) + " " + Words.Iso(End);
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.FindFreeTime"/>: slots ranked soonest first (the longer first at the same start).</summary>
public sealed class FreeTimeResult : AssistantResult
{
    public IReadOnlyList<FreeSlot> Slots { get; internal set; } = Array.Empty<FreeSlot>();
}

/// <summary>0.9.0: one resource's load in a range.</summary>
public sealed class ResourceLoadLine
{
    internal ResourceLoadLine(int id, string name, TimeSpan booked, TimeSpan capacity, IReadOnlyList<DateTime> overloaded)
    {
        ResourceId = id;
        Name = name;
        Booked = booked;
        Capacity = capacity;
        OverloadedDays = overloaded;
    }

    public int ResourceId { get; }

    public string Name { get; }

    /// <summary>Working time booked (two overlapping events count twice).</summary>
    public TimeSpan Booked { get; }

    /// <summary>Working time its calendar has in the range.</summary>
    public TimeSpan Capacity { get; }

    /// <summary>Booked against capacity, in percent (0 with no capacity).</summary>
    public int Percent => Capacity.Ticks > 0 ? (int)Math.Round(100.0 * Booked.Ticks / Capacity.Ticks) : 0;

    /// <summary>The days booked beyond their capacity.</summary>
    public IReadOnlyList<DateTime> OverloadedDays { get; }

    public override string ToString() => Name;
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.LoadSummary"/>.</summary>
public sealed class LoadResult : AssistantResult
{
    public DateTime From { get; internal set; }

    public DateTime To { get; internal set; }

    public IReadOnlyList<ResourceLoadLine> Resources { get; internal set; } = Array.Empty<ResourceLoadLine>();

    public TimeSpan TotalBooked { get; internal set; }

    public TimeSpan TotalCapacity { get; internal set; }

    public int TotalPercent => TotalCapacity.Ticks > 0 ? (int)Math.Round(100.0 * TotalBooked.Ticks / TotalCapacity.Ticks) : 0;

    /// <summary>The most loaded resource (by percent), or null.</summary>
    public ResourceLoadLine? Busiest { get; internal set; }

    /// <summary>The least loaded resource with capacity, or null.</summary>
    public ResourceLoadLine? Quietest { get; internal set; }
}

/// <summary>0.9.0: what kind of problem a <see cref="ScheduleConflict"/> is.</summary>
public enum ScheduleConflictKind
{
    /// <summary>Two events overlap on one resource.</summary>
    Overlap,

    /// <summary>A link is broken: the event starts (or ends) before its predecessor lets it (a pin or a date rule wins).</summary>
    BrokenLink,

    /// <summary>The event ends after its deadline.</summary>
    MissedDeadline,

    /// <summary>A date rule cannot be kept.</summary>
    Constraint,

    /// <summary>Work outside the valid range, or outside the event's own area (<see cref="ScheduledEvent.ConstrainTo"/>).</summary>
    OutsideRange,
}

/// <summary>0.9.0: one problem in the schedule, with the events involved and a plain reason.</summary>
public sealed class ScheduleConflict
{
    internal ScheduleConflict(ScheduleConflictKind kind, IReadOnlyList<int> events, int? resourceId, DateTime start, DateTime end, string reason)
    {
        Kind = kind;
        EventIds = events;
        ResourceId = resourceId;
        Start = start;
        End = end;
        Reason = reason;
    }

    public ScheduleConflictKind Kind { get; }

    /// <summary>The events involved: for an overlap the two, for a broken link the predecessor then the event that waits.</summary>
    public IReadOnlyList<int> EventIds { get; }

    /// <summary>The resource of an overlap.</summary>
    public int? ResourceId { get; }

    /// <summary>When it happens (an overlap: the overlapping stretch).</summary>
    public DateTime Start { get; }

    public DateTime End { get; }

    /// <summary>One sentence in the assistant's locale.</summary>
    public string Reason { get; }

    private string? _key;

    /// <summary>A stable key: kind and ids (for a model to name it back).</summary>
    public string Key => _key ??= Kind switch
    {
        ScheduleConflictKind.Overlap => "overlap:" + TimeText.Int(EventIds[0]) + ":" + TimeText.Int(EventIds[1]),
        ScheduleConflictKind.BrokenLink => "link:" + TimeText.Int(EventIds[0]) + ":" + TimeText.Int(EventIds[1]),
        ScheduleConflictKind.MissedDeadline => "deadline:" + TimeText.Int(EventIds[0]),
        ScheduleConflictKind.Constraint => "rule:" + TimeText.Int(EventIds[0]),
        _ => "outside:" + TimeText.Int(EventIds[0]),
    };

    public override string ToString() => Reason;
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.Conflicts"/>.</summary>
public sealed class ConflictResult : AssistantResult
{
    public IReadOnlyList<ScheduleConflict> Conflicts { get; internal set; } = Array.Empty<ScheduleConflict>();
}

/// <summary>0.9.0: one event on (or near) the critical path.</summary>
public sealed class CriticalStep
{
    internal CriticalStep(ScheduledEvent e)
    {
        EventId = e.Id;
        Name = e.Name;
        Start = e.Start;
        End = e.End;
        Slack = e.Slack;
        Critical = e.Critical;
    }

    public int EventId { get; }

    public string Name { get; }

    public DateTime Start { get; }

    public DateTime End { get; }

    /// <summary>Working time it can slip before the project end moves.</summary>
    public TimeSpan Slack { get; }

    public bool Critical { get; }

    public override string ToString() => Name;
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.CriticalPath"/>.</summary>
public sealed class CriticalPathResult : AssistantResult
{
    /// <summary>The critical events, by start.</summary>
    public IReadOnlyList<CriticalStep> Chain { get; internal set; } = Array.Empty<CriticalStep>();

    /// <summary>The next events by slack (up to ten, not critical), least slack first.</summary>
    public IReadOnlyList<CriticalStep> NearlyCritical { get; internal set; } = Array.Empty<CriticalStep>();

    public DateTime ProjectEnd { get; internal set; }
}

/// <summary>0.9.0: what happened to an event.</summary>
[Flags]
public enum ChangeKinds
{
    None = 0,
    Created = 1,
    Moved = 2,
    Resized = 4,
    Reassigned = 8,
    Removed = 16,
    Renamed = 32,
}

/// <summary>0.9.0: one event's changes since a point, from before the first to after the last.</summary>
public sealed class EventChange
{
    internal EventChange(int id, string name, ChangeKinds kinds, EventState? before, EventState? after)
    {
        EventId = id;
        Name = name;
        Kinds = kinds;
        Before = before;
        After = after;
    }

    public int EventId { get; }

    /// <summary>Its name now (or when it was removed).</summary>
    public string Name { get; }

    public ChangeKinds Kinds { get; }

    /// <summary>How it was (null: it did not exist).</summary>
    public EventState? Before { get; }

    /// <summary>How it is (null: removed).</summary>
    public EventState? After { get; }

    /// <summary>A plain sentence in the assistant's locale (filled by the assistant).</summary>
    public string Text { get; internal set; } = "";

    public override string ToString() => Text;
}

/// <summary>0.9.0: an event's place at one moment.</summary>
public readonly struct EventState
{
    public EventState(string name, int resourceId, DateTime start, DateTime end)
    {
        Name = name;
        ResourceId = resourceId;
        Start = start;
        End = end;
    }

    public string Name { get; }

    public int ResourceId { get; }

    public DateTime Start { get; }

    public DateTime End { get; }

    internal static EventState Of(ScheduledEvent e) => new(e.Name, e.ResourceId, e.Start, e.End);
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.WhatChanged(long)"/>.</summary>
public sealed class ChangesResult : AssistantResult
{
    public IReadOnlyList<EventChange> Changes { get; internal set; } = Array.Empty<EventChange>();

    /// <summary>The schedule's revision now: pass it next time to see only what comes after.</summary>
    public long Revision { get; internal set; }
}

/// <summary>0.9.0: one reason in <see cref="Explanation"/>.</summary>
public enum FactKind
{
    When,
    NotBefore,
    DateRule,
    Pinned,
    WaitsFor,
    ProjectStart,
    CalendarGap,
    Span,
    Slack,
    Critical,
    Blocks,
    Deadline,
    Conflict,
    Progress,
}

/// <summary>0.9.0: one fact about an event, with a sentence.</summary>
public sealed class ExplainFact
{
    internal ExplainFact(FactKind kind, string sentence, int? eventId = null, DateTime? time = null)
    {
        Kind = kind;
        Sentence = sentence;
        EventId = eventId;
        Time = time;
    }

    public FactKind Kind { get; }

    public string Sentence { get; }

    /// <summary>The other event it names (what it waits for).</summary>
    public int? EventId { get; }

    /// <summary>The time it names.</summary>
    public DateTime? Time { get; }

    public override string ToString() => Sentence;
}

/// <summary>0.9.0: the answer of <see cref="ScheduleAssistant.Explain"/>: why an event sits where it does.</summary>
public sealed class Explanation : AssistantResult
{
    public int EventId { get; internal set; }

    /// <summary>The facts, most telling first: when, what holds it there, its slack, what it holds up, its deadline, its conflicts.</summary>
    public IReadOnlyList<ExplainFact> Facts { get; internal set; } = Array.Empty<ExplainFact>();

    /// <summary>The predecessor that decides its start, if one does.</summary>
    public int? DrivenBy { get; internal set; }

    public TimeSpan Slack { get; internal set; }

    public bool Critical { get; internal set; }

    /// <summary>The events that wait for it.</summary>
    public IReadOnlyList<int> Blocks { get; internal set; } = Array.Empty<int>();

    public IReadOnlyList<ScheduleConflict> Conflicts { get; internal set; } = Array.Empty<ScheduleConflict>();

    public EventStatus Status { get; internal set; }

    /// <summary>Every fact's sentence, in order.</summary>
    public IEnumerable<string> Sentences => Facts.Select(f => f.Sentence);
}
