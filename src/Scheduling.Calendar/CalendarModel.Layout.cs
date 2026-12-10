using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>0.8.0: one hour label of the time grid's gutter.</summary>
public sealed class GutterLabel(string key, int y, string text, bool repeated)
{
    public string Key { get; } = key;

    public int Y { get; } = y;

    public string Text { get; } = text;

    /// <summary>The second time round a repeated hour (a day of 25 hours).</summary>
    public bool Repeated { get; } = repeated;
}

/// <summary>0.8.0: everything the view draws for the date range shown, worked out once per change.</summary>
public sealed class CalendarLayoutResult
{
    public CalendarViewKind View { get; init; }

    public bool Narrow { get; init; }

    // ---- the time grid ----

    public IReadOnlyList<DayColumn> Columns { get; init; } = [];

    public IReadOnlyList<CalendarBlock> Blocks { get; init; } = [];

    public IReadOnlyList<CalendarBar> StripBars { get; init; } = [];

    /// <summary>"+n more" in the all-day strip: one cell per column that has hidden bars.</summary>
    public IReadOnlyList<MonthCell> StripMore { get; init; } = [];

    public int StripHeight { get; init; }

    public IReadOnlyList<GutterLabel> Gutter { get; init; } = [];

    public IReadOnlyList<CalendarBand> Bands { get; init; } = [];

    public CalendarAxis? Axis { get; init; }

    public int Gutter0 { get; init; }

    public int ColumnWidth { get; init; }

    public int BodyHeight { get; init; }

    public int Slots { get; init; }

    /// <summary>The now line: its column and y, or column -1.</summary>
    public int NowColumn { get; init; } = -1;

    public int NowY { get; init; }

    // ---- the month ----

    public IReadOnlyList<MonthWeek> Weeks { get; init; } = [];

    public IReadOnlyList<MonthCell> Cells { get; init; } = [];

    public IReadOnlyList<CalendarBar> Bars { get; init; } = [];

    public IReadOnlyList<string> WeekdayNames { get; init; } = [];

    public int WeekColumn { get; init; }

    public int CellWidth { get; init; }

    public int HeadHeight { get; init; }

    public int Capacity { get; init; }

    /// <summary>The days shown, in order (the month: its cells' dates).</summary>
    public IReadOnlyList<DateTime> Days { get; init; } = [];

    // ---- 0.8.0 part 2: the list ----

    /// <summary>The list's days that have rows (or every day, with <see cref="CalendarOptions.ShowEmptyDays"/>), in order.</summary>
    public IReadOnlyList<ListDay> ListDays { get; init; } = [];

    /// <summary>The list's rows as event ids, in order over every day (an event over several days once a day).</summary>
    public int[] ListIds { get; init; } = [];

    /// <summary>For each row of <see cref="ListIds"/>, its day's place in <see cref="ListDays"/>.</summary>
    public int[] ListRowDay { get; init; } = [];

    /// <summary>A list row's height in pixels.</summary>
    public int ListRowHeight { get; init; }

    // ---- 0.8.0 part 2: the year ----

    /// <summary>The year's twelve months, each with its days and their loads.</summary>
    public IReadOnlyList<YearMonth> YearMonths { get; init; } = [];

    /// <summary>Months side by side (4, 3, 2; 1 on a phone).</summary>
    public int YearAcross { get; init; }

    // ---- 0.8.0 part 2: resource columns ----

    /// <summary>Each column's resource (<see cref="CalendarOptions.ResourceColumns"/>), or empty.</summary>
    public int[] ColumnResources { get; init; } = [];

    /// <summary>The columns the now line crosses (today's: one, or one per resource).</summary>
    public int NowSpan { get; init; } = 1;
}

public sealed partial class CalendarModel
{
    /// <summary>Pixels: the gutter, the day header, a lane of the all-day strip, a line in a month cell, a block's least height.</summary>
    internal const int GutterWidth = 56, NarrowGutter = 44, HeaderHeight = 52, LaneHeight = 24, MonthLine = 20, MonthHead = 28, DayNumberHeight = 24, MinBlock = 22;

    /// <summary>The layout of the date range shown, worked out once per change of the schedule, the selection, the view or the size.</summary>
    public Computed<CalendarLayoutResult> Layout { get; }

    private CalendarLayoutResult? _layout;

    // The layout without tracking it (a handler, or an effect that must not re-run on every redraw).
    internal CalendarLayoutResult PeekLayout() => _layout ?? Layout.Value;

