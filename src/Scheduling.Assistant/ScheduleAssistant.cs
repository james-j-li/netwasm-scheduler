using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>0.9.0: what a <see cref="ScheduleAssistant"/> knows beyond the schedule. A timeline's model fills them from its own options.</summary>
public sealed class AssistantOptions
{
    /// <summary>The time now, in the schedule's time (for statuses and "from now"). Default: the timeline's clock, else the browser's local time.</summary>
    public Func<DateTime>? Now { get; init; }

    /// <summary>The language of summaries and reasons. Default: the timeline's locale, else English.</summary>
    public TimelineLocale? Locale { get; init; }

    /// <summary>An event's notes, searched by <see cref="EventQuery.Text"/> beside its name and resource.</summary>
    public Func<ScheduledEvent, string?>? NotesOf { get; init; }

    /// <summary>Asked before a proposal is made, as the timeline asks before a user's edit. Default: the timeline's <see cref="TimelineOptions.CanEdit"/>.</summary>
    public Func<EditRequest, bool>? CanEdit { get; init; }

    /// <summary>Dates outside which no work may go (proposals are refused there; work there is a conflict). Default: the timeline's.</summary>
    public TimeWindow? ValidRange { get; init; }

    /// <summary>How close to its deadline an event that is not done counts as at risk. Default one day.</summary>
    public TimeSpan AtRiskMargin { get; init; } = TimeSpan.FromDays(1);

    /// <summary>The most events an answer lists when the query names no limit. Default 50.</summary>
    public int MaxResults { get; init; } = 50;

    /// <summary>A proposal is shown as ghosts (<c>timeline.Preview(proposal)</c>).</summary>
    public Action<ProposalArgs>? OnProposalPreview { get; init; }

    /// <summary>A proposal was accepted and applied (one undo step).</summary>
    public Action<ProposalArgs>? OnProposalAccepted { get; init; }

    /// <summary>A proposal was rejected (or its preview cleared by an edit).</summary>
    public Action<ProposalArgs>? OnProposalRejected { get; init; }
}

/// <summary>
/// 0.9.0: questions and proposals over a schedule. Every query is a pure function of the schedule (nothing is edited), and
/// answers with typed results that carry the event and resource ids and a one-line <see cref="AssistantResult.Summary"/>.
/// What a query needs (the text of each event, the critical path) is worked out once per schedule revision, not per query.
/// Proposals (<see cref="ProposeMove"/> and the rest) are worked out on a copy and change nothing until accepted.
/// </summary>
public sealed partial class ScheduleAssistant : IDisposable
{
    private readonly AssistantOptions _options;
    private readonly Func<EditRequest, bool>? _canEdit;
    private readonly TimeWindow? _valid;
    private readonly ChangeJournal _journal;

    /// <summary>
    /// 0.9.2: stops recording what changes (the journal behind <see cref="WhatChanged(long)"/> no longer listens to
    /// <see cref="Schedule.Changed"/>; what it recorded still answers). Calling it again does nothing.
    /// </summary>
    public void Dispose() => _journal.Dispose();

    /// <summary>An assistant over a schedule alone (no timeline: no edit rules but the events' own flags and areas).</summary>
    public ScheduleAssistant(Schedule schedule, AssistantOptions? options = null)
    {
        Schedule = schedule;
        _options = options ?? new AssistantOptions();
        _canEdit = _options.CanEdit;
        _valid = _options.ValidRange;
        _journal = new ChangeJournal(schedule, () => Now);
        History = null;
    }

    /// <summary>An assistant over a timeline's schedule: its clock, locale, edit rules and valid range, and its undo history for proposals.</summary>
    public ScheduleAssistant(TimelineModel model, AssistantOptions? options = null)
        : this(model.Schedule, options)
    {
        Model = model;
        History = model.History;
        _canEdit = _options.CanEdit ?? model.Options.CanEdit;
        _valid = _options.ValidRange ?? model.Options.ValidRange;
    }

    public Schedule Schedule { get; }

    /// <summary>The timeline it was made from, or null.</summary>
    public TimelineModel? Model { get; }

    /// <summary>The undo history accepted proposals go through: the timeline's, else one of the assistant's own (made when first needed).</summary>
    public EditHistory? History { get; private set; }

    internal EditHistory EnsureHistory() => History ??= new EditHistory(Schedule);

    public AssistantOptions Options => _options;

    /// <summary>The language of the answers.</summary>
    public TimelineLocale Locale => _options.Locale ?? Model?.Locale ?? TimelineLocale.English;

    /// <summary>The time now (see <see cref="AssistantOptions.Now"/>).</summary>
    public DateTime Now => _options.Now?.Invoke() ?? Model?.Options.Now?.Invoke() ?? TimelineModel.LocalNow();

    internal string W(AssistantText t) => AssistantWords.Of(Locale, t);

    internal string F(AssistantText t, string a, string b = "", string c = "", string d = "") => TimelineLocale.Fill(W(t), a, b, c, d);

