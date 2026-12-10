using System.Diagnostics;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

public sealed partial class ScheduleAssistant
{
    private int _proposalCount;
    private readonly List<Proposal> _proposals = new();

    /// <summary>A proposal made by this assistant, by its <see cref="Proposal.Id"/> (the last 50 are kept), or null.</summary>
    public Proposal? FindProposal(string id) => _proposals.FirstOrDefault(p => p.Id == id);

    /// <summary>Moves an event to start at <paramref name="newStart"/> (its "not before"), on <paramref name="resourceId"/> if given.</summary>
    public Proposal ProposeMove(int eventId, DateTime newStart, int? resourceId = null)
    {
        if (!Live(eventId))
        {
            return Nothing(ProposalKind.Move, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
        }

        var e = Schedule.Events[eventId];
        var res = resourceId ?? e.ResourceId;
        if (!LiveResource(res))
        {
            return Nothing(ProposalKind.Move, F(AssistantText.NoSuchResource, TimeText.Int(res)));
        }

        var label = F(AssistantText.ProposeMove, e.Name, When(newStart));
        return Work(ProposalKind.Move, label, new[] { eventId }, Check(EditKind.Move, e, newStart, res, e.Work), h => h.Move(eventId, newStart, res));
    }

    /// <summary>Gives an event to another resource, at the same time.</summary>
    public Proposal ProposeReassign(int eventId, int resourceId)
    {
        if (!Live(eventId))
        {
            return Nothing(ProposalKind.Reassign, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
        }

        if (!LiveResource(resourceId))
        {
            return Nothing(ProposalKind.Reassign, F(AssistantText.NoSuchResource, TimeText.Int(resourceId)));
        }

        var e = Schedule.Events[eventId];
        var label = F(AssistantText.ProposeReassign, e.Name, ResourceName(resourceId));
        var from = e.ResourceId;
        return Work(ProposalKind.Reassign, label, new[] { eventId }, Check(EditKind.Move, e, e.Start, resourceId, e.Work), h => h.Reassign(eventId, from, resourceId));
    }

    /// <summary>Changes how much work an event takes (its length in working time).</summary>
    public Proposal ProposeResize(int eventId, TimeSpan work)
    {
        if (!Live(eventId))
        {
            return Nothing(ProposalKind.Resize, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
        }

        var e = Schedule.Events[eventId];
        work = work < TimeSpan.Zero ? TimeSpan.Zero : work;
        var label = F(AssistantText.ProposeResize, e.Name, Len(work));
        return Work(ProposalKind.Resize, label, new[] { eventId }, Check(EditKind.Resize, e, e.Start, e.ResourceId, work), h => h.SetWork(eventId, work));
    }

    /// <summary>Adds an event of <paramref name="work"/> on a resource, not before <paramref name="start"/>.</summary>
    public Proposal ProposeCreate(string name, int resourceId, DateTime start, TimeSpan work)
    {
        if (!LiveResource(resourceId))
        {
            return Nothing(ProposalKind.Create, F(AssistantText.NoSuchResource, TimeText.Int(resourceId)));
        }

        name = string.IsNullOrWhiteSpace(name) ? Locale[TimelineText.NewEvent] : name.Trim();
        work = work < TimeSpan.Zero ? TimeSpan.Zero : work;
        var label = F(AssistantText.ProposeCreate, name, ResourceName(resourceId), When(start));
        var id = Schedule.Events.Count;
        string? refused = ReadOnlyNow() ? W(AssistantText.RefusedReadOnly)
            : _canEdit is { } can && !can(new EditRequest(EditKind.Create, null, resourceId, start, work, name)) ? W(AssistantText.RefusedHost) : null;
        return Work(ProposalKind.Create, label, new[] { id }, refused, h => h.AddEvent(name, resourceId, work, start));
    }

    /// <summary>Removes an event (and its links; what waited for it is rescheduled).</summary>
    public Proposal ProposeRemove(int eventId)
    {
        if (!Live(eventId))
        {
            return Nothing(ProposalKind.Remove, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
        }

        var e = Schedule.Events[eventId];
        var label = F(AssistantText.ProposeRemove, e.Name);
        return Work(ProposalKind.Remove, label, new[] { eventId }, Check(EditKind.Delete, e, e.Start, e.ResourceId, e.Work), h => h.RemoveEvent(eventId));
    }

    /// <summary>Levels the events that start in [from, to) on <paramref name="resources"/> (null: all): no overlaps, dependencies and calendars kept.</summary>
    public Proposal ProposeLevel(DateTime? from = null, DateTime? to = null, IReadOnlyList<int>? resources = null)
    {
        var options = new LevelOptions { From = from, To = to, Resources = resources is { Count: > 0 } ? resources.ToArray() : null };
        var p = Work(ProposalKind.Level, W(AssistantText.NothingToLevel), Array.Empty<int>(), ReadOnlyNow() ? W(AssistantText.RefusedReadOnly) : null,
            h => h.Level(options), level: true);
        return p;
    }

    /// <summary>
    /// The smallest change that clears <paramref name="conflict"/>: for an overlap, one of the two moved after the other or into
    /// free time; for a broken link or a date rule, the rule taken off; for a missed deadline, its "not before" taken off or
    /// another resource; for work outside the dates allowed, a move inside. Refused when nothing tried clears it.
    /// </summary>
    public Proposal ProposeResolve(ScheduleConflict conflict)
    {
        var tries = new List<Proposal>();
        var ids = conflict.EventIds.Where(Live).ToArray();
        switch (conflict.Kind)
        {
            case ScheduleConflictKind.Overlap when ids.Length == 2:
                {
                    var a = Schedule.Events[ids[0]];
                    var b = Schedule.Events[ids[1]];
                    var (first, later) = a.Start <= b.Start ? (a, b) : (b, a);
                    tries.Add(ProposeMove(later.Id, Max(later.Start, first.BufferEnd + (later.Start - later.BufferStart))));
                    tries.Add(ProposeMove(first.Id, later.BufferEnd + (first.Start - first.BufferStart)));
                    tries.Add(ProposeFit(later.Id, new FreeTimeQuery { ResourceIds = new[] { later.ResourceId }, From = first.End, To = first.End.AddDays(28) }));
                    break;
                }

            case ScheduleConflictKind.BrokenLink when ids.Length == 2:
                tries.Add(Release(ids[1]));
                break;
            case ScheduleConflictKind.Constraint when ids.Length == 1:
                tries.Add(Release(ids[0]));
                break;
            case ScheduleConflictKind.MissedDeadline when ids.Length == 1:
                {
                    var e = Schedule.Events[ids[0]];
                    if (e.Constraint != ConstraintType.AsSoonAsPossible || e.IsPinned)
                    {
                        tries.Add(Release(e.Id));
                    }

                    for (var r = 0; r < Schedule.Resources.Count && tries.Count < 9; r++)
                    {
                        if (r != e.ResourceId && LiveResource(r) && !e.IsAssignedTo(r))
                        {
                            tries.Add(ProposeReassign(e.Id, r));
                        }
                    }

                    break;
                }

            case ScheduleConflictKind.OutsideRange when ids.Length == 1:
                {
                    var e = Schedule.Events[ids[0]];
                    var cal = Schedule.CalendarOf(e);
                    DateTime? lo = _valid?.Start, hi = _valid?.End;
                    if (e.ConstrainTo is { } area)
                    {
                        lo = area.From is DateTime af && (lo is null || af > lo) ? af : lo;
                        hi = area.To is DateTime at && (hi is null || at < hi) ? at : hi;
                    }

                    if (lo is DateTime l && e.Start < l)
                    {
                        tries.Add(ProposeMove(e.Id, cal.NextWorkingInstant(l)));
                    }
                    else if (hi is DateTime h && e.End > h)
                    {
                        tries.Add(ProposeMove(e.Id, cal.SubtractWork(h, e.Work)));
                    }

                    break;
                }
        }

        var key = conflict.Key;
        Proposal? best = null;
        double bestCost = double.MaxValue;
        foreach (var t in tries)
        {
            if (t.Refused || !t.Removes.Any(c => c.Key == key))
            {
                continue;
            }

            var cost = t.Changes.Sum(c => c.Before is { } b && c.After is { } a ? Math.Abs((a.Start - b.Start).TotalHours) + (a.ResourceId != b.ResourceId ? 8 : 0) : 8)
                + 24.0 * t.Creates.Count;
            if (cost < bestCost)
            {
                best = t;
                bestCost = cost;
            }
        }

        foreach (var t in tries)
        {
            if (t != best)
            {
                _proposals.Remove(t);
            }
        }

        if (best is null)
        {
            return Nothing(ProposalKind.Resolve, W(AssistantText.NothingToResolve));
        }

        return best;
    }

    /// <summary>The smallest change that clears the conflict with this <see cref="ScheduleConflict.Key"/>, or a refusal.</summary>
    public Proposal ProposeResolve(string conflictKey)
    {
        var c = AllConflicts().FirstOrDefault(x => x.Key == conflictKey);
        return c is null ? Nothing(ProposalKind.Resolve, W(AssistantText.NothingToResolve)) : ProposeResolve(c);
    }

    /// <summary>Moves an event into the best (soonest) free slot <paramref name="query"/> finds for it (long enough for its work; its own place counts as free).</summary>
    public Proposal ProposeFit(int eventId, FreeTimeQuery query)
    {
        if (!Live(eventId))
        {
            return Nothing(ProposalKind.Fit, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
        }

        var e = Schedule.Events[eventId];
        var resources = query.ResourceIds.Count > 0 ? query.ResourceIds : new[] { e.ResourceId };
        var copy = Schedule.Copy();
        copy.RemoveEvent(eventId);
        var probe = new ScheduleAssistant(copy, new AssistantOptions { Now = () => Now, Locale = Locale });
        var free = probe.FindFreeTime(new FreeTimeQuery
        {
            ResourceIds = resources, From = query.From ?? Max(Now, Schedule.ProjectStart), To = query.To, WorkingTimeOnly = query.WorkingTimeOnly,
            Hours = query.Hours, Duration = query.Duration > e.Duration ? query.Duration : e.Duration, Limit = 1,
        });
        if (free.Slots.Count == 0)
        {
            return Nothing(ProposalKind.Fit, free.Summary);
        }

        var slot = free.Slots[0];
        var res = resources.Contains(e.ResourceId) ? e.ResourceId : resources[0];
        var label = F(AssistantText.ProposeFit, e.Name, When(slot.Start));
        return Work(ProposalKind.Fit, label, new[] { eventId }, Check(EditKind.Move, e, slot.Start, res, e.Work), h => h.Move(eventId, slot.Start, res));
    }

    // Takes an event's pin and date rule off, so its links decide where it goes.
    private Proposal Release(int eventId)
    {
        var e = Schedule.Events[eventId];
        var label = F(AssistantText.ProposeMove, e.Name, W(AssistantText.Proposed));
        var pinned = e.IsPinned;
        var ruled = e.Constraint != ConstraintType.AsSoonAsPossible;
        return Work(ProposalKind.Move, label, new[] { eventId }, Check(EditKind.Move, e, e.Start, e.ResourceId, e.Work), h =>
        {
            if (pinned)
            {
                h.Unpin(eventId);
            }

            if (ruled)
            {
                h.SetConstraint(eventId, ConstraintType.AsSoonAsPossible);
            }
        }, relabel: true);
    }

    // ---- accept and reject -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Applies a proposal as ONE undo step (its label the undo's name), through the timeline when there is one (animated, its
    /// status line updated). False for a refused one. A proposal made on an older revision is applied as its inputs say (an
    /// event's new place, the levelling options), so it still does what it said, from where things are now.
    /// </summary>
    public bool Accept(Proposal proposal, bool touch = false)
    {
        if (proposal.Refused || proposal.Steps.Count == 0)
        {
            return false;
        }

        if (ReadOnlyNow())
        {
            return false;
        }

        var h = EnsureHistory();
        if (Model is { } m)
        {
            m.BeginEdit();
            var sw = Stopwatch.StartNew();
            Apply(h, proposal);
            var changed = proposal.Changes.Select(c => c.EventId).Where(Live).ToArray();
            m.AfterEdit(changed, F(AssistantText.Accepted, proposal.Label), sw, "edit", changed.Length > 0 ? changed[0] : -1);
        }
        else
        {
            Apply(h, proposal);
        }

        _proposals.Remove(proposal);
        _options.OnProposalAccepted?.Invoke(new ProposalArgs(proposal, touch));
        return true;
    }

    /// <summary>Drops a proposal (its preview, if it shows, is cleared). Nothing in the schedule changes.</summary>
    public void Reject(Proposal proposal, bool touch = false)
    {
        _proposals.Remove(proposal);
        if (ProposalPreview.Current is { } p && p.Proposal == proposal)
        {
            p.Close();
        }

        _options.OnProposalRejected?.Invoke(new ProposalArgs(proposal, touch));
    }

    private static void Apply(EditHistory h, Proposal p)
    {
        using (h.Batch(p.Label))
        {
            foreach (var step in p.Steps)
            {
                step(h);
            }
        }
    }

    // ---- working a proposal out --------------------------------------------------------------------------------------------

    private bool ReadOnlyNow() => Model?.ReadOnly.Peek() == true;

    private bool Default(bool? own, bool timeline) => own ?? timeline;

    // Why the rules refuse an edit of this event, or null: read-only, the flags, then the host's CanEdit.
    private string? Check(EditKind kind, ScheduledEvent e, DateTime start, int resourceId, TimeSpan work)
    {
        if (ReadOnlyNow())
        {
            return W(AssistantText.RefusedReadOnly);
        }

        var o = Model?.Options;
        if (!Default(e.Editable, o?.Editable ?? Schedule.EditableByDefault))
        {
            return F(AssistantText.RefusedLocked, e.Name);
        }

        if (kind == EditKind.Move && start != e.Start && !Default(e.StartEditable, o?.StartEditable ?? true))
        {
            return F(AssistantText.RefusedTime, e.Name);
        }

        if (kind == EditKind.Move && resourceId != e.ResourceId && !Default(e.ResourceEditable, o?.ResourceEditable ?? true))
        {
            return F(AssistantText.RefusedRow, e.Name, ResourceName(e.ResourceId));
        }

        if (kind == EditKind.Resize && !Default(e.DurationEditable, o?.DurationEditable ?? true))
        {
            return F(AssistantText.RefusedLength, e.Name);
        }

        if (_canEdit is { } can && !can(new EditRequest(kind, e.Id, resourceId, start, work, e.Name)))
        {
            return W(AssistantText.RefusedHost);
        }

        return null;
    }

    private Proposal Nothing(ProposalKind kind, string why)
    {
        var p = new Proposal(this, kind, Schedule.Revision) { Id = "p" + TimeText.Int(++_proposalCount), Refused = true, Reason = why, Label = why };
        p.Summary = F(AssistantText.Refused, why);
        return p;
    }

    private Proposal Work(ProposalKind kind, string label, int[] asked, string? refused, Action<EditHistory> step, bool level = false, bool relabel = false)
    {
        if (refused is not null)
        {
            var no = Nothing(kind, refused);
            no.Label = label;
            return no;
        }

        var p = new Proposal(this, kind, Schedule.Revision) { Id = "p" + TimeText.Int(++_proposalCount), Label = label };
        p.Steps.Add(step);
        var copy = Schedule.Copy();
        var h = new EditHistory(copy);
        try
        {
            step(h);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return Nothing(kind, ex.Message);
        }

        // Every event whose place, resource or name differs.
        var changes = new List<ProposalChange>();
        var knock = new List<ProposalChange>();
        var mine = new HashSet<int>(asked);
        var o = Model?.Options;
        for (var id = 0; id < copy.Events.Count; id++)
        {
            var before = id < Schedule.Events.Count && !Schedule.Events[id].IsRemoved ? EventState.Of(Schedule.Events[id]) : (EventState?)null;
            var after = copy.Events[id].IsRemoved ? (EventState?)null : EventState.Of(copy.Events[id]);
            if (before is null && after is null)
            {
                continue;
            }

            if (before is { } b && after is { } a && b.Start == a.Start && b.End == a.End && b.ResourceId == a.ResourceId && b.Name == a.Name)
            {
                continue;
            }

            var k = before is null ? ProposalKind.Create : after is null ? ProposalKind.Remove
                : before.Value.ResourceId != after.Value.ResourceId ? ProposalKind.Reassign
                : before.Value.Start == after.Value.Start ? ProposalKind.Resize : ProposalKind.Move;
            var isMine = level || mine.Contains(id);
            var change = new ProposalChange(id, (after ?? before)!.Value.Name, k, !isMine, before, after);
            (isMine ? changes : knock).Add(change);
        }

        knock.Sort((x, y) => (x.After ?? x.Before)!.Value.Start.CompareTo((y.After ?? y.Before)!.Value.Start));
        changes.AddRange(knock);
        p.Changes = changes;
        p.EndBefore = Schedule.ProjectEnd;
        p.EndAfter = copy.ProjectEnd;

        // The rules on the result: the valid range, an area, no overlap; and for levelling, what the host allows of each move.
        foreach (var c in changes)
        {
            if (c.KnockOn || c.After is not { } a)
            {
                continue;
            }

            var e = copy.Events[c.EventId];
            if (OutsideValid(a.Start, a.End) && !(c.Before is { } b0 && OutsideValid(b0.Start, b0.End)))
            {
                return Nothing(kind, W(AssistantText.RefusedRange), label);
            }

            if (e.ConstrainTo is { } area && !area.Allows(a.Start, a.End, a.ResourceId))
            {
                return Nothing(kind, F(AssistantText.RefusedArea, e.Name), label);
            }

            if (!Default(e.AllowOverlap, o?.AllowOverlap ?? true) && e.Conflict)
            {
                return Nothing(kind, F(AssistantText.RefusedOverlap, e.Name), label);
            }

            if (level && Schedule.Events[c.EventId] is var orig && Check(EditKind.Move, orig, a.Start, a.ResourceId, orig.Work) is { } why)
            {
                return Nothing(kind, why, label);
            }
        }

        if (level)
        {
            if (changes.Count == 0)
            {
                return Nothing(kind, W(AssistantText.NothingToLevel));
            }

            p.Label = F(AssistantText.ProposeLevel, TimeText.Thousands(changes.Count));
        }

        if (relabel && changes.FirstOrDefault(c => !c.KnockOn) is { After: { } moved } first)
        {
            p.Label = F(AssistantText.ProposeMove, first.Name, When(moved.Start));
        }

        // The conflicts before and after.
        var before0 = AllConflicts();
        var after0 = new ScheduleAssistant(copy, new AssistantOptions { Now = () => Now, Locale = Locale, ValidRange = _valid }).AllConflicts();
        var keysBefore = new HashSet<string>(before0.Select(c => c.Key));
        var keysAfter = new HashSet<string>(after0.Select(c => c.Key));
        p.Removes = before0.Where(c => !keysAfter.Contains(c.Key)).ToArray();
        p.Creates = after0.Where(c => !keysBefore.Contains(c.Key)).ToArray();

        p.EventIds = changes.Select(c => c.EventId).ToArray();
        p.ResourceIds = changes.SelectMany(c => new[] { c.Before?.ResourceId, c.After?.ResourceId }).Where(r => r is not null).Select(r => r!.Value).Distinct().ToArray();
        var parts = new List<string> { p.Label };
        if (knock.Count > 0)
        {
            parts.Add(F(AssistantText.AlsoMoves, TimeText.Thousands(knock.Count)));
        }

        if (p.Removes.Count > 0)
        {
            parts.Add(F(AssistantText.ClearsConflicts, TimeText.Thousands(p.Removes.Count)));
        }

        if (p.Creates.Count > 0)
        {
            parts.Add(F(AssistantText.MakesConflicts, TimeText.Thousands(p.Creates.Count)));
        }

        p.Summary = string.Join("; ", parts);
        Keep(p);
        return p;
    }

    private Proposal Nothing(ProposalKind kind, string why, string label)
    {
        var p = Nothing(kind, why);
        p.Label = label;
        return p;
    }

    private void Keep(Proposal p)
    {
        _proposals.Add(p);
        if (_proposals.Count > 50)
        {
            _proposals.RemoveAt(0);
        }
    }
}
