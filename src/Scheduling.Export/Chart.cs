using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Export;

/// <summary>
/// 0.7.0 part 2: a stretch of the chart to draw: time [<see cref="BodyX0"/>, <see cref="BodyX1"/>) in the timeline's body
/// pixels and rows [<see cref="RowFrom"/>, <see cref="RowTo"/>) in the order shown, scaled by <see cref="ScaleX"/> and
/// <see cref="ScaleY"/>, with the names column and the time header drawn on its left and top.
/// </summary>
public readonly record struct ChartWindow(double BodyX0, double BodyX1, int RowFrom, int RowTo, double ScaleX, double ScaleY, int NamesWidth, int HeaderHeight)
{
    /// <summary>The picture's width in CSS pixels.</summary>
    public int Width => NamesWidth + (int)Math.Round((BodyX1 - BodyX0) * ScaleX);

    public override string ToString() => "ChartWindow";
}

/// <summary>
/// Draws the chart from the model as a list of drawing operations for export.mjs (one a line, fields by tabs), in whole
/// CSS pixels, with colours as --tl-* token names that the page resolves in the theme: the same picture whether it becomes
/// a PNG or a printed page, and nothing of the live DOM is read.
/// </summary>
internal sealed class Chart
{
    private readonly StringBuilder _ops = new();
    private readonly TimelineModel _m;
    private readonly ChartWindow _w;
    private readonly int _rowTop0;
    private readonly List<ScheduledEvent> _hits = new();

    private Chart(TimelineModel m, ChartWindow w)
    {
        _m = m;
        _w = w;
        _rowTop0 = w.RowFrom < m.RowCount ? m.RowSpan(w.RowFrom).Top : 0;
    }

    /// <summary>The height of the window's rows, scaled, plus its header.</summary>
    public static int HeightOf(TimelineModel m, ChartWindow w)
    {
        if (w.RowTo <= w.RowFrom || m.RowCount == 0)
        {
            return w.HeaderHeight;
        }

        var top = m.RowSpan(w.RowFrom).Top;
        var last = m.RowSpan(Math.Min(w.RowTo, m.RowCount) - 1);
        return w.HeaderHeight + (int)Math.Round((last.Top + last.Height - top) * w.ScaleY);
    }

    public static string Draw(TimelineModel m, ChartWindow w)
    {
        var c = new Chart(m, w);
        c.Paint();
        return c._ops.ToString();
    }

    private int Bx(double x) => _w.NamesWidth + (int)Math.Round((x - _w.BodyX0) * _w.ScaleX);

    private int Ry(int top) => _w.HeaderHeight + (int)Math.Round((top - _rowTop0) * _w.ScaleY);

