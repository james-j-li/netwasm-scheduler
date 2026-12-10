using Scheduling.Timeline;

namespace Scheduling.Calendar;

// 0.8.0: the keyboard. With an event selected, the timeline's editing keys: arrows move it (a snap step up and down, a day
// left and right; a week up and down in the month), + and - (or Shift+Up and Shift+Down) change its length, Delete, F2,
// Enter twice for the host's editor, Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+X, Ctrl+V, Escape. With none, the arrows move the focused
// slot or day, Enter opens the event there or adds one, Page Up and Page Down go back and on, Home goes to today.
public sealed partial class CalendarModel
{
    private void Key(string key, int mods)
    {
        var ctrl = (mods & 2) != 0;
        var shift = (mods & 1) != 0;
        if (key != "Enter")
        {
            _enterArmed = -1;
        }

        var layout = PeekLayout();
        var selected = Timeline.Selected.Peek() is int s && Live(s) ? s : -1;
        if (ctrl)
        {
            switch (key.ToLowerInvariant())
            {
                case "z":
                    if (shift)
                    {
                        Timeline.Redo();
                    }
                    else
                    {
                        Timeline.Undo();
                    }

                    break;
                case "y":
                    Timeline.Redo();
                    break;
                case "c":
                    Timeline.Copy();
                    break;
                case "x":
                    Timeline.CutCore(fromUi: true);
                    break;
                case "v":
                    Timeline.PasteCore(DefaultResource, FocusTime(layout), fromUi: true);
                    break;
                case "a":
                    var ids = new List<int>(layout.ListIds);
                    foreach (var b in layout.Blocks)
                    {
                        ids.Add(b.Id);
                    }

                    foreach (var b in Cells(layout.View) ? layout.Bars : layout.StripBars)
                    {
                        ids.Add(b.Id);
                    }

                    Timeline.SelectMany(ids);
                    break;
            }

            return;
        }

        if (layout.View == CalendarViewKind.List && ListKey(layout, key, selected))
        {
            return;
        }

        if (layout.View == CalendarViewKind.Year && _yearScale.Peek() is { } year && year.Key(this, key))
        {
            return;
        }

        switch (key)
        {
            case "PageUp":
                Previous();
                break;
            case "PageDown":
                Next();
                break;
            case "Home":
                Today();
                FocusDay.Value = Date.Peek();
                break;
            case "Escape":
                if (MoreDay.Peek() is not null)
                {
                    MoreDay.Value = null;
                }
                else if (_range is not null)
                {
                    ClearRange();
                }
                else
                {
                    Timeline.ClearSelection();
                    PhoneDay.Value = null;
                }

                break;
            case "Delete" or "Backspace" when selected >= 0:
                Timeline.DeleteCore(selected, fromUi: true);
                break;
            case "F2" when selected >= 0:
                if (!RequestEdit(selected))
                {
                    StartRename(selected);
                }

                break;
            case "Enter":
                if (selected >= 0)
                {
                    if ((shift || _enterArmed == selected) && RequestEdit(selected))
                    {
                        _enterArmed = -1;
                    }
                    else
                    {
                        _enterArmed = selected;
                        Timeline.LastAction.Value = LabelOf(Schedule.Events[selected]);
                    }
                }
                else if (EventAtFocus(layout) is int at)
                {
                    Timeline.SelectOnly(at);
                    Timeline.LastAction.Value = LabelOf(Schedule.Events[at]);
                }
                else if (Cells(layout.View))
                {
                    var i = IndexOfDay(layout, FocusDay.Peek());
                    if (i >= 0)
                    {
                        CreateDays(layout, i, i, false);
                    }
                }
                else
                {
                    var start = FocusTime(layout);
                    if (Report(start, start.AddMinutes(Options.SlotMinutes), false) == false)
                    {
                        CreateRange(start, start.AddMinutes(Math.Max(60, Options.SlotMinutes)), DefaultResource, null, fromUi: true);
                    }
                }

                break;
            case "+" or "=" when selected >= 0:
                Lengthen(layout, selected, 1);
                break;
            case "-" when selected >= 0:
                Lengthen(layout, selected, -1);
                break;
            case "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight":
                var dx = key == "ArrowLeft" ? -1 : key == "ArrowRight" ? 1 : 0;
                var dy = key == "ArrowUp" ? -1 : key == "ArrowDown" ? 1 : 0;
                if (selected >= 0 && !Timeline.ReadOnly.Peek())
                {
                    if (shift && dy != 0)
                    {
                        Lengthen(layout, selected, dy);
                    }
                    else
                    {
                        Nudge(layout, selected, dx, dy);
                    }
                }
                else
                {
                    MoveFocus(layout, dx, dy);
                }

                break;
        }
    }

