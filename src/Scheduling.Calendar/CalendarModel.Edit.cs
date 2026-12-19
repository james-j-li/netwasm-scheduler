using System.Diagnostics;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

// 0.8.0: editing from the calendar. Every edit goes through the timeline's own routes (MoveCore, SetWorkCore, SetStartCore,
// CreateCore, DeleteCore...) with fromUi: true, so read-only, the per-event flags, CanEdit, the rule checks (no overlap, the
// event's area), the conflict prompts, the recurring-edit question and the undo history are the timeline's, unchanged. The
// engine schedules by work on a calendar; the calendar turns a drop into the engine's terms:
//   - a block moved: its "not before" is where it was dropped (the engine starts it at the next working instant);
//   - its bottom edge: the work between its start and where the edge was dropped (the end lands there, or, past the
//     working time, where the working time ends, and the status line says so);
//   - its top edge: the start moves and the end stays (TimelineModel.SetStart);
//   - into the all-day strip: it starts at the day's first working instant with a working day's work; out of it into the
//     grid: it starts where it was dropped with an hour of work. Each is one edit (EditHistory.Update): one undo.
public sealed partial class CalendarModel
{
#if NETWASM
    private static int s_instances;

    /// <summary>Unique on the page: calendar.mjs finds this calendar's element by it (data-cal).</summary>
    internal string InstanceKey { get; } = "cal" + TimeText.Int(Interlocked.Increment(ref s_instances));
#else
    // 0.10.0: one count per server render (NwUi's RenderLocal), as TimelineModel.InstanceKey.
    private static readonly NetWasm.UI.RenderLocal<int[]> s_instances = new(() => new int[1]);

    /// <summary>Unique on the page: calendar.mjs finds this calendar's element by it (data-cal).</summary>
    internal string InstanceKey { get; } = "cal" + TimeText.Int(++s_instances.Value[0]);
#endif

    private int _enterArmed = -1;
    private DragArgs? _drag;
    private long _dragRecorded;
    private int? _hovered;
    private SelectArgs? _range;

    // ---- edits from code ---------------------------------------------------------------------------------------------

    /// <summary>Moves an event to start at <paramref name="start"/> (not before it: the next working instant), keeping its work. One undo.</summary>
    public bool MoveTo(int eventId, DateTime start) => Live(eventId) && Move(eventId, start, fromUi: false);

    /// <summary>Changes an event's work so that it ends at <paramref name="end"/> (or where its working time ends before that). One undo.</summary>
    public bool ResizeTo(int eventId, DateTime end) => Live(eventId) && Resize(eventId, end, fromUi: false);

    /// <summary>Makes an event take a whole working day, <paramref name="day"/> (display date). One undo.</summary>
    public bool MakeAllDay(int eventId, DateTime day) => Live(eventId) && AllDay(eventId, day.Date, fromUi: false);

    /// <summary>Adds an event from <paramref name="start"/> to <paramref name="end"/> (the work between them on the resource's calendar). Returns its id.</summary>
    public int? Create(DateTime start, DateTime end, int? resourceId = null, string? name = null) =>
        CreateRange(start, end, resourceId ?? DefaultResource, name, fromUi: false);

    private bool Live(int id) => Timeline.Live(id);

    // ---- the edits ---------------------------------------------------------------------------------------------------

    private bool Move(int id, DateTime start, bool fromUi)
    {
        var e = Schedule.Events[id];
        if (!AllowedDay(id, start))
        {
            return false;
        }

        var ok = Timeline.MoveCore(id, start, e.ResourceId, fromUi, fromUi ? "drop" : "edit");
        Said(id, ok, () => Fill(CalendarText.MovedTo, e.Name, Timeline.When(e.Start)));
        return ok;
    }

    private bool Resize(int id, DateTime end, bool fromUi)
    {
        var e = Schedule.Events[id];
        var calendar = Schedule.CalendarOf(e);
        if (end <= e.Start)
        {
            end = e.Start.AddMinutes(Snap);
        }

        var work = SnapWork(Timeline.WorkFor(e, calendar.WorkBetween(e.Start, end)));
        var ok = Timeline.SetWorkCore(id, work, fromUi, fromUi ? "drop" : "edit", TimelineText.ResizedTo);
        Said(id, ok, () => Math.Abs((e.End - end).TotalMinutes) >= 1
            ? Fill(CalendarText.EndMoved, e.Name, Timeline.When(e.End))
            : Fill(CalendarText.EndsAt, e.Name, Timeline.When(e.End)));
        return ok;
    }