    private void Paint()
    {
        var width = _w.Width;
        var height = HeightOf(_m, _w);
        var body = _w.NamesWidth;
        var head = _w.HeaderHeight;
        Rect(0, 0, width, height, "surface");

        var from = _m.TimeAt(_w.BodyX0);
        var to = _m.TimeAt(_w.BodyX1);
        var calendar = _m.Schedule.Calendar;

        // Days off, shaded down the rows.
        for (var day = from.Date; day < to; day = day.AddDays(1))
        {
            if (!calendar.IsWorkingDay(day))
            {
                var x0 = Math.Max(body, Bx(_m.X(day)));
                var x1 = Math.Min(width, Bx(_m.X(day.AddDays(1))));
                if (x1 > x0)
                {
                    Rect(x0, head, x1 - x0, height - head, "weekend");
                }
            }
        }

        // Rows: zebra, group headers, the line under each; then the bars, kept to the body.
        var zebra = _m.Zebra.Peek();
        var metrics = _m.Metrics;
        var filter = _m.EventFilter.Peek();
        var hide = _m.FilterMode.Peek() == FilterMode.Hide;
        var rowTo = Math.Min(_w.RowTo, _m.RowCount);
        for (var r = _w.RowFrom; r < rowTo; r++)
        {
            var (top, h) = _m.RowSpan(r);
            var y0 = Ry(top);
            var y1 = Ry(top + h);
            if (_m.GroupOfRow(r) is not null)
            {
                Rect(0, y0, width, y1 - y0, "group");
            }
            else if (zebra && r % 2 == 1)
            {
                Rect(0, y0, width, y1 - y0, "zebra");
            }

            Rect(0, y1 - 1, width, 1, "grid");
        }

        Clip(body, head, width - body, height - head);
        for (var r = _w.RowFrom; r < rowTo; r++)
        {
            if (_m.ResourceOfRow(r) is not int resource)
            {
                continue;
            }

            var (top, _) = _m.RowSpan(r);
            _hits.Clear();
            _m.Schedule.EventsInWindow(resource, from, to, _hits);
            foreach (var e in _hits)
            {
                if (filter is not null && hide && !filter(e))
                {
                    continue;
                }

                var lane = e.ResourceId == resource ? e.Lane : e.LaneOn(resource);
                var y = Ry(top + metrics.Padding + lane * metrics.Lane);
                var barH = Math.Max(4, (int)Math.Round(metrics.Bar * _w.ScaleY));
                var colour = _m.Options.ColourOf(e) & 7;
                var step = "step-" + TimeText.Int(colour);
                var x = Bx(_m.X(e.Start));
                if (e.IsMilestone)
                {
                    Diamond(x, y + barH / 2, barH / 2, step);
                    continue;
                }

                var w = Math.Max(3, Bx(_m.X(e.End)) - x);
                Rect(x, y, w, barH, step + "-soft");
                Rect(x, y, Math.Min(3, w), barH, step);
                if (e.PercentDone > 0)
                {
                    Rect(x, y + barH - 3, Math.Max(1, (int)Math.Round(w * Math.Min(1, e.PercentDone))), 3, step);
                }

                if (w > 22 && barH >= 10)
                {
                    Text(x + 7, y + barH / 2, w - 10, "text", false, Math.Min(12, barH - 6), e.Name);
                }
            }
        }

        Unclip();

        // The names column, over anything that ran into it.
        Rect(0, head, body, height - head, "surface");
        for (var r = _w.RowFrom; r < rowTo; r++)
        {
            var (top, h) = _m.RowSpan(r);
            var y0 = Ry(top);
            var y1 = Ry(top + h);
            var group = _m.GroupOfRow(r);
            if (group is not null)
            {
                Rect(0, y0, body, y1 - y0, "group");
            }
            else if (zebra && r % 2 == 1)
            {
                Rect(0, y0, body, y1 - y0, "zebra");
            }

            Rect(0, y1 - 1, body, 1, "grid");
            var name = group ?? (_m.ResourceOfRow(r) is int id ? _m.Schedule.Resources[id].Name : "");
            var indent = 10 + 14 * _m.LevelOfRow(r);
            var size = Math.Max(8, Math.Min(13, (int)Math.Round(13 * Math.Min(1, _w.ScaleY * 1.15))));
            var lineY = y0 + Math.Min(y1 - y0, (int)Math.Round(_m.Metrics.Row * _w.ScaleY)) / 2;
            Text(indent, lineY, body - indent - 6, "text", group is not null, size, name);
        }

        // The time header: the larger unit above, the smaller below.
        Rect(0, 0, width, head, "surface");
        Header(from, to, width, body, head);
        Rect(0, head - 1, width, 1, "border");
        Rect(body - 1, 0, 1, height, "border");
    }