    // Kept by key: Each rebuilds an item whose instance changed, so an unchanged block is handed back as the same object.
    private Dictionary<string, CalendarBlock> _blocks = new(), _nextBlocks = new();
    private Dictionary<string, CalendarBar> _bars = new(), _nextBars = new();
    private Dictionary<string, MonthCell> _cells = new(), _nextCells = new();
    private Dictionary<string, DayColumn> _columns = new(), _nextColumns = new();

    // Per build: the first and last working instants of a day for a calendar (shown times).
    private readonly Dictionary<(WorkCalendar, long), (DateTime First, DateTime Last)> _dayWork = new();

    private CalendarLayoutResult BuildLayout()
    {
        var view = View.Value;
        _ = Timeline.Revision.Value;
        if (view != CalendarViewKind.List)
        {
            // The list's rows read the selection themselves (only those on screen): a click does not lay out 20,000 rows.
            _ = Timeline.Selected.Value;
            _ = Timeline.Selection.Value;
        }

        _ = Timeline.LocaleRevision.Value;
        _ = Timeline.ZoneRevision.Value;
        _ = Timeline.AxisRevision.Value;
        _ = Timeline.Ranges.Value;
        _ = Timeline.ShowRanges.Value;
        _ = Timeline.CalendarRevision.Value;
        _ = _resources.Value;
        _ = _nowTick.Value;
        _ = WeekNumbers.Value;
        _ = ResourceColumns.Value;
        _ = ResourceOffset.Value;
        var year = view == CalendarViewKind.Year ? _yearScale.Value : null;
        var size = Size.Value;
        var date = Date.Value;
        var narrow = Narrow.Value;
        _dayWork.Clear();
        var days = DaysOf(view, date, narrow);
        return view switch
        {
            CalendarViewKind.Month => BuildMonth(days, WeekStart(new DateTime(date.Year, date.Month, 1)), 6, date.Month, size, narrow),
            CalendarViewKind.Weeks => BuildMonth(days, WeekStart(date), WeekCount, 0, size, narrow),
            CalendarViewKind.List => BuildList(days, size, narrow),
            CalendarViewKind.Year when year is not null => year.Lay(this, date, size, narrow),
            _ => BuildGrid(view, days, size, narrow),
        };
    }

    // ---- events in a range --------------------------------------------------------------------------------------------

    /// <summary>Whether an event shows: not removed, on a shown resource, through the filter.</summary>
    public bool Passes(ScheduledEvent e)
    {
        if (e.IsRemoved)
        {
            return false;
        }

        var list = _resources.Peek();
        if (list is not null)
        {
            var on = false;
            foreach (var r in list)
            {
                if (e.IsAssignedTo(r))
                {
                    on = true;
                    break;
                }
            }

            if (!on)
            {
                return false;
            }
        }

        return Options.EventFilter?.Invoke(e) ?? true;
    }

    /// <summary>
    /// Whether an event is drawn across whole days (the all-day strip, a bar in the month): a milestone (see
    /// <see cref="CalendarOptions.MilestonesAllDay"/>), or one that covers all the working time of the days it touches
    /// (its own calendar's), from the first working instant of its first day to the last of its last.
    /// </summary>
    public bool IsAllDay(ScheduledEvent e)
    {
        if (e.IsMilestone)
        {
            return Options.MilestonesAllDay;
        }

        var s = Shown(e.Start);
        var t = Shown(e.End);
        if (t <= s)
        {
            return false;
        }

        var calendar = Schedule.CalendarOf(e);
        return s <= DayWork(calendar, s.Date).First && t >= DayWork(calendar, t.AddTicks(-1).Date).Last;
    }

    /// <summary>The first and last working instants of a display day by a calendar (a day off: midnight to midnight).</summary>
    internal (DateTime First, DateTime Last) DayWork(WorkCalendar calendar, DateTime day)
    {
        if (_dayWork.TryGetValue((calendar, day.Ticks), out var known))
        {
            return known;
        }

        var start = Back(day);
        var end = Back(day.AddDays(1));
        var first = Shown(calendar.NextWorkingInstant(start));
        var last = Shown(calendar.PreviousWorkingInstant(end));
        var result = first.Date == day && first < day.AddDays(1) && last > day
            ? (first, last)
            : (day, day.AddDays(1));
        _dayWork[(calendar, day.Ticks)] = result;
        return result;
    }

    private int Colour(ScheduledEvent e) => Timeline.Options.ColourOf(e) & 7;