    private bool ResizeStart(int id, DateTime start, bool fromUi)
    {
        var e = Schedule.Events[id];
        if (start >= e.End)
        {
            start = e.End.AddMinutes(-Snap);
        }

        var ok = Timeline.SetStartCore(id, start, fromUi, fromUi ? "drop" : "edit");
        Said(id, ok, () => Fill(CalendarText.MovedTo, e.Name, Timeline.When(e.Start)));
        return ok;
    }

    // A whole working day: from the day's first working instant, a working day's work (one edit, one undo).
    private bool AllDay(int id, DateTime day, bool fromUi)
    {
        var e = Schedule.Events[id];
        var calendar = Schedule.CalendarOf(e);
        var (first, last) = DayWork(calendar, day);
        var start = Back(first);
        var work = calendar.WorkBetween(start, Back(last));
        if (work <= TimeSpan.Zero)
        {
            work = calendar.WorkPerDay;
        }

        return Update(id, start, Timeline.WorkFor(e, work), fromUi, () => Fill(CalendarText.MadeAllDay, e.Name, Locale.DayMonth(Shown(e.Start))));
    }

    // Out of the all-day strip into the grid: it starts where dropped, with an hour of work (one edit).
    private bool Timed(int id, DateTime start, bool fromUi)
    {
        var e = Schedule.Events[id];
        return Update(id, start, TimeSpan.FromHours(1), fromUi, () => Fill(CalendarText.MovedTo, e.Name, Timeline.When(e.Start)));
    }

    private bool Update(int id, DateTime start, TimeSpan work, bool fromUi, Func<string> said)
    {
        var e = Schedule.Events[id];
        if (!AllowedDay(id, start) || !Timeline.Allowed(new EditRequest(EditKind.Move, id, e.ResourceId, start, work, e.Name), fromUi))
        {
            Shake(id);
            return false;
        }

        Timeline.BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.Update(id, start, e.ResourceId, work, "Move " + e.Name);
        Timeline.AfterEdit(changed, said(), sw, fromUi ? "drop" : "edit", id);
        Said(id, true, said);
        return true;
    }

    private int? CreateRange(DateTime start, DateTime end, int resourceId, string? name, bool fromUi)
    {
        if (end < start)
        {
            (start, end) = (end, start);
        }

        if (OutsideValid(Shown(start).Date))
        {
            Status.Value = Fill(CalendarText.OutsideRange, Timeline.When(start));
            return null;
        }

        var calendar = Schedule.Resources[resourceId].Calendar ?? Schedule.Calendar;
        var work = calendar.WorkBetween(start, end);
        if (work < TimeSpan.FromMinutes(Snap))
        {
            work = end - start >= TimeSpan.FromMinutes(Snap) ? SnapWork(end - start) : TimeSpan.FromMinutes(Math.Max(Snap, Options.SlotMinutes));
        }

        return Timeline.CreateCore(resourceId, start, SnapWork(work), name ?? Timeline.T(TimelineText.NewEvent), fromUi);
    }

    // The valid range refuses a day outside it.
    private bool AllowedDay(int id, DateTime start)
    {
        if (!OutsideValid(Shown(start).Date))
        {
            return true;
        }

        Status.Value = Fill(CalendarText.OutsideRange, Timeline.When(start));
        Timeline.LastAction.Value = Status.Peek();
        Shake(id);
        return false;
    }

    // After an edit the timeline said what it did, with timings: the calendar says it in its own words.
    private void Said(int id, bool ok, Func<string> what)
    {
        if (ok && !Timeline.LastAction.Peek().StartsWith(Timeline.T(TimelineText.NotAllowed).Split('{')[0], StringComparison.Ordinal))
        {
            Timeline.LastAction.Value = what();
        }
        else if (!ok)
        {
            Shake(id);
        }
    }

    private void Shake(int id)
    {
        if (_mounted)
        {
            CalendarJs.Shake(InstanceKey, id);
        }
    }

