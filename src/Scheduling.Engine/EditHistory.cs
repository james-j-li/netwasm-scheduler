using System;
using System.Collections.Generic;

namespace Scheduling;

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

    /// <summary><see cref="Batch(string)"/> around <paramref name="edits"/>: one undo step for all of them.</summary>
    public void Batch(string label, Action edits)
    {
        using (Batch(label))
        {
            edits();
        }
    }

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
        return Record(new Single("Move " + e.Name, eventId, Inputs.Of(e), new Inputs(resourceId, e.Work, notBefore)));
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
                throw new ArgumentException($"Event {id} is moved twice.", nameof(moves));
            }

            changes.Add((id, Inputs.Of(e), new Inputs(resourceId, e.Work, notBefore)));
        }

        if (changes.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = new Many(label ?? $"Move {changes.Count} events", changes);
        var changed = ApplyMany(edit, undoing: false);
        Push(edit);
        return changed;
    }

    /// <summary><see cref="Schedule.SetWork"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetWork(int eventId, TimeSpan work)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Resize " + e.Name, eventId, Inputs.Of(e), new Inputs(e.ResourceId, work, e.NotBefore)));
    }

    /// <summary>
    /// <see cref="Schedule.Update"/>, remembered: all three inputs at once, one undo. A timeline moving a
    /// bar's start while keeping its end makes this edit (a new "not before" and the work up to the end).
    /// </summary>
    public IReadOnlyCollection<int> Update(int eventId, DateTime? notBefore, int resourceId, TimeSpan work, string? label = null)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single(label ?? "Change " + e.Name, eventId, Inputs.Of(e), new Inputs(resourceId, work, notBefore)));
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
    public IReadOnlyCollection<int> AddDependency(int from, int to, TimeSpan lag = default)
    {
        if (Schedule.LagOf(from, to) is not null)
        {
            throw new InvalidOperationException("Event " + to + " already waits for event " + from + ".");
        }

        Schedule.BeginChanges();
        try
        {
            if (!Schedule.TryAddDependency(from, to, lag, out var cycle))
            {
                throw new DependencyCycleException(cycle);
            }

            var changed = Schedule.Reschedule(to);
            Push(new Linked("Link " + Schedule.Events[from].Name + " → " + Schedule.Events[to].Name, new Dependency(from, to, lag)));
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
    public IReadOnlyCollection<int> SetLag(int from, int to, TimeSpan lag)
    {
        if (Schedule.LagOf(from, to) is not { } before)
        {
            return Array.Empty<int>();
        }

        var changed = Schedule.SetLag(from, to, lag);
        Push(new LagChanged("Lag " + Schedule.Events[from].Name + " → " + Schedule.Events[to].Name, from, to, before, lag));
        return changed;
    }

    /// <summary>
    /// <see cref="Schedule.Level"/>, remembered as one edit: one undo takes every delay it added away.
    /// </summary>
    /// <returns>Ids of the events it delayed.</returns>
    public IReadOnlyList<int> Level()
    {
        var before = new Inputs[Schedule.Events.Count];
        foreach (var e in Schedule.Events)
        {
            before[e.Id] = Inputs.Of(e);
        }

        var delayed = Schedule.Level();
        if (delayed.Count == 0)
        {
            return delayed;
        }

        var changes = new List<(int, Inputs, Inputs)>(delayed.Count);
        foreach (var id in delayed)
        {
            changes.Add((id, before[id], Inputs.Of(Schedule.Events[id])));
        }

        Push(new Bulk("Level resources", changes));
        return delayed;
    }

    /// <summary>Puts back what the last edit (or batch) replaced. Returns the events that changed (empty if nothing to undo).</summary>
    public IReadOnlyCollection<int> Undo() => Step(_undo, _redo, undoing: true);

    /// <summary>Applies again the last edit (or batch) undone.</summary>
    public IReadOnlyCollection<int> Redo() => Step(_redo, _undo, undoing: false);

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
        if (_undo.Count > Limit)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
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
                    var i = undoing ? before : after;
                    Schedule.SetInputs(id, i.ResourceId, i.Work, i.NotBefore);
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
                Schedule.AddDependency(linked.Dependency.From, linked.Dependency.To, linked.Dependency.Lag);
                return Schedule.Reschedule(linked.Dependency.To);
            case Unlinked unlinked when undoing:
            {
                foreach (var d in unlinked.Dependencies)
                {
                    Schedule.AddDependency(d.From, d.To, d.Lag);
                }

                return Schedule.Reschedule(unlinked.Dependencies[0].To);
            }

            case Unlinked unlinked:
                return Schedule.RemoveDependency(unlinked.Dependencies[0].From, unlinked.Dependencies[0].To);
            case LagChanged lag:
                return Schedule.SetLag(lag.From, lag.To, undoing ? lag.Before : lag.After);
            default:
                var single = (Single)edit;
                return ApplyInputs(single.EventId, undoing ? single.Before : single.After);
        }
    }

    private IReadOnlyCollection<int> ApplyMany(Many many, bool undoing)
    {
        var updates = new List<(int, DateTime?, int, TimeSpan)>(many.Changes.Count);
        foreach (var (id, before, after) in many.Changes)
        {
            var i = undoing ? before : after;
            updates.Add((id, i.NotBefore, i.ResourceId, i.Work));
        }

        return Schedule.UpdateMany(updates);
    }

    private IReadOnlyCollection<int> ApplyInputs(int eventId, Inputs inputs) =>
        Schedule.Update(eventId, inputs.NotBefore, inputs.ResourceId, inputs.Work);

    // Plain classes, not records: records bring value equality, hashing and printing that nothing here
    // uses, and in WebAssembly each of those is code in the download.
    private readonly struct Inputs
    {
        public Inputs(int resourceId, TimeSpan work, DateTime? notBefore)
        {
            ResourceId = resourceId;
            Work = work;
            NotBefore = notBefore;
        }

        public int ResourceId { get; }

        public TimeSpan Work { get; }

        public DateTime? NotBefore { get; }

        public static Inputs Of(ScheduledEvent e) => new(e.ResourceId, e.Work, e.NotBefore);
    }

    private abstract class Edit(string label)
    {
        public string Label { get; } = label;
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

    private sealed class LagChanged(string label, int from, int to, TimeSpan before, TimeSpan after) : Edit(label)
    {
        public int From { get; } = from;

        public int To { get; } = to;

        public TimeSpan Before { get; } = before;

        public TimeSpan After { get; } = after;
    }
}
