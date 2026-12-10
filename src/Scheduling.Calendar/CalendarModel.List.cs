using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>0.8.0 part 2: a day heading of the list view, with the place of its rows.</summary>
public sealed class ListDay
{
    internal ListDay(string key) => Key = key;

    public string Key { get; }

    /// <summary>Its place among the days listed (from 0).</summary>
    public int Index { get; init; }

    /// <summary>The day, 00:00 in the display zone.</summary>
    public DateTime Date { get; init; }

    public bool Today { get; init; }

    /// <summary>"Tuesday 8 December".</summary>
    public string Heading { get; init; } = "";

    /// <summary>"Today", "Tomorrow" or "".</summary>
    public string Tag { get; init; } = "";

    /// <summary>The heading and the number of events, for its label.</summary>
    public string Label { get; init; } = "";

    /// <summary>Where its heading is, from the top of the list, and its height with its rows.</summary>
    public int Top { get; init; }

    public int Height { get; init; }

    /// <summary>Its rows in <see cref="CalendarLayoutResult.ListIds"/>: the first and how many.</summary>
    public int First { get; init; }

    public int Count { get; init; }
}

/// <summary>0.8.0 part 2: an event's row under a day of the list view (one per day it touches).</summary>
public sealed class ListRow
{
    internal ListRow(string key) => Key = key;

    public string Key { get; }

    public int Id { get; init; }

    /// <summary>Its place in the list, over every day (from 0).</summary>
    public int Index { get; init; }

    public DateTime Day { get; init; }

    /// <summary>Its top inside its day's group (under the heading).</summary>
    public int Y { get; init; }

    /// <summary>"09:00 – 10:30", "All day", "From 16:30" or "Until 11:00".</summary>
    public string Time { get; init; } = "";

    /// <summary>"Day 2 of 3" for an event over several days, else "".</summary>
    public string Piece { get; init; } = "";

    public string Name { get; init; } = "";

    public string Resource { get; init; } = "";

    /// <summary>Its colour (0-7).</summary>
    public int Colour { get; init; }

    public string Classes { get; init; } = "";

    public string Label { get; init; } = "";
}

public sealed partial class CalendarModel
{
    /// <summary>Pixels: a day heading of the list, a row on a wide screen and on a phone.</summary>
    internal const int ListHead = 36, ListRowHeight = 40, ListRowPhone = 52, ListChunk = 400;

    // The list's scroll, in chunks of ListChunk px (calendar.mjs says when it crosses one): the rows drawn follow it.
    internal Signal<int> ListChunkAt { get; } = new(0);

    /// <summary>The row the keyboard is on in the list (its <see cref="ListRow.Index"/>), or -1.</summary>
    public Signal<int> ListFocus { get; } = new(-1);

    /// <summary>The dates the list view shows (<see cref="CalendarOptions.ListSpan"/> to start with); set it to change them.</summary>
    public Signal<ListSpan> ListSpan { get; }

    /// <summary>Whether the list shows days with no events (<see cref="CalendarShowEmptyDays.Value"/> to start with).</summary>
    public Signal<bool> ShowEmptyDays { get; }

    private Dictionary<string, ListRow> _listRows = new(), _nextListRows = new();
    private Dictionary<string, ListDay> _listDays = new(), _nextListDays = new();

    /// <summary>The first day and the day after the last the list shows (display dates).</summary>
    internal (DateTime Start, DateTime End) ListRange(DateTime date)
    {
        var span = ListSpan.Value;
        switch (span.Kind)
        {
            case 0:
                return (date, date.AddDays(1));
            case 2:
                var first = new DateTime(date.Year, date.Month, 1);
                return (first, first.AddMonths(1));
            case 3:
                return (date, date.AddDays(span.Count));
            default:
                var w = WeekStart(date);
                return (w, w.AddDays(7));
        }
    }

    // The days of the list (hidden weekdays left out).
    private void ListDaysOf(DateTime date, List<DateTime> into)
    {
        var (start, end) = ListRange(date);
        for (var d = start; d < end; d = d.AddDays(1))
        {
            if (!Hidden(d.DayOfWeek))
            {
                into.Add(d);
            }
        }

        if (into.Count == 0)
        {
            into.Add(start);
        }
    }