    private int Snap => Math.Max(1, Options.SnapMinutes);

    private TimeSpan SnapWork(TimeSpan work) =>
        TimeSpan.FromMinutes(Math.Max(Snap, Math.Round(work.TotalMinutes / Snap) * Snap));

    // ---- commands from calendar.mjs ----------------------------------------------------------------------------------

    internal bool _mounted = false;

    /// <summary>
    /// A command from calendar.mjs, ':'-separated. "size:w:h"; "sel:id:keys:x:y:t" (a click or tap on an event);
    /// "dbl:id:x:y:t"; "click:col:min:x:y:keys:t" and "clickday:day:x:y:keys:t" (empty space); "menu:id:day:min:x:y:t";
    /// "drop:id:move|start|end|allday|timed|days:col:min:grabcol"; "mdrop:id:move|start|end:day"; "create:c0:m0:c1:m1:t";
    /// "createday:d0:d1:t"; "more:yyyy-mm-dd:l:t:w:h:t"; "nav:yyyy-mm-dd"; "navweek:yyyy-mm-dd"; "shift:n"; "phoneday:day[:l:t:w:h]";
    /// "key:key:mods"; "rename:id:name"; "hover:id:x:y:t"; "ds:id:mode:t", "dm:id:col:min", "de" (drags, for the
    /// lifecycle callbacks); "sq:c0:m0:c1:m1" (may a range be drawn); "tick"; 0.8.0 part 2, an event carried between the
    /// calendar and its timeline: "xq:place" (asked as it moves) and "xd:place:t" (dropped), the place "t:id:x:y" (timeline
    /// body pixels) or "c:id:g|s|d:a:b" (a grid column and minute, a strip day, a month day). Days and columns count from the view's first.
    /// </summary>
    public void Command(string command)
    {
        var p = command.Split(':');
        if (p[0] != "key")
        {
            _enterArmed = -1;
        }

        var layout = PeekLayout();
        switch (p[0])
        {
            case "size" when p.Length >= 3:
                var w = TimeText.ParseInt(p[1]);
                var h = TimeText.ParseInt(p[2]);
                if (Narrow.Peek() != w < Options.NarrowBelow)
                {
                    Narrow.Value = w < Options.NarrowBelow;
                }

                if (Size.Peek() != (w, h))
                {
                    Size.Value = (w, h);
                }

                break;
            case "tick":
                Tick();
                break;
            case "lfocus" when p.Length >= 2:
                ListFocus.Value = Int(p[1]);
                break;
            case "lscroll" when p.Length >= 2:
                var chunk = Int(p[1]);
                if (ListChunkAt.Peek() != chunk)
                {
                    ListChunkAt.Value = chunk;
                }

                break;
            case "sel" when p.Length >= 6:
                SelectClick(Int(p[1]), Int(p[2]), Num(p[3]), Num(p[4]), p[5] == "1");
                break;
            case "dbl" when p.Length >= 5:
                DoubleClick(Int(p[1]), Num(p[2]), Num(p[3]), p[4] == "1");
                break;
            case "click" when p.Length >= 7:
                _resourceFor = layout.ColumnResources.Length > 0 ? ResourceOfColumn(layout, Int(p[1])) : -1;
                EmptyClick(layout, TimeAtSlot(layout, Int(p[1]), Num(p[2])), Num(p[3]), Num(p[4]), Int(p[5]), p[6] == "1");
                _resourceFor = -1;
                break;
            case "clickday" when p.Length >= 6:
                EmptyClick(layout, DayAt(layout, Int(p[1])) is DateTime d ? Back(d) : null, Num(p[2]), Num(p[3]), Int(p[4]), p[5] == "1");
                break;
            case "menu" when p.Length >= 7:
                Menu(Int(p[1]), layout, Int(p[2]), p[3], Num(p[4]), Num(p[5]), p[6] == "1");
                break;
            case "drop" when p.Length >= 6:
                Drop(layout, Int(p[1]), p[2], Int(p[3]), Num(p[4]), Int(p[5]));
                break;
            case "mdrop" when p.Length >= 4:
                MonthDrop(layout, Int(p[1]), p[2], Int(p[3]));
                break;
            case "create" when p.Length >= 6:
                CreateDrawn(layout, Int(p[1]), Num(p[2]), Int(p[3]), Num(p[4]), p[5] == "1");
                break;
            case "createday" when p.Length >= 4:
                CreateDays(layout, Int(p[1]), Int(p[2]), p[3] == "1");
                break;
            case "more" when p.Length >= 7:
                More(ParseDay(p[1]), Num(p[2]), Num(p[3]), Num(p[4]), Num(p[5]), p[6] == "1");
                break;
            case "nav" when p.Length >= 2:
                NavLink(ParseDay(p[1]), CalendarViewKind.Day);
                break;
            case "navweek" when p.Length >= 2:
                NavLink(ParseDay(p[1]), CalendarViewKind.Week);
                break;
            case "shift" when p.Length >= 2:
                Shift(Int(p[1]));
                break;
            case "phoneday" when p.Length >= 2:
                var day = DayAt(layout, Int(p[1]));
                // A host that shows a day's list itself (OnMoreClick) gets the tap; else the list is under the month.
                if (Options.OnMoreClick is not null && day is DateTime md)
                {
                    More(md, p.Length >= 6 ? Num(p[2]) : 0, p.Length >= 6 ? Num(p[3]) : 0, p.Length >= 6 ? Num(p[4]) : 0, p.Length >= 6 ? Num(p[5]) : 0, true);
                    FocusDay.Value = md;
                    break;
                }

                PhoneDay.Value = PhoneDay.Peek() == day ? null : day;
                if (day is DateTime pd)
                {
                    FocusDay.Value = pd;
                }

                break;
            case "key" when p.Length >= 3:
                Key(p[1].Length == 0 && p.Length > 3 ? ":" : p[1], Int(p[^1]));
                break;
            case "rename" when p.Length >= 3:
                Timeline.RenameCore(Int(p[1]), string.Join(":", p, 2, p.Length - 2), fromUi: true);
                break;
            case "hover" when p.Length >= 5:
                Hover(Int(p[1]), Num(p[2]), Num(p[3]), p[4] == "1");
                break;
            case "ds" when p.Length >= 4:
                CalendarJs.Say(DragStart(Int(p[1]), p[2], p[3] == "1") ? "ok" : "no");
                break;
            case "dm" when p.Length >= 4 && _drag is { } dg:
                if (TimeAtSlot(layout, Int(p[2]), Num(p[3])) is DateTime at)
                {
                    if (dg.Edge == DragEdge.None)
                    {
                        dg.Start = at;
                    }
                    else if (dg.Edge == DragEdge.Start)
                    {
                        dg.Start = at;
                    }
                    else
                    {
                        dg.Work = SnapWork(Schedule.CalendarOf(dg.Event).WorkBetween(dg.Event.Start, at));
                    }
                }

                (dg.Edge == DragEdge.None ? Timeline.Options.OnDragMove : Timeline.Options.OnResizeMove)?.Invoke(dg);
                break;
            case "de":
                DragEnd(false);
                break;
            case "xq" when p.Length >= 5:
                CalendarJs.Say(AcrossAsk(layout, p));
                break;
            case "xd" when p.Length >= 6:
                AcrossDrop(layout, p);
                break;
            case "sq" when p.Length >= 5:
                _resourceFor = layout.ColumnResources.Length > 0 ? ResourceOfColumn(layout, Int(p[1])) : -1;
                CalendarJs.Say(Timeline.Options.CanSelect is not { } can || TimeAtSlot(layout, Int(p[1]), Num(p[2])) is not DateTime a0
                    || TimeAtSlot(layout, Int(p[3]), Num(p[4])) is not DateTime a1 || can(NewRange(a0, a1, false)) ? "ok" : "no");
                _resourceFor = -1;
                break;
            default:
                // 0.8.0 part 2: the year's own ("yday", "yrange", "ymonth"), when there is a year.
                _yearScale.Peek()?.Command(this, p);
                break;
        }
    }