    // 0.9.1: a word with a number, in the form the language gives that number; {0} is the number unless a is given.
    internal string P(AssistantText t, double count, string a, string b = "", string c = "") => TimelineLocale.Fill(Locale.Plural(count, W(t)), a, b, c);

    /// <summary>A time as the person reads it: in the display zone, in the locale.</summary>
    internal string When(DateTime t) => Locale.DateAndTime(Schedule.ToDisplay(t));

    internal string Len(TimeSpan d) => Words.Length(Locale, d);

    internal string ResourceName(int id) => (uint)id < (uint)Schedule.Resources.Count ? Schedule.Resources[id].Name : "#" + TimeText.Int(id);

    internal bool Live(int id) => (uint)id < (uint)Schedule.Events.Count && !Schedule.Events[id].IsRemoved;

    internal bool LiveResource(int id) => (uint)id < (uint)Schedule.Resources.Count && !Schedule.Resources[id].IsRemoved;

    // ---- the index, once per revision ------------------------------------------------------------------------------------

    private long _critRevision = -1;
    private string?[] _folded = Array.Empty<string?>();
    private string?[] _foldedName = Array.Empty<string?>();
    private string?[] _foldedRes = Array.Empty<string?>();
    private string?[] _foldedNotes = Array.Empty<string?>();
    private long _textRevision = -1;

    /// <summary>The critical path's slack and flags, computed once per revision (unless the schedule tracks them).</summary>
    internal void EnsureCritical()
    {
        if (Schedule.TrackCriticalPath || _critRevision == Schedule.Revision)
        {
            return;
        }

        Schedule.ComputeCriticalPath();
        _critRevision = Schedule.Revision;
    }

    // Each event's words: rebuilt only for events whose name, resource name or notes changed (the same string instance is the same text).
    private void EnsureText()
    {
        if (_textRevision == Schedule.Revision && _options.NotesOf is null)
        {
            return;
        }

        var events = Schedule.Events;
        if (_folded.Length < events.Count)
        {
            Array.Resize(ref _folded, events.Count);
            Array.Resize(ref _foldedName, events.Count);
            Array.Resize(ref _foldedRes, events.Count);
            Array.Resize(ref _foldedNotes, events.Count);
        }

        var notes = _options.NotesOf;
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[i];
            if (e.IsRemoved)
            {
                continue;
            }

            var res = Schedule.Resources[e.ResourceId].Name;
            var note = notes?.Invoke(e);
            if (_folded[i] is null || !ReferenceEquals(_foldedName[i], e.Name) || !ReferenceEquals(_foldedRes[i], res) || !ReferenceEquals(_foldedNotes[i], note))
            {
                _foldedName[i] = e.Name;
                _foldedRes[i] = res;
                _foldedNotes[i] = note;
                var extra = e.AssignmentCount > 1 ? string.Join(" ", e.Assignments.Skip(1).Select(a => Schedule.Resources[a.ResourceId].Name)) : "";
                _folded[i] = Words.Fold(e.Name + " " + note + " " + res + " " + extra);
            }
        }