    private string EventClasses(ScheduledEvent e, string kind)
    {
        var sb = new StringBuilder(kind).Append(" step-").Append(Colour(e));
        if (Timeline.Selected.Peek() == e.Id)
        {
            sb.Append(" selected primary");
        }
        else if (Timeline.Selection.Value.Contains(e.Id))
        {
            sb.Append(" selected");
        }

        if (e.Conflict)
        {
            sb.Append(" conflict");
        }

        if (e.IsMilestone)
        {
            sb.Append(" milestone");
        }

        if (e.SeriesId is not null)
        {
            sb.Append(" repeat");
        }

        return sb.Append(Timeline._rules.Classes(e)).ToString();
    }

    private string LabelOf(ScheduledEvent e)
    {
        var s = Shown(e.Start);
        var t = Shown(e.End);
        var l = Locale;
        return e.IsMilestone
            ? e.Name + ", " + l.DateAndTime(s)
            : e.Name + ", " + l.DateAndTime(s) + " – " + (t.Date == s.Date ? l.Clock(t) : l.DateAndTime(t));
    }

    // ---- the time grid ------------------------------------------------------------------------------------------------

    private CalendarLayoutResult BuildGrid(CalendarViewKind view, List<DateTime> days, (int W, int H) size, bool narrow)
    {
        var hours = Timeline.VisibleHours;
        var gutter = narrow ? NarrowGutter : GutterWidth;

        // 0.8.0 part 2: resource columns: each day once a shown resource (a phone: one day, one or two resources from the
        // offset). The columns' days are the axis's days: a day appears once per resource.
        int[] colRes = [];
        var colCals = new List<WorkCalendar>?[0];
        var minW = 24;
        if (ByResource(view) && ColumnResourceIds() is { Count: > 0 } ids)
        {
            if (narrow)
            {
                var k = Math.Min(ids.Count, PhoneColumns(size.W));
                var at = Math.Max(0, Math.Min(ResourceOffset.Peek(), ids.Count - k));
                var window = new List<int>(k);
                for (var i = 0; i < k; i++)
                {
                    window.Add(ids[at + i]);
                }

                ids = window;
                days = [days[0]];
            }
            else
            {
                minW = Math.Max(40, Options.ResourceColumnWidth);
            }

            var expanded = new List<DateTime>(days.Count * ids.Count);
            colRes = new int[days.Count * ids.Count];
            colCals = new List<WorkCalendar>?[colRes.Length];
            foreach (var d in days)
            {
                foreach (var id in ids)
                {
                    colRes[expanded.Count] = id;
                    colCals[expanded.Count] = [Schedule.Resources[id].Calendar ?? Schedule.Calendar];
                    expanded.Add(d);
                }
            }

            days = expanded;
        }

        var axis = new CalendarAxis(Schedule, days, hours?.From ?? 0, hours?.To ?? 24);
        var n = days.Count;
        var colW = Math.Max(minW, (size.W - gutter) / Math.Max(1, n));
        var pxHour = Math.Max(20, Options.HourHeight);
        var body = axis.Minutes * pxHour / 60;
        var today = TodayDate;
        var l = Locale;

        // The columns and their shading.
        var columns = new List<DayColumn>(n);
        var severalDays = colRes.Length > 0 && days[0] != days[^1];
        for (var c = 0; c < n; c++)
        {
            var d = days[c];
            var cals = colRes.Length > 0 ? colCals[c]! : ShownCalendars();
            var off = !AnyWork(d, cals);
            var dst = axis.Kind(c) != 0 ? Timeline.F(TimelineText.Hours, TimeText.Int((int)Math.Round((axis.EndOf(c) - axis.StartOf(c)).TotalHours))) : null;
            var shade = Shade(axis, c, d, pxHour, off, cals);
            var rid = colRes.Length > 0 ? colRes[c] : -1;
            var rname = rid >= 0 ? Schedule.Resources[rid].Name : "";
            var key = TimeText.Iso(d) + "|" + TimeText.Int(c) + "|" + TimeText.Int(colW) + "|" + shade + "|" + (dst ?? "") + "|" + l.Name + (d == today ? "|t" : "") + "|" + TimeText.Int(gutter)
                + (rid >= 0 ? "|r" + TimeText.Int(rid) + "|" + rname + (severalDays ? "|d" : "") : "");
            columns.Add(Keep(_columns, _nextColumns, key, k => new DayColumn(k)
            {
                Index = c, Date = d, Today = d == today, Off = off, Outside = OutsideValid(d), Dst = dst,
                Weekday = l.ShortDays[(int)d.DayOfWeek], Number = Fill(CalendarText.DayOnly, TimeText.Int(d.Day)),
                Label = (rid >= 0 ? rname + ", " : "") + l.Days[(int)d.DayOfWeek] + " " + LongDayMonth(d), Shade = shade, X = c * colW, Width = colW,
                ResourceId = rid, ResourceName = rname, ShowDay = severalDays,
            }));
        }

        Swap(ref _columns, ref _nextColumns);

        // Events: timed blocks by column, all-day bars across the strip.
        var first = axis.StartOf(0);
        var last = axis.EndOf(n - 1);
        var perColumn = new List<int>[n];
        for (var c = 0; c < n; c++)
        {
            perColumn[c] = new List<int>();
        }

        var strip = new List<int>();
        var stripFirst = new List<int>();
        var stripLast = new List<int>();
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved || e.End < first || e.Start >= last || !Passes(e))
            {
                continue;
            }