    // The list's own keys: up and down between rows, Enter opens the selected event (the host's editor, else a rename),
    // left and right go back and on. The rest (Delete, F2, Escape, Page Up and Down, Home) are the calendar's.
    private bool ListKey(CalendarLayoutResult layout, string key, int selected)
    {
        switch (key)
        {
            case "ArrowUp":
                ListStep(layout, -1);
                return true;
            case "ArrowDown":
                ListStep(layout, 1);
                return true;
            case "ArrowLeft":
                Previous();
                return true;
            case "ArrowRight":
                Next();
                return true;
            case "Home":
                Today();
                ListFocus.Value = -1;
                return true;
            case "Enter" when selected >= 0:
                if (!RequestEdit(selected))
                {
                    StartRename(selected);
                }

                return true;
            case "Enter":
                ListStep(layout, 0);
                return true;
            case "+" or "=" or "-":
                return true;
        }

        return false;
    }

    // The instant of the focused slot (the month: the focused day's first working instant).
    private DateTime FocusTime(CalendarLayoutResult layout)
    {
        var day = FocusDay.Peek();
        if (layout.Axis is { } axis && !Cells(layout.View))
        {
            var c = IndexOfDay(layout, day);
            if (c >= 0)
            {
                return axis.TimeAt(c, FocusMinute.Peek());
            }
        }

        var resource = DefaultResource;
        var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
        return Back(DayWork(calendar, day).First);
    }

    private static int IndexOfDay(CalendarLayoutResult layout, DateTime day)
    {
        for (var i = 0; i < layout.Days.Count; i++)
        {
            if (layout.Days[i] == day)
            {
                return i;
            }
        }

        return -1;
    }

    private int? EventAtFocus(CalendarLayoutResult layout)
    {
        var i = IndexOfDay(layout, FocusDay.Peek());
        if (i < 0)
        {
            return null;
        }

        if (Cells(layout.View))
        {
            foreach (var b in layout.Bars)
            {
                if (b.Day0 <= i && i <= b.Day1)
                {
                    return b.Id;
                }
            }

            return null;
        }

        var m = FocusMinute.Peek();
        foreach (var b in layout.Blocks)
        {
            if (b.Column == i && b.TopMinutes <= m && m < b.TopMinutes + Math.Max(Options.SlotMinutes, b.Minutes))
            {
                return b.Id;
            }
        }

        return null;
    }

    private void MoveFocus(CalendarLayoutResult layout, int dx, int dy)
    {
        var day = FocusDay.Peek();
        if (Cells(layout.View))
        {
            var target = day.AddDays(dx + 7 * dy);
            for (var guard = 0; guard < 7 && Hidden(target.DayOfWeek); guard++)
            {
                target = target.AddDays(dx != 0 ? dx : 1);
            }

            FocusDay.Value = target;
            if (IndexOfDay(layout, target) < 0 || layout.View == CalendarViewKind.Month && target.Month != Date.Peek().Month)
            {
                GoTo(target);
            }

            Reveal();
            return;
        }

        if (dy != 0 && layout.Axis is { } axis)
        {
            var slot = Options.SlotMinutes;
            FocusMinute.Value = Math.Max(0, Math.Min(axis.Minutes - slot, FocusMinute.Peek() + dy * slot));
        }

        if (dx != 0)
        {
            var target = day;
            do
            {
                target = target.AddDays(dx);
            }
            while (Hidden(target.DayOfWeek));

            FocusDay.Value = target;
            if (IndexOfDay(layout, target) < 0)
            {
                // Off the days shown: the view follows (a day at a time on a phone and in the day view, a week otherwise).
                if (View.Peek() == CalendarViewKind.Week && !Narrow.Peek())
                {
                    GoTo(target);
                }
                else
                {
                    Shift(dx);
                }

                FocusDay.Value = target;
            }
        }

        Reveal();
    }

