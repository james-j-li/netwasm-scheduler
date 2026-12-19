using NetWasm.UI;
#if NETWASM
using NetWasm.UI.Browser;
#endif
using NetWasm.UI.Reactive;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0: the calendar: a week or a day as a time grid (days as columns, hours running down, an all-day strip on top), or a
/// month of day cells. Styled by the timeline's --tl-* tokens (and a few --cal-* of its own), so one theme styles both.
/// calendar.mjs does the per-frame work (drags, drawing, swipes, the keyboard); C# hears about a gesture once, when it ends.
/// It draws no toolbar: the title (<see cref="CalendarModel.Title"/>), the view switcher and the arrows are the host's.
/// </summary>
public sealed partial class CalendarView(CalendarModel model) : Component
{
    protected override Node Build()
    {
        var m = model;
        var root = Div(
            Class(() => RootClasses(m)),
            Attr("data-cal", m.InstanceKey),
            Attr("data-view", () => ViewName(m.View.Value)),
            Attr("data-hooks", m.HookFlags),
            Attr("data-menu", m.Timeline.Options.OnContextMenu is null ? "false" : "true"),
            Attr("data-press", () => TimeText.Int(m.Timeline.LongPressDelays.Event) + "," + TimeText.Int(m.Timeline.LongPressDelays.Select)),
            Attr("data-clock", () => { _ = m.Timeline.LocaleRevision.Value; return m.Locale.Clock24 ? "24" : "12|" + m.Locale.AmPm[0] + "|" + m.Locale.AmPm[1]; }),
            Attr("data-readonly", () => m.Timeline.ReadOnly.Value ? "true" : null),
            Attr("data-link", () => m.Options.DragWithTimeline ? TimeText.Int(m.Timeline.InstanceKey) : null),
            Attr("dir", () => m.Rtl ? "rtl" : null),
            Attr("lang", () => { _ = m.Timeline.LocaleRevision.Value; return m.Locale.Name; }),
            Attr("role", "region"),
            Attr("aria-roledescription", () => m.Word(CalendarText.RoleDescription)),
            Attr("aria-label", () => m.Title),
            Each(() => new[] { Kind(m.View.Value) }, k => k, k => k switch
            {
                "month" => Month(), "list" => List(), "year" => m.YearScaleShown?.Render(this) as Node ?? Month(), _ => Grid(),
            }),
            Each(() => m.MoreDay.Value is { } d ? [d] : Array.Empty<DateTime>(), d => d, MorePopup),
            P(Class("cal-live"), Attr("role", "status"), Attr("aria-live", "polite"), Text(() => m.Status.Value)));

        OnMount(() =>
        {
            if (!Scheduling.Timeline.TimelineView.HasPage)
            {
                return; // prerender or server render: markup only
            }

#if NETWASM
            using var handle = BrowserDom.GetHandle(root);
            CalendarJs.Attach(handle, m.Command);
#endif
            m._mounted = true;
            m.ScrollToStart();
        });
        OnCleanup(() =>
        {
            m._mounted = false;
            CalendarJs.Detach(m.InstanceKey);
        });
        // A new date range, or a new view of the time grid, opens at the morning (ScrollToHour) or the first event.
        _ = new Effect(() =>
        {
            _ = m.View.Value;
            _ = m.Date.Value;
            if (m._mounted)
            {
                m.ScrollToStart();
            }
        });
        return root;
    }

    private static string ViewName(CalendarViewKind view) => view switch
    {
        CalendarViewKind.Month => "month", CalendarViewKind.Day => "day", CalendarViewKind.List => "list", CalendarViewKind.Year => "year",
        CalendarViewKind.Days => "days", CalendarViewKind.Weeks => "weeks", _ => "week",
    };

    // Which layout draws the view: the time grid, the month's cells or the list.
    private static string Kind(CalendarViewKind view) => view switch
    {
        CalendarViewKind.Month or CalendarViewKind.Weeks => "month", CalendarViewKind.List => "list", CalendarViewKind.Year => "year", _ => "grid",
    };