        _textRevision = Schedule.Revision;
    }

    // ---- status ------------------------------------------------------------------------------------------------------------

    /// <summary>Where an event stands now (flags: in progress and at risk can come together).</summary>
    public EventStatus StatusOf(int eventId) => Live(eventId) ? StatusOf(Schedule.Events[eventId], Now) : EventStatus.None;

    internal EventStatus StatusOf(ScheduledEvent e, DateTime now)
    {
        if (e.PercentDone >= 1 - 1e-9)
        {
            return EventStatus.Done;
        }

        var s = EventStatus.None;
        if (e.MissesDeadline || (e.End <= now && !e.IsMilestone) || (e.IsMilestone && e.Start < now))
        {
            s |= EventStatus.Late;
        }

        if (now < e.Start && e.PercentDone <= 0)
        {
            s |= EventStatus.NotStarted;
        }
        else if (now < e.End || e.PercentDone > 0)
        {
            s |= EventStatus.InProgress;
        }

        if ((s & EventStatus.Late) == 0)
        {
            var behind = false;
            if (now > e.Start && now < e.End && e.End > e.Start)
            {
                var gone = (double)(now - e.Start).Ticks / (e.End - e.Start).Ticks;
                behind = e.PercentDone < gone - 0.25;
            }

            if (behind || (e.Deadline is DateTime d && d - e.End < _options.AtRiskMargin))
            {
                s |= EventStatus.AtRisk;
            }
        }

        return s == EventStatus.None ? EventStatus.NotStarted : s;
    }

    /// <summary>The status as a word in the locale (the most telling one: late, at risk, done, in progress, not started).</summary>
    public string StatusWord(EventStatus s) => W(
        (s & EventStatus.Late) != 0 ? AssistantText.StatusLate
        : (s & EventStatus.AtRisk) != 0 ? AssistantText.StatusAtRisk
        : (s & EventStatus.Done) != 0 ? AssistantText.StatusDone
        : (s & EventStatus.InProgress) != 0 ? AssistantText.StatusInProgress
        : AssistantText.StatusNotStarted);

    // ---- find events -------------------------------------------------------------------------------------------------------

    /// <summary>The events that meet every condition of <paramref name="query"/>, sorted and paged.</summary>
    public EventResult FindEvents(EventQuery query)
    {
        var words = string.IsNullOrWhiteSpace(query.Text) ? null : Words.Split(query.Text);
        if (words is { Length: 0 })
        {
            words = null;
        }

        if (words is not null)
        {
            EnsureText();
        }

        if (query.IsCritical is not null || query.Sort == EventSort.Slack)
        {
            EnsureCritical();
        }

        var now = Now;
        var resources = query.ResourceIds is { Count: > 0 } ids ? ids : null;
        var from = query.From;
        var to = query.To;
        var list = new List<ScheduledEvent>();
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            if (from is DateTime f && (e.IsMilestone ? e.Start < f : e.End <= f))
            {
                continue;
            }

            if (to is DateTime t && (e.IsMilestone ? e.Start >= t : e.Start >= t))
            {
                continue;
            }

            if (resources is not null && !OnAny(e, resources))
            {
                continue;
            }

            if (query.HasConflict is bool c && e.Conflict != c)
            {
                continue;
            }

            if (query.IsCritical is bool cr && e.Critical != cr)
            {
                continue;
            }

            if (query.IsMilestone is bool ms && e.IsMilestone != ms)
            {
                continue;
            }

            if (query.Repeating is bool rp && (e.SeriesId is not null) != rp)
            {
                continue;
            }

            if (query.MinDuration is TimeSpan min && e.End - e.Start < min)
            {
                continue;
            }

            if (query.MaxDuration is TimeSpan max && e.End - e.Start > max)
            {
                continue;
            }

            if (query.Status != EventStatus.None && (StatusOf(e, now) & query.Status) == 0)
            {
                continue;
            }

            if (words is not null && !Words.Matches(_folded[e.Id]!, words))
            {
                continue;
            }

            if (query.Where is { } where && !where(e))
            {
                continue;
            }

            list.Add(e);
        }

        Sort(list, query.Sort, query.Descending);
        var limit = query.Limit > 0 ? query.Limit : _options.MaxResults;
        var skip = Math.Max(0, query.Offset);
        var page = new List<EventMatch>(Math.Min(limit, Math.Max(0, list.Count - skip)));
        for (var i = skip; i < list.Count && page.Count < limit; i++)
        {
            page.Add(Match(list[i], now));
        }

        var result = new EventResult
        {
            Events = page,
            Total = list.Count,
            EventIds = page.Select(m => m.EventId).ToArray(),
            ResourceIds = page.Select(m => m.ResourceId).Distinct().ToArray(),
        };
        result.Summary = list.Count == 0 ? W(AssistantText.FoundNone)
            : list.Count == 1 ? F(AssistantText.FoundOne, Describe(list[0]))
            : P(AssistantText.FoundMany, list.Count, TimeText.Thousands(list.Count)) + ": " + Words.List(list.Take(4).Select(e => e.Name), 3);
        return result;
    }

    internal EventMatch Match(ScheduledEvent e, DateTime now) => new(e, ResourceName(e.ResourceId), StatusOf(e, now));

    // "Name (Resource, Tue 8 Dec 10:00)".
    internal string Describe(ScheduledEvent e) => "“" + e.Name + "” (" + ResourceName(e.ResourceId) + ", " + When(e.Start) + ")";

    private static bool OnAny(ScheduledEvent e, IReadOnlyList<int> resources)
    {
        foreach (var r in resources)
        {
            if (e.ResourceId == r || (e.AssignmentCount > 1 && e.IsAssignedTo(r)))
            {
                return true;
            }
        }

        return false;
    }

    private static void Sort(List<ScheduledEvent> list, EventSort sort, bool descending)
    {
        Dictionary<int, string>? keys = null;
        if (sort == EventSort.Name)
        {
            keys = new Dictionary<int, string>(list.Count);
            foreach (var e in list)
            {
                keys[e.Id] = Words.Fold(e.Name);
            }
        }

        Comparison<ScheduledEvent> by = sort switch
        {
            EventSort.End => (a, b) => Tie(a.End.CompareTo(b.End), a, b),
            EventSort.Name => (a, b) => Tie(string.CompareOrdinal(keys![a.Id], keys[b.Id]), a, b),
            EventSort.Duration => (a, b) => Tie((b.End - b.Start).CompareTo(a.End - a.Start), a, b),
            EventSort.Slack => (a, b) => Tie(a.Slack.CompareTo(b.Slack), a, b),
            _ => (a, b) => Tie(a.Start.CompareTo(b.Start), a, b),
        };
        list.Sort(descending ? (a, b) => by(b, a) : by);
    }

    private static int Tie(int c, ScheduledEvent a, ScheduledEvent b) => c != 0 ? c : a.Id.CompareTo(b.Id);
}