    private static int Int(string s) => TimeText.ParseInt(s);

    private static double Num(string s) => TimeText.TryNum(s, out var v) ? v : 0;

    private static DateTime ParseDay(string iso) =>
        new(TimeText.ParseInt(iso.AsSpan(0, 4)), TimeText.ParseInt(iso.AsSpan(5, 2)), TimeText.ParseInt(iso.AsSpan(8, 2)));

    // The instant at a column and axis minute of the time grid (null off the grid).
    private DateTime? TimeAtSlot(CalendarLayoutResult layout, int column, double minute)
    {
        if (layout.Axis is not { } axis || column < 0 || column >= layout.Columns.Count)
        {
            return null;
        }

        return axis.TimeAt(column, Math.Max(0, Math.Min(axis.Minutes, minute)));
    }

    private static DateTime? DayAt(CalendarLayoutResult layout, int index) =>
        index >= 0 && index < layout.Days.Count ? layout.Days[index] : null;

    // ---- clicks, the menu, hover --------------------------------------------------------------------------------------

    private void SelectClick(int id, int keys, double x, double y, bool touch)
    {
        if (!Live(id))
        {
            return;
        }

        if (_range is not null)
        {
            ClearRange();
        }

        Timeline.Select(TimeText.Int(id) + ((keys & 2) != 0 ? ":c" : ""));
        var e = Schedule.Events[id];
        FocusDay.Value = Shown(e.Start).Date;
        if (touch)
        {
            Hover(id, x, y, true);
        }

        Timeline.Options.OnEventClick?.Invoke(new EventClickArgs(e, e.ResourceId, e.Start, x, y, touch, keys));
    }