    private static string RootClasses(CalendarModel m)
    {
        var c = "tl-tokens cal-viewport";
        c += m.Narrow.Value ? " cal-narrow" : "";
        c += m.Timeline.Options.Animate ? "" : " cal-still";
        c += m.Timeline.BarStyle.Value == BarStyle.Solid ? " cal-solid" : "";
        c += m.Timeline.ReadOnly.Value ? " cal-readonly" : "";
        return c;
    }

    // ---- the time grid ------------------------------------------------------------------------------------------------

    private Node Grid()
    {
        var m = model;
        var layout = m.Layout;
        return Div(
            Class("cal-scroll"),
            Div(
                Class("cal-head"),
                Style(() => "height:" + TimeText.Int(CalendarModel.HeaderHeight) + "px"),
                Div(
                    Class("cal-corner"),
                    Style(() => "width:" + TimeText.Int(layout.Value.Gutter0) + "px"),
                    Text(() => m.WeekNumbers.Value == WeekNumbering.None || layout.Value.Columns.Count == 0 ? "" : m.Word(CalendarText.WeekShort) + " " + TimeText.Int(m.WeekNumber(layout.Value.Columns[0].Date)))),
                Div(
                    Class("cal-heads"),
                    Attr("role", "row"),
                    Style(() => "width:" + TimeText.Int(layout.Value.ColumnWidth * layout.Value.Columns.Count) + "px"),
                    Each(() => layout.Value.Columns, c => c.Key, DayHead))),
            Div(
                Class("cal-allday"),
                Style(() => "top:" + TimeText.Int(CalendarModel.HeaderHeight) + "px;height:" + TimeText.Int(layout.Value.StripHeight) + "px"),
                Div(Class("cal-corner cal-allday-label"), Style(() => "width:" + TimeText.Int(layout.Value.Gutter0) + "px"), Text(() => m.Word(CalendarText.AllDay))),
                Div(
                    Class("cal-strip"),
                    Attr("data-strip", "1"),
                    Style(() => "width:" + TimeText.Int(layout.Value.ColumnWidth * layout.Value.Columns.Count) + "px;--cal-col-w:" + TimeText.Int(layout.Value.ColumnWidth) + "px"),
                    Each(() => layout.Value.Columns, c => c.Key, StripCell),
                    Each(() => layout.Value.StripBars, b => b.Key, b => RenderBar(b, strip: true)),
                    Each(() => layout.Value.StripMore, c => c.Key, RenderMore))),
            Div(
                Class("cal-body"),
                Style(() => "height:" + TimeText.Int(layout.Value.BodyHeight) + "px"),
                Div(
                    Class("cal-gutter"),
                    Attr("aria-hidden", "true"),
                    Style(() => "width:" + TimeText.Int(layout.Value.Gutter0) + "px"),
                    Each(() => layout.Value.Gutter, g => g.Key, g => Span(Class(g.Repeated ? "cal-hour repeated" : "cal-hour"), Style("top:" + TimeText.Int(g.Y) + "px"), g.Text)),
                    Span(Class("cal-now-dot"), Style(() => layout.Value.NowColumn >= 0 ? "top:" + TimeText.Int(layout.Value.NowY) + "px" : "display:none"))),
                Div(
                    Class("cal-grid"),
                    Attr("role", "grid"),
                    Attr("tabindex", "0"),
                    Attr("aria-label", () => m.Title),
                    Attr("aria-roledescription", () => m.Word(CalendarText.RoleDescription)),
                    Attr("aria-description", () => m.Word(CalendarText.Help)),
                    Attr("aria-rowcount", () => TimeText.Int(layout.Value.Slots)),
                    Attr("aria-colcount", () => TimeText.Int(layout.Value.Columns.Count)),
                    Attr("aria-activedescendant", () => FocusedSlot(m)),
                    Attr("data-col-w", () => TimeText.Int(layout.Value.ColumnWidth)),
                    Attr("data-hour-px", TimeText.Int(Math.Max(20, m.Options.HourHeight))),
                    Attr("data-snap", TimeText.Int(Math.Max(1, m.Options.SnapMinutes))),
                    Attr("data-slot", TimeText.Int(m.Options.SlotMinutes)),
                    Attr("data-cols", () => TimeText.Int(layout.Value.Columns.Count)),
                    Attr("data-minutes", () => TimeText.Int(layout.Value.Axis?.Minutes ?? 1440)),
                    Attr("data-from", () => TimeText.Int(layout.Value.Axis?.From ?? 0)),
                    Attr("data-ins", () => layout.Value.Axis is { InsertAt: >= 0 } a ? TimeText.Int(a.InsertAt) + "," + TimeText.Int(a.InsertLength) : null),
                    Style(() => "width:" + TimeText.Int(layout.Value.ColumnWidth * layout.Value.Columns.Count) + "px;--cal-slot:" + TimeText.Int(m.Options.SlotMinutes * Math.Max(20, m.Options.HourHeight) / 60) + "px;--cal-hour:" + TimeText.Int(Math.Max(20, m.Options.HourHeight)) + "px"),
                    Each(() => layout.Value.Columns, c => c.Key, Column),
                    Each(() => layout.Value.Bands, b => b.Key, b => Div(Class(b.Classes), Attr("aria-hidden", "true"), Attr("title", b.Name), Style(Pos(b.X, b.Y, b.Width, b.Height)), Span(Class("cal-band-label"), b.Name))),
                    Each(SlotRows, r => r.Key, SlotRow),
                    Div(
                        Class("cal-events"),
                        Attr("role", "group"),
                        Each(() => layout.Value.Blocks, b => b.Key, RenderBlock)),
                    Div(Class("cal-now"), Attr("aria-hidden", "true"), Style(() => layout.Value.NowColumn is var c and >= 0 && c < layout.Value.Columns.Count
                        ? Pos(layout.Value.Columns[c].X, layout.Value.NowY, layout.Value.ColumnWidth * layout.Value.NowSpan, 0)
                        : "display:none")),
                    Div(Class("cal-focus"), Attr("aria-hidden", "true"), Style(() => FocusStyle(m))))));
    }

