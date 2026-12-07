using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Browser;
using static NetWasm.UI.Html;

namespace Scheduling.Web.Timeline;

/// <summary>
/// The resource timeline: one scroll box holding two rows - the header row (sticky on top: the corner
/// and the time header) and the body row (the resource names, sticky on the left, and the bars). Only what is in the model's
/// rendered window exists in the DOM; rows, nights and weekends are CSS backgrounds, not elements.
/// </summary>
public sealed class TimelineView(TimelineModel model) : Component
{
    protected override Node Build()
    {
        var m = model;
        var body = Div(
            Class("tl-body"),
            Attr("data-row-h", TimelineModel.RowHeight.ToString(CultureInfo.InvariantCulture)),
            Attr("data-snap-minutes", TimelineModel.SnapMinutes.ToString(CultureInfo.InvariantCulture)),
            Attr("data-px-per-hour", () => TimelineModel.Fmt(m.PxPerHour)),
            Style(() => $"width:{TimelineModel.Fmt(m.Width)}px;" + BodyStyle(m)),
            Each(m.VisibleBars, b => b.Key, RenderBar));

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
                    Div(Class("tl-labels"), Each(m.VisibleRows, r => r, RenderRow)),
                    body)));

        OnMount(() =>
        {
            using var vp = BrowserDom.GetHandle(viewport);
            using var b = BrowserDom.GetHandle(body);
            TimelineJs.Attach(vp, b, m.OnScrollMessage, m.Drop, m.Select);
            TimelineJs.Mark("sched:mounted");
        });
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

    private Node RenderRow(int row) => Div(
        Class("tl-row-label"),
        Style($"top:{row * TimelineModel.RowHeight}px"),
        model.Schedule.Resources[row].Name);

    private static Node RenderTick(Tick t) => Div(
        Class(t.Major ? "tl-tick major" : "tl-tick"),
        Style($"left:{TimelineModel.Fmt(t.X)}px;width:{TimelineModel.Fmt(t.Width)}px"),
        Span(t.Label));

    /// <summary>Row lines, nights and weekends as gradients, so they cost no elements at any size.</summary>
    private static string BodyStyle(TimelineModel m)
    {
        var pph = m.PxPerHour;
        var day = 24 * pph;
        var open = m.Schedule.Calendar.DayStart.TotalHours * pph;
        var close = m.Schedule.Calendar.DayEnd.TotalHours * pph;
        // Weekends: the axis starts at midnight on m.Origin; shift the weekly pattern so Saturday lines up.
        var mondayOffset = (((int)m.Origin.DayOfWeek + 6) % 7) * day;
        var f = (Func<double, string>)TimelineModel.Fmt;
        var layers = new List<string>
        {
            $"linear-gradient(to bottom, transparent {TimelineModel.RowHeight - 1}px, var(--grid) {TimelineModel.RowHeight - 1}px)",
            $"repeating-linear-gradient(to right, transparent 0 {f(5 * day)}px, var(--weekend) {f(5 * day)}px {f(7 * day)}px)",
        };
        var sizes = new List<string> { $"100% {TimelineModel.RowHeight}px", "auto" };
        var positions = new List<string> { "0 0", $"-{f(mondayOffset)}px 0" };
        if (pph >= 3)
        {
            layers.Add($"repeating-linear-gradient(to right, var(--night) 0 {f(open)}px, transparent {f(open)}px {f(close)}px, var(--night) {f(close)}px {f(day)}px)");
            sizes.Add("auto");
            positions.Add("0 0");
        }

        return $"background-image:{string.Join(",", layers)};background-size:{string.Join(",", sizes)};background-position:{string.Join(",", positions)}";
    }
}