    private void DoubleClick(int id, double x, double y, bool touch)
    {
        if (!Live(id))
        {
            return;
        }

        var e = Schedule.Events[id];
        if (Timeline.Options.OnEventDoubleClick is { } hook)
        {
            var args = new EventClickArgs(e, e.ResourceId, e.Start, x, y, touch, 0);
            hook(args);
            if (args.Handled)
            {
                return;
            }
        }

        if (Timeline.Options.EditOnDoubleClick || touch)
        {
            if (RequestEdit(id))
            {
                return;
            }
        }

        if (!touch)
        {
            StartRename(id);
        }
    }

    /// <summary>Asks the host's editor (TimelineOptions.OnEditRequest) for an event, with its block's rectangle. Returns whether it was asked.</summary>
    public bool RequestEdit(int id)
    {
        if (Timeline.Options.OnEditRequest is not { } hook || !Live(id) || Timeline.ReadOnly.Peek())
        {
            return false;
        }

        var p = (_mounted ? CalendarJs.Rect(InstanceKey, id) : "").Split(',');
        hook(new EditRequestArgs(id, p.Length == 4 ? Num(p[0]) : 0, p.Length == 4 ? Num(p[1]) : 0, p.Length == 4 ? Num(p[2]) : 0, p.Length == 4 ? Num(p[3]) : 0));
        return true;
    }

    /// <summary>A text box over the event's block to rename it (F2; a double-click without an editor).</summary>
    public void StartRename(int id)
    {
        if (!Live(id))
        {
            return;
        }

        if (Timeline.ReadOnly.Peek())
        {
            Timeline.LastAction.Value = Timeline.T(TimelineText.ReadOnly);
            return;
        }

        Timeline.SelectOnly(id);
        if (_mounted)
        {
            CalendarJs.RenameStart(InstanceKey, id, Schedule.Events[id].Name);
        }
    }

    private void EmptyClick(CalendarLayoutResult layout, DateTime? at, double x, double y, int keys, bool touch)
    {
        if (_range is not null)
        {
            ClearRange();
        }

        MoreDay.Value = null;
        if (Timeline.Selected.Peek() is not null || Timeline.SelectionMode.Peek())
        {
            Timeline.ClearSelection();
        }

        if (at is not DateTime t)
        {
            return;
        }

        var shown = Shown(t);
        FocusDay.Value = shown.Date;
        if (layout.Axis is { } axis && !Cells(layout.View))
        {
            FocusMinute.Value = Math.Max(0, (int)(axis.AxisOf(Math.Max(0, ColumnOf(layout.Days, shown.Date, true)), t) / Options.SlotMinutes) * Options.SlotMinutes);
        }

        if (Timeline.Options.OnDateClick is { } hook)
        {
            var resource = RangeResource;
            var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
            var snapped = SnapTime(t);
            hook(new DateClickArgs(t, snapped, resource, calendar.NextWorkingInstant(t) == t, x, y, touch, keys));
        }
    }

