using System.Text;
using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.Export;

/// <summary>0.8.0 part 2: what <see cref="CalendarPrint.Print"/> prints and on what paper.</summary>
public sealed class CalendarPrintOptions
{
    /// <summary>
    /// Month, Week, Days, Day, Weeks or List; null (the default) takes the calendar's view (a year prints as months, one a
    /// page).
    /// </summary>
    public CalendarViewKind? View { get; init; }

    /// <summary>A date in the first period to print; null takes the calendar's date.</summary>
    public DateTime? Date { get; init; }

    /// <summary>How many periods to print one after another, a page each (1 to 24): months, weeks, days or lists. Default 1.</summary>
    public int Periods { get; init; } = 1;

    public PaperSize Paper { get; init; } = PaperSize.A4;

    public PageOrientation Orientation { get; init; } = PageOrientation.Landscape;

    /// <summary>The title at the top of every page, before the dates the page shows; null: the dates alone.</summary>
    public string? Title { get; init; }

    /// <summary>The text at the top right of every page; null: today's date.</summary>
    public string? PrintedOn { get; init; }

    /// <summary>A key to the colours along the foot of every page (true by default).</summary>
    public bool Legend { get; init; } = true;

    /// <summary>
    /// The key's text for a colour step (0 to 7, as <see cref="TimelineOptions.ColourOf"/> gives it); "" leaves the colour
    /// out. Null, or a null answer, names the resources of the page's events in that colour.
    /// </summary>
    public Func<int, string?>? LegendName { get; init; }

    /// <summary>The first hour a week or day page shows; null: 8, or earlier for an earlier event.</summary>
    public int? FirstHour { get; init; }

    /// <summary>The hour a week or day page ends at; null: 18, or later for a later event.</summary>
    public int? LastHour { get; init; }

    /// <summary>A CSS selector of an element to show the pages in, on screen, instead of printing (a preview); null prints.</summary>
    public string? PreviewInto { get; init; }

    /// <summary>The name <see cref="TimelineOptions.OnExport"/> is told.</summary>
    public string FileName { get; init; } = "calendar.pdf";
}

/// <summary>0.8.0 part 2: one printed calendar page.</summary>
public sealed class CalendarPrintPage(int number, CalendarViewKind view, DateTime from, DateTime to, string title, int events)
{
    /// <summary>From 1.</summary>
    public int Number { get; } = number;

    /// <summary>Month, Week, Days, Day, Weeks or List.</summary>
    public CalendarViewKind View { get; } = view;

    /// <summary>The first date the page shows.</summary>
    public DateTime From { get; } = from;

    /// <summary>The day after the last.</summary>
    public DateTime To { get; } = to;

    /// <summary>The page's title line, as printed.</summary>
    public string Title { get; } = title;

    /// <summary>The events drawn on the page (an event over several days counts once).</summary>
    public int Events { get; } = events;
}

/// <summary>0.8.0 part 2: the pages <see cref="CalendarPrint.Print"/> prints, in CSS pixels (96 a inch).</summary>
public sealed class CalendarPrintLayout(string pageCss, int pageWidth, int pageHeight, int contentWidth, int contentHeight, int chartHeight, IReadOnlyList<CalendarPrintPage> pages)
{
    /// <summary>The @page size ("A4 landscape").</summary>
    public string PageCss { get; } = pageCss;

    public int PageWidth { get; } = pageWidth;

    public int PageHeight { get; } = pageHeight;

    /// <summary>Inside the 10 mm margins.</summary>
    public int ContentWidth { get; } = contentWidth;

    public int ContentHeight { get; } = contentHeight;

    /// <summary>The calendar's part of a page: the content less the title line and the footer.</summary>
    public int ChartHeight { get; } = chartHeight;

    public IReadOnlyList<CalendarPrintPage> Pages { get; } = pages;
}

