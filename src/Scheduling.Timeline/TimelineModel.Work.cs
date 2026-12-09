using System.Diagnostics;
using System.Globalization;

namespace Scheduling.Timeline;

// 0.6 part 2: events on several resources (units, effort-driven), split events, buffers, priorities and levelling
// options. Each edit is one undo step, rescheduled and animated like a drop.
public sealed partial class TimelineModel
{
    /// <summary>
    /// Assigns an event to another resource as well, with <paramref name="units"/> of it (1 is full time): it gets a bar
    /// on that row, which moves with it. One undo. False if it is there already or the edit is not allowed.
    /// </summary>
    public bool AddAssignment(int eventId, int resourceId, double units = 1)
    {
        if (!Live(eventId) || (uint)resourceId >= (uint)Schedule.Resources.Count || Schedule.Events[eventId].IsAssignedTo(resourceId))
        {
            return false;
        }

        return EventEdit(eventId, 0, resourceId, units, $"“{Schedule.Events[eventId].Name}” is on {Schedule.Resources[resourceId].Name} too");
    }

    /// <summary>Takes an event off one of its resources (off its primary one, the next becomes primary). One undo.</summary>
    public bool RemoveAssignment(int eventId, int resourceId)
    {
        if (!Live(eventId) || !Schedule.Events[eventId].IsAssignedTo(resourceId) || Schedule.Events[eventId].AssignmentCount < 2)
        {
            return false;
        }

        return EventEdit(eventId, 1, resourceId, 0, $"“{Schedule.Events[eventId].Name}” is off {Schedule.Resources[resourceId].Name}");
    }

    /// <summary>Changes how much of one of its resources an event takes (1 is full time). One undo.</summary>
    public bool SetUnits(int eventId, int resourceId, double units)
    {
        if (!Live(eventId) || !Schedule.Events[eventId].IsAssignedTo(resourceId) || !(units > 0 && units <= 100))
        {
            return false;
        }

        return EventEdit(eventId, 2, resourceId, units, string.Create(CultureInfo.InvariantCulture, $"“{Schedule.Events[eventId].Name}” takes {TimeText.Num(units * 100, 0)}% of {Schedule.Resources[resourceId].Name}"));
    }

    /// <summary>Moves one of an event's assignments to another resource, the others staying (what dropping one of its bars on another row does). One undo.</summary>
    public bool Reassign(int eventId, int fromResourceId, int toResourceId)
    {
        if (!Live(eventId) || (uint)toResourceId >= (uint)Schedule.Resources.Count || !Schedule.Events[eventId].IsAssignedTo(fromResourceId) || Schedule.Events[eventId].IsAssignedTo(toResourceId))
        {
            return false;
        }

        return EventEdit(eventId, 3, fromResourceId, toResourceId, $"“{Schedule.Events[eventId].Name}”: {Schedule.Resources[fromResourceId].Name} → {Schedule.Resources[toResourceId].Name}");
    }

    /// <summary>Effort-driven or not: with it, the work is shared, so a second full-time resource halves the time. One undo.</summary>
    public bool SetEffortDriven(int eventId, bool effortDriven) =>
        Live(eventId) && EventEdit(eventId, 4, effortDriven ? 1 : 0, 0, $"“{Schedule.Events[eventId].Name}” is {(effortDriven ? "effort-driven" : "a fixed duration")}");

    /// <summary>
    /// Splits an event at <paramref name="at"/> (inside it): it pauses there for <paramref name="gap"/> of working time,
    /// free time on its rows. One undo. False if the time is not inside its work.
    /// </summary>
    public bool Split(int eventId, DateTime at, TimeSpan gap)
    {
        if (!Live(eventId) || gap <= TimeSpan.Zero || Schedule.Events[eventId] is var e && (e.IsMilestone || at <= e.Start || at >= e.End))
        {
            return false;
        }

        _splitAt = at;
        _splitGap = gap;
        return EventEdit(eventId, 5, 0, 0, $"Split “{e.Name}” at {TimeText.DateAndTime(at)}");
    }