    private static string Pos(int x, int y, int w, int h) =>
        "inset-inline-start:" + TimeText.Int(x) + "px;top:" + TimeText.Int(y) + "px;width:" + TimeText.Int(w) + "px" + (h > 0 ? ";height:" + TimeText.Int(h) + "px" : "");

    private static string? FocusedSlot(CalendarModel m)
    {
        var layout = m.Layout.Value;
        var c = IndexOf(layout.Days, m.FocusDay.Value);
        return c < 0 ? null : m.SlotId(c, m.FocusMinute.Value / m.Options.SlotMinutes);
    }

    private static string FocusStyle(CalendarModel m)
    {
        var layout = m.Layout.Value;
        var c = IndexOf(layout.Days, m.FocusDay.Value);
        if (c < 0)
        {
            return "display:none";
        }

        var px = Math.Max(20, m.Options.HourHeight);
        var y = m.FocusMinute.Value / m.Options.SlotMinutes * m.Options.SlotMinutes * px / 60;
        return Pos(c * layout.ColumnWidth, y, layout.ColumnWidth, m.Options.SlotMinutes * px / 60);
    }

    private static int IndexOf(IReadOnlyList<DateTime> days, DateTime d)
    {
        for (var i = 0; i < days.Count; i++)
        {
            if (days[i] == d)
            {
                return i;
            }
        }

        return -1;
    }

    private Node DayHead(DayColumn c) => c.ResourceId >= 0 ? ResourceHead(c) : Div(
        Class("cal-dayhead" + (c.Today ? " today" : "") + (c.Off ? " off" : "") + (c.Outside ? " outside" : "")),
        Attr("role", "columnheader"),
        Attr("aria-label", c.Label),
        Style(Pos(c.X, 0, c.Width, 0)),
        Span(Class("cal-weekday"), c.Weekday),
        Button(
            Type("button"),
            Class("cal-daynum"),
            Attr("data-nav", TimeText.Iso(c.Date)),
            Attr("tabindex", "-1"),
            Attr("aria-label", c.Label),
            c.Number),
        c.Dst is { } dst ? Span(Class("cal-dst"), dst) : Spread());