    private DateTime SnapTime(DateTime t)
    {
        var s = Shown(t);
        var minutes = Math.Round(s.TimeOfDay.TotalMinutes / Snap) * Snap;
        return Back(s.Date.AddMinutes(minutes));
    }

    private void Menu(int id, CalendarLayoutResult layout, int day, string minute, double x, double y, bool touch)
    {
        if (Timeline.Options.OnContextMenu is not { } hook)
        {
            return;
        }

        DateTime time;
        if (Live(id))
        {
            if (!Timeline.IsSelected(id))
            {
                Timeline.SelectOnly(id);
            }

            time = Schedule.Events[id].Start;
        }
        else
        {
            time = (minute.Length > 0 && minute != "-" ? TimeAtSlot(layout, day, Num(minute)) : DayAt(layout, day) is DateTime d ? Back(d) : null) ?? Back(Date.Peek());
        }

        var p = Live(id) && _mounted ? CalendarJs.Rect(InstanceKey, id).Split(',') : [];
        hook(new ContextMenuArgs(Live(id) ? id : null, Live(id) ? Schedule.Events[id].ResourceId : DefaultResource, time, Timeline.ClampX(x), Timeline.ClampY(y))
        {
            Touch = touch,
            Left = p.Length == 4 ? Num(p[0]) : 0, Top = p.Length == 4 ? Num(p[1]) : 0, Width = p.Length == 4 ? Num(p[2]) : 0, Height = p.Length == 4 ? Num(p[3]) : 0,
        });
    }

    private void Hover(int id, double x, double y, bool touch)
    {
        if (Timeline.Options.OnEventHover is not { } hook)
        {
            return;
        }

        int? now = Live(id) ? id : null;
        if (now == _hovered)
        {
            return;
        }

        if (_hovered is int was && Live(was))
        {
            hook(new EventHoverArgs(Schedule.Events[was], false, x, y, touch));
        }

        _hovered = now;
        if (now is int n)
        {
            hook(new EventHoverArgs(Schedule.Events[n], true, x, y, touch));
        }
    }

    private void More(DateTime day, double left, double top, double width, double height, bool touch)
    {
        if (Options.OnMoreClick is { } hook)
        {
            hook(new MoreClickArgs(day, EventsOn(day), left, top, width, height, touch));
            return;
        }

        MoreDay.Value = MoreDay.Peek() == day ? null : day;
    }

    private void NavLink(DateTime day, CalendarViewKind view)
    {
        if (Options.OnNavLink is { } hook)
        {
            hook(new NavLinkArgs(day, view));
            return;
        }

        GoTo(day);
        SetView(view);
    }

    // ---- drops --------------------------------------------------------------------------------------------------------

    private void Drop(CalendarLayoutResult layout, int id, string mode, int column, double minute, int grab)
    {
        if (!Live(id) || layout.Axis is not { } axis)
        {
            DragEnd(false);
            return;
        }

        var e = Schedule.Events[id];
        var ok = false;
        switch (mode)
        {
            case "move" when TimeAtSlot(layout, column, minute) is DateTime top && grab >= 0 && grab < layout.Columns.Count:
                // The block grabbed may be a later day's piece of the event: the event moves by as much as that piece.
                var pieceStart = e.Start > axis.StartOf(grab) ? e.Start : axis.StartOf(grab);
                var start = top - (pieceStart - e.Start);
                // 0.8.0 part 2: into another resource's column: to that resource as well.
                var from = layout.ColumnResources.Length > grab ? layout.ColumnResources[grab] : -1;
                var to = layout.ColumnResources.Length > column && column >= 0 ? layout.ColumnResources[column] : -1;
                ok = from != to && from >= 0 && to >= 0
                    ? MoveToResource(id, start, from, to)
                    : start != e.Start && Move(id, start, fromUi: true);
                break;
            case "end" when TimeAtSlot(layout, column, minute) is DateTime end:
                ok = Resize(id, end, fromUi: true);
                break;
            case "start" when TimeAtSlot(layout, column, minute) is DateTime begin:
                ok = ResizeStart(id, begin, fromUi: true);
                break;
            case "allday" when column >= 0 && column < layout.Columns.Count:
                ok = AllDay(id, layout.Columns[column].Date, fromUi: true);
                break;
            case "timed" when TimeAtSlot(layout, column, minute) is DateTime at:
                ok = Timed(id, at, fromUi: true);
                break;
            case "days" when column >= 0 && column < layout.Columns.Count && grab >= 0 && grab < layout.Columns.Count:
                // An all-day bar along the strip: the same time of day, as many days on as the columns it moved.
                var by = layout.Columns[column].Date - layout.Columns[grab].Date;
                ok = by != TimeSpan.Zero && Move(id, Back(Shown(e.Start) + by), fromUi: true);
                break;
        }

        DragEnd(true);
        _ = ok;
    }