    /// <summary>Joins a split event's parts again: one piece, no pauses. One undo.</summary>
    public bool Join(int eventId) =>
        Live(eventId) && Schedule.Events[eventId].Splits.Count > 0 && EventEdit(eventId, 6, 0, 0, $"“{Schedule.Events[eventId].Name}” is one piece again");

    /// <summary>Working time kept free before and after an event on its rows (set-up, clean-up): thin hatched tails. One undo.</summary>
    public bool SetBuffers(int eventId, TimeSpan before, TimeSpan after)
    {
        if (!Live(eventId) || before < TimeSpan.Zero || after < TimeSpan.Zero)
        {
            return false;
        }

        _splitAt = default;
        _splitGap = before;
        _bufferAfter = after;
        return EventEdit(eventId, 7, 0, 0, string.Create(CultureInfo.InvariantCulture, $"“{Schedule.Events[eventId].Name}”: {TimeText.Num(before.TotalHours)} h before, {TimeText.Num(after.TotalHours)} h after"));
    }

    /// <summary>An event's priority, 0 to 1,000 (500 by default): levelling with priorities books the higher first. One undo.</summary>
    public bool SetPriority(int eventId, int priority) =>
        Live(eventId) && priority is >= 0 and <= 1000
        && EventEdit(eventId, 8, priority, 0, string.Create(CultureInfo.InvariantCulture, $"“{Schedule.Events[eventId].Name}” has priority {priority}"));

    private DateTime _splitAt;
    private TimeSpan _splitGap, _bufferAfter;

    /// <summary>One of the edits above, by number (a switch rather than a lambda each: less code in the download).</summary>
    private bool EventEdit(int eventId, int what, int a, double b, string done)
    {
        if (!Allowed(EditOf(EditKind.Move, eventId), fromUi: false))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        IReadOnlyCollection<int> changed;
        try
        {
            changed = what switch
            {
                0 => History.AddAssignment(eventId, a, b),
                1 => History.RemoveAssignment(eventId, a),
                2 => History.SetUnits(eventId, a, b),
                3 => History.Reassign(eventId, a, (int)b),
                4 => History.SetEffortDriven(eventId, a == 1),
                5 => History.Split(eventId, _splitAt, _splitGap),
                6 => History.SetSplits(eventId, null),
                7 => History.SetBuffers(eventId, _splitGap, _bufferAfter),
                _ => History.SetPriority(eventId, a),
            };
        }
        catch (InvalidOperationException ex)
        {
            LastAction.Value = ex.Message;
            return false;
        }
        catch (ArgumentException ex)
        {
            LastAction.Value = ex.Message;
            return false;
        }

        AfterEdit(changed, done, sw, "edit", eventId);
        return true;
    }

    /// <summary>
    /// Levels with options (<see cref="LevelOptions"/>): only some dates, resources or events move; priorities; splits
    /// allowed; a longest delay. One undo. Returns what moved and by how much (null when read-only).
    /// </summary>
    public LevelResult? Level(LevelOptions options)
    {
        if (ReadOnly.Peek())
        {
            LastAction.Value = "The timeline is read-only: nothing can be changed.";
            return null;
        }

        var sw = Stopwatch.StartNew();
        var endBefore = Schedule.ProjectEnd;
        BeginEdit();
        var result = History.Level(options);
        var split = 0;
        foreach (var m in result.Moves)
        {
            split += m.Split ? 1 : 0;
        }

        var what = result.Moves.Count == 0
            ? "Nothing to level with these options"
            : string.Create(CultureInfo.InvariantCulture,
                $"Levelled: {TimeText.Thousands(result.Moves.Count)} moved{(split > 0 ? ", " + TimeText.Int(split) + " split" : "")}; the project ends {TimeText.DateAndTime(Schedule.ProjectEnd)} (was {TimeText.DateAndTime(endBefore)})");
        AfterEdit(result.Delayed, what, sw, "level");
        return result;
    }

