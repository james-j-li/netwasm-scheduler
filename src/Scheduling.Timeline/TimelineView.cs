using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Browser;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Scheduling.Timeline;

/// <summary>
/// The resource timeline: one scroll box holding two rows - the header row (sticky on top: the corner
/// and the time header) and the body row (the resource names, sticky on the left, and the bars). Only what is in the model's
/// rendered window exists in the DOM; nights and weekends are CSS backgrounds, not elements. Rows grow
/// with their lanes: overlapping events are stacked, not drawn over each other.
/// </summary>
public sealed class TimelineView(TimelineModel model) : Component
{
    protected override Node Build()
    {
        var m = model;
        // Both columns show the same rows: compute them once per change, not once per column.
        var rows = new NetWasm.UI.Reactive.Computed<IReadOnlyList<Row>>(m.VisibleRows);
        var overviewHost = Div(Class("tl-overview"), Attr("title", "Zoom in to Days or Hours to drag"));
        var body = Div(
            Class("tl-body"),
            Attr("data-snap-minutes", TimelineModel.SnapMinutes.ToString(CultureInfo.InvariantCulture)),
            Attr("data-px-per-hour", () => TimelineModel.Fmt(m.PxPerHour)),
            Style(() => $"width:{TimelineModel.Fmt(m.Width)}px;" + BodyStyle(m)),
            Each(() => rows.Value, r => r.Index, RenderRowBody),
            // The Weeks-zoom canvas lives in here; timeline.mjs creates it, so this element has no children
            // of NetWasm's for it to disturb.
            overviewHost,
            // After the rows, so a row with its own (opaque) calendar background does not hide them;
            // under the bars, which sit above them by z-index.
            SvgEl(
                "svg",
                Class("tl-deps"),
                Attr("aria-hidden", "true"),
                SvgEl("path", Class("tl-dep"), Attr("d", m.DependencyPath)),
                SvgEl("path", Class("tl-dep selected"), Attr("d", m.SelectedDependencyPath))));

        var viewport = Div(
            Class("tl-viewport"),
            Attr("tabindex", "0"),
            Attr("aria-label", "Resource timeline"),
            Div(
                Class("tl-canvas"),
                Style(() => $"width:{TimelineModel.Fmt(TimelineModel.LabelWidth + m.Width)}px"),
                // Two full-width rows, each with a sticky-left cell. (Not one grid: a sticky grid item
                // cannot leave its own grid cell, so the names scrolled away once you scrolled right.)
                Div(
                    Class("tl-head-row"),
                    Div(Class("tl-corner"), Span("Resource"), Span(Class("tl-count"), Text(() => $"{m.Schedule.Resources.Count:N0} rows"))),
                    Div(Class("tl-header"), Style(() => $"width:{TimelineModel.Fmt(m.Width)}px"), Each(m.VisibleTicks, t => t.Key, RenderTick))),
                Div(
                    Class("tl-body-row"),
                    Style(() => $"height:{TimelineModel.Fmt(m.Height)}px"),
                    Div(Class("tl-labels"), Each(() => rows.Value, r => r.Index, RenderRow)),
                    body)));

        OnMount(() =>
        {
            using var vp = BrowserDom.GetHandle(viewport);
            using var b = BrowserDom.GetHandle(body);
            using var host = BrowserDom.GetHandle(overviewHost);
            TimelineJs.Attach(vp, b, m.OnScrollMessage, m.Drop, m.Select, m.Command);
            TimelineJs.OverviewAttach(host, TimelineModel.LabelWidth, TimelineModel.HeaderHeight);
            TimelineJs.Mark("sched:mounted");
        });
        // The canvas gets the window's bars whenever they change (in Weeks zoom; otherwise none, which
        // hides it). Before the canvas exists, timeline.mjs keeps them for when it does.
        _ = new Effect(() => TimelineJs.OverviewSet(m.OverviewRects()));
        OnCleanup(TimelineJs.Detach);
        return viewport;
    }

    private Node RenderBar(Bar bar)
    {
        var e = model.Schedule.Events[bar.Id];
        var title = string.Create(CultureInfo.InvariantCulture,
            $"{e.Name}\n{e.Start:ddd d MMM HH:mm} – {e.End:ddd d MMM HH:mm}\n{e.Work.TotalHours:0.##} h of work{(e.Conflict ? "\nOverlaps another event on this resource" : "")}");
        return Div(
            Class(bar.Classes),
            Attr("data-id", bar.Id.ToString(CultureInfo.InvariantCulture)),
            Attr("title", title),
            Style($"left:{TimelineModel.Fmt(bar.X)}px;top:{TimelineModel.Fmt(bar.Y)}px;width:{TimelineModel.Fmt(bar.Width)}px"),
            Span(Class("bar-label"), e.Name));
    }