    // 0.8.0 part 2: a resource column's header: its name, and its day when several days show (the day opens on a click).
    private Node ResourceHead(DayColumn c) => Div(
        Class("cal-dayhead cal-reshead" + (c.Today ? " today" : "") + (c.Off ? " off" : "") + (c.Outside ? " outside" : "") + (c.ShowDay ? " with-day" : "")),
        Attr("role", "columnheader"),
        Attr("aria-label", c.Label),
        Attr("title", c.ResourceName),
        Style(Pos(c.X, 0, c.Width, 0)),
        Span(Class("cal-resname"), c.ResourceName),
        c.ShowDay
            ? Button(Type("button"), Class("cal-resday"), Attr("data-nav", TimeText.Iso(c.Date)), Attr("tabindex", "-1"), Attr("aria-label", c.Label), c.Weekday + " " + c.Number)
            : Spread());

    private Node StripCell(DayColumn c) => Div(
        Class("cal-adcell" + (c.Today ? " today" : "") + (c.Off ? " off" : "") + (c.Outside ? " outside" : "")),
        Attr("data-col", TimeText.Int(c.Index)),
        Style(Pos(c.X, 0, c.Width, 0)));

    private Node Column(DayColumn c) => Div(
        Class("cal-col" + (c.Today ? " today" : "") + (c.Off ? " off" : "") + (c.Outside ? " outside" : "") + (c.Shade.Contains("--cal-skip", StringComparison.Ordinal) ? " skip" : "")),
        Attr("data-col", TimeText.Int(c.Index)),
        Attr("aria-hidden", "true"),
        Style(Pos(c.X, 0, c.Width, 0) + ";height:100%;" + c.Shade));

    // The grid's rows for assistive technology (and its slot lines): a row a slot, a cell a day.
    private IReadOnlyList<SlotRowItem> SlotRows()
    {
        var layout = model.Layout.Value;
        _ = model.Timeline.LocaleRevision.Value;
        var list = new List<SlotRowItem>(layout.Slots);
        var key = TimeText.Int(layout.ColumnWidth) + "|" + TimeText.Int(layout.Columns.Count) + "|" + (layout.Columns.Count > 0 ? TimeText.Iso(layout.Columns[0].Date) : "") + "|" + model.Locale.Name + (model.Locale.Clock24 ? "" : "a");
        for (var r = 0; r < layout.Slots; r++)
        {
            list.Add(_rows.TryGetValue(key + "|" + TimeText.Int(r), out var item) ? item : (_rows[key + "|" + TimeText.Int(r)] = new SlotRowItem(key + "|" + TimeText.Int(r), r, layout)));
        }

        if (_rows.Count > 4 * Math.Max(1, layout.Slots))
        {
            _rows.Clear();
        }

        return list;
    }

    private readonly Dictionary<string, SlotRowItem> _rows = new();

    private sealed class SlotRowItem(string key, int row, CalendarLayoutResult layout)
    {
        public string Key { get; } = key;

        public int Row { get; } = row;

        public CalendarLayoutResult Layout { get; } = layout;
    }

    private Node SlotRow(SlotRowItem item)
    {
        var m = model;
        var layout = item.Layout;
        var slot = m.Options.SlotMinutes;
        var px = Math.Max(20, m.Options.HourHeight);
        var minute = item.Row * slot;
        var wall = minute + (layout.Axis?.From ?? 0);
        var cells = new List<Content>(layout.Columns.Count + 4)
        {
            Class((wall % 60 == 0 ? "cal-slotrow hour" : "cal-slotrow")),
            Attr("role", "row"),
            Attr("aria-rowindex", TimeText.Int(item.Row + 1)),
            Style("top:" + TimeText.Int(minute * px / 60) + "px;height:" + TimeText.Int(slot * px / 60) + "px"),
        };
        for (var c = 0; c < layout.Columns.Count; c++)
        {
            var col = layout.Columns[c];
            var at = layout.Axis is { } a ? m.Shown(a.TimeAt(c, minute)) : col.Date.AddMinutes(wall);
            cells.Add(Div(
                Class("cal-slot"),
                Attr("id", m.SlotId(c, item.Row)),
                Attr("role", "gridcell"),
                Attr("aria-label", col.Label + ", " + m.Locale.Clock(at)),
                Style(Pos(col.X, 0, col.Width, 0))));
        }

        return Div([.. cells]);
    }

