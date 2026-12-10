using NetWasm.UI;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Calendar;

// 0.8.0 part 2: the list view. A day is a group in the page's flow, as tall as its heading and rows, with its heading sticky
// at its top; its rows are placed inside it and only those near the screen are drawn (CalendarModel.ListRowsIn), so 20,000
// events in a month draw a few dozen rows. A listbox: the arrows move between rows (aria-activedescendant).
public sealed partial class CalendarView
{
    private Node List()
    {
        var m = model;
        var layout = m.Layout;
        return Div(
            Class("cal-scroll cal-list-scroll"),
            Div(
                Class("cal-list"),
                Attr("role", "listbox"),
                Attr("tabindex", "0"),
                Attr("aria-label", () => m.Title),
                Attr("aria-roledescription", () => m.Word(CalendarText.RoleDescription)),
                Attr("aria-description", () => m.Word(CalendarText.ListHelp)),
                Attr("aria-activedescendant", () => m.ListFocus.Value >= 0 && m.ListFocus.Value < layout.Value.ListIds.Length ? m.ListRowId(m.ListFocus.Value) : null),
                Attr("data-chunk", TimeText.Int(CalendarModel.ListChunk)),
                Style(() => "height:" + TimeText.Int(Math.Max(layout.Value.BodyHeight, 1)) + "px"),
                Each(() => layout.Value.ListDays, d => d.Key, ListDayNode),
                Each(() => layout.Value.ListDays.Count == 0 ? [m.Options.NoEventsText ?? m.Word(CalendarText.NoEvents)] : Array.Empty<string>(), t => t,
                    t => P(Class("cal-lempty"), Attr("role", "status"), t))));
    }

    private Node ListDayNode(ListDay day)
    {
        var m = model;
        return El(
            "section",
            Class("cal-lday" + (day.Today ? " today" : "")),
            Attr("role", "group"),
            Attr("aria-label", day.Label),
            Attr("data-day", TimeText.Int(day.Index)),
            Style("height:" + TimeText.Int(day.Height) + "px"),
            Div(
                Class("cal-lhead"),
                Attr("aria-hidden", "true"),
                Button(Type("button"), Class("cal-lnav"), Attr("data-nav", TimeText.Iso(day.Date)), Attr("tabindex", "-1"), day.Heading),
                day.Tag.Length > 0 ? Span(Class("cal-ltag"), day.Tag) : Spread()),
            Div(
                Class("cal-lrows"),
                Each(() => m.ListRowsIn(day), r => r.Key, ListRowNode)));
    }

    private Node ListRowNode(ListRow r)
    {
        var m = model;
        return Div(
            Class(r.Classes + " step-" + TimeText.Int(r.Colour)),
            Attr("id", m.ListRowId(r.Index)),
            Attr("role", "option"),
            Attr("data-id", TimeText.Int(r.Id)),
            Attr("data-row", TimeText.Int(r.Index)),
            Attr("aria-selected", r.Classes.Contains(" selected", StringComparison.Ordinal) ? "true" : "false"),
            Attr("aria-label", r.Label),
            Style("top:" + TimeText.Int(r.Y) + "px"),
            Span(Class("cal-dot"), Attr("aria-hidden", "true")),
            Span(Class("cal-ltime"), r.Time),
            Span(Class("cal-lname"), r.Name, r.Piece.Length > 0 ? Span(Class("cal-lpiece"), r.Piece) : Spread()),
            r.Resource.Length > 0 ? Span(Class("cal-lres"), r.Resource) : Spread());
    }
}