    // The list: every event of the dates shown, under each day it touches, the ones across the whole day first, then by
    // start. Only ids and days are kept per row (20,000 events in a month make 20,000 rows): a row's words are made when it
    // comes near the screen (ListRowsIn).
    private CalendarLayoutResult BuildList(List<DateTime> days, (int W, int H) size, bool narrow)
    {
        var l = Locale;
        var today = TodayDate;
        var n = days.Count;
        var first = Back(days[0]);
        var last = Back(days[^1].AddDays(1));
        var perDay = new List<int>[n];
        var keys = new List<long>[n];
        for (var i = 0; i < n; i++)
        {
            perDay[i] = new List<int>();
            keys[i] = new List<long>();
        }

        var day0 = days[0];
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved || e.Start >= last || e.End < first || e.End == first && e.Start < first || !Passes(e))
            {
                continue;
            }

            var s = Shown(e.Start);
            var d0 = s.Date;
            var d1 = e.IsMilestone || e.End <= e.Start ? d0 : Shown(e.End).AddTicks(-1).Date;
            if (d1 < d0)
            {
                d1 = d0;
            }

            var whole = IsAllDay(e) && !e.IsMilestone;
            for (var d = d0 < day0 ? day0 : d0; d <= d1; d = d.AddDays(1))
            {
                var i = IndexOfListDay(days, d);
                if (i == -2)
                {
                    break;
                }

                if (i < 0)
                {
                    continue;
                }

                perDay[i].Add(e.Id);
                // Across the whole day first (an all-day event, or a middle day of a long one), then by start on that day.
                var across = whole || d > d0 && d < d1;
                var at = d > d0 ? 0 : (long)(s - d).TotalMinutes + 1;
                keys[i].Add((across ? 0 : 1L << 40) | (at << 20) | (uint)(e.Id & 0xFFFFF));
            }
        }

        var rowH = narrow ? ListRowPhone : ListRowHeight;
        var listDays = new List<ListDay>(n);
        var ids = new List<int>();
        var rowDay = new List<int>();
        var top = 0;
        for (var i = 0; i < n; i++)
        {
            var count = perDay[i].Count;
            if (count == 0 && !ShowEmptyDays.Value)
            {
                continue;
            }

            var order = new int[count];
            for (var k = 0; k < count; k++)
            {
                order[k] = k;
            }

            SortByKey(order, keys[i].ToArray(), count);
            var firstRow = ids.Count;
            foreach (var k in order)
            {
                ids.Add(perDay[i][k]);
                rowDay.Add(listDays.Count);
            }

            var d = days[i];
            var tag = d == today ? Word(CalendarText.Today) : d == today.AddDays(1) ? Word(CalendarText.Tomorrow) : "";
            var heading = l.Days[(int)d.DayOfWeek] + " " + LongDayMonth(d) + (d.Year != today.Year ? " " + TimeText.Int(d.Year) : "");
            var label = heading + (tag.Length > 0 ? ", " + tag : "") + ", " + Fill(CalendarText.EventsCount, TimeText.Int(count));
            var height = ListHead + Math.Max(count, ShowEmptyDays.Value && count == 0 ? 1 : 0) * rowH;
            var key = "l" + TimeText.Iso(d) + "|" + TimeText.Int(top) + "|" + TimeText.Int(height) + "|" + TimeText.Int(firstRow) + "|" + tag + "|" + label;
            listDays.Add(Keep(_listDays, _nextListDays, key, k => new ListDay(k)
            {
                Index = listDays.Count, Date = d, Today = d == today, Heading = heading, Tag = tag, Label = label, Top = top, Height = height,
                First = firstRow, Count = count,
            }));
            top += height;
        }

        Swap(ref _listDays, ref _nextListDays);
        return new CalendarLayoutResult
        {
            View = CalendarViewKind.List, Narrow = narrow, Days = days, ListDays = listDays, ListIds = ids.ToArray(), ListRowDay = rowDay.ToArray(),
            ListRowHeight = rowH, BodyHeight = top,
        };
    }

    // A day's place in the list's days: -1 a hidden day, -2 past the last.
    private static int IndexOfListDay(List<DateTime> days, DateTime d)
    {
        if (d > days[^1])
        {
            return -2;
        }

        var lo = 0;
        var hi = days.Count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (days[mid] == d)
            {
                return mid;
            }

            if (days[mid] < d)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return -1;
    }

    /// <summary>
    /// The rows of a day of the list that are near the screen (the list is virtualized: a month of 20,000 events draws a few
    /// dozen rows). Reactive: the scroll's chunk, the selection.
    /// </summary>
    public IReadOnlyList<ListRow> ListRowsIn(ListDay day)
    {
        var layout = Layout.Value;
        var chunk = ListChunkAt.Value;
        var height = Size.Value.H;
        var rowH = layout.ListRowHeight;
        var y0 = (chunk - 1) * ListChunk - day.Top - ListHead;
        var y1 = (chunk + 2) * ListChunk + height - day.Top - ListHead;
        var a = Math.Max(0, y0 / Math.Max(1, rowH));
        var b = Math.Min(day.Count, y1 / Math.Max(1, rowH) + 1);
        if (b <= a)
        {
            return [];
        }

        _ = Timeline.Selected.Value;
        _ = Timeline.Selection.Value;
        var list = new List<ListRow>(b - a);
        for (var k = a; k < b; k++)
        {
            list.Add(ListRowAt(layout, day, day.First + k));
        }

        // Rows far from the screen are let go now and then (the dictionary holds the rows drawn lately).
        if (_listRows.Count > 4000)
        {
            _listRows.Clear();
        }

        return list;
    }

    /// <summary>The row at <paramref name="index"/> of the list (made, or found again unchanged).</summary>
    internal ListRow ListRowAt(CalendarLayoutResult layout, ListDay day, int index)
    {
        var id = layout.ListIds[index];
        var e = Schedule.Events[id];
        var d = day.Date;
        var l = Locale;
        var s = Shown(e.Start);
        var t = Shown(e.End);
        var d0 = s.Date;
        var d1 = e.IsMilestone || e.End <= e.Start ? d0 : t.AddTicks(-1).Date;
        if (d1 < d0)
        {
            d1 = d0;
        }

        string time;
        var piece = "";
        if (d1 > d0)
        {
            var all = (int)(d1 - d0).TotalDays + 1;
            var nth = (int)(d - d0).TotalDays + 1;
            piece = Fill(CalendarText.DayOfDays, TimeText.Int(nth), TimeText.Int(all));
            var whole = IsAllDay(e);
            time = d == d0 && !whole && s.TimeOfDay > TimeSpan.Zero ? Fill(CalendarText.FromTime, l.Clock(s))
                : d == d1 && !whole && t.TimeOfDay > TimeSpan.Zero ? Fill(CalendarText.UntilTime, l.Clock(t))
                : CalendarWords.Of(l, CalendarText.AllDay);
        }
        else
        {
            time = TimeOf(e);
        }

        var resource = (uint)e.ResourceId < (uint)Schedule.Resources.Count ? Schedule.Resources[e.ResourceId].Name : "";
        var classes = EventClasses(e, "cal-lrow") + (piece.Length > 0 ? " piece" : "");
        var label = e.Name + ", " + time + (piece.Length > 0 ? ", " + piece : "") + (resource.Length > 0 ? ", " + resource : "");
        var y = (index - day.First) * layout.ListRowHeight;
        var key = TimeText.Int(id) + "|" + TimeText.Iso(d) + "|" + TimeText.Int(index) + "|" + TimeText.Int(y) + "|" + classes + "|" + e.Name + "|" + time + "|" + piece + "|" + resource + "|" + l.Name;
        if (!_listRows.TryGetValue(key, out var row))
        {
            row = new ListRow(key)
            {
                Id = id, Index = index, Day = d, Y = y, Time = time, Piece = piece, Name = e.Name, Resource = resource, Colour = Colour(e),
                Classes = classes, Label = label,
            };
            _listRows[key] = row;
        }

        return row;
    }

    // The list's day holding row `index`.
    internal static ListDay? ListDayOf(CalendarLayoutResult layout, int index)
    {
        if (index < 0 || index >= layout.ListRowDay.Length)
        {
            return null;
        }

        return layout.ListDays[layout.ListRowDay[index]];
    }

    // Up and down in the list: the next row is focused and its event selected, and kept in view.
    private void ListStep(CalendarLayoutResult layout, int by)
    {
        var count = layout.ListIds.Length;
        if (count == 0)
        {
            return;
        }

        var at = ListFocus.Peek();
        if (at < 0 || at >= count)
        {
            // From the selected event's first row, else the first row (or the last, going up).
            at = -1;
            if (Timeline.Selected.Peek() is int sel)
            {
                at = Array.IndexOf(layout.ListIds, sel);
            }

            at = at < 0 ? (by > 0 ? 0 : count - 1) : Math.Max(0, Math.Min(count - 1, at + by));
        }
        else
        {
            at = Math.Max(0, Math.Min(count - 1, at + by));
        }

        ListFocus.Value = at;
        var id = layout.ListIds[at];
        Timeline.SelectOnly(id);
        Timeline.LastAction.Value = LabelOf(Schedule.Events[id]);
        if (_mounted && ListDayOf(layout, at) is { } day)
        {
            CalendarJs.ListReveal(InstanceKey, day.Top + ListHead + (at - day.First) * layout.ListRowHeight, layout.ListRowHeight);
        }
    }
}