    private void Reveal()
    {
        if (!_mounted)
        {
            return;
        }

        var layout = PeekLayout();
        var i = IndexOfDay(layout, FocusDay.Peek());
        CalendarJs.Reveal(InstanceKey, Cells(layout.View) ? CellId(i) : SlotId(i, FocusMinute.Peek() / Options.SlotMinutes));
    }

    // The views of day cells: the month and the weeks.
    internal static bool Cells(CalendarViewKind view) => view is CalendarViewKind.Month or CalendarViewKind.Weeks;

    internal string SlotId(int column, int slot) => InstanceKey + "-s" + TimeText.Int(column) + "-" + TimeText.Int(slot);

    internal string CellId(int index) => InstanceKey + "-d" + TimeText.Int(index);

    internal string ListRowId(int index) => InstanceKey + "-r" + TimeText.Int(index);

    // An arrow on the selected event: a snap step up or down, a day left or right (the month: a day, or a week up and down).
    private void Nudge(CalendarLayoutResult layout, int id, int dx, int dy)
    {
        var e = Schedule.Events[id];
        var shown = Shown(e.Start);
        DateTime target;
        if (Cells(layout.View) || dx != 0)
        {
            var days = dx + (Cells(layout.View) ? 7 * dy : 0);
            var day = shown.Date.AddDays(days);
            for (var guard = 0; guard < 7 && Hidden(day.DayOfWeek); guard++)
            {
                day = day.AddDays(Math.Sign(days));
            }

            target = Back(day + shown.TimeOfDay);
        }
        else
        {
            target = Back(shown.AddMinutes(dy * Snap));
        }

        KeyStep(id, false, () => Move(id, target, fromUi: true));
        FocusDay.Value = Shown(e.Start).Date;
        if (IndexOfDay(PeekLayout(), FocusDay.Peek()) < 0)
        {
            GoTo(FocusDay.Peek());
        }
    }

    // + and -: a snap step longer or shorter (the month: a day).
    private void Lengthen(CalendarLayoutResult layout, int id, int by)
    {
        var e = Schedule.Events[id];
        if (e.IsMilestone)
        {
            return;
        }

        var end = Cells(layout.View)
            ? Back(Shown(e.End).AddDays(by))
            : e.End.AddMinutes(by * Snap);
        KeyStep(id, true, () => Resize(id, end, fromUi: true));
    }

    // A new week or day opens at ScrollToHour. calendar.mjs places it on the grid as drawn (data-from: the visible hours
    // may start later), a frame later when the grid is not drawn yet (a switch from the month).
    internal void ScrollToStart()
    {
        if (!_mounted || Cells(View.Peek()))
        {
            return;
        }

        if (View.Peek() == CalendarViewKind.Year)
        {
            // The year opens at today's month when today is in it, else at January.
            CalendarJs.YearReveal(InstanceKey, TodayDate.Year == Date.Peek().Year ? TodayDate.Month - 1 : -1);
            return;
        }

        if (View.Peek() == CalendarViewKind.List)
        {
            // The list opens at today's heading when today is listed, else at its top (calendar.mjs looks, once it is drawn).
            ListFocus.Value = -1;
            CalendarJs.ListReveal(InstanceKey, -1, 0);
            return;
        }

        CalendarJs.ScrollTo(InstanceKey, Math.Max(0, Options.ScrollToHour * 60));
    }
}
