using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// Undo and redo for the edits a user makes on a <see cref="Schedule"/>: moving an event, changing its
/// work, and levelling. Make the edits through this class instead of the schedule, and it remembers what each one
/// replaced.
/// </summary>
/// <remarks>
/// It records inputs, not results. A schedule is a function of its inputs (each event's resource, work
/// and "not before"), so undoing an edit is putting its inputs back and rescheduling what depends on them:
/// the same incremental path as the edit itself, at the same cost, and nothing computed has to be stored.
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
        var edit = new Single(
            "Move " + e.Name,
            eventId,
            Before: new Inputs(e.ResourceId, e.Work, e.NotBefore),
            After: new Inputs(resourceId, e.Work, notBefore));
        return Record(edit);
    }

    /// <summary><see cref="Schedule.SetWork"/>, remembered.</summary>
    public IReadOnlyCollection<int> SetWork(int eventId, TimeSpan work)
    {
        var e = Schedule.Events[eventId];
        var edit = new Single(
            "Resize " + e.Name,
            eventId,
            Before: new Inputs(e.ResourceId, e.Work, e.NotBefore),
            After: new Inputs(e.ResourceId, work, e.NotBefore));
        return Record(edit);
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
            before[e.Id] = new Inputs(e.ResourceId, e.Work, e.NotBefore);
        }

        var delayed = Schedule.Level();
        if (delayed.Count == 0)
        {
            return delayed;
        }

        var changes = new List<(int, Inputs, Inputs)>(delayed.Count);
        foreach (var id in delayed)
        {
            var e = Schedule.Events[id];
            changes.Add((id, before[id], new Inputs(e.ResourceId, e.Work, e.NotBefore)));
        }

        _undo.Add(new Bulk("Level resources", changes));
        if (_undo.Count > Limit)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        return delayed;
    }

    /// <summary>Puts back what the last edit replaced. Returns the events that changed (empty if nothing to undo).</summary>
    public IReadOnlyCollection<int> Undo() => Step(_undo, _redo, e => e.Before);

    /// <summary>Applies again the last edit undone.</summary>
    public IReadOnlyCollection<int> Redo() => Step(_redo, _undo, e => e.After);

    /// <summary>Forgets every edit (for example after loading another project).</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private IReadOnlyCollection<int> Record(Single edit)
    {
        var changed = Apply(edit.EventId, edit.After);
        _undo.Add(edit);
        if (_undo.Count > Limit)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        return changed;
    }

    private IReadOnlyCollection<int> Step(List<Edit> from, List<Edit> to, Func<Single, Inputs> inputs)
    {
        if (from.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        if (edit is Bulk bulk)
        {
            // Many events at once: set them all, then one full pass, rather than one propagation each.
            var undoing = from == _undo;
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

        var single = (Single)edit;
        return Apply(single.EventId, inputs(single));
    }

    private IReadOnlyCollection<int> Apply(int eventId, Inputs inputs)
    {
        var e = Schedule.Events[eventId];
        if (e.Work == inputs.Work)
        {
            return Schedule.Move(eventId, inputs.NotBefore, inputs.ResourceId);
        }

        // Only resizes change work, and a resize changes nothing else.
        return Schedule.SetWork(eventId, inputs.Work);
    }

    private readonly record struct Inputs(int ResourceId, TimeSpan Work, DateTime? NotBefore);

    private abstract record Edit(string Label);

    private sealed record Single(string Label, int EventId, Inputs Before, Inputs After) : Edit(Label);

    private sealed record Bulk(string Label, List<(int EventId, Inputs Before, Inputs After)> Changes) : Edit(Label);
}
