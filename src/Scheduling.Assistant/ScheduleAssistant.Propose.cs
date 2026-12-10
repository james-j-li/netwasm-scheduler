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
    public Proposal ProposeMove(int eventId, DateTime newStart, int? resourceId = null) => Work(MoveAsk(eventId, newStart, resourceId));

    /// <summary>Gives an event to another resource, at the same time.</summary>
    public Proposal ProposeReassign(int eventId, int resourceId) => Work(ReassignAsk(eventId, resourceId));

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
        return Work(new Ask(ProposalKind.Resize, label, new[] { eventId }, Check(EditKind.Resize, e, e.Start, e.ResourceId, work), h => h.SetWork(eventId, work)));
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
        return Work(new Ask(ProposalKind.Create, label, new[] { id }, refused, h => h.AddEvent(name, resourceId, work, start)));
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
        return Work(new Ask(ProposalKind.Remove, label, new[] { eventId }, Check(EditKind.Delete, e, e.Start, e.ResourceId, e.Work), h => h.RemoveEvent(eventId)));
    }

    /// <summary>
    /// Levels the events that start in [from, to) on <paramref name="resources"/> (null: all): no overlaps, dependencies and calendars
    /// kept. On hundreds of events in a schedule of thousands this is a few hundred milliseconds of work in WebAssembly: use
    /// <see cref="ProposeLevelAsync"/> in a page, which gives the same proposal without holding up a frame.
    /// </summary>
    public Proposal ProposeLevel(DateTime? from = null, DateTime? to = null, IReadOnlyList<int>? resources = null) => Work(LevelAsk(from, to, resources));

    /// <summary>
    /// 0.9.1: <see cref="ProposeLevel"/> worked out a slice of about 8 ms a frame (the copy, the levelling, the comparison and the
    /// conflicts before and after), so the page keeps drawing; <paramref name="progress"/> hears 0 to 1 after each slice. The
    /// same proposal as the one-piece form. If the schedule changes while it works, it starts again from the new state;
    /// <paramref name="cancel"/> stops it between two slices (the task is then cancelled, and nothing has changed).
    /// </summary>
    public Task<Proposal> ProposeLevelAsync(DateTime? from = null, DateTime? to = null, IReadOnlyList<int>? resources = null,
        IProgress<double>? progress = null, CancellationToken cancel = default) =>
        Sliced(box => WorkSteps(LevelAsk(from, to, resources), true, box), progress, cancel);

    /// <summary>
    /// The smallest change that clears <paramref name="conflict"/>: for an overlap, one of the two moved after the other or into
    /// free time; for a broken link or a date rule, the rule taken off; for a missed deadline, its "not before" taken off or
    /// another resource; for work outside the dates allowed, a move inside. Refused when nothing tried clears it.
    /// </summary>
    public Proposal ProposeResolve(ScheduleConflict conflict) => Drain(box => ResolveSteps(conflict, false, box));

    /// <summary>The smallest change that clears the conflict with this <see cref="ScheduleConflict.Key"/>, or a refusal.</summary>
    public Proposal ProposeResolve(string conflictKey)
    {
        var c = AllConflicts().FirstOrDefault(x => x.Key == conflictKey);
        return c is null ? Nothing(ProposalKind.Resolve, W(AssistantText.NothingToResolve)) : ProposeResolve(c);
    }

    /// <summary>0.9.1: <see cref="ProposeResolve(ScheduleConflict)"/> a slice a frame (each try is a copy of the schedule); see <see cref="ProposeLevelAsync"/>.</summary>
    public Task<Proposal> ProposeResolveAsync(ScheduleConflict conflict, IProgress<double>? progress = null, CancellationToken cancel = default) =>
        Sliced(box => ResolveSteps(conflict, true, box), progress, cancel);

    /// <summary>0.9.1: <see cref="ProposeResolve(string)"/> a slice a frame; see <see cref="ProposeLevelAsync"/>.</summary>
    public Task<Proposal> ProposeResolveAsync(string conflictKey, IProgress<double>? progress = null, CancellationToken cancel = default) =>
        Sliced(box => ResolveKeySteps(conflictKey, box), progress, cancel);

    /// <summary>Moves an event into the best (soonest) free slot <paramref name="query"/> finds for it (long enough for its work; its own place counts as free).</summary>
    public Proposal ProposeFit(int eventId, FreeTimeQuery query) => Drain(box => FitSteps(eventId, query, false, box, true));

    /// <summary>0.9.1: <see cref="ProposeFit"/> a slice a frame; see <see cref="ProposeLevelAsync"/>.</summary>
    public Task<Proposal> ProposeFitAsync(int eventId, FreeTimeQuery query, IProgress<double>? progress = null, CancellationToken cancel = default) =>
        Sliced(box => FitSteps(eventId, query, true, box, true), progress, cancel);

    // ---- what each proposal asks for ---------------------------------------------------------------------------------------

    // A proposal before it is worked out: its edit (as inputs), or the refusal already given.
    private sealed class Ask(ProposalKind kind, string label, int[] asked, string? refused, Action<EditHistory> step)
    {
        public ProposalKind Kind { get; } = kind;

        public string Label { get; } = label;

        public int[] Asked { get; } = asked;

        public string? Refused { get; } = refused;

        public Action<EditHistory> Step { get; } = step;

        public LevelOptions? Level { get; init; }

        public bool Relabel { get; init; }

        public Proposal? Done { get; init; }
    }

    private Ask Answered(Proposal done) => new(done.Kind, done.Label, Array.Empty<int>(), null, _ => { }) { Done = done };

    private Ask MoveAsk(int eventId, DateTime newStart, int? resourceId)
    {
        if (!Live(eventId))
        {
            return Answered(Nothing(ProposalKind.Move, F(AssistantText.NoSuchEvent, TimeText.Int(eventId))));
        }

        var e = Schedule.Events[eventId];
        var res = resourceId ?? e.ResourceId;
        if (!LiveResource(res))
        {
            return Answered(Nothing(ProposalKind.Move, F(AssistantText.NoSuchResource, TimeText.Int(res))));
        }

        var label = F(AssistantText.ProposeMove, e.Name, When(newStart));
        return new Ask(ProposalKind.Move, label, new[] { eventId }, Check(EditKind.Move, e, newStart, res, e.Work), h => h.Move(eventId, newStart, res));
    }

    private Ask ReassignAsk(int eventId, int resourceId)
    {
        if (!Live(eventId))
        {
            return Answered(Nothing(ProposalKind.Reassign, F(AssistantText.NoSuchEvent, TimeText.Int(eventId))));
        }

        if (!LiveResource(resourceId))
        {
            return Answered(Nothing(ProposalKind.Reassign, F(AssistantText.NoSuchResource, TimeText.Int(resourceId))));
        }

        var e = Schedule.Events[eventId];
        var label = F(AssistantText.ProposeReassign, e.Name, ResourceName(resourceId));
        var from = e.ResourceId;
        return new Ask(ProposalKind.Reassign, label, new[] { eventId }, Check(EditKind.Move, e, e.Start, resourceId, e.Work), h => h.Reassign(eventId, from, resourceId));
    }

    private Ask LevelAsk(DateTime? from, DateTime? to, IReadOnlyList<int>? resources)
    {
        var options = new LevelOptions { From = from, To = to, Resources = resources is { Count: > 0 } ? resources.ToArray() : null };
        return new Ask(ProposalKind.Level, W(AssistantText.NothingToLevel), Array.Empty<int>(), ReadOnlyNow() ? W(AssistantText.RefusedReadOnly) : null,
            h => h.Level(options)) { Level = options };
    }

    // Takes an event's pin and date rule off, so its links decide where it goes.
    private Ask ReleaseAsk(int eventId)
    {
        var e = Schedule.Events[eventId];
        var label = F(AssistantText.ProposeMove, e.Name, W(AssistantText.Proposed));
        var pinned = e.IsPinned;
        var ruled = e.Constraint != ConstraintType.AsSoonAsPossible;
        return new Ask(ProposalKind.Move, label, new[] { eventId }, Check(EditKind.Move, e, e.Start, e.ResourceId, e.Work), h =>
        {
            if (pinned)
            {
                h.Unpin(eventId);
            }

            if (ruled)
            {
                h.SetConstraint(eventId, ConstraintType.AsSoonAsPossible);
            }
        }) { Relabel = true };
    }

    // Free time is looked for on a copy without the event (its own place counts as free); then it is moved there.
    private IEnumerable<double> FitSteps(int eventId, FreeTimeQuery query, bool sliced, Stepped<Proposal> into, bool keep)
    {
        if (!Live(eventId))
        {
            into.Value = Nothing(ProposalKind.Fit, F(AssistantText.NoSuchEvent, TimeText.Int(eventId)));
            yield break;
        }

        var e = Schedule.Events[eventId];
        var resources = query.ResourceIds.Count > 0 ? query.ResourceIds : new[] { e.ResourceId };
        Schedule copy;
        if (sliced)
        {
            var made = new Stepped<Schedule>();
            foreach (var f in Schedule.CopySteps(made))
            {
                yield return 0.4 * f;
            }

            copy = made.Value!;
        }
        else
        {
            copy = Schedule.Copy();
        }

        copy.RemoveEvent(eventId);
        var probe = new ScheduleAssistant(copy, new AssistantOptions { Now = () => Now, Locale = Locale });
        var free = probe.FindFreeTime(new FreeTimeQuery
        {
            ResourceIds = resources, From = query.From ?? Max(Now, Schedule.ProjectStart), To = query.To, WorkingTimeOnly = query.WorkingTimeOnly,
            Hours = query.Hours, Duration = query.Duration > e.Duration ? query.Duration : e.Duration, Limit = 1,
        });
        if (free.Slots.Count == 0)
        {
            into.Value = Nothing(ProposalKind.Fit, free.Summary);
            yield break;
        }

        yield return 0.4;
        var slot = free.Slots[0];
        var res = resources.Contains(e.ResourceId) ? e.ResourceId : resources[0];
        var label = F(AssistantText.ProposeFit, e.Name, When(slot.Start));
        var ask = new Ask(ProposalKind.Fit, label, new[] { eventId }, Check(EditKind.Move, e, slot.Start, res, e.Work), h => h.Move(eventId, slot.Start, res));
        foreach (var f in WorkSteps(ask, sliced, into, keep))
        {
            yield return 0.4 + 0.6 * f;
        }
    }

    private IEnumerable<double> ResolveKeySteps(string conflictKey, Stepped<Proposal> into)
    {
        foreach (var f in ConflictSteps())
        {
            yield return 0.1 * f;
        }

        var c = AllConflicts().FirstOrDefault(x => x.Key == conflictKey);
        if (c is null)
        {
            into.Value = Nothing(ProposalKind.Resolve, W(AssistantText.NothingToResolve));
            yield break;
        }

        foreach (var f in ResolveSteps(c, true, into))
        {
            yield return 0.1 + 0.9 * f;
        }
    }

    // Each try worked out like any proposal (on its own copy), the cheapest that clears the conflict kept.
    private IEnumerable<double> ResolveSteps(ScheduleConflict conflict, bool sliced, Stepped<Proposal> into)
    {
        var tries = new List<Func<Stepped<Proposal>, IEnumerable<double>>>();
        IEnumerable<double> Try(Ask ask, Stepped<Proposal> box) => WorkSteps(ask, sliced, box, keep: false);
        var ids = conflict.EventIds.Where(Live).ToArray();
        switch (conflict.Kind)
        {
            case ScheduleConflictKind.Overlap when ids.Length == 2:
                {
                    var a = Schedule.Events[ids[0]];
                    var b = Schedule.Events[ids[1]];
                    var (first, later) = a.Start <= b.Start ? (a, b) : (b, a);
                    var one = MoveAsk(later.Id, Max(later.Start, first.BufferEnd + (later.Start - later.BufferStart)), null);
                    var two = MoveAsk(first.Id, later.BufferEnd + (first.Start - first.BufferStart), null);
                    var fit = new FreeTimeQuery { ResourceIds = new[] { later.ResourceId }, From = first.End, To = first.End.AddDays(28) };
                    tries.Add(box => Try(one, box));
                    tries.Add(box => Try(two, box));
                    tries.Add(box => FitSteps(later.Id, fit, sliced, box, keep: false));
                    break;
                }

            case ScheduleConflictKind.BrokenLink when ids.Length == 2:
                {
                    var ask = ReleaseAsk(ids[1]);
                    tries.Add(box => Try(ask, box));
                    break;
                }

            case ScheduleConflictKind.Constraint when ids.Length == 1:
                {
                    var ask = ReleaseAsk(ids[0]);
                    tries.Add(box => Try(ask, box));
                    break;
                }

            case ScheduleConflictKind.MissedDeadline when ids.Length == 1:
                {
                    var e = Schedule.Events[ids[0]];
                    if (e.Constraint != ConstraintType.AsSoonAsPossible || e.IsPinned)
                    {
                        var ask = ReleaseAsk(e.Id);
                        tries.Add(box => Try(ask, box));
                    }

                    for (var r = 0; r < Schedule.Resources.Count && tries.Count < 9; r++)
                    {
                        if (r != e.ResourceId && LiveResource(r) && !e.IsAssignedTo(r))
                        {
                            var ask = ReassignAsk(e.Id, r);
                            tries.Add(box => Try(ask, box));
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
                        var ask = MoveAsk(e.Id, cal.NextWorkingInstant(l), null);
                        tries.Add(box => Try(ask, box));
                    }
                    else if (hi is DateTime h && e.End > h)
                    {
                        var ask = MoveAsk(e.Id, cal.SubtractWork(h, e.Work), null);
                        tries.Add(box => Try(ask, box));
                    }

                    break;
                }
        }

        var key = conflict.Key;
        Proposal? best = null;
        double bestCost = double.MaxValue;
        for (var i = 0; i < tries.Count; i++)
        {
            var box = new Stepped<Proposal>();
            foreach (var f in tries[i](box))
            {
                yield return (i + f) / tries.Count;
            }

            var t = box.Value!;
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

        if (best is null)
        {
            into.Value = Nothing(ProposalKind.Resolve, W(AssistantText.NothingToResolve));
            yield break;
        }

        Keep(best);
        into.Value = best;
    }

    // ---- accept and reject -------------------------------------------------------------------------------------------------

    /// <summary>
    /// Applies a proposal as ONE undo step (its label the undo's name), through the timeline when there is one (animated, its
    /// status line updated). False for a refused one. A proposal made on an older revision is applied as its inputs say (an
    /// event's new place, the levelling options), so it still does what it said, from where things are now. 0.9.1: a levelling
    /// accepted on the revision it was worked out on sets the delays it found in one propagation (it does not level again), so
    /// hundreds of events are accepted inside a frame.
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
            if (p.Levelled is { } done && !p.IsStale)
            {
                h.SetLevelled(done, p.Label);
                return;
            }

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

    private Proposal Work(Ask ask) => ask.Done ?? Drain(box => WorkSteps(ask, false, box));

    // The one-piece forms run the same steps without stopping.
    private static Proposal Drain(Func<Stepped<Proposal>, IEnumerable<double>> steps)
    {
        var box = new Stepped<Proposal>();
        foreach (var _ in steps(box))
        {
        }

        return box.Value!;
    }

    // How long a slice may run: about half a frame, less what the frame has spent already (never under 2 ms).
    private const double SliceMs = 8;

    // The asynchronous forms: the steps run until the slice's time is spent, then wait for the next frame. A change to the
    // schedule between two slices starts the work again (what was read before it no longer holds).
    private async Task<Proposal> Sliced(Func<Stepped<Proposal>, IEnumerable<double>> steps, IProgress<double>? progress, CancellationToken cancel)
    {
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var box = new Stepped<Proposal>();
            var revision = Schedule.Revision;
            var changed = false;
            using (var run = steps(box).GetEnumerator())
            {
                var t0 = Stopwatch.GetTimestamp();
                var budget = (long)(SliceMs * Stopwatch.Frequency / 1000);
                while (run.MoveNext())
                {
                    if (Stopwatch.GetTimestamp() - t0 < budget)
                    {
                        continue;
                    }

                    progress?.Report(run.Current);
                    var spent = await AssistantFrames.Next();
                    cancel.ThrowIfCancellationRequested();
                    if (Schedule.Revision != revision)
                    {
                        changed = true;
                        break;
                    }

                    t0 = Stopwatch.GetTimestamp();
                    budget = (long)(Math.Max(2, SliceMs - spent) * Stopwatch.Frequency / 1000);
                }
            }

            if (changed)
            {
                continue;
            }

            progress?.Report(1);
            return box.Value!;
        }
    }

    // A proposal worked out on a copy: the copy, the edit, every event compared, the rules on the result, the conflicts before
    // and after. Pauses (a yield, with how much is done) every few hundred events; the one-piece form never stops at them.
    private IEnumerable<double> WorkSteps(Ask ask, bool sliced, Stepped<Proposal> into, bool keep = true)
    {
        if (ask.Done is { } done)
        {
            into.Value = done;
            yield break;
        }

        var kind = ask.Kind;
        var label = ask.Label;
        var level = ask.Level is not null;
        if (ask.Refused is { } refused)
        {
            into.Value = Nothing(kind, refused, label);
            yield break;
        }

        var p = new Proposal(this, kind, Schedule.Revision) { Id = "p" + TimeText.Int(++_proposalCount), Label = label };
        p.Steps.Add(ask.Step);
        Schedule copy;
        if (sliced)
        {
            var made = new Stepped<Schedule>();
            foreach (var f in Schedule.CopySteps(made))
            {
                yield return 0.3 * f;
            }

            copy = made.Value!;
        }
        else
        {
            copy = Schedule.Copy();
        }

        LevelResult? levelled = null;
        string? failed = null;
        if (sliced && ask.Level is { } options)
        {
            var result = new Stepped<LevelResult>();
            using var run = copy.LevelSteps(options, result).GetEnumerator();
            while (true)
            {
                bool more;
                try
                {
                    more = run.MoveNext();
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                {
                    failed = ex.Message;
                    break;
                }

                if (!more)
                {
                    break;
                }

                yield return 0.3 + 0.4 * run.Current;
            }

            yield return 0.7;
            levelled = result.Value;
        }
        else
        {
            try
            {
                if (ask.Level is { } o)
                {
                    levelled = new EditHistory(copy).Level(o);
                }
                else
                {
                    ask.Step(new EditHistory(copy));
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                failed = ex.Message;
            }
        }

        if (failed is not null)
        {
            into.Value = Nothing(kind, failed);
            yield break;
        }

        if (levelled is not null)
        {
            var afters = new (int, EventInputs)[levelled.Delayed.Count];
            for (var i = 0; i < afters.Length; i++)
            {
                var id = levelled.Delayed[i];
                afters[i] = (id, EventInputs.Of(copy.Events[id]));
            }

            p.Levelled = afters;
        }

        yield return 0.7;

        // Every event whose place, resource or name differs.
        var changes = new List<ProposalChange>();
        var knock = new List<ProposalChange>();
        var mine = new HashSet<int>(ask.Asked);
        var opts = Model?.Options;
        var count = copy.Events.Count;
        for (var id = 0; id < count; id++)
        {
            if (id % 1024 == 1023)
            {
                yield return 0.7 + 0.1 * id / count;
            }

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
                into.Value = Nothing(kind, W(AssistantText.RefusedRange), label);
                yield break;
            }

            if (e.ConstrainTo is { } area && !area.Allows(a.Start, a.End, a.ResourceId))
            {
                into.Value = Nothing(kind, F(AssistantText.RefusedArea, e.Name), label);
                yield break;
            }

            if (!Default(e.AllowOverlap, opts?.AllowOverlap ?? true) && e.Conflict)
            {
                into.Value = Nothing(kind, F(AssistantText.RefusedOverlap, e.Name), label);
                yield break;
            }

            if (level && Schedule.Events[c.EventId] is var orig && Check(EditKind.Move, orig, a.Start, a.ResourceId, orig.Work) is { } why)
            {
                into.Value = Nothing(kind, why, label);
                yield break;
            }
        }

        if (level)
        {
            if (changes.Count == 0)
            {
                into.Value = Nothing(kind, W(AssistantText.NothingToLevel));
                yield break;
            }

            p.Label = P(AssistantText.ProposeLevel, changes.Count, TimeText.Thousands(changes.Count));
        }

        if (ask.Relabel && changes.FirstOrDefault(c => !c.KnockOn) is { After: { } moved } first)
        {
            p.Label = F(AssistantText.ProposeMove, first.Name, When(moved.Start));
        }

        yield return 0.8;

        // The conflicts before and after.
        foreach (var f in ConflictSteps())
        {
            yield return 0.8 + 0.05 * f;
        }

        var before0 = AllConflicts();
        var probe = new ScheduleAssistant(copy, new AssistantOptions { Now = () => Now, Locale = Locale, ValidRange = _valid });
        foreach (var f in probe.ConflictSteps())
        {
            yield return 0.85 + 0.14 * f;                                                     // to 0.98: the steps after report 0.99
        }

        yield return 0.99;
        var after0 = probe.AllConflicts();
        var keysBefore = new HashSet<string>(before0.Select(c => c.Key));
        var keysAfter = new HashSet<string>(after0.Select(c => c.Key));
        yield return 0.99;
        p.Removes = before0.Where(c => !keysAfter.Contains(c.Key)).ToArray();
        p.Creates = after0.Where(c => !keysBefore.Contains(c.Key)).ToArray();

        yield return 0.99;
        p.EventIds = changes.Select(c => c.EventId).ToArray();
        p.ResourceIds = changes.SelectMany(c => new[] { c.Before?.ResourceId, c.After?.ResourceId }).Where(r => r is not null).Select(r => r!.Value).Distinct().ToArray();
        yield return 0.99;
        var parts = new List<string> { p.Label };
        if (knock.Count > 0)
        {
            parts.Add(P(AssistantText.AlsoMoves, knock.Count, TimeText.Thousands(knock.Count)));
        }

        if (p.Removes.Count > 0)
        {
            parts.Add(P(AssistantText.ClearsConflicts, p.Removes.Count, TimeText.Thousands(p.Removes.Count)));
        }

        if (p.Creates.Count > 0)
        {
            parts.Add(P(AssistantText.MakesConflicts, p.Creates.Count, TimeText.Thousands(p.Creates.Count)));
        }

        p.Summary = string.Join("; ", parts);
        if (keep)
        {
            Keep(p);
        }

        into.Value = p;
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

/// <summary>
/// 0.9.1: a pause between two slices, as a task: a short timer, so the browser paints a frame and takes input before the
/// next slice. (Not a [JSImport] with a callback: NetWasm 0.16 keys such callbacks by method token alone, and a second
/// assembly's callback with the same token stops a host's build.) The value is how much of the frame is spent already: none.
/// </summary>
internal static class AssistantFrames
{
    /// <summary>How many pauses were taken (the tests count them).</summary>
    public static int Count { get; private set; }

    public static async Task<double> Next()
    {
        Count++;
        await Task.Delay(1);
        return 0;
    }
}