/// <summary>
/// 0.8.0 part 2: a calendar on paper. The month, week, days, day, weeks and list views drawn from the model onto pages (the
/// paper and orientation asked for, a title, the date, "Page n of m" and a key to the colours on each), in light colours,
/// through the timeline's print path: <see cref="TimelineOptions.OnExport"/> first (<see cref="ExportKind.Print"/>), then the
/// browser's print dialog, which prints or saves a PDF; or a preview on the page.
/// </summary>
public static class CalendarPrint
{
    private const int Legend = 22;

    /// <summary>The pages a print would have (for a host's own preview or page count).</summary>
    public static CalendarPrintLayout Pages(CalendarModel calendar, CalendarPrintOptions? options = null) => Lay(calendar, options ?? new CalendarPrintOptions(), null);

    /// <summary>
    /// Prints the calendar: tells <see cref="TimelineOptions.OnExport"/> (which may take it over), then opens the print dialog
    /// on the pages; with <see cref="CalendarPrintOptions.PreviewInto"/>, shows them there instead.
    /// </summary>
    public static CalendarPrintLayout Print(CalendarModel calendar, CalendarPrintOptions? options = null)
    {
        if (calendar is null)
        {
            throw new ArgumentNullException(nameof(calendar));
        }

        options ??= new CalendarPrintOptions();
        var timeline = calendar.Timeline;
        if (options.PreviewInto is null)
        {
            var args = new ExportArgs(timeline, ExportKind.Print, options.FileName, "application/pdf", null, null);
            timeline.Options.OnExport?.Invoke(args);
            if (args.Handled)
            {
                return Lay(calendar, options, null);
            }
        }

        var sb = new StringBuilder();
        var layout = Lay(calendar, options, sb);
        var date = options.PrintedOn ?? timeline.Locale.LongDay(TimelineModel.LocalNow()) + " " + TimeText.Int(TimelineModel.LocalNow().Year);
        ExportJs.Print(timeline.InstanceKey, layout.PageCss, layout.ContentWidth, layout.ContentHeight, layout.ChartHeight, options.Title ?? "", date, sb.ToString(), options.PreviewInto ?? "");
        return layout;
    }

