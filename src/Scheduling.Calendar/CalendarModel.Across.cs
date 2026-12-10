using Scheduling.Timeline;

namespace Scheduling.Calendar;

// 0.8.0 part 2: an event carried between this calendar and a TimelineView of the same model (CalendarOptions.DragWithTimeline).
// external.mjs (Scheduling.Sources) carries it: its card, the finger's touch events, edge scrolling. calendar.mjs is the
// surface it asks: over the calendar the place is a grid slot, a strip day or a month day; over the timeline a row and a time
// in its body. C# answers each new place at once with whether it may go there ("xq": a refusal is drawn refused and the
// status line says why) and makes the move on the drop ("xd"): one move through the timeline's own routes, one undo.
public sealed partial class CalendarModel
{
    private string _acrossSaid = "";

    // Where a carried event would go: its "not before", its resource, and the day for the all-day strip (null: a timed move).
    private (DateTime Start, int Resource, DateTime? AllDay)? AcrossTarget(CalendarLayoutResult layout, string[] p, ScheduledEvent e)
    {
        if (p[1] == "t")
        {
            if (Timeline.ResourceAt(Math.Max(0, Num(p[4]))) is not int resource || !LiveResource(resource))
            {
                return null;
            }

            return (Timeline.SnappedTimeAt(Num(p[3])), resource, null);
        }

        if (p.Length < 6)
        {
            return null;
        }

        var a = Int(p[4]);
        switch (p[3])
        {
            case "g" when TimeAtSlot(layout, a, Num(p[5])) is DateTime at:
                // A resource column says whose it becomes; otherwise it stays on its own row.
                var to = a >= 0 && a < layout.ColumnResources.Length && LiveResource(layout.ColumnResources[a]) ? layout.ColumnResources[a] : e.ResourceId;
                return (at, to, null);
            case "s" when a >= 0 && a < layout.Columns.Count:
                var day = layout.Columns[a].Date;
                var strip = a < layout.ColumnResources.Length && LiveResource(layout.ColumnResources[a]) ? layout.ColumnResources[a] : e.ResourceId;
                return (Back(DayWork(Schedule.Resources[strip].Calendar ?? Schedule.Calendar, day).First), strip, day);
            case "d" when DayAt(layout, a) is DateTime d:
                // A day of the month: the same time of day on that day.
                return (Back(d + Shown(e.Start).TimeOfDay), e.ResourceId, null);
            default:
                return null;
        }
    }

    // Why the event may not start at start on resource (as the drop would be refused), or null. The flags and CanEdit as the
    // timeline asks them, the valid range as the calendar does, and its area (ConstrainTo) where the engine would put it.
    internal string? AcrossRefusal(ScheduledEvent e, DateTime start, int resource)
    {
        if (Timeline.ReadOnly.Peek())
        {
            return Timeline.T(TimelineText.ReadOnly);
        }

        var request = new EditRequest(EditKind.Move, e.Id, resource, start, e.Work, e.Name);
        if (Timeline._rules.LockedOut(request, e) is { } locked)
        {
            return locked;
        }

        if (OutsideValid(Shown(start).Date))
        {
            return Fill(CalendarText.OutsideRange, Timeline.When(start));
        }

        if (e.ConstrainTo is { } area)
        {
            var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
            var from = calendar.NextWorkingInstant(start);
            var end = e.Work > TimeSpan.Zero ? calendar.AddWork(from, e.Work) : from;
            if (!area.Allows(from, end, resource))
            {
                return Timeline.F(TimelineText.MustStay, e.Name, Timeline._rules.AreaText(area));
            }
        }

        if (Timeline.Options.CanEdit is { } canEdit && !canEdit(request))
        {
            return Timeline.F(TimelineText.NotAllowed, Timeline.F(TimelineText.DescMove, e.Name, Schedule.Resources[resource].Name));
        }

        return null;
    }

    // "xq": "ok" or "no", then over the timeline the row and the bar it would make ("top:height:x:width"), over the calendar
    // the minutes its block would take. A refusal's reason goes to the status line (once for each new reason).
    private string AcrossAsk(CalendarLayoutResult layout, string[] p)
    {
        var id = Int(p[2]);
        if (!Live(id) || AcrossTarget(layout, p, Schedule.Events[id]) is not { } target)
        {
            return "none";
        }

        var e = Schedule.Events[id];
        var why = AcrossRefusal(e, target.Start, target.Resource);
        if (why is not null && why != _acrossSaid)
        {
            _acrossSaid = why;
            Status.Value = why;
        }

        var verdict = why is null ? "ok:" : "no:";
        if (p[1] == "t")
        {
            // Where it would really be: the engine starts it at the next working instant of the row's calendar.
            var calendar = Schedule.Resources[target.Resource].Calendar ?? Schedule.Calendar;
            var start = calendar.NextWorkingInstant(target.Start);
            var x0 = (int)Math.Round(Timeline.X(start));
            var x1 = (int)Math.Round(Timeline.X(e.Work > TimeSpan.Zero ? calendar.AddWork(start, e.Work) : start));
            var (top, height) = Timeline.RowBounds(target.Resource);
            return verdict + TimeText.Int(top) + ":" + TimeText.Int(height) + ":" + TimeText.Int(x0) + ":" + TimeText.Int(Math.Max(x1 - x0, 8));
        }

        var minutes = (int)Math.Min(24 * 60, Math.Max(Snap, (e.End - e.Start).TotalMinutes));
        return verdict + TimeText.Int(minutes);
    }

    // "xd": the move, through the routes a drag in the calendar takes (one undo), or the refusal said and shaken.
    private void AcrossDrop(CalendarLayoutResult layout, string[] p)
    {
        _acrossSaid = "";
        var id = Int(p[2]);
        if (!Live(id) || AcrossTarget(layout, p, Schedule.Events[id]) is not { } target)
        {
            return;
        }

        var e = Schedule.Events[id];
        var touch = p[^1] == "1";
        var toTimeline = p[1] == "t";
        if (AcrossRefusal(e, target.Start, target.Resource) is { } why)
        {
            Status.Value = why;
            Timeline.LastAction.Value = why;
            Shake(id);
            Options.OnDragAcross?.Invoke(new DragAcrossArgs(id, e.Name, toTimeline, target.Start, target.Resource, touch, false, why));
            return;
        }

        var before = Timeline.History.Recorded;
        var moved = target.AllDay is DateTime day
            ? AllDay(id, day, fromUi: true) && (target.Resource == e.ResourceId || MoveToResource(id, e.Start, e.ResourceId, target.Resource))
            : target.Resource != e.ResourceId
                ? MoveToResource(id, target.Start, e.ResourceId, target.Resource)
                : Move(id, target.Start, fromUi: true);
        if (target.AllDay is not null && target.Resource != e.ResourceId && Timeline.History.Recorded - before == 2)
        {
            // Into another resource's strip: made all day and moved there, one step.
            Timeline.History.JoinLast(2, "Move " + e.Name);
        }

        Options.OnDragAcross?.Invoke(new DragAcrossArgs(id, e.Name, toTimeline, target.Start, target.Resource, touch, moved, moved ? null : Status.Peek()));
    }
}