    private Node RenderRow(Row row) => Div(
        Class("tl-row-label"),
        Style(() => $"top:{row.Top.Value}px;height:{row.Height.Value}px"),
        Span(Class("tl-row-name"), model.Schedule.Resources[row.Index].Name),
        CalendarTag(model.Schedule.Resources[row.Index].Calendar),
        Span(
            Class("tl-lanes"),
            Attr("title", () => row.Lanes.Value > 1 ? $"Up to {row.Lanes.Value} events overlap here; they are stacked in {row.Lanes.Value} lanes" : null),
            Text(() => row.Lanes.Value > 1 ? $"×{row.Lanes.Value}" : "")));

    /// <summary>"06–14" (and "Sat" for a sixth day) beside a resource that keeps its own hours.</summary>
    private static Content CalendarTag(WorkCalendar? calendar)
    {
        if (calendar is null)
        {
            return Text("");
        }

        // "06–14" when the hours are whole, which they usually are; the days only when not Monday to Friday.
        static string Clock(TimeSpan t) => t.Minutes == 0 ? $"{t.Hours:00}" : $"{t.Hours:00}:{t.Minutes:00}";
        var hours = $"{Clock(calendar.DayStart)}–{Clock(calendar.DayEnd)}";
        var weekdays = Enum.GetValues<DayOfWeek>().Count(calendar.IsWorkingDayOfWeek);
        var standardWeek = weekdays == 5 && !calendar.IsWorkingDayOfWeek(DayOfWeek.Saturday) && !calendar.IsWorkingDayOfWeek(DayOfWeek.Sunday);
        var extra = standardWeek ? "" : $" · {weekdays}d";
        return Span(Class("tl-cal"), Attr("title", $"Its own calendar: {calendar.DayStart:hh\\:mm}–{calendar.DayEnd:hh\\:mm}, {weekdays} days a week"), hours + extra);
    }

    /// <summary>A row across the body: its line, and its bars. It moves when a row above it grows; its bars do not change.</summary>
    private Node RenderRowBody(Row row)
    {
        // A resource on its own calendar covers the standard background with its own.
        var calendar = model.Schedule.Resources[row.Index].Calendar;
        return Div(
            Class(calendar is null ? "tl-row" : "tl-row own-calendar"),
            Style(() => $"top:{row.Top.Value}px;height:{row.Height.Value}px"
                + (calendar is null ? "" : ";" + CalendarBackground(model, calendar))),
            Each(() => model.BarsIn(row), b => b.Key, RenderBar));
    }

    private static Node RenderTick(Tick t) => Div(
        Class(t.Major ? "tl-tick major" : "tl-tick"),
        Style($"left:{TimelineModel.Fmt(t.X)}px;width:{TimelineModel.Fmt(t.Width)}px"),
        Span(t.Label));

    /// <summary>The standard calendar's nights and days off, behind every row.</summary>
    private static string BodyStyle(TimelineModel m) => CalendarBackground(m, m.Schedule.Calendar);

    /// <summary>
    /// A calendar's nights and days off as gradients, so they cost no elements at any size: one layer
    /// for the week (each non-working day shaded), one for the hours outside the working day.
    /// </summary>
    private static string CalendarBackground(TimelineModel m, WorkCalendar calendar)
    {
        var pph = m.PxPerHour;
        var day = 24 * pph;
        var f = (Func<double, string>)TimelineModel.Fmt;

        // The week starts at x = 0 on m.Origin's weekday, so the stops run from that day.
        var stops = new List<string>();
        for (var i = 0; i < 7; i++)
        {
            var weekday = m.Origin.AddDays(i);
            var colour = calendar.IsWorkingDayOfWeek(weekday.DayOfWeek) ? "transparent" : "var(--tl-weekend)";
            stops.Add($"{colour} {f(i * day)}px {f((i + 1) * day)}px");
        }

        var layers = new List<string> { $"repeating-linear-gradient(to right, {string.Join(", ", stops)})" };
        if (pph >= 3)
        {
            var open = calendar.DayStart.TotalHours * pph;
            var close = calendar.DayEnd.TotalHours * pph;
            layers.Add($"repeating-linear-gradient(to right, var(--tl-night) 0 {f(open)}px, transparent {f(open)}px {f(close)}px, var(--tl-night) {f(close)}px {f(day)}px)");
        }

        return $"background-image:{string.Join(",", layers)}";
    }
}
