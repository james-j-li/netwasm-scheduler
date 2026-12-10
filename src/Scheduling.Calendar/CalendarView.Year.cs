using NetWasm.UI;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Calendar;

// 0.8.0 part 2: the year view's drawing, reached only through YearLoad.Render: an app that never makes a YearScale has none
// of it. Twelve month boxes placed by the layout; a month is redrawn only when one of its days changed. A day is a cell of a
// grid (aria-activedescendant follows the keyboard); its tint is one of five classes (--cal-load-1 to 5), its words its label
// and its tooltip (calendar.mjs shows it on hover and on focus).
internal sealed partial class YearLoad
{
    internal override object? Render(object view) => ((CalendarView)view).YearNode();
}

public sealed partial class CalendarView
{
    internal Node YearNode()
    {
        var m = model;
        var layout = m.Layout;
        return Div(
            Class("cal-scroll cal-year-scroll"),
            Div(
                Class("cal-ylegend"),
                Attr("aria-hidden", "true"),
                Span(Text(() => m.Word(CalendarText.LoadLess))),
                Span(Class("cal-ysw l1")),
                Span(Class("cal-ysw l2")),
                Span(Class("cal-ysw l3")),
                Span(Class("cal-ysw l4")),
                Span(Class("cal-ysw l5")),
                Span(Text(() => m.Word(CalendarText.LoadMore)))),
            Div(
                Class("cal-year"),
                Attr("role", "grid"),
                Attr("tabindex", "0"),
                Attr("aria-label", () => m.Title),
                Attr("aria-roledescription", () => m.Word(CalendarText.RoleDescription)),
                Attr("aria-description", () => m.Word(CalendarText.YearHelp)),
                Attr("aria-activedescendant", () => YearFocus(m) is { } f ? m.YearCellId(f.Day.Index) : null),
                Style(() => "height:" + TimeText.Int(layout.Value.BodyHeight) + "px;--cal-ycell:" + TimeText.Int(layout.Value.CellWidth) + "px"),
                Each(() => layout.Value.YearMonths, mo => mo.Key, YearMonthNode),
                Div(Class("cal-yfocus"), Attr("aria-hidden", "true"), Style(() => YearFocus(m) is { } f
                    ? "inset-inline-start:" + TimeText.Int(f.Month.X + f.Day.X) + "px;top:" + TimeText.Int(f.Month.Y + f.Day.Y) + "px"
                    : "display:none"))));
    }

    // The day the keyboard is on, when it is in the year shown.
    private static (YearMonth Month, YearDay Day)? YearFocus(CalendarModel m)
    {
        var layout = m.Layout.Value;
        var day = m.FocusDay.Value;
        if (layout.YearMonths.Count != 12 || day.Year != layout.YearMonths[0].Date.Year)
        {
            return null;
        }

        var month = layout.YearMonths[day.Month - 1];
        return (month, month.Days[day.Day - 1]);
    }

    private Node YearMonthNode(YearMonth mo)
    {
        var m = model;
        var names = m.PeekLayout().WeekdayNames;
        var cell = m.PeekLayout().CellWidth;
        var parts = new List<Content>
        {
            Class("cal-ymonth"),
            Attr("role", "rowgroup"),
            Attr("aria-label", mo.Name),
            Attr("data-m", TimeText.Int(mo.Date.Month - 1)),
            Style("inset-inline-start:" + TimeText.Int(mo.X) + "px;top:" + TimeText.Int(mo.Y) + "px;width:" + TimeText.Int(mo.Width) + "px;height:" + TimeText.Int(mo.Height) + "px"),
            Button(Type("button"), Class("cal-ymname"), Attr("data-navmonth", TimeText.Int(mo.Date.Month - 1)), Attr("tabindex", "-1"), mo.Name),
        };
        var head = new List<Content> { Class("cal-ywd"), Attr("aria-hidden", "true") };
        for (var c = 0; c < names.Count; c++)
        {
            head.Add(Span(Style("inset-inline-start:" + TimeText.Int(4 + c * cell) + "px"), names[c]));
        }

        parts.Add(Div([.. head]));

        // A row a week (role row; the cells are placed by the layout).
        List<Content>? row = null;
        var rowY = -1;
        foreach (var d in mo.Days)
        {
            if (d.Y != rowY)
            {
                if (row is not null)
                {
                    parts.Add(Div([.. row]));
                }

                row = [Class("cal-yrow"), Attr("role", "row")];
                rowY = d.Y;
            }

            var cellParts = new List<Content>
            {
                Class("cal-yday l" + TimeText.Int(d.Level) + (d.Today ? " today" : "") + (d.Outside ? " outside" : "") + (d.Picked ? " picked" : "")),
                Attr("id", m.YearCellId(d.Index)),
                Attr("role", "gridcell"),
                Attr("data-yd", TimeText.Int(d.Index)),
                Attr("aria-label", d.Tip),
                Style("inset-inline-start:" + TimeText.Int(d.X) + "px;top:" + TimeText.Int(d.Y) + "px"),
                d.Number,
            };
            if (d.Picked)
            {
                cellParts.Add(Attr("aria-selected", "true"));
            }

            if (d.Today)
            {
                cellParts.Add(Attr("aria-current", "date"));
            }

            row!.Add(Div([.. cellParts]));
        }

        if (row is not null)
        {
            parts.Add(Div([.. row]));
        }

        return Div([.. parts]);
    }
}