    private Node RenderBlock(CalendarBlock b)
    {
        var parts = new List<Content>
        {
            Class(b.Classes),
            Attr("data-id", TimeText.Int(b.Id)),
            Attr("data-col", TimeText.Int(b.Column)),
            Attr("data-top", TimeText.Int(b.TopMinutes)),
            Attr("data-min", TimeText.Int(b.Minutes)),
            Attr("role", "button"),
            Attr("aria-label", b.Label),
            Attr("aria-pressed", b.Classes.Contains(" selected", StringComparison.Ordinal) ? "true" : "false"),
            Style(() =>
            {
                _ = b.Moved.Value;
                return Pos(b.X, b.Y, b.Width, b.Height);
            }),
        };
        if (b.Hatch is { } hatch)
        {
            foreach (var piece in hatch.Split(';'))
            {
                var comma = piece.IndexOf(',');
                parts.Add(Span(Class("cal-hatch"), Style("top:" + piece.Substring(0, comma) + "%;height:" + piece.Substring(comma + 1) + "%")));
            }
        }

        parts.Add(Span(Class("cal-ev-time"), b.Time));
        parts.Add(Span(Class("cal-ev-name"), b.Name));
        if (b.First)
        {
            parts.Add(Span(Class("cal-edge top"), Attr("data-edge", "start"), Attr("aria-hidden", "true")));
        }

        if (b.Last)
        {
            parts.Add(Span(Class("cal-edge bottom"), Attr("data-edge", "end"), Attr("aria-hidden", "true")));
        }

        return Div([.. parts]);
    }

    private Node RenderBar(CalendarBar b, bool strip)
    {
        var parts = new List<Content>
        {
            Class(b.Classes),
            Attr("data-id", TimeText.Int(b.Id)),
            Attr("data-d0", TimeText.Int(b.Day0)),
            Attr("data-d1", TimeText.Int(b.Day1)),
            Attr("role", "button"),
            Attr("aria-label", b.Label),
            Attr("aria-pressed", b.Classes.Contains(" selected", StringComparison.Ordinal) ? "true" : "false"),
            Style(Pos(b.X, b.Y, b.Width, 0)),
        };
        if (b.Time is { } time)
        {
            parts.Add(Span(Class("cal-dot"), Attr("aria-hidden", "true")));
            parts.Add(Span(Class("cal-ev-time"), time));
        }

        parts.Add(Span(Class("cal-ev-name"), b.Name));
        if (b.Time is null && !b.Classes.Contains(" milestone", StringComparison.Ordinal))
        {
            if (!b.Classes.Contains(" cont-start", StringComparison.Ordinal))
            {
                parts.Add(Span(Class("cal-edge start"), Attr("data-edge", "start"), Attr("aria-hidden", "true")));
            }

            if (!b.Classes.Contains(" cont-end", StringComparison.Ordinal))
            {
                parts.Add(Span(Class("cal-edge end"), Attr("data-edge", "end"), Attr("aria-hidden", "true")));
            }
        }

        return Div([.. parts]);
    }

