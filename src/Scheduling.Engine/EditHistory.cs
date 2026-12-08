using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// Undo and redo for the edits a user makes on a <see cref="Schedule"/>: moving an event, changing its
/// work or its start, adding, removing and renaming events, and levelling. Make the edits through this
/// class instead of the schedule, and it remembers what each one replaced.
/// </summary>
/// <remarks>
/// <para>It records inputs, not results. A schedule is a function of its inputs (each event's resource, work
/// and "not before"), so undoing an edit is putting its inputs back and rescheduling what depends on them:
/// the same incremental path as the edit itself, at the same cost, and nothing computed has to be stored.</para>
/// <para>Removing an event keeps its slot (<see cref="ScheduledEvent.IsRemoved"/>), so undoing a removal
/// brings back the same id with its dependencies, and undoing an add removes the event again (redo
/// brings the same id back). Ids never change.</para>
/// </remarks>
public sealed class EditHistory
{
    private readonly List<Edit> _undo = new();
    private readonly List<Edit> _redo = new();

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

    /// <summary>The most edits kept; the oldest is forgotten past it.</summary>
    public int Limit { get; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>What <see cref="Undo"/> would undo, for a tooltip or a menu ("Move Job 12 · Build").</summary>
    public string? NextUndo => _undo.Count > 0 ? _undo[_undo.Count - 1].Label : null;

    public string? NextRedo => _redo.Count > 0 ? _redo[_redo.Count - 1].Label : null;

    /// <summary><see cref="Schedule.Move"/>, remembered.</summary>
    public IReadOnlyCollection<int> Move(int eventId, DateTime notBefore, int resourceId)
    {
        var e = Schedule.Events[eventId];
        return Record(new Single("Move " + e.Name, eventId, Inputs.Of(e), new Inputs(resourceId, e.Work, notBefore)));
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
        var e = Schedule.AddEvent(name, resourceId, work, notBefore);
        Schedule.Reschedule(e.Id);
        Push(new Added("Add " + name, e.Id));
        return e;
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

    /// <summary>Puts back what the last edit replaced. Returns the events that changed (empty if nothing to undo).</summary>
    public IReadOnlyCollection<int> Undo() => Step(_undo, _redo, undoing: true);

    /// <summary>Applies again the last edit undone.</summary>
    public IReadOnlyCollection<int> Redo() => Step(_redo, _undo, undoing: false);

    /// <summary>Forgets every edit (for example after loading another project).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private IReadOnlyCollection<int> Record(Single edit)
    {
        var changed = Apply(edit.EventId, edit.After);
        Push(edit);
        return changed;
    }

    private void Push(Edit edit)
    {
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
        if (from.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        switch (edit)
        {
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
            default:
                var single = (Single)edit;
                return Apply(single.EventId, undoing ? single.Before : single.After);
        }
    }

    private IReadOnlyCollection<int> Apply(int eventId, Inputs inputs) =>
        Schedule.Update(eventId, inputs.NotBefore, inputs.ResourceId, inputs.Work);

    private readonly record struct Inputs(int ResourceId, TimeSpan Work, DateTime? NotBefore)
    {
        public static Inputs Of(ScheduledEvent e) => new(e.ResourceId, e.Work, e.NotBefore);
    }

    private abstract record Edit(string Label);

    private sealed record Single(string Label, int EventId, Inputs Before, Inputs After) : Edit(Label);

    private sealed record Bulk(string Label, List<(int EventId, Inputs Before, Inputs After)> Changes) : Edit(Label);

    private sealed record Added(string Label, int EventId) : Edit(Label)
    {
        public IReadOnlyList<Dependency> Dependencies { get; set; } = Array.Empty<Dependency>();
    }

    private sealed record Removed(string Label, int EventId, IReadOnlyList<Dependency> Dependencies) : Edit(Label);

    private sealed record Renamed(string Label, int EventId, string Before, string After) : Edit(Label);
}
