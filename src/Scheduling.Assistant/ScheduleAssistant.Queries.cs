using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

public sealed partial class ScheduleAssistant
{
    // ---- free time ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Stretches of at least <see cref="FreeTimeQuery.Duration"/> when every resource asked is free together: inside working
    /// time of each one's calendar (unless <see cref="FreeTimeQuery.WorkingTimeOnly"/> is false) and the hours asked, with no
    /// event (nor its buffers) on any of them. Soonest first.
    /// </summary>
    public FreeTimeResult FindFreeTime(FreeTimeQuery query)
    {
        var from = query.From ?? Max(Now, Schedule.ProjectStart);
        var to = query.To ?? from.AddDays(28);
        if (to - from > TimeSpan.FromDays(400))
        {
            to = from.AddDays(400);
        }

        var ids = query.ResourceIds.Where(LiveResource).Distinct().ToArray();
        var slots = new List<FreeSlot>();
        if (ids.Length > 0 && to > from)
        {
            List<(DateTime S, DateTime E)>? free = null;
            foreach (var r in ids)
            {
                var mine = FreeOf(r, from, to, query.WorkingTimeOnly, query.Hours);
                free = free is null ? mine : Intersect(free, mine);
            }

            var limit = query.Limit > 0 ? query.Limit : 10;
            foreach (var (s, e) in free!)
            {
                if (e - s >= query.Duration && query.Duration >= TimeSpan.Zero)
                {
                    slots.Add(new FreeSlot(s, e, ids));
                    if (slots.Count >= limit)
                    {
                        break;
                    }
                }
            }
        }

        var result = new FreeTimeResult { Slots = slots, ResourceIds = ids };
        result.Summary = slots.Count == 0 ? F(AssistantText.FreeNone, Len(query.Duration))
            : slots.Count == 1 ? F(AssistantText.FreeOne, Span(slots[0].Start, slots[0].End))
            : P(AssistantText.FreeMany, slots.Count, TimeText.Int(slots.Count), Len(query.Duration), Span(slots[0].Start, slots[0].End));
        return result;
    }

    /// <summary>A stretch of time in the locale's words ("Tue 8 Dec 10:00 to 12:00"; the end's day when it is another day).</summary>
    public string Span(DateTime s, DateTime e)
    {
        var ds = Schedule.ToDisplay(s);
        var de = Schedule.ToDisplay(e);
        var end = ds.Date == de.Date ? Locale.Clock(de) : Locale.DateAndTime(de);
        return TimelineLocale.Fill(CalendarWords.Of(Locale, CalendarText.TitleRange), Locale.DateAndTime(ds), end);
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    /// <summary>A resource's free stretches in [from, to), sorted and apart.</summary>
    internal List<(DateTime S, DateTime E)> FreeOf(int resourceId, DateTime from, DateTime to, bool workingOnly, HourRange? hours)
    {
        // Where it may be: working time (or all of it), cut to the hours asked.
        var open = new List<(DateTime S, DateTime E)>();
        var cal = Schedule.Resources[resourceId].Calendar ?? Schedule.Calendar;
        var zone = Schedule.TimeKind == TimeKind.Utc ? cal.TimeZone ?? Schedule.DisplayTimeZone : null;
        var hourZone = Schedule.TimeKind == TimeKind.Utc ? Schedule.DisplayTimeZone : null;
        if (workingOnly)
        {
            var first = (zone is null ? from : zone.ToLocal(from)).Date.AddDays(-1);
            var last = (zone is null ? to : zone.ToLocal(to)).Date.AddDays(1);
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                foreach (var h in cal.HoursOf(day))
                {
                    var s = day + h.Start;
                    var e = day + h.End;
                    if (zone is not null)
                    {
                        s = zone.ToUtc(s);
                        e = zone.ToUtc(e);
                    }

                    s = Max(s, from);
                    e = Min(e, to);
                    if (e > s)
                    {
                        Add(open, s, e);
                    }
                }
            }
        }
        else
        {
            open.Add((from, to));
        }

        if (hours is HourRange hr)
        {
            var window = new List<(DateTime S, DateTime E)>();
            var first = (hourZone is null ? from : hourZone.ToLocal(from)).Date.AddDays(-1);
            var last = (hourZone is null ? to : hourZone.ToLocal(to)).Date.AddDays(1);
            for (var day = first; day <= last; day = day.AddDays(1))
            {
                var s = day.AddHours(hr.From);
                var e = day.AddHours(hr.To);
                if (hourZone is not null)
                {
                    s = hourZone.ToUtc(s);
                    e = hourZone.ToUtc(e);
                }

                Add(window, Max(s, from), Min(e, to));
            }

            open = Intersect(open, window);
        }

        // Less what is booked: every event on it (any assignment), its parts and buffers.
        var busy = new List<(DateTime S, DateTime E)>();
        var found = new List<ScheduledEvent>();
        Schedule.EventsInWindow(resourceId, from - TimeSpan.FromDays(1), to, found);
        foreach (var ev in found)
        {
            if (ev.IsMilestone)
            {
                continue;
            }

            foreach (var piece in Pieces(ev))
            {
                busy.Add(piece);
            }
        }

        busy.Sort((a, b) => a.S.CompareTo(b.S));
        return Subtract(open, busy);
    }

