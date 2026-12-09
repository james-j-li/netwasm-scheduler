using System.Diagnostics;
using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// Several selected events, moving and deleting them together, the internal clipboard, progress, and
// the one-undo multi-field edit for host editors.
public sealed partial class TimelineModel
{
    // The selected events when there are several (an immutable snapshot, replaced on each change); null
    // while the selection is just Selected. Selected is always one of them, the primary.
    private readonly Signal<HashSet<int>?> _multi = new(null);

    /// <summary>
    /// Every selected event (with <see cref="Selected"/>, the primary one, among them): Ctrl or Cmd+click adds
    /// and removes, Shift+click selects along a resource, Shift+drag on empty space draws a box, Ctrl+A takes
    /// the primary's resource. Read it in a lambda and it updates. Empty when nothing is selected.
    /// </summary>
    public Computed<IReadOnlyCollection<int>> Selection { get; }

    /// <summary>How many events are selected (not tracked: read <see cref="Selection"/> in a lambda for that).</summary>
    public int SelectionCount => Selected.Peek() is not int id ? 0 : _multi.Peek() is { } multi && multi.Contains(id) ? multi.Count : 1;

    private IReadOnlyCollection<int> EffectiveSelection()
    {
        var multi = _multi.Value;
        if (Selected.Value is not int id)
        {
            return Array.Empty<int>();
        }

        return multi is not null && multi.Contains(id) ? multi : new[] { id };
    }

    private bool IsSelected(int id)
    {
        if (Selected.Peek() is not int primary)
        {
            return false;
        }

        return primary == id || (_multi.Peek() is { } multi && multi.Contains(primary) && multi.Contains(id));
    }

    /// <summary>The selected live events, primary last.</summary>
    private List<int> SelectedIds()
    {
        var ids = new List<int>();
        if (Selected.Peek() is not int primary)
        {
            return ids;
        }

        if (_multi.Peek() is { } multi && multi.Contains(primary))
        {
            foreach (var id in multi)
            {
                if (id != primary && Live(id))
                {
                    ids.Add(id);
                }
            }

            Sorting.Ints(ids);
        }

        if (Live(primary))
        {
            ids.Add(primary);
        }

        return ids;
    }

    private static int? MaxOf(HashSet<int> set)
    {
        int? max = null;
        foreach (var id in set)
        {
            max = max is int m && m > id ? m : id;
        }

        return max;
    }

    /// <summary>Selects one event alone (or nothing).</summary>
    private void SelectOnly(int? id)
    {
        if (_multi.Peek() is not null)
        {
            _multi.Value = null;
        }

        Selected.Value = id;
    }

    /// <summary>Lets go of every selected event.</summary>
    public void ClearSelection()
    {
        LinkingFrom.Value = null;
        SetSelectionMode(false);
        SelectOnly(null);
    }

    /// <summary>
    /// Selects these events (removed ones are skipped); the last becomes the primary one
    /// (<see cref="Selected"/>). Returns how many are selected.
    /// </summary>
    public int SelectMany(IEnumerable<int> ids)
    {
        var set = new HashSet<int>();
        int? last = null;
        foreach (var id in ids)
        {
            if (Live(id) && set.Add(id))
            {
                last = id;
            }
        }

        SetSelection(set, last);
        return set.Count;
    }

    private void SetSelection(HashSet<int> set, int? primary)
    {
        if (set.Count == 0 || primary is null)
        {
            SelectOnly(null);
            return;
        }

        if (set.Count == 1)
        {
            SelectOnly(primary);
        }
        else
        {
            // The set first, then the primary (often the same as before, so no second render).
            _multi.Value = set;
            Selected.Value = primary;
        }

        AnnounceSelection();
    }