            if (e.Start == e.End && e.End == first && !e.IsMilestone)
            {
                continue;
            }

            if (colRes.Length > 0)
            {
                // Resource columns: in each column of a resource it is on, a piece a column.
                var allDay = IsAllDay(e);
                var a0 = Shown(e.Start).Date;
                var a1 = e.IsMilestone ? a0 : Shown(e.End).AddTicks(-1).Date;
                for (var c = 0; c < n; c++)
                {
                    if (!e.IsAssignedTo(colRes[c]))
                    {
                        continue;
                    }

                    if (allDay)
                    {
                        if (days[c] >= a0 && days[c] <= a1)
                        {
                            strip.Add(e.Id);
                            stripFirst.Add(c);
                            stripLast.Add(c);
                        }
                    }
                    else if (e.Start < axis.EndOf(c) && (e.End > axis.StartOf(c) || e.IsMilestone && e.Start >= axis.StartOf(c)))
                    {
                        perColumn[c].Add(e.Id);
                    }
                }

                continue;
            }

            if (IsAllDay(e))
            {
                var d0 = Shown(e.Start).Date;
                var d1 = e.IsMilestone ? d0 : Shown(e.End).AddTicks(-1).Date;
                var c0 = ColumnOf(days, d0, true);
                var c1 = ColumnOf(days, d1, false);
                if (c0 <= c1 && c0 < n && c1 >= 0)
                {
                    strip.Add(e.Id);
                    stripFirst.Add(c0);
                    stripLast.Add(c1);
                }

                continue;
            }