    /// <summary>An event's busy pieces: its buffer before, its parts, its buffer after.</summary>
    internal static IEnumerable<(DateTime S, DateTime E)> Pieces(ScheduledEvent e)
    {
        if (e.BufferStart < e.Start)
        {
            yield return (e.BufferStart, e.Start);
        }

        for (var i = 0; i < e.SegmentCount; i++)
        {
            if (e.SegmentEnd(i) > e.SegmentStart(i))
            {
                yield return (e.SegmentStart(i), e.SegmentEnd(i));
            }
        }

        if (e.BufferEnd > e.End)
        {
            yield return (e.End, e.BufferEnd);
        }
    }

    // Appends [s, e) to a sorted list, joining it to the last stretch when they touch.
    private static void Add(List<(DateTime S, DateTime E)> list, DateTime s, DateTime e)
    {
        if (e <= s)
        {
            return;
        }

        if (list.Count > 0 && list[list.Count - 1].E >= s)
        {
            var last = list[list.Count - 1];
            list[list.Count - 1] = (last.S, Max(last.E, e));
            return;
        }

        list.Add((s, e));
    }

    internal static List<(DateTime S, DateTime E)> Intersect(List<(DateTime S, DateTime E)> a, List<(DateTime S, DateTime E)> b)
    {
        var r = new List<(DateTime S, DateTime E)>();
        int i = 0, j = 0;
        while (i < a.Count && j < b.Count)
        {
            var s = Max(a[i].S, b[j].S);
            var e = Min(a[i].E, b[j].E);
            if (e > s)
            {
                r.Add((s, e));
            }

            if (a[i].E < b[j].E)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return r;
    }

    // open (sorted, apart) less busy (sorted by start, may overlap).
    private static List<(DateTime S, DateTime E)> Subtract(List<(DateTime S, DateTime E)> open, List<(DateTime S, DateTime E)> busy)
    {
        var r = new List<(DateTime S, DateTime E)>();
        var j = 0;
        foreach (var (os, oe) in open)
        {
            var s = os;
            while (j < busy.Count && busy[j].E <= s)
            {
                j++;
            }

            var k = j;
            while (k < busy.Count && busy[k].S < oe)
            {
                if (busy[k].S > s)
                {
                    r.Add((s, busy[k].S));
                }

                if (busy[k].E > s)
                {
                    s = busy[k].E;
                }

                k++;
            }

            if (oe > s)
            {
                r.Add((s, oe));
            }
        }

        return r;
    }

    // ---- load ----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Each resource's booked working time against its capacity in [from, to), the days it is booked beyond capacity, the team's
    /// totals, and the busiest and quietest. <paramref name="resources"/> null or empty: every resource.
    /// </summary>
    public LoadResult LoadSummary(DateTime from, DateTime to, IReadOnlyList<int>? resources = null)
    {
        var ids = resources is { Count: > 0 } ? resources.Where(LiveResource).Distinct().ToArray()
            : Enumerable.Range(0, Schedule.Resources.Count).Where(LiveResource).ToArray();
        var lines = new List<ResourceLoadLine>(ids.Length);
        var day0 = from.Date;
        var days = Math.Max(1, (int)Math.Ceiling((to - day0).TotalDays));
        var booked = new TimeSpan[days];
        var available = new TimeSpan[days];
        TimeSpan totalBooked = default, totalCap = default;
        foreach (var r in ids)
        {
            var load = to > from ? Schedule.LoadOf(r, from, to) : default;
            var over = new List<DateTime>();
            if (to > from)
            {
                Array.Clear(booked, 0, days);
                Array.Clear(available, 0, days);
                Schedule.LoadSeries(r, day0, TimeSpan.FromDays(1), days, booked, available);
                for (var d = 0; d < days; d++)
                {
                    if (booked[d] > available[d] + TimeSpan.FromMinutes(1) && day0.AddDays(d + 1) > from)
                    {
                        over.Add(day0.AddDays(d));
                    }
                }
            }

            lines.Add(new ResourceLoadLine(r, ResourceName(r), load.Booked, load.Available, over));
            totalBooked += load.Booked;
            totalCap += load.Available;
        }

        ResourceLoadLine? busiest = null, quietest = null;
        foreach (var l in lines)
        {
            if (l.Capacity.Ticks <= 0)
            {
                continue;
            }

            if (busiest is null || Ratio(l) > Ratio(busiest))
            {
                busiest = l;
            }

            if (quietest is null || Ratio(l) < Ratio(quietest))
            {
                quietest = l;
            }
        }

        var result = new LoadResult
        {
            From = from, To = to, Resources = lines, TotalBooked = totalBooked, TotalCapacity = totalCap, Busiest = busiest, Quietest = quietest,
            ResourceIds = ids,
        };
        var overloaded = lines.Where(l => l.OverloadedDays.Count > 0).OrderByDescending(l => l.OverloadedDays.Count).ToList();
        var line = F(AssistantText.LoadLine, Words.Hours(totalBooked), Words.Hours(totalCap), TimeText.Int(result.TotalPercent));
        result.Summary = line + "; " + (overloaded.Count == 0 ? W(AssistantText.NobodyOverloaded)
            : F(AssistantText.Overloaded, Words.List(overloaded.Select(l => l.Name), 3), TimeText.Int(overloaded[0].OverloadedDays.Count)));
        return result;
    }

    private static double Ratio(ResourceLoadLine l) => l.Capacity.Ticks > 0 ? (double)l.Booked.Ticks / l.Capacity.Ticks : 0;

    // ---- conflicts -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Every problem in [from, to) (null: anywhere): overlaps on a resource, broken links, missed deadlines, date rules that
    /// cannot be kept, and work outside the valid range or an event's own area. Each names its events and says why.
    /// </summary>
    public ConflictResult Conflicts(DateTime? from = null, DateTime? to = null)
    {
        var all = AllConflicts();
        var list = from is null && to is null ? all : all.Where(c =>
            (from is not DateTime f || c.End > f || (c.End == c.Start && c.Start >= f)) && (to is not DateTime t || c.Start < t)).ToList();
        var result = new ConflictResult
        {
            Conflicts = list,
            EventIds = list.SelectMany(c => c.EventIds).Distinct().ToArray(),
            ResourceIds = list.Where(c => c.ResourceId is not null).Select(c => c.ResourceId!.Value).Distinct().ToArray(),
        };
        result.Summary = list.Count == 0 ? W(AssistantText.NoConflicts)
            : P(AssistantText.ConflictsCount, list.Count, TimeText.Thousands(list.Count)) + ": " + list[0].Reason;
        return result;
    }

    private List<ScheduleConflict>? _conflicts;
    private long _conflictRevision = -1;
    private TimelineLocale? _conflictLocale;

    // Every conflict, worked out once per revision (and language).
    private List<ScheduleConflict> AllConflicts()
    {
        if (!ConflictsCurrent())
        {
            foreach (var _ in ConflictSteps())
            {
            }
        }

        return _conflicts!;
    }

    private bool ConflictsCurrent() => _conflicts is not null && _conflictRevision == Schedule.Revision && ReferenceEquals(_conflictLocale, Locale);

    // 0.9.1: AllConflicts a piece at a time (a proposal worked out a slice a frame), pausing every few hundred events.
    internal IEnumerable<double> ConflictSteps()
    {
        if (ConflictsCurrent())
        {
            yield break;
        }

        var list = new List<ScheduleConflict>();
        var rows = Schedule.Resources.Count;
        var seen = 0;
        var listed = 0;

        // Overlaps, per resource: a sweep over the busy pieces of the events on it.
        var found = new List<ScheduledEvent>();
        for (var r = 0; r < Schedule.Resources.Count; r++)
        {
            if (!LiveResource(r) || Schedule.Resources[r].ConflictCount == 0)
            {
                continue;
            }

            found.Clear();
            var on = Schedule.EventsOn(r);
            // Each conflict found costs its sentence (names, times): counted as eight events.
            seen += on.Count + 8 * (list.Count - listed);
            listed = list.Count;
            if (seen >= 512)
            {
                seen = 0;
                yield return 0.4 * r / rows;
            }

            foreach (var e in on)
            {
                if (!e.IsMilestone && e.ConflictOn(r))
                {
                    found.Add(e);
                }
            }

            found.Sort((a, b) => a.BufferStart != b.BufferStart ? a.BufferStart.CompareTo(b.BufferStart) : a.Id.CompareTo(b.Id));
            for (var i = 0; i < found.Count; i++)
            {
                var a = found[i];
                for (var j = i + 1; j < found.Count && found[j].BufferStart < a.BufferEnd; j++)
                {
                    var b = found[j];
                    if (OverlapOf(a, b, r) is (DateTime s, DateTime e))
                    {
                        var (x, y) = a.Id < b.Id ? (a, b) : (b, a);
                        list.Add(new ScheduleConflict(ScheduleConflictKind.Overlap, new[] { x.Id, y.Id }, r, s, e,
                            F(AssistantText.OverlapReason, x.Name, y.Name, ResourceName(r)) + " · " + Span(s, e)));
                    }
                }
            }
        }

        var events = Schedule.Events;
        var count = events.Count;
        for (var n = 0; n < count; n++)
        {
            var e = events[n];
            seen += 1 + 8 * (list.Count - listed);
            listed = list.Count;
            if (seen >= 512)
            {
                seen = 0;
                yield return 0.4 + 0.5 * n / count;
            }

            if (e.IsRemoved)
            {
                continue;
            }

            var preds = Schedule.PredecessorsOf(e.Id);
            for (var i = 0; i < preds.Count; i++)
            {
                var d = preds[i];
                var slip = Schedule.LinkSlip(d.From, d.To);
                if (slip > TimeSpan.Zero)
                {
                    list.Add(new ScheduleConflict(ScheduleConflictKind.BrokenLink, new[] { d.From, d.To }, null, e.Start, e.End,
                        F(AssistantText.LinkReason, e.Name, Schedule.Events[d.From].Name, Len(slip))));
                }
            }

            if (e.MissesDeadline)
            {
                list.Add(new ScheduleConflict(ScheduleConflictKind.MissedDeadline, new[] { e.Id }, null, e.Deadline!.Value, e.End,
                    F(AssistantText.DeadlineReason, e.Name, When(e.End), When(e.Deadline!.Value))));
            }

            if (e.ConstraintViolated)
            {
                list.Add(new ScheduleConflict(ScheduleConflictKind.Constraint, new[] { e.Id }, null, e.Start, e.End,
                    F(AssistantText.ConstraintReason, e.Name, RuleText(e))));
            }

            if (OutsideValid(e.Start, e.End))
            {
                list.Add(new ScheduleConflict(ScheduleConflictKind.OutsideRange, new[] { e.Id }, null, e.Start, e.End, F(AssistantText.OutsideReason, e.Name)));
            }
            else if (e.ConstrainTo is { } area && !area.Allows(e.Start, e.End, e.ResourceId))
            {
                list.Add(new ScheduleConflict(ScheduleConflictKind.OutsideRange, new[] { e.Id }, null, e.Start, e.End, F(AssistantText.AreaReason, e.Name)));
            }
        }

        yield return 0.9;
        list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : string.CompareOrdinal(a.Key, b.Key));
        yield return 0.95;
        _conflicts = list;
        _conflictRevision = Schedule.Revision;
        _conflictLocale = Locale;
    }

