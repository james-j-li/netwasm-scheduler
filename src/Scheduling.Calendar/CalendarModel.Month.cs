using Scheduling.Timeline;

namespace Scheduling.Calendar;

public sealed partial class CalendarModel
{
    // Six weeks of day cells. Events are bucketed by week row once per change; each row lays its bars and items in lanes up to
    // what a cell has room for, and a day with more says "+n more": what does not fit is counted, never laid out or drawn.
    // 0.8.0 part 2: the weeks view draws the same: `rows` weeks from `start0`, and no day is another month's (month 0).
    private CalendarLayoutResult BuildMonth(List<DateTime> days, DateTime start0, int rows, int month, (int W, int H) size, bool narrow)
    {
        var cols = Math.Max(1, days.Count / rows);
        var weekCol = WeekNumbers.Value != WeekNumbering.None ? (narrow ? 26 : 34) : 0;
        var cellW = Math.Max(20, (size.W - weekCol) / cols);
        var rowH = Math.Max(narrow ? 46 : 72, (size.H - MonthHead) / rows);
        var capacity = narrow ? 0 : Math.Max(1, Options.MaxEventsPerDay ?? (rowH - DayNumberHeight - 2) / MonthLine);
        var today = TodayDate;
        var l = Locale;
        var first = Back(days[0]);
        var last = Back(days[^1].AddDays(1));

        // Bucket by week row.
        var rowIds = new List<int>[rows];
        var rowFirst = new List<int>[rows];
        var rowLast = new List<int>[rows];
        var rowTimes = new List<string?>[rows];
        for (var r = 0; r < rows; r++)
        {
            rowIds[r] = new List<int>();
            rowFirst[r] = new List<int>();
            rowLast[r] = new List<int>();
            rowTimes[r] = new List<string?>();
        }

        var count = new int[days.Count];
        var dots = new int[days.Count * 3];
        var lastDay = rows * 7 - 1;
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved || e.End < first || e.Start >= last || !Passes(e))
            {
                continue;
            }

            var s = Shown(e.Start);
            var d0 = s.Date;
            var allDay = IsAllDay(e);
            var d1 = e.IsMilestone || e.End <= e.Start ? d0 : Shown(e.End).AddTicks(-1).Date;
            if (d1 < d0)
            {
                d1 = d0;
            }