            for (var c = 0; c < n; c++)
            {
                if (e.Start < axis.EndOf(c) && (e.End > axis.StartOf(c) || e.IsMilestone && e.Start >= axis.StartOf(c)))
                {
                    perColumn[c].Add(e.Id);
                }
            }
        }

        var blocks = new List<CalendarBlock>();
        for (var c = 0; c < n; c++)
        {
            LayColumn(axis, c, perColumn[c], colW, pxHour, blocks);
        }

        Swap(ref _blocks, ref _nextBlocks);

        // The all-day strip: lanes, three at most (two on a phone), then "+n more".
        var capacity = narrow ? 2 : 3;
        var (stripBars, stripMore, lanes) = LayBars(strip, stripFirst, stripLast, n, capacity, 0, colW, 0, LaneHeight, 3, days);
        var stripHeight = Math.Max(1, lanes) * LaneHeight + 6;

        // The gutter: an hour a label (a repeated hour twice).
        var gutterLabels = new List<GutterLabel>();
        for (var h = axis.From / 60; h * 60 < axis.From + axis.Minutes - (axis.InsertAt >= 0 ? axis.InsertLength : 0); h++)
        {
            var wall = h * 60;
            var y = (wall - axis.From + (axis.InsertAt >= 0 && wall >= axis.InsertAt + axis.InsertLength ? axis.InsertLength : 0)) * pxHour / 60;
            if (h > axis.From / 60)
            {
                gutterLabels.Add(new GutterLabel("h" + TimeText.Int(h) + l.Name + (l.Clock24 ? "" : "a"), y, l.Hour(new DateTime(2000, 1, 1).AddHours(h)), false));
            }

            if (axis.InsertAt >= 0 && wall == axis.InsertAt)
            {
                gutterLabels.Add(new GutterLabel("r" + TimeText.Int(h), y + axis.InsertLength * pxHour / 60, l.Hour(new DateTime(2000, 1, 1).AddHours(h)), true));
            }
        }

        // The now line, across today's column.
        var nowColumn = -1;
        var nowY = 0;
        var nowSpan = 0;
        for (var c = 0; c < n; c++)
        {
            if (days[c] == today)
            {
                var a = axis.AxisOf(c, Timeline.Now());
                if (a >= 0 && a <= axis.Minutes)
                {
                    nowColumn = nowColumn < 0 ? c : nowColumn;
                    nowY = (int)(a * pxHour / 60);
                    nowSpan++;
                }
            }
        }

        Swap(ref _bars, ref _nextBars);
        Swap(ref _cells, ref _nextCells);
        return new CalendarLayoutResult
        {
            View = view, Narrow = narrow, Columns = columns, Blocks = blocks, StripBars = stripBars, StripMore = stripMore,
            StripHeight = stripHeight, Gutter = gutterLabels, Bands = BandsOf(axis, days, colW, pxHour, colRes), Axis = axis, Gutter0 = gutter,
            ColumnWidth = colW, BodyHeight = body, Slots = axis.Minutes / Options.SlotMinutes, NowColumn = nowColumn, NowY = nowY, Days = days,
            ColumnResources = colRes, NowSpan = Math.Max(1, nowSpan),
        };
    }

    // The column of a day: the first shown at or after it (from), or the last at or before it.
    private static int ColumnOf(IReadOnlyList<DateTime> days, DateTime d, bool from)
    {
        if (from)
        {
            for (var c = 0; c < days.Count; c++)
            {
                if (days[c] >= d)
                {
                    return c;
                }
            }

            return days.Count;
        }

        for (var c = days.Count - 1; c >= 0; c--)
        {
            if (days[c] <= d)
            {
                return c;
            }
        }

        return -1;
    }

    // Whether any shown resource (or the schedule's calendar) works on a day.
    private bool AnyWork(DateTime day) => AnyWork(day, ShownCalendars());

    private static bool AnyWork(DateTime day, List<WorkCalendar> calendars)
    {
        foreach (var cal in calendars)
        {
            if (cal.IsWorkingDay(day))
            {
                return true;
            }
        }

        return false;
    }

    private List<WorkCalendar> ShownCalendars()
    {
        var list = new List<WorkCalendar>();
        var shown = _resources.Peek();
        foreach (var r in Schedule.Resources)
        {
            if (r.IsRemoved || shown is not null && !Shows(r.Id))
            {
                continue;
            }

            var cal = r.Calendar ?? Schedule.Calendar;
            if (!list.Contains(cal))
            {
                list.Add(cal);
            }
        }

        if (list.Count == 0)
        {
            list.Add(Schedule.Calendar);
        }

        return list;
    }

    // A column's background: outside the working hours of every shown calendar (the night shade; a day off, the weekend
    // shade), the hour a short day skips and the hour a plain day lacks beside a long one hatched. Integer pixels.
    private static string Shade(CalendarAxis axis, int column, DateTime day, int pxHour, bool off, List<WorkCalendar> calendars)
    {
        var layers = new StringBuilder();
        var skip = axis.Skipped(column) ?? axis.Empty(column);
        if (skip is { } s)
        {
            layers.Append("--cal-skip-top:").Append(s.Top * pxHour / 60).Append("px;--cal-skip-h:").Append(s.Length * pxHour / 60).Append("px;");
        }

        if (off)
        {
            return layers.Append("background:var(--tl-weekend)").ToString();
        }

        // Working minutes of the day: a minute works when any shown calendar works then (wall clock of the day).
        var open = new List<(int From, int To)>();
        foreach (var cal in calendars)
        {
            foreach (var h in cal.HoursOf(day))
            {
                open.Add(((int)h.Start.TotalMinutes, (int)h.End.TotalMinutes));
            }
        }

        if (open.Count == 0)
        {
            return layers.Append("background:var(--tl-weekend)").ToString();
        }

        // Merge (a handful of stretches: insertion sort).
        for (var i = 1; i < open.Count; i++)
        {
            var x = open[i];
            var j = i - 1;
            while (j >= 0 && open[j].From > x.From)
            {
                open[j + 1] = open[j];
                j--;
            }

            open[j + 1] = x;
        }

        var g = new StringBuilder("background-image:linear-gradient(to bottom");
        var at = 0;
        var end = axis.Minutes * pxHour / 60;
        var cursor = 0;
        foreach (var (from, to) in open)
        {
            if (to <= cursor)
            {
                continue;
            }

            var y0 = Math.Max(0, axis.WallToAxis(column, Math.Max(from, cursor)) * pxHour / 60);
            var y1 = Math.Min(end, axis.WallToAxis(column, to) * pxHour / 60);
            if (y0 > at)
            {
                g.Append(",var(--tl-night) ").Append(at).Append("px ").Append(y0).Append("px");
            }

            if (y1 > y0)
            {
                g.Append(",transparent ").Append(y0).Append("px ").Append(y1).Append("px");
                at = Math.Max(at, y1);
            }

            cursor = Math.Max(cursor, to);
        }

        if (at < end)
        {
            g.Append(",var(--tl-night) ").Append(at).Append("px ").Append(end).Append("px");
        }

        return layers.Append(g.Append(')')).ToString();
    }

    // The blocks of one day column: overlapping events side by side.
    private void LayColumn(CalendarAxis axis, int c, List<int> ids, int colW, int pxHour, List<CalendarBlock> into)
    {
        var n = ids.Count;
        if (n == 0)
        {
            return;
        }

        var top = new int[n];
        var bottom = new int[n];
        var realBottom = new int[n];
        var axisTop = new double[n];
        var axisBottom = new double[n];
        var height = axis.Minutes * pxHour / 60;
        for (var i = 0; i < n; i++)
        {
            var e = Schedule.Events[ids[i]];
            var a0 = Math.Max(0, axis.AxisOf(c, e.Start));
            var a1 = Math.Min(axis.Minutes, axis.AxisOf(c, e.End));
            a0 = Math.Min(a0, axis.Minutes);
            axisTop[i] = a0;
            axisBottom[i] = Math.Max(a0, a1);
            top[i] = (int)(a0 * pxHour / 60);
            realBottom[i] = (int)(axisBottom[i] * pxHour / 60);
            // A short event keeps a least height; the layout uses the drawn height, so drawn blocks never overlap.
            bottom[i] = Math.Max(realBottom[i], top[i] + MinBlock);
            if (bottom[i] > height)
            {
                top[i] = Math.Max(0, height - MinBlock);
                bottom[i] = height;
            }
        }

        var order = new int[n];
        var column = new int[n];
        var columns = new int[n];
        var span = new int[n];
        CalendarLayout.Columns(n, top, bottom, order, column, columns, span);
        var inner = colW - 6;
        var l = Locale;
        for (var i = 0; i < n; i++)
        {
            var e = Schedule.Events[ids[i]];
            var x0 = inner * column[i] / columns[i];
            var x1 = inner * (column[i] + span[i]) / columns[i];
            var x = c * colW + 1 + x0;
            var w = Math.Max(4, x1 - x0 - 2);
            var y = top[i];
            var h = Math.Max(MinBlock, bottom[i] - top[i]) - 1;
            var firstPiece = e.Start >= axis.StartOf(c);
            var lastPiece = e.End <= axis.EndOf(c);
            var s = Shown(e.Start);
            var t = Shown(e.End);
            var time = e.IsMilestone ? l.Clock(s) : l.Clock(s) + " – " + l.Clock(t);
            var hatch = Hatch(e, axis, c, axisTop[i], axisBottom[i]);
            var classes = EventClasses(e, "cal-ev cal-block") + (h < 40 ? " short" : "") + (firstPiece ? "" : " cont-top") + (lastPiece ? "" : " cont-bottom");
            // x and width are not in the key: a block whose neighbours changed keeps its element and moves (Moved).
            var key = TimeText.Int(e.Id) + "|" + TimeText.Int(c) + "|" + TimeText.Int(y) + "," + TimeText.Int(h) + "|" + classes + "|" + e.Name + "|" + time + "|" + hatch + "|" + l.Name;
            var a0 = (int)axisTop[i];
            var a1 = (int)axisBottom[i];
            var block = Keep(_blocks, _nextBlocks, key, k => new CalendarBlock(k)
            {
                Id = e.Id, Column = c, X = x, Y = y, Width = w, Height = h, Classes = classes, Name = e.Name, Time = time, Hatch = hatch,
                First = firstPiece, Last = lastPiece, TopMinutes = a0, Minutes = a1 - a0, Label = LabelOf(e),
            });
            if (block.X != x || block.Width != w)
            {
                block.X = x;
                block.Width = w;
                block.Moved.Value = block.Moved.Peek() + 1;
            }

            into.Add(block);
        }
    }

    // The stretches of a block outside its event's working time, as "top%,height%;..." (null: none): the calendar's working
    // hours of that day, on the display wall clock.
    private string? Hatch(ScheduledEvent e, CalendarAxis axis, int c, double a0, double a1)
    {
        if (e.IsMilestone || a1 - a0 < 1)
        {
            return null;
        }

        var calendar = Schedule.CalendarOf(e);
        var day = Shown(axis.StartOf(c)).Date;
        var w0 = (Shown(axis.TimeAt(c, a0)) - day).TotalMinutes;
        var w1 = (Shown(axis.TimeAt(c, a1)) - day).TotalMinutes;
        if (a1 >= axis.Minutes)
        {
            w1 = Math.Max(w1, 24 * 60);
        }

        var sb = new StringBuilder();
        var span = a1 - a0;
        var at = w0;
        void Add(double from, double to)
        {
            if (to - from < 1)
            {
                return;
            }

            var y0 = (axis.WallToAxis(c, (int)from) - a0) / span * 100;
            var y1 = (axis.WallToAxis(c, (int)to) - a0) / span * 100;
            y0 = Math.Max(0, y0);
            y1 = Math.Min(100, y1);
            if (y1 - y0 >= 1)
            {
                sb.Append(sb.Length == 0 ? "" : ";").Append((int)y0).Append(',').Append((int)Math.Ceiling(y1 - y0));
            }
        }

        foreach (var h in calendar.HoursOf(day))
        {
            var open = h.Start.TotalMinutes;
            var close = h.End.TotalMinutes;
            if (close <= at)
            {
                continue;
            }

            if (open > at)
            {
                Add(at, Math.Min(open, w1));
            }

            at = Math.Max(at, close);
            if (at >= w1)
            {
                break;
            }
        }

        if (at < w1)
        {
            Add(at, w1);
        }

        return sb.Length == 0 ? null : sb.ToString();
    }

    // The timeline's time ranges in the day columns (those across every row, and those of a shown resource).
    private List<CalendarBand> BandsOf(CalendarAxis axis, List<DateTime> days, int colW, int pxHour, int[] colRes)
    {
        var list = new List<CalendarBand>();
        if (!Timeline.ShowRanges.Peek())
        {
            return list;
        }

        foreach (var r in Timeline.Ranges.Peek())
        {
            if (r.ResourceId is int rid && !Shows(rid) || !Timeline.IsToneVisible(r.Tone))
            {
                continue;
            }

            for (var c = 0; c < days.Count; c++)
            {
                if (r.End < axis.StartOf(c) || r.Start >= axis.EndOf(c) || colRes.Length > 0 && r.ResourceId is int own && own != colRes[c])
                {
                    continue;
                }

                var y0 = (int)(Math.Max(0, axis.AxisOf(c, r.Start)) * pxHour / 60);
                var y1 = (int)(Math.Min(axis.Minutes, axis.AxisOf(c, r.End)) * pxHour / 60);
                var tone = r.Tone switch { RangeTone.Accent => " accent", RangeTone.Warning => " warning", RangeTone.Danger => " danger", _ => "" };
                list.Add(new CalendarBand(r.Id + "|" + TimeText.Int(c) + "|" + TimeText.Int(y0) + "," + TimeText.Int(y1) + "," + TimeText.Int(colW))
                {
                    Name = r.Name, Classes = (r.IsDeadline ? "cal-band deadline" : "cal-band") + tone,
                    X = c * colW, Y = y0, Width = colW, Height = Math.Max(r.IsDeadline ? 0 : 2, y1 - y0),
                });
            }
        }

        return list;
    }

    // ---- bars in lanes (the all-day strip and the month) ---------------------------------------------------------------

    // Bars of one row: lanes up to capacity, a day's last line "+n more" when it has more than fit. Returns the bars (split
    // where a day hides them), the "+n more" cells and the lanes used.
    private (List<CalendarBar> Bars, List<MonthCell> More, int Lanes) LayBars(
        List<int> ids, List<int> firstCol, List<int> lastCol, int cols, int capacity, int row, int colW, int y0, int laneH, int x0, IReadOnlyList<DateTime> days, int dayBase = 0, List<string?>? times = null)
    {
        var n = ids.Count;
        var bars = new List<CalendarBar>();
        var more = new List<MonthCell>();
        if (n == 0)
        {
            return (bars, more, 0);
        }

        // By first column, the longest first, then by start.
        var order = new int[n];
        var keys = new long[n];
        for (var i = 0; i < n; i++)
        {
            order[i] = i;
            var e = Schedule.Events[ids[i]];
            var len = lastCol[i] - firstCol[i];
            keys[i] = ((long)Math.Max(0, firstCol[i]) << 56) | ((long)(63 - Math.Min(63, len)) << 50) | ((long)(times?[i] is null ? 0 : 1) << 49)
                | ((e.Start.Ticks / TimeSpan.TicksPerMinute) & ((1L << 49) - 1));
        }

        SortByKey(order, keys, n);
        var first = new int[n];
        var last = new int[n];
        for (var k = 0; k < n; k++)
        {
            first[k] = Math.Max(0, firstCol[order[k]]);
            last[k] = Math.Min(cols - 1, lastCol[order[k]]);
        }

        var lane = new int[n];
        var used = CalendarLayout.Lanes(n, first, last, cols, capacity, lane);

        // Items per day, and the lanes that show each day.
        var count = new int[cols];
        for (var k = 0; k < n; k++)
        {
            for (var d = first[k]; d <= last[k]; d++)
            {
                count[d]++;
            }
        }

        var visible = new int[cols];
        for (var d = 0; d < cols; d++)
        {
            visible[d] = CalendarLayout.VisibleLanes(count[d], capacity);
        }

        var shown = new int[cols];
        for (var k = 0; k < n; k++)
        {
            if (lane[k] < 0)
            {
                continue;
            }

            var e = Schedule.Events[ids[order[k]]];
            var time = times?[order[k]];
            // A run of days where its lane shows.
            var runStart = -1;
            for (var d = first[k]; d <= last[k] + 1; d++)
            {
                var shows = d <= last[k] && lane[k] < visible[d];
                if (shows)
                {
                    shown[d]++;
                    if (runStart < 0)
                    {
                        runStart = d;
                    }

                    continue;
                }

                if (runStart >= 0)
                {
                    bars.Add(Bar(e, row, lane[k], runStart, d - 1, first[k], last[k], firstCol[order[k]] < 0 || runStart > first[k], lastCol[order[k]] >= cols || d - 1 < last[k], colW, y0, laneH, x0, time, dayBase));
                    runStart = -1;
                }
            }
        }

        for (var d = 0; d < cols; d++)
        {
            var hidden = count[d] - shown[d];
            if (hidden > 0)
            {
                var label = Fill(CalendarText.More, TimeText.Int(hidden));
                more.Add(Keep(_cells, _nextCells, "m" + TimeText.Int(row) + "|" + TimeText.Int(d) + "|" + TimeText.Int(hidden) + "|" + TimeText.Int(colW) + "|" + TimeText.Int(y0) + "|" + label, k => new MonthCell(k)
                {
                    Index = dayBase + d, Row = row, Column = d, Date = days[dayBase + d], More = hidden, Count = count[d], Label = label,
                    X = d * colW + x0, Y = y0 + Math.Max(0, visible[d]) * laneH, Width = colW - 2 * x0, Height = laneH,
                }));
            }
        }

        return (bars, more, Math.Min(used, capacity));
    }

    private CalendarBar Bar(ScheduledEvent e, int row, int lane, int c0, int c1, int first, int last, bool contLeft, bool contRight, int colW, int y0, int laneH, int inset, string? time, int dayBase)
    {
        var classes = EventClasses(e, time is null ? "cal-ev cal-bar" : "cal-ev cal-item") + (contLeft ? " cont-start" : "") + (contRight ? " cont-end" : "");
        var x = c0 * colW + inset;
        var w = (c1 - c0 + 1) * colW - 2 * inset;
        var y = y0 + lane * laneH;
        var key = "b" + TimeText.Int(e.Id) + "|" + TimeText.Int(row) + "|" + TimeText.Int(c0) + "-" + TimeText.Int(c1) + "|" + TimeText.Int(x) + "," + TimeText.Int(y) + "," + TimeText.Int(w) + "|" + classes + "|" + e.Name + "|" + (time ?? "") + "|" + Locale.Name;
        return Keep(_bars, _nextBars, key, k => new CalendarBar(k)
        {
            Id = e.Id, Row = row, Lane = lane, Column = c0, Span = c1 - c0 + 1, X = x, Y = y, Width = w, Classes = classes, Name = e.Name, Time = time,
            Label = LabelOf(e), Day0 = dayBase + c0, Day1 = dayBase + c1,
        });
    }

    // Indices by a long key, ascending: a merge sort (no comparer delegate).
    internal static void SortByKey(int[] order, long[] keys, int n)
    {
        if (n < 2)
        {
            return;
        }

        var tmp = new int[n];
        for (var width = 1; width < n; width *= 2)
        {
            for (var lo = 0; lo < n; lo += 2 * width)
            {
                var mid = Math.Min(lo + width, n);
                var hi = Math.Min(lo + 2 * width, n);
                int a = lo, b = mid, o = lo;
                while (a < mid && b < hi)
                {
                    tmp[o++] = keys[order[b]] < keys[order[a]] ? order[b++] : order[a++];
                }

                while (a < mid)
                {
                    tmp[o++] = order[a++];
                }

                while (b < hi)
                {
                    tmp[o++] = order[b++];
                }
            }

            Array.Copy(tmp, order, n);
        }
    }

    private static T Keep<T>(Dictionary<string, T> now, Dictionary<string, T> next, string key, Func<string, T> make)
    {
        if (!now.TryGetValue(key, out var item) && !next.TryGetValue(key, out item))
        {
            item = make(key);
        }

        next[key] = item;
        return item;
    }

    private static void Swap<T>(ref Dictionary<string, T> now, ref Dictionary<string, T> next)
    {
        (now, next) = (next, now);
        next.Clear();
    }
}