    internal bool OutsideValid(DateTime s, DateTime e) =>
        _valid is { } v && ((v.Start is DateTime vs && s < vs) || (v.End is DateTime ve && e > ve));

    /// <summary>Where two events overlap on a resource (their busy pieces, their units above one), or null.</summary>
    internal static (DateTime, DateTime)? OverlapOf(ScheduledEvent a, ScheduledEvent b, int resourceId)
    {
        if (a.IsMilestone || b.IsMilestone || a.UnitsOn(resourceId) + b.UnitsOn(resourceId) <= 1 + 1e-9)
        {
            return null;
        }

        DateTime? s = null, e = null;
        foreach (var p in Pieces(a))
        {
            foreach (var q in Pieces(b))
            {
                var ps = Max(p.S, q.S);
                var pe = Min(p.E, q.E);
                if (pe > ps)
                {
                    s = s is DateTime x ? Min(x, ps) : ps;
                    e = e is DateTime y ? Max(y, pe) : pe;
                }
            }
        }

        return s is DateTime ss && e is DateTime ee ? (ss, ee) : null;
    }

    internal string RuleText(ScheduledEvent e)
    {
        var name = Locale[e.Constraint switch
        {
            ConstraintType.StartNoEarlierThan => TimelineText.StartNoEarlierThan,
            ConstraintType.StartNoLaterThan => TimelineText.StartNoLaterThan,
            ConstraintType.FinishNoEarlierThan => TimelineText.FinishNoEarlierThan,
            ConstraintType.FinishNoLaterThan => TimelineText.FinishNoLaterThan,
            ConstraintType.MustStartOn => TimelineText.MustStartOn,
            ConstraintType.MustFinishOn => TimelineText.MustFinishOn,
            ConstraintType.AsLateAsPossible => TimelineText.AsLateAsPossible,
            _ => TimelineText.AsSoonAsPossible,
        }];
        return e.ConstraintDate is DateTime d ? name + " " + When(d) : name;
    }