    private void MonthDrop(CalendarLayoutResult layout, int id, string mode, int day)
    {
        if (!Live(id))
        {
            DragEnd(false);
            return;
        }

        var e = Schedule.Events[id];
        var calendar = Schedule.CalendarOf(e);
        switch (mode)
        {
            case "move":
                // "move" carries the number of days it moved by: the same time of day, that many days on.
                if (day != 0)
                {
                    var target = Shown(e.Start).Date.AddDays(day);
                    for (var guard = 0; guard < 7 && Hidden(target.DayOfWeek); guard++)
                    {
                        target = target.AddDays(Math.Sign(day));
                    }

                    Move(id, Back(target + Shown(e.Start).TimeOfDay), fromUi: true);
                }

                break;
            case "end" when DayAt(layout, day) is DateTime d:
                Resize(id, Back(DayWork(calendar, d).Last), fromUi: true);
                break;
            case "start" when DayAt(layout, day) is DateTime d:
                ResizeStart(id, Back(DayWork(calendar, d).First), fromUi: true);
                break;
        }

        DragEnd(true);
    }

    private void CreateDrawn(CalendarLayoutResult layout, int c0, double m0, int c1, double m1, bool touch)
    {
        if (TimeAtSlot(layout, c0, m0) is not DateTime a || TimeAtSlot(layout, c1, m1) is not DateTime b)
        {
            return;
        }

        if (a > b)
        {
            (a, b) = (b, a);
        }

        if (b <= a)
        {
            b = a.AddMinutes(Options.SlotMinutes);
        }

        // 0.8.0 part 2: drawn in a resource's column: for that resource.
        _resourceFor = layout.ColumnResources.Length > 0 ? ResourceOfColumn(layout, c0) : -1;
        try
        {
            if (Report(a, b, touch))
            {
                return;
            }

            CreateRange(a, b, RangeResource, null, fromUi: true);
        }
        finally
        {
            _resourceFor = -1;
        }
    }

    private void CreateDays(CalendarLayoutResult layout, int d0, int d1, bool touch)
    {
        if (DayAt(layout, Math.Min(d0, d1)) is not DateTime a || DayAt(layout, Math.Max(d0, d1)) is not DateTime b)
        {
            return;
        }

        _resourceFor = layout.ColumnResources.Length > 0 ? ResourceOfColumn(layout, Math.Min(d0, d1)) : -1;
        var resource = RangeResource;
        var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
        var start = Back(DayWork(calendar, a).First);
        var end = Back(DayWork(calendar, b).Last);
        var reported = Report(Back(a), Back(b.AddDays(1)), touch);
        _resourceFor = -1;
        if (reported)
        {
            return;
        }

        if (calendar.WorkBetween(start, end) <= TimeSpan.Zero)
        {
            start = Back(a);
            end = start.AddTicks(calendar.WorkPerDay.Ticks);
        }

        CreateRange(start, end, resource, null, fromUi: true);
    }

    // SelectMode.Report: the range is reported (OnSelect), not made into an event. CanSelect may refuse it.
    private bool Report(DateTime a, DateTime b, bool touch)
    {
        var o = Timeline.Options;
        if (o.SelectMode != SelectMode.Report)
        {
            return o.CanSelect is { } veto && !veto(NewRange(a, b, touch));
        }

        var args = NewRange(a, b, touch);
        if (o.CanSelect?.Invoke(args) == false)
        {
            return true;
        }

        ClearRange();
        _range = args;
        Timeline.LastAction.Value = Timeline.F(TimelineText.SelectedRange, Timeline.When(a), Timeline.When(b), Schedule.Resources[args.ResourceId].Name);
        o.OnSelect?.Invoke(args);
        return true;
    }

