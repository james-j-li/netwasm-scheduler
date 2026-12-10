using System;
using System.Collections.Generic;

namespace Scheduling;

using Inputs = EventInputs;

/// <summary>
/// Undo and redo for the edits a user makes on a <see cref="Schedule"/>: moving an event, changing its
/// work or its start, adding, removing and renaming events, its progress, adding and removing
/// dependencies and their lag, and levelling. Make the edits through this class instead of the schedule,
/// and it remembers what each one replaced. <see cref="Batch(string)"/> makes several edits one undo step.
/// </summary>
/// <remarks>
/// <para>It records inputs, not results. A schedule is a function of its inputs (each event's resource, work
/// and "not before", and the dependencies), so undoing an edit is putting its inputs back and rescheduling
/// what depends on them: the same incremental path as the edit itself, at the same cost, and nothing
/// computed has to be stored.</para>
/// <para>Removing an event keeps its slot (<see cref="ScheduledEvent.IsRemoved"/>), so undoing a removal
/// brings back the same id with its dependencies, and undoing an add removes the event again (redo
/// brings the same id back). Ids never change.</para>
/// </remarks>
public sealed class EditHistory
{
    private readonly List<Edit> _undo = new();
    private readonly List<Edit> _redo = new();

    // The open batch, if any: edits go into it instead of onto the undo list.
    private Group? _batch;
    private int _batchDepth;