    // ---- the critical path -----------------------------------------------------------------------------------------------------

    /// <summary>The critical events in order, with the slack of each and of the next ten, and the project end.</summary>
    public CriticalPathResult CriticalPath()
    {
        EnsureCritical();
        var chain = new List<CriticalStep>();
        var near = new List<ScheduledEvent>();
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            if (e.Critical)
            {
                chain.Add(new CriticalStep(e));
            }
            else
            {
                near.Add(e);
            }
        }

        chain.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.EventId.CompareTo(b.EventId));
        near.Sort((a, b) => a.Slack != b.Slack ? a.Slack.CompareTo(b.Slack) : a.Id.CompareTo(b.Id));
        var result = new CriticalPathResult
        {
            Chain = chain,
            NearlyCritical = near.Take(10).Select(e => new CriticalStep(e)).ToArray(),
            ProjectEnd = Schedule.ProjectEnd,
            EventIds = chain.Select(c => c.EventId).ToArray(),
        };
        result.ResourceIds = chain.Select(c => Schedule.Events[c.EventId].ResourceId).Distinct().ToArray();
        result.Summary = chain.Count == 0 ? W(AssistantText.NoCritical)
            : P(AssistantText.CriticalLine, chain.Count, TimeText.Thousands(chain.Count), When(Schedule.ProjectEnd));
        return result;
    }

    // ---- what changed ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What was created, moved, resized, reassigned, renamed or removed after <paramref name="sinceRevision"/> (a
    /// <see cref="Schedule.Revision"/>), one entry an event from how it was before the first change to how it is now. Only
    /// changes made while this assistant existed are known.
    /// </summary>
    public ChangesResult WhatChanged(long sinceRevision) => Changes(_journal.Since(sinceRevision, null));

    /// <summary>What changed at or after <paramref name="since"/> (the assistant's clock, <see cref="Now"/>).</summary>
    public ChangesResult WhatChanged(DateTime since) => Changes(_journal.Since(long.MinValue, since));

    /// <summary>The schedule's revision now (to pass to <see cref="WhatChanged(long)"/> later).</summary>
    public long Revision => Schedule.Revision;

    private ChangesResult Changes(List<EventChange> changes)
    {
        foreach (var c in changes)
        {
            c.Text = ChangeText(c);
        }

        var result = new ChangesResult
        {
            Changes = changes,
            Revision = Schedule.Revision,
            EventIds = changes.Select(c => c.EventId).ToArray(),
            ResourceIds = changes.Select(c => (c.After ?? c.Before)!.Value.ResourceId).Distinct().ToArray(),
        };
        result.Summary = changes.Count == 0 ? W(AssistantText.NothingChanged)
            : P(AssistantText.ChangedCount, changes.Count, TimeText.Thousands(changes.Count)) + ": " + changes[0].Text;
        return result;
    }

    /// <summary>"“Design”: moved from Tue 8 Dec 10:00, moved from Ana to Ben" in the assistant's locale.</summary>
    public string ChangeText(EventChange c)
    {
        var parts = new List<string>();
        var k = c.Kinds;
        if ((k & ChangeKinds.Created) != 0)
        {
            parts.Add(W(AssistantText.WasAdded));
        }

        if ((k & ChangeKinds.Removed) != 0)
        {
            parts.Add(W(AssistantText.WasRemoved));
        }

        if (c.Before is { } b && c.After is { } a)
        {
            if ((k & ChangeKinds.Moved) != 0)
            {
                parts.Add(F(AssistantText.WasMoved, When(b.Start)));
            }

            if ((k & ChangeKinds.Resized) != 0)
            {
                parts.Add(F(AssistantText.WasResized, When(a.End), When(b.End)));
            }

            if ((k & ChangeKinds.Reassigned) != 0)
            {
                parts.Add(F(AssistantText.WasReassigned, ResourceName(b.ResourceId), ResourceName(a.ResourceId)));
            }

            if ((k & ChangeKinds.Renamed) != 0)
            {
                parts.Add(F(AssistantText.WasRenamed, b.Name));
            }
        }

        return "“" + c.Name + "”: " + string.Join(", ", parts);
    }
}
