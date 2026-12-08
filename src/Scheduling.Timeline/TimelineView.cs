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
    private static int s_instances;

    // Element ids for aria-activedescendant, unique per timeline on the page.
    private readonly string _ids = "tl" + Interlocked.Increment(ref s_instances).ToString(CultureInfo.InvariantCulture);

    protected override Node Build()
    {
        var m = model;
        // Both columns show the same rows: compute them once per change, not once per column.
        var rows = new NetWasm.UI.Reactive.Computed<IReadOnlyList<Row>>(m.VisibleRows);
        var overviewHost = Div(Class("tl-overview"), Attr("aria-hidden", "true"), Attr("title", "Zoom in to Days or Hours to drag"));
        // timeline.mjs owns this layer's children (the drag ghost, the hover card, the time beside a
        // dragged bar), so NetWasm has nothing in it to disturb.
        var fxLayer = Div(Class("tl-fx"), Attr("aria-hidden", "true"));
        var body = Div(
            Class("tl-body"),
            Attr("data-snap-minutes", TimelineModel.SnapMinutes.ToString(CultureInfo.InvariantCulture)),
            Attr("data-px-per-hour", () => TimelineModel.Fmt(m.PxPerHour)),
            // What timeline.mjs needs to draw a new bar while it is dragged out, and to know whether it may.
            Attr("data-bar-height", () => Px(m, d => d.Bar)),
            Attr("data-bar-top", () => Px(m, d => d.Padding)),
            Attr("data-readonly", () => m.ReadOnly.Value ? "true" : null),
            Attr("data-deps", () => m.DependencyMode.Value == DependencyMode.Focus && m.ShowDependencies.Value ? "focus" : null),
            Style(() => $"width:{TimelineModel.Fmt(m.Width)}px;" + BodyStyle(m)),
            // First, so the rows' backgrounds are under them and every bar over them.
            Div(Class("tl-today"), Attr("aria-hidden", "true"), Style(() => m.TodayColumn is { } c ? $"transform:translateX({c.X}px);width:{c.Width}px" : "display:none")),
            Div(Class("tl-marker end"), Attr("aria-hidden", "true"), Style(() => $"transform:translateX({m.ProjectEndX}px)")),
            Div(Class("tl-marker now"), Attr("aria-hidden", "true"), Style(() => m.NowX is int x ? $"transform:translateX({x}px)" : "display:none")),
            Each(() => rows.Value, r => r.Index, RenderRowBody),
            // The Weeks-zoom canvas lives in here; timeline.mjs creates it, so this element has no children
            // of NetWasm's for it to disturb.
            overviewHost,
            fxLayer,
            // After the rows, so a row with its own (opaque) calendar background does not hide them;
            // under the bars, which sit above them by z-index.
            SvgEl(
                "svg",
                Class("tl-deps"),
                Attr("aria-hidden", "true"),
                SvgEl("path", Class("tl-dep"), Attr("d", m.DependencyPath)),
                SvgEl("path", Class("tl-dep selected"), Attr("d", m.SelectedDependencyPath))));

        var viewport = Div(
            Class(() => ViewportClasses(m)),
            // The row and bar sizes, for the stylesheet: set from the density, not to be overridden.
            Style(() => $"--tl-row-height:{Px(m, d => d.Row)}px;--tl-bar-height:{Px(m, d => d.Bar)}px"),
            Attr("tabindex", "0"),
            Attr("role", "application"),
            Attr("aria-roledescription", "resource timeline"),
            Attr("aria-label", () => m.ReadOnly.Value
                ? "Resource timeline, read-only. Click an event to select it; [ and ] go to its neighbours, Enter brings it into view."
                : "Resource timeline. Click an event, then arrow keys move it, Shift moves it further, + and - change its work, [ and ] go to its neighbours, F2 renames it, Delete deletes it. Drag on empty space to add an event."),
            Attr("aria-keyshortcuts", "ArrowLeft ArrowRight ArrowUp ArrowDown + - [ ] Enter Shift+Enter F2 Delete Escape Control+Z Control+Shift+Z Shift+F10"),
            Attr("aria-activedescendant", () => m.Selected.Value is int id ? BarId(id) : null),
            Attr("data-menu", m.Options.OnContextMenu is null ? "false" : "true"),
            Div(
                Class("tl-canvas"),
                Style(() => $"width:{TimelineModel.Fmt(TimelineModel.LabelWidth + m.Width)}px"),
                // Two full-width rows, each with a sticky-left cell. (Not one grid: a sticky grid item
                // cannot leave its own grid cell, so the names scrolled away once you scrolled right.)
                Div(
                    Class("tl-head-row"),
                    Attr("aria-hidden", "true"),
                    Div(Class("tl-corner"), Span("Resource"), Span(Class("tl-count"), Text(() => $"{m.Schedule.Resources.Count:N0} rows"))),
                    Div(
                        Class("tl-header"),
                        Style(() => $"width:{TimelineModel.Fmt(m.Width)}px"),
                        Each(m.VisibleTicks, t => t.Key, RenderTick),
                        Span(Class("tl-flag end"), Style(() => $"transform:translateX({m.ProjectEndX}px)"), Text(() => m.ProjectEndLabel)),
                        Span(Class("tl-flag now"), Style(() => m.NowX is int x ? $"transform:translateX({x}px)" : "display:none"), "Now"))),
                Div(
                    Class("tl-body-row"),
                    Style(() => $"height:{TimelineModel.Fmt(m.Height)}px"),
                    Div(Class("tl-labels"), Attr("aria-hidden", "true"), Each(() => rows.Value, r => r.Index, RenderRow)),
                    body)));

        OnMount(() =>
        {
            using var vp = BrowserDom.GetHandle(viewport);
            using var b = BrowserDom.GetHandle(body);
            using var host = BrowserDom.GetHandle(overviewHost);
            using var fx = BrowserDom.GetHandle(fxLayer);
            TimelineJs.Attach(vp, b, m.OnScrollMessage, m.Drop, m.Select, m.Command);
            TimelineJs.FxAttach(fx, m.Origin.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            TimelineJs.OverviewAttach(host, TimelineModel.LabelWidth, TimelineModel.HeaderHeight);
            TimelineJs.Mark("sched:mounted");
        });
        // The canvas gets the window's bars whenever they change (in Weeks zoom; otherwise none, which
        // hides it). Before the canvas exists, timeline.mjs keeps them for when it does.
        _ = new Effect(() => TimelineJs.OverviewSet(m.OverviewRects()));
        OnCleanup(TimelineJs.Detach);
        return viewport;
    }

    private static string ViewportClasses(TimelineModel m)
    {
        var classes = "tl-viewport";
        classes += m.Options.Animate ? "" : " tl-still";
        classes += m.BarStyle.Value == BarStyle.Solid ? " tl-solid" : "";
        classes += m.Zebra.Value ? " tl-zebra" : "";
        classes += m.ReadOnly.Value ? " tl-readonly" : "";
        return classes + m.Density.Value switch
        {
            TimelineDensity.Compact => " tl-compact",
            TimelineDensity.Comfortable => " tl-comfortable",
            _ => "",
        };
    }

    private static string Px(TimelineModel m, Func<RowMetrics, int> size) =>
        size(TimelineModel.MetricsOf(m.Density.Value)).ToString(CultureInfo.InvariantCulture);

    private string BarId(int id) => _ids + "-e" + id.ToString(CultureInfo.InvariantCulture);

    private Node RenderBar(Bar bar)
    {
        var e = model.Schedule.Events[bar.Id];
        return Div(
            Class(bar.Classes),
            Attr("id", BarId(bar.Id)),
            Attr("role", "button"),
            Attr("aria-current", bar.Classes.Contains(" selected", StringComparison.Ordinal) ? "true" : "false"),
            Attr("data-id", bar.Id.ToString(CultureInfo.InvariantCulture)),
            Attr("data-tip", Tip(e)),
            Attr("aria-label", e.Name),
            Style($"left:{TimelineModel.Fmt(bar.X)}px;top:{TimelineModel.Fmt(bar.Y)}px;width:{TimelineModel.Fmt(bar.Width)}px"),
            Span(Class("bar-label"), e.Name));
    }

    /// <summary>
    /// The hover card's lines (timeline.mjs lays them out): the name, the resource, the times, the
    /// work; then flags, "!" for a warning and "*" for the critical path.
    /// </summary>
    private string Tip(ScheduledEvent e)
    {
        var s = model.Schedule;
        var tip = new System.Text.StringBuilder()
            .Append(e.Name).Append('\n')
            .Append(s.Resources[e.ResourceId].Name).Append('\n')
            .Append(e.Start.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture)).Append(" – ")
            .Append(e.End.ToString(e.End.Date == e.Start.Date ? "HH:mm" : "ddd d MMM HH:mm", CultureInfo.InvariantCulture)).Append('\n')
            .Append(e.Work.TotalHours.ToString("0.##", CultureInfo.InvariantCulture)).Append(" h of work");
        var waitsFor = s.PredecessorsOf(e.Id).Count;
        var waiting = s.SuccessorsOf(e.Id).Count;
        if (waitsFor + waiting > 0)
        {
            tip.Append(" · waits for ").Append(waitsFor).Append(", ").Append(waiting).Append(" wait for it");
        }

        if (e.NotBefore is DateTime notBefore && notBefore > e.Start.AddMinutes(-1) && notBefore <= e.Start)
        {
            tip.Append("\nPinned: not before ").Append(notBefore.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture));
        }

        if (model.ShowCritical.Peek())
        {
            tip.Append(e.Critical ? "\n*On the critical path" : "\nSlack " + Slack(e.Slack));
        }

        if (e.Conflict)
        {
            tip.Append("\n!Overlaps another event on this resource");
        }

        return tip.ToString();
    }

    private static string Slack(TimeSpan slack) => slack.TotalHours >= 24
        ? slack.TotalDays.ToString("0.#", CultureInfo.InvariantCulture) + " days"
        : slack.TotalHours.ToString("0.#", CultureInfo.InvariantCulture) + " h";

    private Node RenderRow(Row row) => Div(
        Class(row.Index % 2 == 1 ? "tl-row-label odd" : "tl-row-label"),
        Style(() => $"top:{row.Top.Value}px;height:{row.Height.Value}px"),
        Span(Class("tl-row-name"), model.Schedule.Resources[row.Index].Name),
        CalendarTag(model.Schedule.Resources[row.Index].Calendar),
        Span(
            Class(() => row.Conflicts.Value > 0 ? "tl-conflicts" : "tl-conflicts none"),
            Attr("title", () => row.Conflicts.Value > 0 ? $"{row.Conflicts.Value} of its events overlap another" : null),
            Text(() => row.Conflicts.Value > 0 ? row.Conflicts.Value.ToString(CultureInfo.InvariantCulture) : "")),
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
            Class((calendar is null ? "tl-row" : "tl-row own-calendar") + (row.Index % 2 == 1 ? " odd" : "")),
            Attr("role", "group"),
            Attr("aria-label", model.Schedule.Resources[row.Index].Name),
            Attr("data-row", row.Index.ToString(CultureInfo.InvariantCulture)),
            Style(() => $"top:{row.Top.Value}px;height:{row.Height.Value}px"
                + (calendar is null ? "" : ";" + CalendarBackground(model, calendar))),
            Each(() => model.BarsIn(row), b => b.Key, RenderBar));
    }

    private static Node RenderTick(Tick t) => Div(
        Class((t.Major ? "tl-tick major" : "tl-tick") + (t.Today ? " today" : "") + (t.Weekend ? " weekend" : "")),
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