    private SelectArgs NewRange(DateTime a, DateTime b, bool touch)
    {
        var resource = RangeResource;
        var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
        return new SelectArgs(a < b ? a : b, a < b ? b : a, resource, touch, calendar.NextWorkingInstant(a < b ? a : b));
    }

    /// <summary>The range drawn in SelectMode.Report, while it is kept (null: none).</summary>
    public SelectArgs? SelectionRange => _range;

    /// <summary>Clears the range drawn in SelectMode.Report (and calls OnUnselect).</summary>
    public void ClearRange()
    {
        if (_range is not { } was)
        {
            return;
        }

        _range = null;
        Timeline.Options.OnUnselect?.Invoke(was);
    }

    // ---- the drag lifecycle callbacks ---------------------------------------------------------------------------------

    private bool DragStart(int id, string mode, bool touch)
    {
        _drag = null;
        if (!Live(id))
        {
            return false;
        }

        var e = Schedule.Events[id];
        var edge = mode == "start" ? DragEdge.Start : mode == "end" ? DragEdge.End : DragEdge.None;
        var args = new DragArgs(Timeline, e, e.ResourceId, edge, touch, keyboard: false);
        (edge == DragEdge.None ? Timeline.Options.OnDragStart : Timeline.Options.OnResizeStart)?.Invoke(args);
        if (args.Cancel)
        {
            Timeline.LastAction.Value = Timeline.T(edge == DragEdge.None ? TimelineText.HostStoppedMove : TimelineText.HostStoppedResize);
            return false;
        }

        _drag = args;
        _dragRecorded = History.Recorded;
        return true;
    }

    private void DragEnd(bool dropped)
    {
        if (_drag is not { } d)
        {
            return;
        }

        _drag = null;
        var e = d.Event;
        if (dropped && !e.IsRemoved)
        {
            d.Start = e.Start;
            d.Work = e.Work;
            d.ResourceId = e.ResourceId;
            d.Committed = History.Recorded > _dragRecorded && (d.Start != d.OldStart || d.Work != d.OldWork);
        }
        else
        {
            d.Start = d.OldStart;
            d.Work = d.OldWork;
            d.ResourceId = d.OldResourceId;
        }

        d.Settled();
        (d.Edge == DragEdge.None ? Timeline.Options.OnDragEnd : Timeline.Options.OnResizeEnd)?.Invoke(d);
    }

    // A keyboard step with the lifecycle callbacks around it (a keyboard drag of one step).
    private void KeyStep(int id, bool resize, Action step)
    {
        var o = Timeline.Options;
        if ((o.OnDragStart ?? o.OnDragEnd ?? o.OnResizeStart ?? o.OnResizeEnd) is null)
        {
            step();
            return;
        }

        var e = Schedule.Events[id];
        var args = new DragArgs(Timeline, e, e.ResourceId, resize ? DragEdge.End : DragEdge.None, touch: false, keyboard: true);
        (resize ? o.OnResizeStart : o.OnDragStart)?.Invoke(args);
        if (args.Cancel)
        {
            Timeline.LastAction.Value = Timeline.T(resize ? TimelineText.HostStoppedResize : TimelineText.HostStoppedMove);
            return;
        }

        _drag = args;
        _dragRecorded = History.Recorded;
        step();
        DragEnd(true);
    }

    /// <summary>Which callbacks calendar.mjs should report to: the same letters as the timeline's data-hooks.</summary>
    internal string HookFlags
    {
        get
        {
            var o = Timeline.Options;
            return (o.OnEventHover is null ? "" : "h")
                + ((o.OnDragStart ?? o.OnDragMove ?? o.OnDragEnd ?? o.OnResizeStart ?? o.OnResizeMove ?? o.OnResizeEnd) is null ? "" : "g")
                + ((o.OnDragMove ?? o.OnResizeMove) is null ? "" : "m") + (o.CanSelect is null ? "" : "v")
                + (o.OnContextMenu is null ? "" : "c");
        }
    }
}