    // The pages, and with `ops` their drawing: per page "width\theight\ttitle\tpage words\trtl" and the operations, pages
    // split by form feeds.
    private static CalendarPrintLayout Lay(CalendarModel calendar, CalendarPrintOptions options, StringBuilder? ops)
    {
        if (calendar is null)
        {
            throw new ArgumentNullException(nameof(calendar));
        }

        var paper = TimelineExport.PaperOf(options.Paper, options.Orientation);
        var chartH = paper.ContentHeight - TimelineExport.TitleBand - TimelineExport.FooterBand;
        var view = options.View ?? calendar.View.Peek();
        if (view == CalendarViewKind.Year)
        {
            view = CalendarViewKind.Month;
        }

        var date = (options.Date ?? calendar.Date.Peek()).Date;
        var count = Math.Clamp(options.Periods, 1, 24);
        var pages = new List<CalendarPrintPage>();
        var draw = new Sheet(calendar, options, paper.ContentWidth, chartH);
        var words = calendar.Timeline.Locale[TimelineText.PageOf];
        var rtl = calendar.Timeline.Locale.Direction == TimelineDirection.Rtl ? "1" : "0";
        for (var p = 0; p < count; p++)
        {
            var (from, to, next) = Period(calendar, view, date);
            var period = calendar.TitleOf(view == CalendarViewKind.Weeks ? CalendarViewKind.Days : view, from, to, date);
            var title = options.Title is { Length: > 0 } t ? t + " · " + period : period;
            if (view == CalendarViewKind.List)
            {
                // A list runs on over as many pages as it needs.
                foreach (var (rows, n) in draw.List(from, to))
                {
                    Add(rows, n);
                }
            }
            else
            {
                var n = view switch
                {
                    CalendarViewKind.Month => draw.Month(from, to, date.Month),
                    CalendarViewKind.Weeks => draw.Month(from, to, 0),
                    _ => draw.Grid(from, to),
                };
                Add(draw.Take(), n);
            }

            date = next;

            void Add(string drawn, int events)
            {
                if (ops is not null)
                {
                    if (ops.Length > 0)
                    {
                        ops.Append('\f');
                    }

                    ops.Append(TimeText.Int(paper.ContentWidth)).Append('\t').Append(TimeText.Int(chartH)).Append('\t').Append(Clean(title))
                        .Append('\t').Append(Clean(words)).Append('\t').Append(rtl).Append('\n').Append(drawn);
                }

                pages.Add(new CalendarPrintPage(pages.Count + 1, view, from, to, title, events));
            }
        }

        return new CalendarPrintLayout(paper.Css, paper.PageWidth, paper.PageHeight, paper.ContentWidth, paper.ContentHeight, chartH, pages);
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\f', ' ');

    // A period's dates [from, to) and a date in the next one.
    private static (DateTime From, DateTime To, DateTime Next) Period(CalendarModel c, CalendarViewKind view, DateTime date)
    {
        switch (view)
        {
            case CalendarViewKind.Month:
            {
                var first = new DateTime(date.Year, date.Month, 1);
                var start = c.WeekStart(first);
                var end = c.WeekStart(first.AddMonths(1).AddDays(-1)).AddDays(7);
                return (start, end, first.AddMonths(1));
            }
            case CalendarViewKind.Weeks:
            {
                var start = c.WeekStart(date);
                return (start, start.AddDays(7 * c.WeekCount), start.AddDays(7 * c.WeekCount));
            }
            case CalendarViewKind.Day:
                return (date, date.AddDays(1), date.AddDays(1));
            case CalendarViewKind.Days:
                return (date, date.AddDays(c.DayCount), date.AddDays(c.DayCount));
            case CalendarViewKind.List:
            {
                var (a, b) = c.ListRange(date);
                return (a, b, b);
            }
            default:
            {
                var start = c.WeekStart(date);
                return (start, start.AddDays(7), start.AddDays(7));
            }
        }
    }

    // Draws pages as export.mjs's operations (Chart's: R, T, C, U), in whole CSS pixels and --tl-* token names.
    private sealed class Sheet(CalendarModel c, CalendarPrintOptions o, int width, int height)
    {
        private readonly StringBuilder _ops = new();
        private readonly List<ScheduledEvent> _events = new();
        private readonly HashSet<int> _steps = new();
        private readonly HashSet<int> _counted = new();

        public string Take()
        {
            var s = _ops.ToString();
            _ops.Clear();
            return s;
        }

        private TimelineLocale L => c.Timeline.Locale;

        private int Step(ScheduledEvent e) => c.Timeline.Options.ColourOf(e) & 7;

        // The events shown that touch [from, to) in display time, all-day ones first, then by start and name.
        private List<ScheduledEvent> On(DateTime from, DateTime to)
        {
            var list = new List<ScheduledEvent>();
            foreach (var e in c.Timeline.Schedule.Events)
            {
                if (!c.Passes(e))
                {
                    continue;
                }

                var s = c.Shown(e.Start);
                var t = c.Shown(e.End);
                if (t > s ? s < to && t > from : s >= from && s < to)
                {
                    list.Add(e);
                }
            }

            list.Sort((a, b) =>
            {
                var d = c.IsAllDay(b).CompareTo(c.IsAllDay(a));
                return d != 0 ? d : a.Start != b.Start ? a.Start.CompareTo(b.Start) : string.CompareOrdinal(a.Name, b.Name);
            });
            return list;
        }

        private void Count(ScheduledEvent e)
        {
            _counted.Add(e.Id);
            _steps.Add(Step(e));
        }

        private int Begin()
        {
            _ops.Clear();
            _steps.Clear();
            _counted.Clear();
            return o.Legend ? height - Legend : height;
        }

        // ---- month and weeks ----

        public int Month(DateTime from, DateTime to, int month)
        {
            var bottom = Begin();
            const int head = 22;
            var rows = Math.Max(1, (to - from).Days / 7);
            var cw = width / 7;
            var ch = (bottom - head) / rows;
            Rect(0, 0, width, bottom, "surface");
            for (var d = 0; d < 7; d++)
            {
                Text(d * cw + 6, head / 2, cw - 10, "muted", true, 11, L.ShortDay(from.AddDays(d)));
            }

            var all = On(from, to);
            var more = c.Word(CalendarText.More);
            const int line = 15;
            for (var i = 0; i < rows * 7; i++)
            {
                var day = from.AddDays(i);
                int x = i % 7 * cw, y = head + i / 7 * ch;
                var outside = month != 0 && day.Month != month;
                if (outside || c.Timeline.HiddenDays?.Contains(day.DayOfWeek) == true)
                {
                    Rect(x, y, cw, ch, "weekend");
                }

                Text(x + 6, y + 10, cw - 12, outside ? "muted" : "text", day == c.TodayDate, 11, TimeText.Int(day.Day));
                _events.Clear();
                foreach (var e in all)
                {
                    var s = c.Shown(e.Start);
                    var t = c.Shown(e.End);
                    if (t > s ? s < day.AddDays(1) && t > day : s >= day && s < day.AddDays(1))
                    {
                        _events.Add(e);
                    }
                }

                var room = Math.Max(0, (ch - 22) / line);
                var shown = _events.Count <= room ? _events.Count : Math.Max(0, room - 1);
                for (var k = 0; k < shown; k++)
                {
                    var e = _events[k];
                    Count(e);
                    var ly = y + 20 + k * line;
                    var step = "step-" + TimeText.Int(Step(e));
                    if (c.IsAllDay(e))
                    {
                        Rect(x + 3, ly, cw - 6, line - 2, step + "-soft");
                        Rect(x + 3, ly, 3, line - 2, step);
                        Text(x + 9, ly + (line - 2) / 2, cw - 14, "text", true, 10, e.Name);
                    }
                    else
                    {
                        Rect(x + 4, ly + 4, 5, 5, step);
                        var time = L.Clock(c.Shown(e.Start) < day ? day : c.Shown(e.Start));
                        Text(x + 12, ly + (line - 2) / 2, cw - 16, "text", false, 10, time + " " + e.Name);
                    }
                }

                if (shown < _events.Count)
                {
                    Text(x + 6, y + 20 + shown * line + (line - 2) / 2, cw - 12, "muted", true, 10, TimelineLocale.Fill(more, TimeText.Int(_events.Count - shown)));
                    for (var k = shown; k < _events.Count; k++)
                    {
                        Count(_events[k]);
                    }
                }
            }

            for (var r = 0; r <= rows; r++)
            {
                Rect(0, head + r * ch, cw * 7, 1, "border");
            }

            for (var d = 0; d <= 7; d++)
            {
                Rect(Math.Min(d * cw, cw * 7 - 1), head, 1, rows * ch, "border");
            }

            Key(bottom);
            return _counted.Count;
        }

        // ---- week, days and day ----

        public int Grid(DateTime from, DateTime to)
        {
            var bottom = Begin();
            const int gutter = 44, head = 26;
            var days = Math.Max(1, (to - from).Days);
            var cw = (width - gutter) / days;
            var all = On(from, to);

            // The hours: 8 to 18, or wider to hold the events, or as asked.
            int h0 = 8, h1 = 18;
            var allDay = new int[days];
            foreach (var e in all)
            {
                if (c.IsAllDay(e))
                {
                    for (var d = 0; d < days; d++)
                    {
                        if (c.Shown(e.Start) < from.AddDays(d + 1) && c.Shown(e.End) > from.AddDays(d))
                        {
                            allDay[d]++;
                        }
                    }

                    continue;
                }

                var s = c.Shown(e.Start);
                var t = c.Shown(e.End);
                if (s.Date == t.Date || t.TimeOfDay == TimeSpan.Zero && t.Date == s.Date.AddDays(1))
                {
                    h0 = Math.Min(h0, s.Hour);
                    h1 = Math.Max(h1, t.TimeOfDay == TimeSpan.Zero && t > s ? 24 : t.Minute > 0 ? t.Hour + 1 : t.Hour);
                }
                else
                {
                    (h0, h1) = (0, 24);
                }
            }

            h0 = Math.Clamp(o.FirstHour ?? h0, 0, 23);
            h1 = Math.Clamp(o.LastHour ?? h1, h0 + 1, 24);
            const int stripLine = 15;
            var stripRows = Math.Min(4, allDay.Length == 0 ? 0 : allDay.Max());
            var strip = stripRows == 0 ? 0 : stripRows * stripLine + 6;
            var top = head + strip;
            var hourPx = Math.Max(8, (bottom - top) / (h1 - h0));
            var body = hourPx * (h1 - h0);
            Rect(0, 0, width, bottom, "surface");

            for (var d = 0; d < days; d++)
            {
                var day = from.AddDays(d);
                var x = gutter + d * cw;
                if (c.Timeline.HiddenDays?.Contains(day.DayOfWeek) == true || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday && days > 1)
                {
                    Rect(x, top, cw, body, "weekend");
                }

                Text(x + 6, head / 2, cw - 10, day == c.TodayDate ? "text" : "muted", true, 11, L.ShortDay(day) + " " + TimeText.Int(day.Day));
            }

            for (var h = h0; h <= h1; h++)
            {
                var y = top + (h - h0) * hourPx;
                Rect(gutter, y, cw * days, 1, h == h0 || h == h1 ? "border" : "grid");
                if (h < h1)
                {
                    Text(4, y + 7, gutter - 8, "muted", false, 9, L.Hour(new DateTime(2000, 1, 1, h, 0, 0)));
                }
            }

            for (var d = 0; d <= days; d++)
            {
                Rect(Math.Min(gutter + d * cw, gutter + cw * days - 1), 0, 1, top + body, "border");
            }

            Rect(gutter, head - 1, cw * days, 1, "border");

            // The all-day strip, a line an event, its first day onwards.
            var lanes = new int[days];
            foreach (var e in all)
            {
                if (!c.IsAllDay(e))
                {
                    continue;
                }

                Count(e);
                var d0 = Math.Max(0, (c.Shown(e.Start).Date - from).Days);
                var d1 = Math.Min(days - 1, Math.Max(d0, (c.Shown(e.End).AddTicks(-1).Date - from).Days));
                var lane = 0;
                for (var d = d0; d <= d1; d++)
                {
                    lane = Math.Max(lane, lanes[d]);
                }

                for (var d = d0; d <= d1; d++)
                {
                    lanes[d] = lane + 1;
                }

                if (lane >= stripRows)
                {
                    continue;
                }

                var step = "step-" + TimeText.Int(Step(e));
                int x = gutter + d0 * cw + 2, y = head + 3 + lane * stripLine, w = (d1 - d0 + 1) * cw - 4;
                Rect(x, y, w, stripLine - 2, step + "-soft");
                Rect(x, y, 3, stripLine - 2, step);
                Text(x + 6, y + (stripLine - 2) / 2, w - 9, "text", true, 10, e.Name);
            }

            // The timed events of each day, side by side where they overlap.
            for (var d = 0; d < days; d++)
            {
                var day = from.AddDays(d);
                var a = day.AddHours(h0);
                var b = day.AddHours(h1);
                _events.Clear();
                foreach (var e in all)
                {
                    if (!c.IsAllDay(e) && c.Shown(e.Start) < b && (c.Shown(e.End) > a || c.Shown(e.End) == c.Shown(e.Start) && c.Shown(e.Start) >= a))
                    {
                        _events.Add(e);
                    }
                }

                var i = 0;
                while (i < _events.Count)
                {
                    // A cluster: events that overlap one another, in lanes.
                    var j = i;
                    var end = Clip(_events[i], a, b).End;
                    var ends = new List<DateTime>();
                    var lane = new int[_events.Count];
                    while (j < _events.Count && (j == i || Clip(_events[j], a, b).Start < end))
                    {
                        var (s, t) = Clip(_events[j], a, b);
                        var k = ends.FindIndex(x => x <= s);
                        if (k < 0)
                        {
                            ends.Add(t);
                            k = ends.Count - 1;
                        }
                        else
                        {
                            ends[k] = t;
                        }

                        lane[j] = k;
                        if (t > end)
                        {
                            end = t;
                        }

                        j++;
                    }

                    var w = (cw - 4) / Math.Max(1, ends.Count);
                    for (var k = i; k < j; k++)
                    {
                        var e = _events[k];
                        Count(e);
                        var (s, t) = Clip(e, a, b);
                        var y0 = top + (int)Math.Round((s - a).TotalHours * hourPx);
                        var y1 = Math.Max(y0 + 12, top + (int)Math.Round((t - a).TotalHours * hourPx));
                        var x = gutter + d * cw + 2 + lane[k] * w;
                        var step = "step-" + TimeText.Int(Step(e));
                        Rect(x, y0 + 1, w - 2, y1 - y0 - 2, step + "-soft");
                        Rect(x, y0 + 1, 3, y1 - y0 - 2, step);
                        Clip(x, y0 + 1, w - 2, y1 - y0 - 2);
                        Text(x + 6, y0 + 8, w - 10, "text", true, 10, e.Name);
                        if (y1 - y0 >= 28)
                        {
                            Text(x + 6, y0 + 21, w - 10, "muted", false, 9, c.TimeOf(e));
                        }

                        Unclip();
                    }

                    i = j;
                }
            }

            Key(bottom);
            return _counted.Count;
        }

        private (DateTime Start, DateTime End) Clip(ScheduledEvent e, DateTime a, DateTime b)
        {
            var s = c.Shown(e.Start);
            var t = c.Shown(e.End);
            if (t <= s)
            {
                t = s.AddMinutes(30);
            }

            return (s < a ? a : s, t > b ? b : t);
        }

        // ---- the list ----

        public IEnumerable<(string Ops, int Events)> List(DateTime from, DateTime to)
        {
            var bottom = Begin();
            const int dayH = 26, rowH = 20;
            var y = 0;
            var any = false;
            var allDay = c.Word(CalendarText.AllDay);
            for (var day = from; day < to; day = day.AddDays(1))
            {
                _events.Clear();
                foreach (var e in On(day, day.AddDays(1)))
                {
                    _events.Add(e);
                }

                if (_events.Count == 0)
                {
                    continue;
                }

                // A day's heading stays with at least its first row.
                if (y + dayH + rowH > bottom && any)
                {
                    Key(bottom);
                    yield return (Take(), _counted.Count);
                    Begin();
                    y = 0;
                }

                any = true;
                Rect(0, y, width, dayH - 4, "weekend");
                Text(8, y + (dayH - 4) / 2, width - 16, "text", true, 12, L.LongDay(day) + " " + TimeText.Int(day.Year));
                y += dayH;
                foreach (var e in _events.ToArray())
                {
                    if (y + rowH > bottom)
                    {
                        Key(bottom);
                        yield return (Take(), _counted.Count);
                        Begin();
                        y = 0;
                    }

                    Count(e);
                    var step = "step-" + TimeText.Int(Step(e));
                    var s = c.Shown(e.Start);
                    var t = c.Shown(e.End);
                    var when = c.IsAllDay(e) || s <= day && t >= day.AddDays(1)
                        ? allDay
                        : L.Clock(s < day ? day : s) + " – " + L.Clock(t > day.AddDays(1) ? day.AddDays(1) : t);
                    Text(8, y + rowH / 2, 120, "muted", false, 10, when);
                    Rect(136, y + rowH / 2 - 4, 8, 8, step);
                    var who = e.ResourceId >= 0 && e.ResourceId < c.Timeline.Schedule.Resources.Count ? c.Timeline.Schedule.Resources[e.ResourceId].Name : "";
                    Text(152, y + rowH / 2, width - 152 - 170, "text", false, 11, e.Name);
                    Text(width - 160, y + rowH / 2, 152, "muted", false, 10, who);
                    Rect(8, y + rowH - 1, width - 16, 1, "grid");
                    y += rowH;
                }
            }

            if (!any)
            {
                Text(8, 14, width - 16, "muted", false, 11, c.Options.NoEventsText ?? c.Word(CalendarText.NoEvents));
            }

            Key(bottom);
            yield return (Take(), _counted.Count);
        }

        // ---- the key ----

        private void Key(int top)
        {
            if (!o.Legend || _steps.Count == 0)
            {
                return;
            }

            var x = 0;
            var y = top + Legend / 2 + 2;
            var steps = _steps.ToList();
            steps.Sort();
            foreach (var step in steps)
            {
                var name = o.LegendName?.Invoke(step) ?? NamesOf(step);
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                var w = Math.Min(220, 22 + name.Length * 6);
                if (x + w > width)
                {
                    break;
                }

                Rect(x, y - 5, 10, 10, "step-" + TimeText.Int(step));
                Text(x + 15, y, w - 20, "muted", false, 10, name);
                x += w + 8;
            }
        }

        // The resources of the page's events in a colour, by name.
        private string NamesOf(int step)
        {
            var names = new List<string>();
            var resources = c.Timeline.Schedule.Resources;
            foreach (var id in _counted)
            {
                var e = c.Timeline.Schedule.Events[id];
                if (Step(e) != step || e.ResourceId < 0 || e.ResourceId >= resources.Count)
                {
                    continue;
                }

                var name = resources[e.ResourceId].Name;
                if (!names.Contains(name))
                {
                    names.Add(name);
                }
            }

            names.Sort(string.CompareOrdinal);
            return names.Count > 3 ? string.Join(", ", names.Take(3)) + " …" : string.Join(", ", names);
        }

        // ---- the operations, as Chart writes them ----

        private void Rect(int x, int y, int w, int h, string colour)
        {
            if (w <= 0 || h <= 0)
            {
                return;
            }

            _ops.Append('R').Append('\t').Append(TimeText.Int(x)).Append('\t').Append(TimeText.Int(y)).Append('\t').Append(TimeText.Int(w))
                .Append('\t').Append(TimeText.Int(h)).Append('\t').Append(colour).Append('\n');
        }

        private void Text(int x, int y, int max, string colour, bool bold, int size, string text)
        {
            if (max < 6 || text.Length == 0)
            {
                return;
            }

            _ops.Append('T').Append('\t').Append(TimeText.Int(x)).Append('\t').Append(TimeText.Int(y)).Append('\t').Append(TimeText.Int(max))
                .Append('\t').Append(colour).Append('\t').Append(bold ? "b" : "n").Append('\t').Append(TimeText.Int(size)).Append('\t');
            foreach (var ch in text)
            {
                _ops.Append(ch is '\t' or '\n' or '\r' or '\f' ? ' ' : ch);
            }

            _ops.Append('\n');
        }

        private void Clip(int x, int y, int w, int h) =>
            _ops.Append('C').Append('\t').Append(TimeText.Int(x)).Append('\t').Append(TimeText.Int(y)).Append('\t').Append(TimeText.Int(Math.Max(0, w)))
                .Append('\t').Append(TimeText.Int(Math.Max(0, h))).Append('\n');

        private void Unclip() => _ops.Append('U').Append('\n');
    }
}
