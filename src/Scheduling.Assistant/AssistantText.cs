using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>
/// 0.9.0: the words the assistant writes (summaries, reasons, explanations, proposals), in this order. A
/// <see cref="TimelineLocale"/> carries them after the calendar's words (<see cref="CalendarText"/>) in its
/// <see cref="TimelineLocale.Words"/>: the shipped languages (Scheduling.Locales) have them all; a host's own locale without
/// them gets English. {0} to {3} are filled in.
/// </summary>
public enum AssistantText
{
    FoundNone,
    FoundOne,
    FoundMany,
    FreeNone,
    FreeOne,
    FreeMany,
    LoadLine,
    Overloaded,
    NobodyOverloaded,
    NoConflicts,
    ConflictsCount,
    OverlapReason,
    LinkReason,
    DeadlineReason,
    ConstraintReason,
    OutsideReason,
    AreaReason,
    CriticalLine,
    NoCritical,
    NothingChanged,
    ChangedCount,
    WasAdded,
    WasRemoved,
    WasMoved,
    WasResized,
    WasReassigned,
    WasRenamed,
    ExplainWhen,
    ExplainNotBefore,
    ExplainRule,
    ExplainPinned,
    ExplainWaits,
    ExplainProjectStart,
    ExplainCalendar,
    ExplainSpan,
    ExplainSlack,
    ExplainCritical,
    ExplainBlocks,
    ExplainDeadlineMet,
    ExplainDeadlineMissed,
    ExplainConflict,
    ExplainProgress,
    StatusNotStarted,
    StatusInProgress,
    StatusDone,
    StatusLate,
    StatusAtRisk,
    ProposeMove,
    ProposeReassign,
    ProposeResize,
    ProposeCreate,
    ProposeRemove,
    ProposeLevel,
    ProposeFit,
    AlsoMoves,
    ClearsConflicts,
    MakesConflicts,
    Refused,
    RefusedReadOnly,
    RefusedLocked,
    RefusedTime,
    RefusedRow,
    RefusedLength,
    RefusedHost,
    RefusedRange,
    RefusedArea,
    RefusedOverlap,
    NoSuchEvent,
    NoSuchResource,
    NothingToLevel,
    NothingToResolve,
    WaitingForPerson,
    Accepted,
    Rejected,
    NoProposal,
    Proposed,
}

/// <summary>0.9.0: the assistant's words in a <see cref="TimelineLocale"/>: <see cref="Of"/>, and English.</summary>
public static class AssistantWords
{
    /// <summary>Where the assistant's words start in <see cref="TimelineLocale.Words"/>: after the calendar's.</summary>
    public static int Offset => CalendarWords.Offset + CalendarWords.English.Length;

    /// <summary>A word in <paramref name="locale"/>, or in English when the locale does not carry the assistant's words.</summary>
    public static string Of(TimelineLocale locale, AssistantText text)
    {
        var i = Offset + (int)text;
        var words = locale.Words;
        return i < words.Length && words[i].Length > 0 ? words[i] : English[(int)text];
    }

    /// <summary>Whether <paramref name="locale"/> carries every assistant word (the shipped languages do).</summary>
    public static bool Complete(TimelineLocale locale) => locale.Words.Length >= Offset + English.Length;

    /// <summary>The English words, in <see cref="AssistantText"/> order.</summary>
    public static readonly string[] English = TimelineLocale.Lines("""
        No events match
        One event: {0}
        {0} event|{0} events
        No free time of {0} or more
        One free slot: {0}
        {0} free slot of {1} or more: {2}|{0} free slots of {1} or more, the first {2}
        {0} h booked of {1} h ({2}%)
        Over capacity: {0} (up to {1} days)
        Nobody is over capacity
        No conflicts
        {0} conflict|{0} conflicts
        “{0}” and “{1}” overlap on {2}
        “{0}” starts before “{1}” lets it, by {2}
        “{0}” ends {1}, after its deadline {2}
        “{0}” cannot keep its date rule: {1}
        “{0}” is outside the dates allowed
        “{0}” is outside where it may go
        {0} event on the critical path; the project ends {1}|{0} events on the critical path; the project ends {1}
        No critical path
        Nothing changed
        {0} event changed|{0} events changed
        added
        removed
        moved from {0}
        now ends {0} (was {1})
        moved from {0} to {1}
        renamed from “{0}”
        “{0}” runs from {1} to {2}
        It may not start before {0}
        Its date rule: {0}
        It is pinned at {0}
        It waits for “{0}” ({1})
        It starts when the project starts
        It waits for working time on {0}'s calendar until {1}
        Its {0} of work spans {1} with the time off between
        It can slip {0} before the project end moves
        It is on the critical path: any delay moves the project end
        It holds up {0}
        It meets its deadline {0}
        It misses its deadline {0} by {1}
        Conflict: {0}
        {0}% done
        not started
        in progress
        done
        late
        at risk
        Move “{0}” to {1}
        Give “{0}” to {1}
        Make “{0}” take {1}
        Add “{0}” for {1} at {2}
        Remove “{0}”
        Level {0} event|Level {0} events
        Move “{0}” into the free time at {1}
        {0} more event moves with it|{0} more events move with it
        clears {0} conflict|clears {0} conflicts
        makes {0} new conflict|makes {0} new conflicts
        Not possible: {0}
        the schedule is read-only
        “{0}” is locked
        “{0}” cannot move in time
        “{0}” stays on {1}
        the length of “{0}” is fixed
        the host does not allow it
        it would be outside the dates allowed
        it would put “{0}” outside where it may go
        “{0}” may not overlap another event
        There is no event {0}
        There is no resource {0}
        Nothing to level
        Nothing to resolve
        Waiting for the person to accept
        Accepted: {0}
        Rejected: {0}
        There is no proposal to accept
        Proposed
        """);
}