    private void Header(DateTime from, DateTime to, int width, int body, int head)
    {
        var mid = head / 2;
        var dayPx = _m.PxPerHour * 24 * _w.ScaleX;
        Clip(body, 0, width - body, head);
        if (dayPx >= 26)
        {
            // Days below, weeks above.
            for (var day = from.Date; day < to; day = day.AddDays(1))
            {
                var x0 = Bx(_m.X(day));
                var x1 = Bx(_m.X(day.AddDays(1)));
                if (x1 - x0 < 2)
                {
                    continue;
                }

                Rect(x0, mid, 1, head - mid, "grid");
                Text(x0 + 5, mid + (head - mid) / 2, x1 - x0 - 8, "muted", false, 11, dayPx >= 60 ? TimeText.Day3(day) + " " + TimeText.Int(day.Day) : TimeText.Int(day.Day));
                if (day.DayOfWeek == DayOfWeek.Monday || day == from.Date)
                {
                    var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
                    Rect(x0, 0, 1, mid, "grid");
                    Text(x0 + 5, mid / 2, Bx(_m.X(monday.AddDays(7))) - x0 - 8, "text", true, 11, "Week of " + TimeText.DayMonth(monday));
                }
            }
        }
        else if (dayPx >= 3)
        {
            // Weeks below, months above.
            var start = from.Date.AddDays(-(((int)from.DayOfWeek + 6) % 7));
            for (var week = start; week < to; week = week.AddDays(7))
            {
                var x0 = Bx(_m.X(week));
                var x1 = Bx(_m.X(week.AddDays(7)));
                Rect(x0, mid, 1, head - mid, "grid");
                Text(x0 + 4, mid + (head - mid) / 2, x1 - x0 - 6, "muted", false, 11, TimeText.DayMonth(week));
            }

            for (var month = new DateTime(from.Year, from.Month, 1); month < to; month = month.AddMonths(1))
            {
                var x0 = Bx(_m.X(month < from ? from : month));
                var x1 = Bx(_m.X(month.AddMonths(1)));
                Rect(x0, 0, 1, mid, "grid");
                Text(x0 + 5, mid / 2, x1 - x0 - 8, "text", true, 11, TimeText.LongMonth(month) + " " + TimeText.Int(month.Year));
            }
        }
        else
        {
            // Months below, years above.
            for (var month = new DateTime(from.Year, from.Month, 1); month < to; month = month.AddMonths(1))
            {
                var x0 = Bx(_m.X(month < from ? from : month));
                var x1 = Bx(_m.X(month.AddMonths(1)));
                Rect(x0, mid, 1, head - mid, "grid");
                Text(x0 + 4, mid + (head - mid) / 2, x1 - x0 - 6, "muted", false, 11, TimeText.Month3(month));
                if (month.Month == 1 || month == new DateTime(from.Year, from.Month, 1))
                {
                    Rect(x0, 0, 1, mid, "grid");
                    Text(x0 + 5, mid / 2, 200, "text", true, 11, TimeText.Int(month.Year));
                }
            }
        }

        Unclip();
    }

    // ---- the operations -------------------------------------------------------------------------------

    private void Rect(int x, int y, int w, int h, string colour)
    {
        if (w <= 0 || h <= 0)
        {
            return;
        }

        _ops.Append('R');
        Num(x).Num(y).Num(w).Num(h).Str(colour);
        _ops.Append('\n');
    }

    // Text at x, centred on y, cut with an ellipsis at maxWidth.
    private void Text(int x, int y, int maxWidth, string colour, bool bold, int size, string text)
    {
        if (maxWidth < 6 || text.Length == 0)
        {
            return;
        }

        _ops.Append('T');
        Num(x).Num(y).Num(maxWidth).Str(colour).Str(bold ? "b" : "n").Num(size);
        _ops.Append('\t');
        foreach (var ch in text)
        {
            _ops.Append(ch is '\t' or '\n' or '\r' ? ' ' : ch);
        }

        _ops.Append('\n');
    }

    private void Diamond(int x, int y, int r, string colour)
    {
        _ops.Append('D');
        Num(x).Num(y).Num(Math.Max(3, r)).Str(colour);
        _ops.Append('\n');
    }

    private void Clip(int x, int y, int w, int h)
    {
        _ops.Append('C');
        Num(x).Num(y).Num(Math.Max(0, w)).Num(Math.Max(0, h));
        _ops.Append('\n');
    }

    private void Unclip() => _ops.Append('U').Append('\n');

    private Chart Num(int v)
    {
        _ops.Append('\t').Append(TimeText.Int(v));
        return this;
    }

    private Chart Str(string s)
    {
        _ops.Append('\t').Append(s);
        return this;
    }
}