    private Node RenderMore(MonthCell c) => Button(
        Type("button"),
        Class("cal-more"),
        Attr("data-more", TimeText.Iso(c.Date)),
        Attr("tabindex", "-1"),
        Attr("aria-label", c.Label + ", " + c.Date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        Style(Pos(c.X, c.Y, c.Width, 0)),
        c.Label);

    // ---- the month ----------------------------------------------------------------------------------------------------

    private Node Month()
    {
        var m = model;
        var layout = m.Layout;
        return Div(
            Class("cal-scroll cal-month-scroll"),
            Div(
                Class("cal-month"),
                Attr("role", "grid"),
                Attr("tabindex", "0"),
                Attr("aria-label", () => m.Title),
                Attr("aria-roledescription", () => m.Word(CalendarText.RoleDescription)),
                Attr("aria-description", () => m.Word(CalendarText.Help)),
                Attr("aria-rowcount", () => TimeText.Int(layout.Value.Weeks.Count + 1)),
                Attr("aria-activedescendant", () => IndexOf(layout.Value.Days, m.FocusDay.Value) is var i and >= 0 ? m.CellId(i) : null),
                Attr("data-cols", () => TimeText.Int(Math.Max(1, layout.Value.Days.Count / Math.Max(1, layout.Value.Weeks.Count)))),
                Attr("data-cell-w", () => TimeText.Int(layout.Value.CellWidth)),
                Attr("data-head", TimeText.Int(CalendarModel.MonthHead)),
                Attr("data-wk", () => TimeText.Int(layout.Value.WeekColumn)),
                Style(() => "height:" + TimeText.Int(layout.Value.BodyHeight) + "px;--cal-wk:" + TimeText.Int(layout.Value.WeekColumn) + "px"),
                Div(
                    Class("cal-mhead"),
                    Attr("role", "row"),
                    Style(() => "height:" + TimeText.Int(CalendarModel.MonthHead) + "px"),
                    Each(() => layout.Value.WeekColumn > 0 ? [m.Word(CalendarText.WeekShort)] : Array.Empty<string>(), s => s, s => Span(Class("cal-mwk"), Attr("role", "columnheader"), s)),
                    Each(MonthHeads, h => h.Key, h => Span(Class("cal-mname"), Attr("role", "columnheader"), Style("inset-inline-start:" + TimeText.Int(h.X) + "px;width:" + TimeText.Int(h.Width) + "px"), h.Text))),
                Each(() => layout.Value.Weeks, w => w.Key, Week),
                Div(
                    Class("cal-bars"),
                    Attr("role", "group"),
                    Style(() => "inset-inline-start:" + TimeText.Int(layout.Value.WeekColumn) + "px"),
                    Each(() => layout.Value.Bars, b => b.Key, b => RenderBar(b, strip: false)),
                    Each(() => layout.Value.StripMore, c => c.Key, RenderMore))),
            Each(() => m.Narrow.Value && m.PhoneDay.Value is { } d ? [d] : Array.Empty<DateTime>(), d => d, PhoneList));
    }

    private sealed class HeadItem(string key, string text, int x, int width)
    {
        public string Key { get; } = key;

        public string Text { get; } = text;

        public int X { get; } = x;

        public int Width { get; } = width;
    }

    private IReadOnlyList<HeadItem> MonthHeads()
    {
        var layout = model.Layout.Value;
        var list = new List<HeadItem>();
        for (var c = 0; c < layout.WeekdayNames.Count; c++)
        {
            var x = layout.WeekColumn + c * layout.CellWidth;
            list.Add(new HeadItem(layout.WeekdayNames[c] + "|" + TimeText.Int(x) + "|" + TimeText.Int(layout.CellWidth), layout.WeekdayNames[c], x, layout.CellWidth));
        }

        return list;
    }

    private Node Week(MonthWeek w)
    {
        var m = model;
        var row = w.Row;
        return Div(
            Class("cal-week"),
            Attr("role", "row"),
            Attr("aria-rowindex", TimeText.Int(row + 2)),
            Style("top:" + TimeText.Int(w.Y) + "px;height:" + TimeText.Int(w.Height) + "px"),
            w.Number.Length > 0
                ? Button(Type("button"), Class("cal-wknum"), Attr("role", "rowheader"), Attr("data-navweek", TimeText.Iso(w.Start)), Attr("tabindex", "-1"),
                    Attr("aria-label", m.Fill(CalendarText.WeekNumber, w.Number)), w.Number)
                : Spread(),
            Each(() => CellsOf(m.Layout.Value, row), c => c.Key, Cell));
    }

    private static IReadOnlyList<MonthCell> CellsOf(CalendarLayoutResult layout, int row)
    {
        var list = new List<MonthCell>(7);
        foreach (var c in layout.Cells)
        {
            if (c.Row == row)
            {
                list.Add(c);
            }
        }

        return list;
    }

    private Node Cell(MonthCell c)
    {
        var m = model;
        var parts = new List<Content>
        {
            Class("cal-cell" + (c.InMonth ? "" : " quiet") + (c.Today ? " today" : "") + (c.Off ? " off" : "") + (c.Outside ? " outside" : "")),
            Attr("id", m.CellId(c.Index)),
            Attr("role", "gridcell"),
            Attr("data-day", TimeText.Int(c.Index)),
            Attr("aria-label", c.Label),
            Attr("aria-selected", () => m.PhoneDay.Value == c.Date ? "true" : null),
            Style("inset-inline-start:calc(var(--cal-wk) + " + TimeText.Int(c.X) + "px);width:" + TimeText.Int(c.Width) + "px;height:100%"),
            Button(Type("button"), Class("cal-daynum"), Attr("data-nav", TimeText.Iso(c.Date)), Attr("tabindex", "-1"), Attr("aria-label", c.Label), c.Number),
        };
        if (c.Dots.Length > 0)
        {
            var dots = new List<Content> { Class("cal-dots"), Attr("aria-hidden", "true") };
            foreach (var d in c.Dots)
            {
                dots.Add(Span(Class("cal-dot step-" + TimeText.Int(d))));
            }

            if (c.Count > 3)
            {
                dots.Add(Span(Class("cal-count"), "+" + TimeText.Int(c.Count - 3)));
            }

            parts.Add(Span([.. dots]));
        }

        return Div([.. parts]);
    }

    // On a phone: the tapped day's events under the month.
    private Node PhoneList(DateTime day) => DayList(day, "cal-daylist", close: false);

    private Node MorePopup(DateTime day) => DayList(day, model.Narrow.Peek() ? "cal-pop cal-sheet" : "cal-pop", close: true);

    private Node DayList(DateTime day, string classes, bool close)
    {
        var m = model;
        var items = new List<Content>
        {
            Class(classes),
            Attr("role", close ? "dialog" : "region"),
            Attr("aria-label", m.Fill(CalendarText.EventsOn, m.Locale.LongDay(day))),
        };
        // The phone's list under the month: its title is the day's link (the cell's number lists the day there).
        var head = new List<Content>
        {
            Class("cal-pop-head"),
            close
                ? Span(Class("cal-pop-title"), m.Fill(CalendarText.EventsOn, m.Locale.LongDay(day)))
                : Button(Type("button"), Class("cal-pop-title cal-pop-link"), Attr("data-nav", TimeText.Iso(day)), m.Fill(CalendarText.EventsOn, m.Locale.LongDay(day))),
        };
        if (close)
        {
            head.Add(Button(Type("button"), Class("cal-pop-close"), Attr("aria-label", m.Word(CalendarText.Close)), Attr("data-close", "1"), OnClick(() => m.MoreDay.Value = null), "×"));
        }

        items.Add(Div([.. head]));
        var events = m.EventsOn(day);
        if (events.Count == 0)
        {
            items.Add(P(Class("cal-pop-empty"), m.Word(CalendarText.NoEvents)));
        }

        var list = new List<Content> { Class("cal-pop-list") };
        foreach (var e in events)
        {
            var id = e.Id;
            list.Add(El(
                "li",
                Button(
                    Type("button"),
                    Class(() => (m.Timeline.Selected.Value == id ? "cal-pop-item selected" : "cal-pop-item") + " step-" + TimeText.Int(m.Timeline.Options.ColourOf(e) & 7)),
                    Attr("data-id", TimeText.Int(id)),
                    OnClick(() =>
                    {
                        if (m.Timeline.Selected.Peek() == id)
                        {
                            m.RequestEdit(id);
                        }
                        else
                        {
                            m.Timeline.Select(TimeText.Int(id));
                        }
                    }),
                    Span(Class("cal-dot"), Attr("aria-hidden", "true")),
                    Span(Class("cal-pop-time"), m.TimeOf(e)),
                    Span(Class("cal-pop-name"), e.Name))));
        }

        items.Add(El("ul", [.. list]));
        return Div([.. items]);
    }
}