    private void AnnounceSelection()
    {
        var count = SelectionCount;
        if (count > 1)
        {
            LastAction.Value = string.Create(CultureInfo.InvariantCulture, $"{TimeText.Thousands(count)} events selected. Drag one or use the arrow keys to move them all; Delete deletes them; Ctrl+C copies them.");
        }
        else if (Selected.Peek() is int id)
        {
            LastAction.Value = $"Selected “{Schedule.Events[id].Name}”.";
        }
    }

    private void ToggleSelected(int id)
    {
        var set = new HashSet<int>(SelectedIds());
        int? primary = Selected.Peek();
        if (set.Remove(id))
        {
            if (primary == id)
            {
                primary = MaxOf(set);
            }
        }
        else
        {
            set.Add(id);
            primary = id;
        }

        SetSelection(set, primary);
        if (set.Count == 0)
        {
            LastAction.Value = "Nothing selected.";
        }
    }

    /// <summary>Shift+click: the primary event, the clicked one and everything between them on that resource.</summary>
    private void SelectRangeTo(int id)
    {
        if (Selected.Peek() is not int primary || !Live(primary) || Schedule.Events[primary].ResourceId != Schedule.Events[id].ResourceId)
        {
            SelectOnly(id);
            return;
        }

        var list = Schedule.EventsOn(Schedule.Events[id].ResourceId);
        int a = -1, b = -1;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Id == primary)
            {
                a = i;
            }