    /// <summary>Says why an edit was refused, and shakes the bar.</summary>
    private void Refuse(int eventId, string why)
    {
        LastAction.Value = why;
        TimelineJs.Shake(eventId);
    }

    /// <summary>
    /// The work that makes an event <paramref name="span"/> long from start to end (what dragging its end means):
    /// its pauses left out, and times its units when it is effort-driven.
    /// </summary>
    private TimeSpan WorkFor(ScheduledEvent e, TimeSpan span)
    {
        if (e.SegmentCount == 1 && !e.EffortDriven)
        {
            return span;
        }

        var pauses = Schedule.CalendarOf(e).WorkBetween(e.Start, e.End) - e.Duration;
        var duration = span - pauses;
        if (duration < TimeSpan.FromMinutes(1))
        {
            duration = TimeSpan.FromMinutes(1);
        }

        return e.EffortDriven ? TimeSpan.FromMinutes(Math.Round(duration.TotalMinutes * e.TotalUnits)) : duration;
    }

    /// <summary>
    /// The bar of an event on one of its other rows was dropped: along in time, the whole event moves (every bar of
    /// it); onto another row, only this assignment goes there. One undo for both.
    /// </summary>
    private void DropAssist(ScheduledEvent e, int onRow, TimeSpan shift, double dy)
    {
        var target = MiddleY(e, onRow) is var middle and >= 0 ? ResourceAt(middle + dy) ?? onRow : onRow;
        if (target != onRow && e.IsAssignedTo(target))
        {
            Refuse(e.Id, "“" + e.Name + "” is on " + Schedule.Resources[target].Name + " already");
            return;
        }

        if ((shift != TimeSpan.Zero || target != onRow) && Allowed(new EditRequest(EditKind.Move, e.Id, target, e.Start + shift, e.Work, e.Name), fromUi: true))
        {
            BeginEdit();
            var sw = Stopwatch.StartNew();
            var changed = History.Reassign(e.Id, onRow, target, shift == TimeSpan.Zero ? null : e.Start + shift);
            AfterEdit(changed, "Moved “" + e.Name + "” on " + Schedule.Resources[target].Name, sw, "drop", e.Id);
        }
    }

    /// <summary>
    /// Part <paramref name="part"/> of a split event was dragged by <paramref name="shift"/>: the pause before it gets
    /// longer or shorter, the parts after it go along; let go on the part before it, the two join. (Part 0 drags the
    /// whole event, as Drop does.)
    /// </summary>
    private void MovePart(ScheduledEvent e, int part, TimeSpan shift)
    {
        var eventId = e.Id;
        if (part >= e.SegmentCount || shift == TimeSpan.Zero || !Allowed(new EditRequest(EditKind.Move, eventId, e.ResourceId, e.Start, e.Work, e.Name), fromUi: true))
        {
            return;
        }

        // The pauses that make parts, in order (one per part after the first), and the one before this part.
        var splits = new EventSplit[e.SegmentCount - 1];
        var duration = e.Duration;
        var done = TimeSpan.Zero;
        var n = 0;
        foreach (var s in e.Splits)
        {
            if (s.Offset > done && s.Offset < duration && n < splits.Length)
            {
                splits[n++] = s;
                done = s.Offset;
            }
        }

        var calendar = Schedule.CalendarOf(e);
        var before = e.SegmentEnd(part - 1);
        var start = calendar.NextWorkingInstant(e.SegmentStart(part) + shift);
        var gap = start <= before ? TimeSpan.Zero : calendar.WorkBetween(before, start);
        // No pause left: the two parts join (an empty pause counts for nothing).
        splits[part - 1] = new EventSplit(splits[part - 1].Offset, gap);
        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.SetSplits(eventId, splits, "Move part of " + e.Name);
        AfterEdit(changed, gap == TimeSpan.Zero ? "Joined two parts of “" + e.Name + "”" : "Moved part " + TimeText.Int(part + 1) + " of “" + e.Name + "”", sw, "drop", eventId);
    }
}