            var bar = allDay || d1 > d0;
            var i0 = Math.Max(0, (int)(d0 - start0).TotalDays);
            var i1 = Math.Min(lastDay, (int)(d1 - start0).TotalDays);
            for (var r = i0 / 7; r <= i1 / 7 && r < rows; r++)
            {
                var c0 = CellColumn(days, cols, r, d0, true);
                var c1 = CellColumn(days, cols, r, d1, false);
                if (c1 < 0 || c0 >= cols || c0 > c1 && c0 >= 0 && c1 < cols)
                {
                    continue;
                }

                rowIds[r].Add(e.Id);
                rowFirst[r].Add(c0);
                rowLast[r].Add(c1);
                rowTimes[r].Add(bar ? null : l.Clock(s));
                for (var c = Math.Max(0, c0); c <= Math.Min(cols - 1, c1); c++)
                {
                    var k = r * cols + c;
                    if (count[k] < 3)
                    {
                        dots[k * 3 + count[k]] = Colour(e);
                    }

                    count[k]++;
                }
            }
        }

        var bars = new List<CalendarBar>();
        var more = new List<MonthCell>();
        if (!narrow)
        {
            for (var r = 0; r < rows; r++)
            {
                var (b, m, _) = LayBars(rowIds[r], rowFirst[r], rowLast[r], cols, capacity, r, cellW, MonthHead + r * rowH + DayNumberHeight, MonthLine, 2, days, r * cols, rowTimes[r]);
                bars.AddRange(b);
                more.AddRange(m);
            }
        }

        // The cells, the weeks and the weekday names.
        var cells = new List<MonthCell>(days.Count);
        for (var i = 0; i < days.Count; i++)
        {
            var d = days[i];
            var r = i / cols;
            var c = i % cols;
            var n = count[i];
            var dotList = narrow ? new int[Math.Min(3, n)] : [];
            for (var k = 0; k < dotList.Length; k++)
            {
                dotList[k] = dots[i * 3 + k];
            }

            var off = !AnyWork(d);
            var label = l.Days[(int)d.DayOfWeek] + " " + LongDayMonth(d) + (n > 0 ? ", " + Fill(CalendarText.EventsCount, TimeText.Int(n)) : "");
            var inMonth = month == 0 || d.Month == month;
            var key = "c" + TimeText.Iso(d) + "|" + TimeText.Int(n) + "|" + string.Join(",", dotList) + "|" + TimeText.Int(cellW) + "," + TimeText.Int(rowH) + (inMonth ? "" : "|o") + (d == today ? "|t" : "") + (off ? "|f" : "") + "|" + label;
            cells.Add(Keep(_cells, _nextCells, key, k => new MonthCell(k)
            {
                Index = i, Row = r, Column = c, Date = d, InMonth = inMonth, Today = d == today, Off = off, Outside = OutsideValid(d),
                Count = n, Dots = dotList, Number = TimeText.Int(d.Day), Label = label,
                X = c * cellW, Y = MonthHead + r * rowH, Width = cellW, Height = rowH,
            }));
        }

        var weeks = new List<MonthWeek>(rows);
        for (var r = 0; r < rows; r++)
        {
            var ws = days[r * cols];
            var number = WeekNumbers.Value == WeekNumbering.None ? "" : TimeText.Int(WeekNumber(ws));
            weeks.Add(new MonthWeek("w" + TimeText.Iso(ws) + number + TimeText.Int(rowH)) { Row = r, Start = ws, Number = number, Y = MonthHead + r * rowH, Height = rowH });
        }

        var names = new List<string>(cols);
        for (var c = 0; c < cols; c++)
        {
            names.Add(narrow ? l.ShortDays[(int)days[c].DayOfWeek].Substring(0, Math.Min(l.ShortDays[(int)days[c].DayOfWeek].Length, 3)) : l.ShortDays[(int)days[c].DayOfWeek]);
        }

        Swap(ref _bars, ref _nextBars);
        Swap(ref _cells, ref _nextCells);
        return new CalendarLayoutResult
        {
            View = month == 0 ? CalendarViewKind.Weeks : CalendarViewKind.Month, Narrow = narrow, Weeks = weeks, Cells = cells, Bars = bars, StripMore = more, WeekdayNames = names,
            WeekColumn = weekCol, CellWidth = cellW, HeadHeight = MonthHead, Capacity = capacity, Days = days, BodyHeight = MonthHead + rows * rowH,
        };
    }

    // The column in week row r of a date: the first shown at or after it (from), or the last at or before it; -1 before the
    // row, cols after it (a bar that goes on).
    private static int CellColumn(List<DateTime> days, int cols, int row, DateTime d, bool from)
    {
        var a = days[row * cols];
        var b = days[row * cols + cols - 1];
        if (d < a)
        {
            return -1;
        }

        if (d > b)
        {
            return cols;
        }

        if (from)
        {
            for (var c = 0; c < cols; c++)
            {
                if (days[row * cols + c] >= d)
                {
                    return c;
                }
            }

            return cols;
        }

        for (var c = cols - 1; c >= 0; c--)
        {
            if (days[row * cols + c] <= d)
            {
                return c;
            }
        }

        return -1;
    }

    /// <summary>
    /// The events the calendar shows on a display day: those across the whole day first, then by start. For "+n more",
    /// the phone's day list and a host's popover.
    /// </summary>
    public IReadOnlyList<ScheduledEvent> EventsOn(DateTime day)
    {
        day = day.Date;
        var from = Back(day);
        var to = Back(day.AddDays(1));
        var list = new List<ScheduledEvent>();
        var keys = new List<long>();
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved || e.Start >= to || e.End < from || e.End == from && e.Start < from || !Passes(e))
            {
                continue;
            }

            list.Add(e);
            keys.Add((IsAllDay(e) ? 0 : 1L << 62) | (e.Start.Ticks >> 4));
        }

        var order = new int[list.Count];
        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        SortByKey(order, keys.ToArray(), order.Length);
        var sorted = new ScheduledEvent[order.Length];
        for (var i = 0; i < order.Length; i++)
        {
            sorted[i] = list[order[i]];
        }

        return sorted;
    }

    /// <summary>"09:00 – 10:30" or the locale's "All day", for a list of a day's events.</summary>
    public string TimeOf(ScheduledEvent e)
    {
        if (IsAllDay(e) && !e.IsMilestone)
        {
            return Word(CalendarText.AllDay);
        }

        var s = Shown(e.Start);
        var t = Shown(e.End);
        return e.IsMilestone ? Locale.Clock(s) : Locale.Clock(s) + " – " + (t.Date == s.Date ? Locale.Clock(t) : Locale.DateAndTime(t));
    }
}