            if (list[i].Id == id)
            {
                b = i;
            }
        }

        var set = new HashSet<int>(SelectedIds());
        for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++)
        {
            set.Add(list[i].Id);
        }

        SetSelection(set, id);
    }

    /// <summary>Ctrl+A: every event on the primary event's resource.</summary>
    private void SelectAllOnResource()
    {
        if (Selected.Peek() is not int primary || !Live(primary))
        {
            LastAction.Value = "Select an event first: Ctrl+A selects every event on its resource.";
            return;
        }

        var set = new HashSet<int>();
        foreach (var e in Schedule.EventsOn(Schedule.Events[primary].ResourceId))
        {
            set.Add(e.Id);
        }

        SetSelection(set, primary);
    }

    /// <summary>Shift+drag on empty space: the bars the box touches (body pixels), added to the selection with Ctrl.</summary>
    private void SelectBand(double x0, double y0, double x1, double y1, bool adding)
    {
        if (OverviewMode)
        {
            return;
        }

        var (left, right) = (Math.Min(x0, x1), Math.Max(x0, x1));
        var (top, bottom) = (Math.Min(y0, y1), Math.Max(y0, y1));
        var set = adding ? new HashSet<int>(SelectedIds()) : new HashSet<int>();
        int? last = adding ? Selected.Peek() : null;
        var from = TimeAt(left - MilestoneHalf);
        var to = TimeAt(right + MilestoneHalf);
        var m = _metrics;
        var layout = _eventLayout;
        for (var v = RowAt(top); v <= RowAt(bottom) && v < _viewRes.Length; v++)
        {
            var r = _viewRes[v];
            if (r < 0)
            {
                continue;
            }

            var lanes = Schedule.Resources[r].LaneCount;
            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                // Events the filter hides or dims are not picked.
                if (!PassesEventFilter(e))
                {
                    continue;
                }

                var (y, height) = BarY(e.LaneOn(r), lanes, layout);
                var barTop = _rowTop[v] + y;
                var x = X(e.Start);
                var (l, rr) = e.IsMilestone ? (x - MilestoneHalf, x + MilestoneHalf) : (x, Math.Max(x + 3, X(e.End)));
                if (barTop < bottom && barTop + (height == 0 ? m.Bar : height) > top && l < right && rr > left && set.Add(e.Id))
                {
                    last = e.Id;
                }
            }
        }

        SetSelection(set, last);
        if (set.Count == 0)
        {
            LastAction.Value = "The box touched no event.";
        }
    }

    /// <summary>After an edit that removed events (a delete, an undone add): nothing removed stays selected, hovered or linked.</summary>
    private void ForgetRemoved()
    {
        var kept = new HashSet<int>();
        if (_multi.Peek() is { } multi)
        {
            foreach (var id in multi)
            {
                if (Live(id))
                {
                    kept.Add(id);
                }
            }
        }

        if (_multi.Peek() is { } all && kept.Count < all.Count)
        {
            int? primary = Selected.Peek() is int p && kept.Contains(p) ? p : MaxOf(kept);
            SetSelection(kept, primary);
        }
        else if (Selected.Peek() is int id && !Live(id))
        {
            SelectOnly(null);
        }

        if (Hovered.Peek() is int h && !Live(h))
        {
            Hovered.Value = null;
        }

        if (LinkingFrom.Peek() is int f && !Live(f))
        {
            LinkingFrom.Value = null;
        }

        if (SelectedDependency.Peek() is (int from, int to) && (!Live(from) || !Live(to) || Schedule.LagOf(from, to) is null))
        {
            SelectedDependency.Value = null;
        }
    }

    // ---- several at once ------------------------------------------------------------------------------

    /// <summary>
    /// Moves every selected event by <paramref name="shift"/> in time and <paramref name="rows"/> resources
    /// (clamped so all stay on the timeline), as one undo. Each move is asked of <see cref="TimelineOptions.CanEdit"/>
    /// first: if any is refused, nothing moves.
    /// </summary>
    private bool MoveSelection(TimeSpan shift, int rows, string kind, int focus)
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            return false;
        }

        // Rows are counted among the resource rows on screen, in their view order (headers skipped);
        // an event whose row is hidden stays on its resource.
        int minRow = int.MaxValue, maxRow = 0;
        foreach (var id in ids)
        {
            var pos = PositionOf(Schedule.Events[id].ResourceId);
            if (pos >= 0)
            {
                minRow = Math.Min(minRow, pos);
                maxRow = Math.Max(maxRow, pos);
            }
        }

        rows = minRow == int.MaxValue ? 0 : Math.Min(Math.Max(rows, -minRow), _resOrder.Length - 1 - maxRow);
        var moves = new List<(int Id, DateTime? NotBefore, int Resource)>(ids.Count);
        foreach (var id in ids)
        {
            var e = Schedule.Events[id];
            moves.Add((id, e.Start + shift, ResourceSteps(e.ResourceId, rows)));
        }

        foreach (var (id, notBefore, resource) in moves)
        {
            var e = Schedule.Events[id];
            if (!Allowed(new EditRequest(EditKind.Move, id, resource, notBefore ?? e.Start, e.Work, e.Name), fromUi: true))
            {
                return false;
            }
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        // One propagation for the whole group, and one undo step.
        var changed = History.MoveMany(moves);
        AfterEdit(changed, string.Create(CultureInfo.InvariantCulture, $"Moved {moves.Count} events"), sw, kind, focus);
        return true;
    }

    /// <summary>Deletes every selected event (and their dependencies) as one undo. Returns how many were deleted.</summary>
    public int DeleteSelection() => DeleteSelectionCore(fromUi: false);

    private int DeleteSelectionCore(bool fromUi)
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            return 0;
        }

        if (ids.Count == 1)
        {
            return DeleteCore(ids[0], fromUi) ? 1 : 0;
        }

        foreach (var id in ids)
        {
            var e = Schedule.Events[id];
            if (!Allowed(new EditRequest(EditKind.Delete, id, e.ResourceId, e.Start, e.Work, e.Name), fromUi))
            {
                return 0;
            }
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = new HashSet<int>();
        using (History.Batch(string.Create(CultureInfo.InvariantCulture, $"Delete {ids.Count} events")))
        {
            foreach (var id in ids)
            {
                changed.UnionWith(History.RemoveEvent(id));
            }
        }

        ForgetRemoved();
        AfterEdit(changed, string.Create(CultureInfo.InvariantCulture, $"Deleted {ids.Count} events (Ctrl+Z brings them back)"), sw, "edit");
        return ids.Count;
    }

    // ---- the clipboard (the timeline's own, not the system's) ---------------------------------------------

    private sealed class ClipEvent(int source, string name, int rowOffset, TimeSpan offset, TimeSpan work, double done)
    {
        public int Source { get; } = source;

        public string Name { get; } = name;

        public int RowOffset { get; } = rowOffset;

        public TimeSpan Offset { get; } = offset;

        public TimeSpan Work { get; } = work;

        public double Done { get; } = done;

        // Where a paste puts it.
        public int Resource { get; set; }

        public DateTime NotBefore { get; set; }
    }

    private sealed class Clip(List<ClipEvent> events, List<Dependency> links, int resource, DateTime earliest, int primary)
    {
        public List<ClipEvent> Events { get; } = events;

        public List<Dependency> Links { get; } = links;

        public int Resource { get; } = resource;

        public DateTime Earliest { get; } = earliest;

        public int Primary { get; } = primary;
    }

    private Clip? _clipboard;

    /// <summary>Whether <see cref="Paste"/> has something to paste.</summary>
    public bool CanPaste => _clipboard is not null;

    /// <summary>
    /// Copies the selected events, and the dependencies among them with their lags, to the timeline's own
    /// clipboard (not the system's). Returns how many were copied.
    /// </summary>
    public int Copy()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            LastAction.Value = "Select events to copy first.";
            return 0;
        }

        var primary = Schedule.Events[ids[^1]];
        var earliest = DateTime.MaxValue;
        foreach (var id in ids)
        {
            earliest = Schedule.Events[id].Start < earliest ? Schedule.Events[id].Start : earliest;
        }

        var inside = new HashSet<int>(ids);
        var events = new List<ClipEvent>(ids.Count);
        var links = new List<Dependency>();
        foreach (var id in ids)
        {
            var e = Schedule.Events[id];
            var rowOffset = PositionOf(e.ResourceId) >= 0 && PositionOf(primary.ResourceId) >= 0
                ? PositionOf(e.ResourceId) - PositionOf(primary.ResourceId)
                : e.ResourceId - primary.ResourceId;
            events.Add(new ClipEvent(id, e.Name, rowOffset, e.Start - earliest, e.Work, e.PercentDone));
            foreach (var d in Schedule.SuccessorsOf(id))
            {
                if (inside.Contains(d.To))
                {
                    links.Add(d);
                }
            }
        }

        _clipboard = new Clip(events, links, primary.ResourceId, earliest, primary.Id);
        LastAction.Value = ids.Count == 1
            ? $"Copied “{primary.Name}”: Ctrl+V pastes it under the pointer."
            : string.Create(CultureInfo.InvariantCulture, $"Copied {ids.Count} events and {links.Count} links among them: Ctrl+V pastes them under the pointer.");
        return ids.Count;
    }

    /// <summary><see cref="Copy"/>, then <see cref="DeleteSelection"/>. Returns how many were cut.</summary>
    public int Cut() => CutCore(fromUi: false);

    private int CutCore(bool fromUi)
    {
        var count = Copy();
        if (count == 0)
        {
            return 0;
        }

        var deleted = DeleteSelectionCore(fromUi);
        if (deleted > 0)
        {
            LastAction.Value = string.Create(CultureInfo.InvariantCulture, $"Cut {deleted} event{(deleted == 1 ? "" : "s")}: Ctrl+V pastes {(deleted == 1 ? "it" : "them")} under the pointer.");
        }

        return deleted;
    }

    /// <summary>
    /// Pastes copies of what was copied: the earliest starts at <paramref name="start"/>, the primary one on
    /// <paramref name="resourceId"/> and the others on the same rows relative to it (clamped), with the same
    /// names, work, progress and the dependencies among them. One undo; the copies are selected.
    /// </summary>
    /// <returns>The new events' ids (empty when there is nothing to paste or while read-only).</returns>
    public IReadOnlyList<int> Paste(int resourceId, DateTime start) => PasteCore(resourceId, start, fromUi: false);

    private void PasteAtPointer(double? x, double? y)
    {
        if (_clipboard is not { } clip)
        {
            LastAction.Value = "Nothing to paste: Ctrl+C copies the selected events.";
            return;
        }

        if (x is double bx && y is double by && !OverviewMode)
        {
            // Over a group header: onto the first resource below it.
            var v = RowAt(by);
            while (v < _viewRes.Length && _viewRes[v] < 0)
            {
                v++;
            }

            if (v < _viewRes.Length)
            {
                PasteCore(_viewRes[v], SnapTime(bx), fromUi: true);
            }

            return;
        }

        // The pointer is elsewhere: one snap step after the primary event, on its resource.
        var step = TimeSpan.FromMinutes(SnapMinutes);
        if (Selected.Peek() is int primary && Live(primary))
        {
            var e = Schedule.Events[primary];
            PasteCore(e.ResourceId, e.Start + step, fromUi: true);
        }
        else
        {
            PasteCore(clip.Resource, clip.Earliest + step, fromUi: true);
        }
    }

    private DateTime SnapTime(double x)
    {
        var snap = Snap;
        if (_fold is not null)
        {
            return _fold.Snapped(TimeAt(x), snap);
        }

        return Origin + TimeSpan.FromMinutes(Math.Round(x / _pph * 60 / snap) * snap);
    }

    private IReadOnlyList<int> PasteCore(int resourceId, DateTime start, bool fromUi)
    {
        if (_clipboard is not { } clip)
        {
            return Array.Empty<int>();
        }

        var last = Schedule.Resources.Count - 1;
        var placed = clip.Events;
        foreach (var c in placed)
        {
            // Rows apart as they were on screen (among the rows shown), else by resource order.
            c.Resource = PositionOf(resourceId) >= 0 ? ResourceSteps(resourceId, c.RowOffset) : Math.Min(Math.Max(resourceId + c.RowOffset, 0), last);
            c.NotBefore = start + c.Offset;
            if (!Allowed(new EditRequest(EditKind.Create, null, c.Resource, c.NotBefore, c.Work, c.Name), fromUi))
            {
                return Array.Empty<int>();
            }
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var map = new Dictionary<int, int>();
        var changed = new HashSet<int>();
        using (History.Batch(string.Create(CultureInfo.InvariantCulture, $"Paste {placed.Count} event{(placed.Count == 1 ? "" : "s")}")))
        {
            foreach (var c in placed)
            {
                var e = History.AddEvent(c.Name, c.Resource, c.Work, c.NotBefore);
                if (c.Done > 0)
                {
                    History.SetPercentDone(e.Id, c.Done);
                }

                map[c.Source] = e.Id;
                changed.Add(e.Id);
            }

            foreach (var d in clip.Links)
            {
                changed.UnionWith(History.AddDependency(map[d.From], map[d.To], d.Lag, d.Type));
            }
        }

        var ids = new List<int>(placed.Count);
        foreach (var c in placed)
        {
            ids.Add(map[c.Source]);
        }

        SetSelection(new HashSet<int>(ids), map[clip.Primary]);
        AfterEdit(changed, string.Create(CultureInfo.InvariantCulture,
            $"Pasted {ids.Count} event{(ids.Count == 1 ? "" : "s")}{(clip.Links.Count > 0 ? $" and {clip.Links.Count} link{(clip.Links.Count == 1 ? "" : "s")}" : "")} on {Schedule.Resources[Math.Min(Math.Max(resourceId, 0), last)].Name} (one Ctrl+Z takes {(ids.Count == 1 ? "it" : "them")} away)"), sw, "edit", map[clip.Primary]);
        return ids;
    }

    // ---- progress, milestones and the editor's edit ------------------------------------------------

    /// <summary>Sets how much of an event is done (0 to 1, clamped) from code. Undoable. Returns whether it changed.</summary>
    public bool SetPercentDone(int eventId, double percentDone) => SetPercentDoneCore(eventId, percentDone, fromUi: false);

    private bool SetPercentDoneCore(int eventId, double percentDone, bool fromUi)
    {
        if (!Live(eventId) || Schedule.Events[eventId].IsMilestone)
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        var value = Math.Min(Math.Max(double.IsNaN(percentDone) ? 0 : percentDone, 0), 1);
        if (Math.Abs(value - e.PercentDone) < 1e-9)
        {
            return false;
        }

        if (!Allowed(new EditRequest(EditKind.Progress, eventId, e.ResourceId, e.Start, e.Work, e.Name) { PercentDone = value }, fromUi))
        {
            return false;
        }

        var sw = Stopwatch.StartNew();
        History.SetPercentDone(eventId, value);
        AfterEdit(new[] { eventId }, string.Create(CultureInfo.InvariantCulture, $"“{e.Name}” is {TimeText.Num(value * 100, 0)}% done"), sw, "edit");
        return true;
    }

    /// <summary>Alt+click on empty space: a milestone at the snapped time under the pointer.</summary>
    private void CreateMilestoneAt(double x, double y)
    {
        if (OverviewMode)
        {
            return;
        }

        if (ResourceAt(y) is int resource)
        {
            CreateCore(resource, SnapTime(x), TimeSpan.Zero, "Milestone", fromUi: true);
        }
    }

    /// <summary>
    /// Changes several things about an event at once, as ONE undo step, for a host's editor: each argument
    /// left null stays as it is. <paramref name="asSoonAsPossible"/> takes its "not before" away (it starts as
    /// soon as its predecessors allow); <paramref name="work"/> zero makes it a milestone. From code: not
    /// asked of <see cref="TimelineOptions.CanEdit"/>; refused while read-only.
    /// </summary>
    /// <returns>Whether anything changed.</returns>
    public bool Edit(int eventId, string? name = null, DateTime? notBefore = null, int? resourceId = null, TimeSpan? work = null, double? percentDone = null, bool asSoonAsPossible = false)
    {
        if (!Live(eventId))
        {
            return false;
        }

        if (ReadOnly.Peek())
        {
            LastAction.Value = "The timeline is read-only: nothing can be changed.";
            return false;
        }

        var e = Schedule.Events[eventId];
        var newName = name?.Trim() is { Length: > 0 } n ? n : e.Name;
        var newNotBefore = asSoonAsPossible ? null : notBefore ?? e.NotBefore;
        var newResource = resourceId ?? e.ResourceId;
        var newWork = work is { } w && w >= TimeSpan.Zero ? w : e.Work;
        var newDone = percentDone is double p ? Math.Min(Math.Max(double.IsNaN(p) ? 0 : p, 0), 1) : e.PercentDone;
        var moves = newNotBefore != e.NotBefore || newResource != e.ResourceId || newWork != e.Work;
        var renames = newName != e.Name;
        var progresses = Math.Abs(newDone - e.PercentDone) > 1e-9 && newWork > TimeSpan.Zero;
        if (!moves && !renames && !progresses)
        {
            return false;
        }

        var oldName = e.Name;
        BeginEdit();
        var sw = Stopwatch.StartNew();
        IReadOnlyCollection<int> changed = new[] { eventId };
        using (History.Batch("Edit " + oldName))
        {
            if (moves)
            {
                changed = History.Update(eventId, newNotBefore, newResource, newWork, "Edit " + oldName);
            }

            if (renames)
            {
                History.Rename(eventId, newName);
            }

            if (progresses)
            {
                History.SetPercentDone(eventId, newDone);
            }
        }

        AfterEdit(changed, $"Edited “{newName}”", sw, "edit", eventId);
        return true;
    }
}