    public EditHistory(Schedule schedule, int limit = 500)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Keep at least one edit.");
        }

        Schedule = schedule;
        Limit = limit;
    }

    public Schedule Schedule { get; }

    /// <summary>The most edits kept; the oldest is forgotten past it. A batch counts as one.</summary>
    public int Limit { get; }

    public bool CanUndo => _undo.Count > 0 && _batch is null;

    public bool CanRedo => _redo.Count > 0 && _batch is null;

    /// <summary>Whether a <see cref="Batch(string)"/> is open.</summary>
    public bool IsBatching => _batch is not null;

    /// <summary>What <see cref="Undo"/> would undo, for a tooltip or a menu ("Move Job 12 · Build").</summary>
    public string? NextUndo => _undo.Count > 0 ? _undo[_undo.Count - 1].Label : null;

    public string? NextRedo => _redo.Count > 0 ? _redo[_redo.Count - 1].Label : null;

    /// <summary>How many steps <see cref="Undo"/> can take back (a batch counts as one).</summary>
    public int UndoCount => _undo.Count;

    /// <summary>How many steps <see cref="Redo"/> can bring back.</summary>
    public int RedoCount => _redo.Count;

    /// <summary>
    /// The label of the undo step <paramref name="back"/> steps back: 0 is <see cref="NextUndo"/>, up to
    /// <see cref="UndoCount"/> - 1, the oldest kept. For a history list.
    /// </summary>
    public string UndoLabel(int back) => _undo[_undo.Count - 1 - back].Label;

    /// <summary>The label of the redo step <paramref name="ahead"/> steps ahead: 0 is <see cref="NextRedo"/>.</summary>
    public string RedoLabel(int ahead) => _redo[_redo.Count - 1 - ahead].Label;

    // ---- batches ------------------------------------------------------------------------------------

    /// <summary>
    /// Starts a batch: every edit until the returned object is disposed becomes one undo step, called
    /// <paramref name="label"/>, and the schedule raises one <see cref="Schedule.Changed"/> set for all of
    /// them. A batch inside a batch joins the outer one (its label is not used). A batch with no edits
    /// leaves no step. Undo and redo cannot be called while a batch is open.
    /// </summary>
    /// <example><code>
    /// using (history.Batch("Move 3 events"))
    /// {
    ///     history.Move(a, t1, r);
    ///     history.Move(b, t2, r);
    ///     history.Move(c, t3, r);
    /// }
    /// </code></example>
    public IDisposable Batch(string label)
    {
        if (label is null)
        {
            throw new ArgumentNullException(nameof(label));
        }

        if (_batchDepth++ == 0)
        {
            _batch = new Group(label, new List<Edit>());
            Schedule.BeginChanges();
        }

        return new BatchScope(this);
    }

    /// <summary>
    /// 0.7.0 part 2: <see cref="Batch(string)"/>, and with <paramref name="quiet"/> a promise that the caller deals with
    /// what the edits break: a check that waits for the batch's end (the timeline's conflict prompts,
    /// <c>TimelineOptions.OnConflict</c>) is skipped for this batch (<see cref="IsQuiet"/>). Inside another batch, a
    /// quiet one makes the whole outer batch quiet.
    /// </summary>
    public IDisposable Batch(string label, bool quiet)
    {
        var scope = Batch(label);
        _quiet |= quiet;
        return scope;
    }

    /// <summary>0.7.0 part 2: whether the open batch (or the one whose <see cref="BatchEnded"/> is running) was asked to be quiet.</summary>
    public bool IsQuiet => _quiet;

    private bool _quiet;

    /// <summary><see cref="Batch(string)"/> around <paramref name="edits"/>: one undo step for all of them.</summary>
    public void Batch(string label, Action edits)
    {
        using (Batch(label))
        {
            edits();
        }
    }

    /// <summary>
    /// 0.7.0: raised once after the outermost <see cref="Batch(string)"/> ends (its edits are one undo step by then), so a
    /// check made for each edit can wait for the end and run once.
    /// </summary>
    public event Action? BatchEnded;

    private void EndBatch()
    {
        if (--_batchDepth > 0)
        {
            return;
        }

        var group = _batch!;
        _batch = null;
        try
        {
            if (group.Edits.Count > 0)
            {
                Push(group);
            }
        }
        finally
        {
            Schedule.EndChanges();
        }

        try
        {
            BatchEnded?.Invoke();
        }
        finally
        {
            _quiet = false;
        }
    }

    private sealed class BatchScope(EditHistory history) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            history.EndBatch();
        }
    }

    // ---- edits --------------------------------------------------------------------------------------

    /// <summary><see cref="Schedule.Move"/>, remembered.</summary>
    public IReadOnlyCollection<int> Move(int eventId, DateTime notBefore, int resourceId) =>
        Move(eventId, (DateTime?)notBefore, resourceId);

    /// <summary><see cref="Schedule.Move"/>, remembered; a null <paramref name="notBefore"/> takes the constraint away (as soon as its predecessors allow).</summary>
    public IReadOnlyCollection<int> Move(int eventId, DateTime? notBefore, int resourceId)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Move " + e.Name, eventId, Inputs.Of(e), Schedule.Moved(e, notBefore, resourceId, e.Work)));
    }

    /// <summary>
    /// Moves many events at once - each to its own "not before" and resource - and reschedules them in one
    /// propagation (what dragging a selection of bars does), remembered as one undo step.
    /// </summary>
    /// <returns>Ids of the events that changed, as for <see cref="Schedule.Move"/>.</returns>
    public IReadOnlyCollection<int> MoveMany(IEnumerable<(int EventId, DateTime? NotBefore, int ResourceId)> moves, string? label = null)
    {
        if (moves is null)
        {
            throw new ArgumentNullException(nameof(moves));
        }

        var changes = new List<(int, Inputs, Inputs)>();
        var seen = new HashSet<int>();
        foreach (var (id, notBefore, resourceId) in moves)
        {
            var e = Schedule.Events[id];
            if (!seen.Add(id))
            {
                throw new ArgumentException("Event " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " is moved twice.", nameof(moves));
            }

            changes.Add((id, Inputs.Of(e), Schedule.Moved(e, notBefore, resourceId, e.Work)));
        }

        if (changes.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = new Many(label ?? "Move " + changes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " events", changes);
        var changed = ApplyMany(edit, undoing: false);
        Push(edit);
        return changed;
    }

    /// <summary><see cref="Schedule.SetWork"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetWork(int eventId, TimeSpan work)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Resize " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).With(e.ResourceId, work)));
    }

    /// <summary>
    /// <see cref="Schedule.Update"/>, remembered: all three inputs at once, one undo. A timeline moving a
    /// bar's start while keeping its end makes this edit (a new "not before" and the work up to the end).
    /// </summary>
    public IReadOnlyCollection<int> Update(int eventId, DateTime? notBefore, int resourceId, TimeSpan work, string? label = null)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single(label ?? "Change " + e.Name, eventId, Inputs.Of(e), Schedule.Moved(e, notBefore, resourceId, work)));
    }

    /// <summary><see cref="Schedule.SetConstraint"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetConstraint(int eventId, ConstraintType type, DateTime? date = null)
    {
        Schedule.CheckConstraint(type, date);
        var e = Schedule.Events[eventId];
        return Record(new Single("Constrain " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithConstraint(type, date)));
    }

    /// <summary><see cref="Schedule.SetDeadline"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetDeadline(int eventId, DateTime? deadline)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Deadline of " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithDeadline(deadline)));
    }

    /// <summary>
    /// <see cref="Schedule.Pin"/>, remembered: pins the event at <paramref name="start"/> (null: where it is), on
    /// <paramref name="resourceId"/> if given (a bar dropped with Alt held: moved and pinned, one undo).
    /// </summary>
    public IReadOnlyCollection<int> Pin(int eventId, DateTime? start = null, int? resourceId = null)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Pin " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).With(resourceId ?? e.ResourceId, e.Work).WithPin(start ?? e.Start)));
    }

    /// <summary><see cref="Schedule.SetCalendar"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetCalendar(int eventId, WorkCalendar? calendar)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Calendar of " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithCalendar(calendar)));
    }

    /// <summary><see cref="Schedule.AddAssignment"/>, remembered.</summary>
    public IReadOnlyCollection<int> AddAssignment(int eventId, int resourceId, double units = 1)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Assign " + Schedule.Resources[resourceId].Name + " to " + e.Name, eventId, Inputs.Of(e), Schedule.WithAssignment(e, resourceId, units)));
    }

    /// <summary><see cref="Schedule.RemoveAssignment"/>, remembered.</summary>
    public IReadOnlyCollection<int> RemoveAssignment(int eventId, int resourceId)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Take " + Schedule.Resources[resourceId].Name + " off " + e.Name, eventId, Inputs.Of(e), Schedule.WithoutAssignment(e, resourceId)));
    }

    /// <summary><see cref="Schedule.SetUnits"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetUnits(int eventId, int resourceId, double units)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Units of " + e.Name, eventId, Inputs.Of(e), Schedule.WithUnits(e, resourceId, units)));
    }

    /// <summary><see cref="Schedule.Reassign"/>, remembered.</summary>
    public IReadOnlyCollection<int> Reassign(int eventId, int fromResourceId, int toResourceId) => Reassign(eventId, fromResourceId, toResourceId, null);

    /// <summary>
    /// <see cref="Schedule.Reassign"/> and, with <paramref name="notBefore"/>, a move of the whole event there (as
    /// <see cref="Move(int, DateTime?, int)"/>): one of its bars dragged along and onto another row. One edit.
    /// </summary>
    public IReadOnlyCollection<int> Reassign(int eventId, int fromResourceId, int toResourceId, DateTime? notBefore)
    {
        var e = Schedule.Events[eventId];
        var after = Schedule.Reassigned(e, fromResourceId, toResourceId);
        return Record(new Single((fromResourceId == toResourceId ? "Move " : "Reassign ") + e.Name, eventId, Inputs.Of(e), notBefore is null ? after : Schedule.Moved(after, e, notBefore)));
    }

    /// <summary><see cref="Schedule.SetEffortDriven"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetEffortDriven(int eventId, bool effortDriven)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single((effortDriven ? "Effort-driven " : "Fixed duration ") + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithEffortDriven(effortDriven)));
    }

    /// <summary><see cref="Schedule.Split"/>, remembered.</summary>
    public IReadOnlyCollection<int> Split(int eventId, DateTime at, TimeSpan gap)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Split " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithSplits(Schedule.SplitAt(e, at, gap))));
    }

    /// <summary><see cref="Schedule.SetSplits"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetSplits(int eventId, IReadOnlyList<EventSplit>? splits, string? label = null)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single(label ?? "Split " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithSplits(Schedule.NormalSplits(splits))));
    }

    /// <summary><see cref="Schedule.SetBuffers"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetBuffers(int eventId, TimeSpan before, TimeSpan after)
    {
        if (before < TimeSpan.Zero || after < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(before), "A buffer cannot be negative.");
        }

        var e = Schedule.Events[eventId];
        return Record(new Single("Buffers of " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithBuffers(before, after)));
    }

    /// <summary><see cref="Schedule.SetPriority"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetPriority(int eventId, int priority)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Priority of " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithPriority(Schedule.CheckPriority(priority))));
    }

    /// <summary><see cref="Schedule.Unpin"/>, remembered.</summary>
    public IReadOnlyCollection<int> Unpin(int eventId)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Unpin " + e.Name, eventId, Inputs.Of(e), Inputs.Of(e).WithPin(null)));
    }

    /// <summary>
    /// Adds an event and schedules it (<see cref="Schedule.AddEvent"/>, then <see cref="Schedule.Reschedule"/>),
    /// remembered: an undo removes it again, a redo brings back the same id.
    /// </summary>
    public ScheduledEvent AddEvent(string name, int resourceId, TimeSpan work, DateTime? notBefore = null)
    {
        Schedule.BeginChanges();
        try
        {
            var e = Schedule.AddEvent(name, resourceId, work, notBefore);
            Schedule.Reschedule(e.Id);
            Push(new Added("Add " + name, e.Id));
            return e;
        }
        finally
        {
            Schedule.EndChanges();
        }
    }

    /// <summary>
    /// <see cref="Schedule.RemoveEvent"/>, remembered: an undo puts the event back with every dependency
    /// it had, and the schedule is as it was.
    /// </summary>
    public IReadOnlyCollection<int> RemoveEvent(int eventId)
    {
        var e = Schedule.Events[eventId];
        var edit = new Removed("Delete " + e.Name, eventId, DependenciesOf(eventId));
        var changed = Schedule.RemoveEvent(eventId);
        Push(edit);
        return changed;
    }

    /// <summary>0.7.0: <see cref="Schedule.AddResource"/>, remembered: an undo takes it away again, a redo brings back the same id.</summary>
    public Resource AddResource(string name, WorkCalendar? calendar = null)
    {
        var r = Schedule.AddResource(name, calendar);
        Push(new ResourceEdit("Add " + name, r.Id, null, null));
        return r;
    }

    /// <summary>0.7.0: <see cref="Schedule.RenameResource"/>, remembered.</summary>
    public void RenameResource(int resourceId, string name)
    {
        var before = Schedule.Resources[resourceId].Name;
        Schedule.RenameResource(resourceId, name);
        Push(new ResourceEdit("Rename " + before, resourceId, before, name));
    }

    /// <summary>
    /// 0.7.0: takes a resource away, one undo step. A resource with events is refused (false, nothing changes) unless
    /// <paramref name="moveEventsTo"/> names another: they move there first (an event already on that one only leaves
    /// this one), in the same step.
    /// </summary>
    public bool RemoveResource(int resourceId, int? moveEventsTo = null)
    {
        var r = Schedule.Resources[resourceId];
        var events = Schedule.EventsOn(resourceId);
        if (r.IsRemoved || (events.Count > 0 && (moveEventsTo is not int to || to == resourceId || (uint)to >= (uint)Schedule.Resources.Count || Schedule.Resources[to].IsRemoved)))
        {
            return false;
        }

        using (Batch("Remove " + r.Name))
        {
            if (moveEventsTo is int target)
            {
                foreach (var e in new List<ScheduledEvent>(events))
                {
                    if (e.IsAssignedTo(target))
                    {
                        RemoveAssignment(e.Id, resourceId);
                    }
                    else
                    {
                        Reassign(e.Id, resourceId, target);
                    }
                }
            }

            Schedule.RemoveResource(resourceId);
            Push(new ResourceEdit("Remove " + r.Name, resourceId, null, null) { Removing = true });
        }

        return true;
    }

    /// <summary>0.7.0: <see cref="Schedule.SetEditFlags"/>, remembered.</summary>
    public void SetEditFlags(int eventId, EventEditFlags flags)
    {
        var e = Schedule.Events[eventId];
        var edit = new RulesChanged("Edit rules of " + e.Name, eventId, e.EditFlags, flags, e.ConstrainTo, e.ConstrainTo);
        Schedule.SetEditFlags(eventId, flags);
        Push(edit);
    }

    /// <summary>0.7.0: <see cref="Schedule.SetConstrainTo"/>, remembered.</summary>
    public void SetConstrainTo(int eventId, EventArea? area)
    {
        var e = Schedule.Events[eventId];
        var edit = new RulesChanged("Limit " + e.Name, eventId, e.EditFlags, e.EditFlags, e.ConstrainTo, area);
        Schedule.SetConstrainTo(eventId, area);
        Push(edit);
    }

    /// <summary><see cref="Schedule.Rename"/>, remembered.</summary>
    public void Rename(int eventId, string name)
    {
        var e = Schedule.Events[eventId];
        var edit = new Renamed("Rename " + e.Name, eventId, e.Name, name);
        Schedule.Rename(eventId, name);
        Push(edit);
    }

    /// <summary><see cref="Schedule.SetPercentDone"/>, remembered (clamped to 0..1).</summary>
    public void SetPercentDone(int eventId, double percentDone)
    {
        var e = Schedule.Events[eventId];
        var edit = new Progressed("Progress of " + e.Name, eventId, e.PercentDone, ScheduledEvent.ClampPercent(percentDone));
        Schedule.SetPercentDone(eventId, percentDone);
        Push(edit);
    }

    /// <summary>
    /// <paramref name="to"/> waits for <paramref name="from"/> (finish to start, plus <paramref name="lag"/>),
    /// rescheduled at once and remembered: an undo takes the dependency away again.
    /// </summary>
    /// <exception cref="DependencyCycleException">It would close a loop (the exception names its events); nothing is added.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="to"/> already waits for <paramref name="from"/>.</exception>
    public IReadOnlyCollection<int> AddDependency(int from, int to, TimeSpan lag = default) => AddDependency(from, to, lag, DependencyType.FinishToStart);

    /// <summary><see cref="AddDependency(int, int, TimeSpan)"/> of a <paramref name="type"/> (start to start, finish to finish, ...).</summary>
    public IReadOnlyCollection<int> AddDependency(int from, int to, TimeSpan lag, DependencyType type)
    {
        if (Schedule.LagOf(from, to) is not null)
        {
            throw new InvalidOperationException("Event " + to + " already waits for event " + from + ".");
        }

        Schedule.BeginChanges();
        try
        {
            if (!Schedule.TryAddDependency(from, to, lag, type, out var cycle))
            {
                throw new DependencyCycleException(cycle);
            }

            var changed = Schedule.Reschedule(to);
            Push(new Linked("Link " + Schedule.Events[from].Name + " → " + Schedule.Events[to].Name, new Dependency(from, to, lag, type)));
            return changed;
        }
        finally
        {
            Schedule.EndChanges();
        }
    }

    /// <summary><see cref="Schedule.RemoveDependency"/>, remembered: an undo puts it back with its lag. Empty if there was none.</summary>
    public IReadOnlyCollection<int> RemoveDependency(int from, int to)
    {
        var removed = new List<Dependency>();
        foreach (var d in Schedule.SuccessorsOf(from))
        {
            if (d.To == to)
            {
                removed.Add(d);
            }
        }

        if (removed.Count == 0)
        {
            return Array.Empty<int>();
        }

        var changed = Schedule.RemoveDependency(from, to);
        Push(new Unlinked("Unlink " + Schedule.Events[from].Name + " → " + Schedule.Events[to].Name, removed));
        return changed;
    }

    /// <summary><see cref="Schedule.SetLag"/>, remembered. Empty if there is no such dependency.</summary>
    public IReadOnlyCollection<int> SetLag(int from, int to, TimeSpan lag) =>
        Schedule.DependencyOf(from, to) is { } d ? SetLink(d, new Dependency(from, to, lag, d.Type), "Lag ") : Array.Empty<int>();

    /// <summary><see cref="Schedule.SetDependencyType"/>, remembered. Empty if there is no such dependency.</summary>
    public IReadOnlyCollection<int> SetDependencyType(int from, int to, DependencyType type) =>
        Schedule.DependencyOf(from, to) is { } d ? SetLink(d, new Dependency(from, to, d.Lag, type), "Link type ") : Array.Empty<int>();

    private IReadOnlyCollection<int> SetLink(Dependency before, Dependency after, string label)
    {
        var changed = Schedule.SetLink(after.From, after.To, after.Lag, after.Type);
        Push(new LagChanged(label + Schedule.Events[after.From].Name + " → " + Schedule.Events[after.To].Name, before, after));
        return changed;
    }

    /// <summary>
    /// <see cref="Schedule.Level"/>, remembered as one edit: one undo takes every delay it added away.
    /// </summary>
    /// <returns>Ids of the events it delayed.</returns>
    public IReadOnlyList<int> Level() => Level(null).Delayed;

    /// <summary><see cref="Schedule.Level(LevelOptions)"/>, remembered as one edit.</summary>
    public LevelResult Level(LevelOptions? options)
    {
        var before = new Inputs[Schedule.Events.Count];
        foreach (var e in Schedule.Events)
        {
            before[e.Id] = Inputs.Of(e);
        }

        var result = Schedule.Level(options);
        var delayed = result.Delayed;
        if (delayed.Count == 0)
        {
            return result;
        }

        var changes = new List<(int, Inputs, Inputs)>(delayed.Count);
        foreach (var id in delayed)
        {
            changes.Add((id, before[id], Inputs.Of(Schedule.Events[id])));
        }

        Push(new Bulk("Level resources", changes));
        return result;
    }

    /// <summary>
    /// 0.9.1: the inputs a levelling worked out on a copy of this schedule (made at its present revision), set here in one
    /// propagation rather than levelling again; remembered as one edit whose undo is incremental too.
    /// </summary>
    internal IReadOnlyCollection<int> SetLevelled(IReadOnlyList<(int EventId, EventInputs After)> afters, string label)
    {
        var changes = new List<(int, Inputs, Inputs)>(afters.Count);
        foreach (var (id, after) in afters)
        {
            changes.Add((id, Inputs.Of(Schedule.Events[id]), after));
        }

        if (changes.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = new Many(label, changes);
        var changed = ApplyMany(edit, undoing: false);
        Push(edit);
        return changed;
    }

    /// <summary>Puts back what the last edit (or batch) replaced. Returns the events that changed (empty if nothing to undo).</summary>
    public IReadOnlyCollection<int> Undo() => Step(_undo, _redo, undoing: true);

    /// <summary>Applies again the last edit (or batch) undone.</summary>
    public IReadOnlyCollection<int> Redo() => Step(_redo, _undo, undoing: false);

    /// <summary>
    /// Makes the last <paramref name="steps"/> undo steps one step, called <paramref name="label"/> (an edit and the fix a
    /// host chose for it). Nothing happens with fewer than two steps, fewer on the list, or while a batch is open.
    /// </summary>
    public void JoinLast(int steps, string label)
    {
        if (_batch is not null || steps < 2 || steps > _undo.Count)
        {
            return;
        }

        var from = _undo.Count - steps;
        var edits = _undo.GetRange(from, steps);
        _undo.RemoveRange(from, steps);
        _undo.Add(new Group(label, edits));
    }

    /// <summary>How many steps were ever put on the undo list (it keeps counting past <see cref="Limit"/>).</summary>
    public long Recorded { get; private set; }

    /// <summary>Forgets what could be redone (after an edit that was cancelled by undoing it).</summary>
    public void ForgetRedo() => _redo.Clear();

    /// <summary>Forgets every edit (for example after loading another project).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private IReadOnlyCollection<int> Record(Single edit)
    {
        var changed = ApplyInputs(edit.EventId, edit.After);
        Push(edit);
        return changed;
    }

    private void Push(Edit edit)
    {
        if (_batch is { } batch)
        {
            batch.Edits.Add(edit);
            return;
        }

        _undo.Add(edit);
        Recorded++;
        if (_undo.Count > Limit)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        StepRecorded?.Invoke();
    }

    /// <summary>
    /// 0.7.0 part 3: raised after a step is put on the undo list (an edit, or a batch when it ends), with the edit already
    /// applied; for something that keeps its own state in step with the schedule's (Scheduling.Recurrence's series).
    /// </summary>
    public event Action? StepRecorded;

    // The events the newest step names (its undo touches them), for Scheduling.Recurrence to hold on to.
    internal void NamedByLast(HashSet<int> into)
    {
        if (_undo.Count > 0)
        {
            Named(_undo[_undo.Count - 1], into);
        }
    }

    private static void Named(Edit edit, HashSet<int> into)
    {
        switch (edit)
        {
            case Single x: into.Add(x.EventId); break;
            case Bulk x: foreach (var c in x.Changes) { into.Add(c.EventId); } break;
            case Many x: foreach (var c in x.Changes) { into.Add(c.EventId); } break;
            case Group x: foreach (var g in x.Edits) { Named(g, into); } break;
            case Added x: into.Add(x.EventId); break;
            case Removed x: into.Add(x.EventId); break;
            case Renamed x: into.Add(x.EventId); break;
            case Progressed x: into.Add(x.EventId); break;
            case RulesChanged x: into.Add(x.EventId); break;
            case Linked x: into.Add(x.Dependency.From); into.Add(x.Dependency.To); break;
            case Unlinked x: foreach (var d in x.Dependencies) { into.Add(d.From); into.Add(d.To); } break;
            case LagChanged x: into.Add(x.Before.From); into.Add(x.Before.To); break;
        }
    }

    /// <summary>
    /// 0.7.0 part 3: puts a step on the undo list that the caller has already applied and that undoes and redoes itself:
    /// <paramref name="apply"/> is called with true to undo it and false to redo it, and returns the ids of the events it
    /// changed. For state outside the schedule that goes with an edit (a repeating series' rule); join it to the edit with
    /// <see cref="JoinLast"/>.
    /// </summary>
    public void Record(string label, Func<bool, IReadOnlyCollection<int>> apply)
    {
        if (label is null || apply is null)
        {
            throw new ArgumentNullException(label is null ? nameof(label) : nameof(apply));
        }

        Push(new Custom(label, apply));
    }

    private sealed class Custom(string label, Func<bool, IReadOnlyCollection<int>> apply) : Edit(label)
    {
        public override IReadOnlyCollection<int>? ApplyTo(Schedule schedule, bool undoing) => apply(undoing);
    }

    private List<Dependency> DependenciesOf(int eventId)
    {
        var list = new List<Dependency>(Schedule.PredecessorsOf(eventId));
        list.AddRange(Schedule.SuccessorsOf(eventId));
        return list;
    }

    private IReadOnlyCollection<int> Step(List<Edit> from, List<Edit> to, bool undoing)
    {
        if (_batch is not null)
        {
            throw new InvalidOperationException("Undo and redo wait until the open batch is done.");
        }

        if (from.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        Schedule.BeginChanges();
        try
        {
            return Apply(edit, undoing);
        }
        finally
        {
            Schedule.EndChanges();
        }
    }

    private IReadOnlyCollection<int> Apply(Edit edit, bool undoing)
    {
        if (edit.ApplyTo(Schedule, undoing) is { } done)
        {
            // An edit that applies itself (0.7.0 rules): a virtual call, so that what only it needs stays out of a download
            // that never makes one.
            return done;
        }

        switch (edit)
        {
            case Group group:
            {
                // Backwards to undo, forwards to redo.
                var all = new HashSet<int>();
                for (var i = 0; i < group.Edits.Count; i++)
                {
                    var child = group.Edits[undoing ? group.Edits.Count - 1 - i : i];
                    all.UnionWith(Apply(child, undoing));
                }

                return all;
            }

            case Bulk bulk:
            {
                // Many events at once: set them all, then one full pass, rather than one propagation each.
                var ids = new List<int>(bulk.Changes.Count);
                foreach (var (id, before, after) in bulk.Changes)
                {
                    Schedule.SetInputs(id, undoing ? before : after);
                    ids.Add(id);
                }

                Schedule.ScheduleAll();
                return ids;
            }

            case Many many:
                return ApplyMany(many, undoing);
            case Added added when undoing:
                // Whatever was connected to it since is connected again by a redo.
                added.Dependencies = DependenciesOf(added.EventId);
                return Schedule.RemoveEvent(added.EventId);
            case Added added:
                return Schedule.RestoreEvent(added.EventId, added.Dependencies);
            case Removed removed when undoing:
                return Schedule.RestoreEvent(removed.EventId, removed.Dependencies);
            case Removed removed:
                return Schedule.RemoveEvent(removed.EventId);
            case Renamed renamed:
                Schedule.Rename(renamed.EventId, undoing ? renamed.Before : renamed.After);
                return new[] { renamed.EventId };
            case Progressed progressed:
                Schedule.SetPercentDone(progressed.EventId, undoing ? progressed.Before : progressed.After);
                return new[] { progressed.EventId };
            case Linked linked when undoing:
                return Schedule.RemoveDependency(linked.Dependency.From, linked.Dependency.To);
            case Linked linked:
                Schedule.AddDependency(linked.Dependency.From, linked.Dependency.To, linked.Dependency.Lag, linked.Dependency.Type);
                return Schedule.Reschedule(linked.Dependency.To);
            case Unlinked unlinked when undoing:
            {
                foreach (var d in unlinked.Dependencies)
                {
                    Schedule.AddDependency(d.From, d.To, d.Lag, d.Type);
                }

                return Schedule.Reschedule(unlinked.Dependencies[0].To);
            }

            case Unlinked unlinked:
                return Schedule.RemoveDependency(unlinked.Dependencies[0].From, unlinked.Dependencies[0].To);
            case ResourceEdit res when res.Before is not null:
                Schedule.RenameResource(res.ResourceId, undoing ? res.Before : res.After!);
                return Array.Empty<int>();
            case ResourceEdit res when res.Removing != undoing:
                // Undoing an add, or redoing a removal: the slot is taken away again.
                Schedule.RemoveResource(res.ResourceId);
                return Array.Empty<int>();
            case ResourceEdit res:
                Schedule.RestoreResource(res.ResourceId);
                return Array.Empty<int>();
            case LagChanged lag:
            {
                var d = undoing ? lag.Before : lag.After;
                return Schedule.SetLink(d.From, d.To, d.Lag, d.Type);
            }

            default:
                var single = (Single)edit;
                return ApplyInputs(single.EventId, undoing ? single.Before : single.After);
        }
    }

    private IReadOnlyCollection<int> ApplyMany(Many many, bool undoing)
    {
        var updates = new List<(int, EventInputs)>(many.Changes.Count);
        foreach (var (id, before, after) in many.Changes)
        {
            updates.Add((id, undoing ? before : after));
        }

        return Schedule.UpdateMany(updates);
    }

    private IReadOnlyCollection<int> ApplyInputs(int eventId, Inputs inputs)
    {
        if (inputs.Work < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(inputs), "Work cannot be negative.");
        }

        return Schedule.ApplyInputs(eventId, inputs);
    }

    // Plain classes, not records: records bring value equality, hashing and printing that nothing here
    // uses, and in WebAssembly each of those is code in the download.

    private abstract class Edit(string label)
    {
        public string Label { get; } = label;

        // Null: Apply's switch applies it.
        public virtual IReadOnlyCollection<int>? ApplyTo(Schedule schedule, bool undoing) => null;
    }

    private sealed class Single(string label, int eventId, Inputs before, Inputs after) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public Inputs Before { get; } = before;

        public Inputs After { get; } = after;
    }

    private sealed class Bulk(string label, List<(int EventId, Inputs Before, Inputs After)> changes) : Edit(label)
    {
        public List<(int EventId, Inputs Before, Inputs After)> Changes { get; } = changes;
    }

    private sealed class Group(string label, List<Edit> edits) : Edit(label)
    {
        public List<Edit> Edits { get; } = edits;
    }

    private sealed class Many(string label, List<(int EventId, Inputs Before, Inputs After)> changes) : Edit(label)
    {
        public List<(int EventId, Inputs Before, Inputs After)> Changes { get; } = changes;
    }

    private sealed class Added(string label, int eventId) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public IReadOnlyList<Dependency> Dependencies { get; set; } = Array.Empty<Dependency>();
    }

    private sealed class Removed(string label, int eventId, IReadOnlyList<Dependency> dependencies) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public IReadOnlyList<Dependency> Dependencies { get; } = dependencies;
    }

    private sealed class Renamed(string label, int eventId, string before, string after) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public string Before { get; } = before;

        public string After { get; } = after;
    }

    private sealed class Progressed(string label, int eventId, double before, double after) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public double Before { get; } = before;

        public double After { get; } = after;
    }

    private sealed class Linked(string label, Dependency dependency) : Edit(label)
    {
        public Dependency Dependency { get; } = dependency;
    }

    private sealed class Unlinked(string label, List<Dependency> dependencies) : Edit(label)
    {
        public List<Dependency> Dependencies { get; } = dependencies;
    }

    /// <summary>0.7.0: an event's edit flags or its area changed.</summary>
    private sealed class RulesChanged(string label, int eventId, EventEditFlags before, EventEditFlags after, EventArea? areaBefore, EventArea? areaAfter) : Edit(label)
    {
        public int EventId { get; } = eventId;

        public EventEditFlags Before { get; } = before;

        public EventEditFlags After { get; } = after;

        public EventArea? AreaBefore { get; } = areaBefore;

        public EventArea? AreaAfter { get; } = areaAfter;

        public override IReadOnlyCollection<int> ApplyTo(Schedule schedule, bool undoing)
        {
            schedule.SetEditFlags(EventId, undoing ? Before : After);
            schedule.SetConstrainTo(EventId, undoing ? AreaBefore : AreaAfter);
            return new[] { EventId };
        }
    }

    /// <summary>0.7.0: a resource added (or removed, <see cref="Removing"/>), or renamed (<see cref="Before"/> set).</summary>
    private sealed class ResourceEdit(string label, int resourceId, string? before, string? after) : Edit(label)
    {
        public int ResourceId { get; } = resourceId;

        public string? Before { get; } = before;

        public string? After { get; } = after;

        public bool Removing { get; init; }
    }

    /// <summary>A dependency's lag or type changed.</summary>
    private sealed class LagChanged(string label, Dependency before, Dependency after) : Edit(label)
    {
        public Dependency Before { get; } = before;

        public Dependency After { get; } = after;
    }
}
