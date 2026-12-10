using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>0.9.0: what a proposal does, or what one of its changes is.</summary>
public enum ProposalKind
{
    Move,
    Reassign,
    Resize,
    Create,
    Remove,
    Level,

    /// <summary>The smallest change that clears a conflict (one of the kinds above, worked out by <see cref="ScheduleAssistant.ProposeResolve"/>).</summary>
    Resolve,

    /// <summary>Into the best free slot (<see cref="ScheduleAssistant.ProposeFit"/>).</summary>
    Fit,
}

/// <summary>0.9.0: one event's change in a proposal: where it is and where it would be.</summary>
public sealed class ProposalChange
{
    internal ProposalChange(int eventId, string name, ProposalKind kind, bool knockOn, EventState? before, EventState? after)
    {
        EventId = eventId;
        Name = name;
        Kind = kind;
        KnockOn = knockOn;
        Before = before;
        After = after;
    }

    /// <summary>The event (for a new one: the id it would get if the schedule does not change before it is accepted).</summary>
    public int EventId { get; }

    public string Name { get; }

    /// <summary>Move, Reassign, Resize, Create or Remove.</summary>
    public ProposalKind Kind { get; }

    /// <summary>A consequence (a dependent rescheduled, an event levelling delays), not what was asked.</summary>
    public bool KnockOn { get; }

    /// <summary>How it is now (null: a new event).</summary>
    public EventState? Before { get; }

    /// <summary>How it would be (null: removed).</summary>
    public EventState? After { get; }

    public override string ToString() => Name;
}

/// <summary>
/// 0.9.0: a change worked out on a copy of the schedule, never applied by itself: the changes with before and after (the knock-on
/// changes to dependents too), the conflicts it would clear and make, and a sentence. Show it with
/// <c>timeline.Preview(proposal)</c>, apply it with <see cref="ScheduleAssistant.Accept"/> (one undo step), or drop it. A
/// refused one (<see cref="Refused"/>) says why in <see cref="AssistantResult.Summary"/>.
/// </summary>
public sealed class Proposal : AssistantResult
{
    internal Proposal(ScheduleAssistant owner, ProposalKind kind, long revision)
    {
        Owner = owner;
        Kind = kind;
        BaseRevision = revision;
    }

    internal ScheduleAssistant Owner { get; }

    // The edits, as inputs: applied to the copy to work the proposal out, and to the schedule (in one batch) to accept it.
    internal List<Action<EditHistory>> Steps { get; } = new();

    // 0.9.1: for a levelling, the inputs it gave the events it delayed on the copy: accepted on the same revision, they are set
    // in one propagation (fast) instead of levelling the whole schedule again.
    internal IReadOnlyList<(int EventId, EventInputs After)>? Levelled { get; set; }

    /// <summary>A key a host or a model names it by ("p1", "p2"...).</summary>
    public string Id { get; internal set; } = "";

    public ProposalKind Kind { get; }

    /// <summary>The schedule's revision it was worked out on: <see cref="IsStale"/> once the schedule has changed since.</summary>
    public long BaseRevision { get; }

    public bool IsStale => Owner.Schedule.Revision != BaseRevision;

    /// <summary>A rule refused it (read-only, a lock, <c>CanEdit</c>, the valid range, an area, no overlap) or nothing could be done; the summary says why.</summary>
    public bool Refused { get; internal set; }

    /// <summary>Why it was refused (also in the summary), or null.</summary>
    public string? Reason { get; internal set; }

    /// <summary>Every event that would change, what was asked first, then the knock-on changes by start.</summary>
    public IReadOnlyList<ProposalChange> Changes { get; internal set; } = Array.Empty<ProposalChange>();

    /// <summary>The conflicts it would clear.</summary>
    public IReadOnlyList<ScheduleConflict> Removes { get; internal set; } = Array.Empty<ScheduleConflict>();

    /// <summary>The conflicts it would make.</summary>
    public IReadOnlyList<ScheduleConflict> Creates { get; internal set; } = Array.Empty<ScheduleConflict>();

    /// <summary>The project end before and after.</summary>
    public DateTime EndBefore { get; internal set; }

    public DateTime EndAfter { get; internal set; }

    /// <summary>What was asked, in a few words ("Move “Design review” to Fri 11 Dec 10:00"): the undo step's label when accepted.</summary>
    public string Label { get; internal set; } = "";
}

/// <summary>0.9.0: what a proposal hook hears.</summary>
public sealed class ProposalArgs
{
    internal ProposalArgs(Proposal proposal, bool touch)
    {
        Proposal = proposal;
        Touch = touch;
    }

    public Proposal Proposal { get; }

    /// <summary>A finger accepted or rejected it (from a host's own button: as the host says).</summary>
    public bool Touch { get; }

    public override string ToString() => Proposal.Label;
}
