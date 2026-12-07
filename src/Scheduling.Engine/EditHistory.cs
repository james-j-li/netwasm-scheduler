using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// Undo and redo for the edits a user makes on a <see cref="Schedule"/>: moving an event and changing its
/// work. Make the edits through this class instead of the schedule, and it remembers what each one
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
        var edit = new Edit(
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
        var edit = new Edit(
            "Resize " + e.Name,
            eventId,
            Before: new Inputs(e.ResourceId, e.Work, e.NotBefore),
            After: new Inputs(e.ResourceId, work, e.NotBefore));
        return Record(edit);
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

    private IReadOnlyCollection<int> Record(Edit edit)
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

    private IReadOnlyCollection<int> Step(List<Edit> from, List<Edit> to, Func<Edit, Inputs> inputs)
    {
        if (from.Count == 0)
        {
            return Array.Empty<int>();
        }

        var edit = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        to.Add(edit);
        return Apply(edit.EventId, inputs(edit));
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

    private sealed record Edit(string Label, int EventId, Inputs Before, Inputs After);
}
