using Scheduling.Calendar;
using Scheduling.Export;
using Scheduling.Locales;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.8.0 part 2: the list, the year, resource columns, custom spans, the calendar and the timeline in step.</summary>
public class CalendarViewsTests
{
    private static TimeZoneRules Zone(string id) => TimeZones.TimeZones.Find(id) ?? throw new InvalidOperationException("No zone " + id);

    private static CalendarModel Calendar(Schedule s, CalendarOptions options, TimelineOptions? timeline = null, int width = 1200)
    {
        var t = new TimelineModel(s, timeline);
        var c = new CalendarModel(t, options);
        c.Command("size:" + width + ":800");
        return c;
    }

    // ---- the list -----------------------------------------------------------------------------------------------------

    // Every event of a display day, the brute way: it touches the day, and shows.
    private static List<int> Brute(CalendarModel c, DateTime day)
    {
        var s = c.Schedule;
        var list = new List<(bool Across, double At, int Id)>();
        foreach (var e in s.Events)
        {
            if (e.IsRemoved || !c.Passes(e))
            {
                continue;
            }

            var d0 = c.Shown(e.Start).Date;
            var d1 = e.IsMilestone || e.End <= e.Start ? d0 : c.Shown(e.End).AddTicks(-1).Date;
            if (d1 < d0)
            {
                d1 = d0;
            }

            if (day < d0 || day > d1)
            {
                continue;
            }

            var across = c.IsAllDay(e) && !e.IsMilestone || day > d0 && day < d1;
            list.Add((across, day > d0 ? 0 : Math.Floor((c.Shown(e.Start) - day).TotalMinutes) + 1, e.Id));
        }

        return list.OrderBy(x => x.Across ? 0 : 1).ThenBy(x => x.At).ThenBy(x => x.Id).Select(x => x.Id).ToList();
    }

    private static void CheckList(CalendarModel c)
    {
        var layout = c.Layout.Value;
        Assert.Equal(CalendarViewKind.List, layout.View);
        var (start, end) = c.VisibleRange;
        var listed = new HashSet<DateTime>();
        var top = 0;
        foreach (var day in layout.ListDays)
        {
            Assert.InRange(day.Date, start, end.AddTicks(-1));
            Assert.Equal(top, day.Top);
            top += day.Height;
            listed.Add(day.Date);
            var rows = layout.ListIds.Skip(day.First).Take(day.Count).ToList();
            Assert.Equal(Brute(c, day.Date), rows);
            // Every row's words: an event over several days says which day of how many.
            foreach (var k in Enumerable.Range(day.First, day.Count))
            {
                var row = c.ListRowAt(layout, day, k);
                var e = c.Schedule.Events[row.Id];
                var several = c.Shown(e.End).AddTicks(-1).Date > c.Shown(e.Start).Date && !e.IsMilestone;
                Assert.Equal(several, row.Piece.Length > 0);
            }
        }

        // A day of the range with events is listed; one without is not (unless ShowEmptyDays).
        for (var d = start; d < end; d = d.AddDays(1))
        {
            Assert.Equal(Brute(c, d).Count > 0 || c.ShowEmptyDays.Peek(), listed.Contains(d));
        }

        Assert.Equal(top, layout.BodyHeight);
    }

    [Fact]
    public void The_list_groups_every_event_under_each_day_it_touches_across_month_ends()
    {
        var always = new WorkCalendar(TimeSpan.FromHours(7), TimeSpan.FromHours(21), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(always, new DateTime(2027, 1, 25, 7, 0, 0));
        var a = s.AddResource("A").Id;
        var b = s.AddResource("B").Id;
        var rnd = new Random(5);
        for (var i = 0; i < 160; i++)
        {
            var day = new DateTime(2027, 1, 25).AddDays(rnd.Next(0, 14));
            var kind = rnd.Next(10);
            var work = kind == 0 ? TimeSpan.FromHours(14 * rnd.Next(2, 4)) : kind == 1 ? TimeSpan.Zero : kind == 2 ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(30 * rnd.Next(1, 8));
            s.AddEvent("E" + i, i % 2 == 0 ? a : b, work, kind == 0 ? day.AddHours(7) : day.AddHours(7).AddMinutes(30 * rnd.Next(0, 26)));
        }

        s.ScheduleAll();
        foreach (var span in new[] { ListSpan.Week, ListSpan.Month, ListSpan.Days(9), ListSpan.Day })
        {
            var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = new DateTime(2027, 1, 29), ListSpan = span });
            CheckList(c);
            // On across the month's end, and on again.
            c.Next();
            CheckList(c);
            c.Next();
            CheckList(c);
            c.ShowEmptyDays.Value = true;
            CheckList(c);
            c.Previous();
            CheckList(c);
        }

        var month = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = new DateTime(2027, 1, 29), ListSpan = ListSpan.Month });
        Assert.Equal((new DateTime(2027, 1, 1), new DateTime(2027, 2, 1)), month.VisibleRange);
        Assert.Equal("January 2027", month.Title);
        month.Next();
        Assert.Equal((new DateTime(2027, 2, 1), new DateTime(2027, 3, 1)), month.VisibleRange);
        // Only one resource.
        month.SetResources([b]);
        CheckList(month);
        Assert.All(month.Layout.Value.ListIds, id => Assert.Equal(b, s.Events[id].ResourceId));
    }

    [Theory]
    [InlineData("America/New_York")]
    [InlineData("Pacific/Auckland")]
    [InlineData("Europe/Stockholm")]
    public void The_list_groups_by_the_display_zones_days(string zone)
    {
        var z = Zone(zone);
        var always = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>());
        // Across the end of March (Europe's clocks go forward on the last Sunday) and the month's end.
        var s = new Schedule(always, new DateTime(2027, 3, 25)) { TimeKind = TimeKind.Utc, DisplayTimeZone = z };
        var r = s.AddResource("A").Id;
        var rnd = new Random(9);
        for (var i = 0; i < 120; i++)
        {
            s.AddEvent("E" + i, r, TimeSpan.FromMinutes(30 * rnd.Next(1, 30)), new DateTime(2027, 3, 25).AddMinutes(15 * rnd.Next(0, 4 * 24 * 12)));
        }

        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = new DateTime(2027, 3, 27), ListSpan = ListSpan.Days(7) });
        CheckList(c);
        // A row late in the evening by UTC is under the next day in Auckland, the same one in New York.
        foreach (var day in c.Layout.Value.ListDays)
        {
            foreach (var id in c.Layout.Value.ListIds.Skip(day.First).Take(day.Count))
            {
                var e = s.Events[id];
                Assert.True(z.ToLocal(e.Start).Date <= day.Date && day.Date <= z.ToLocal(e.End.AddTicks(-1)).Date, e.Name + " under " + day.Date);
            }
        }

        c.Next();
        CheckList(c);
    }

    [Fact]
    public void The_list_says_today_tomorrow_and_nothing_and_keys_walk_its_rows()
    {
        var today = new DateTime(2026, 12, 10);
        var s = new Schedule(WorkCalendar.Standard(), today.AddHours(8));
        var a = s.AddResource("Ana").Id;
        s.AddEvent("First", a, TimeSpan.FromHours(1), today.AddHours(9));
        s.AddEvent("Second", a, TimeSpan.FromHours(1), today.AddDays(1).AddHours(9));
        s.AddEvent("Long", a, TimeSpan.FromHours(20), today.AddHours(12));
        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = today, ListSpan = ListSpan.Days(14) },
            new TimelineOptions { Now = () => today.AddHours(10) });
        var layout = c.Layout.Value;
        var t = layout.ListDays.Single(d => d.Date == today);
        Assert.Equal("Today", t.Tag);
        Assert.True(t.Today);
        Assert.Equal("Tomorrow", layout.ListDays.Single(d => d.Date == today.AddDays(1)).Tag);
        // Long: from 12:00 on Thursday over the weekend into the next week: "From", whole days, "Until".
        var longRows = Enumerable.Range(0, layout.ListIds.Length).Where(k => s.Events[layout.ListIds[k]].Name == "Long").ToList();
        Assert.True(longRows.Count >= 2);
        var first = c.ListRowAt(layout, CalendarModel.ListDayOf(layout, longRows[0])!, longRows[0]);
        Assert.Equal("From 12:00", first.Time);
        Assert.StartsWith("Day 1 of ", first.Piece, StringComparison.Ordinal);
        var last = c.ListRowAt(layout, CalendarModel.ListDayOf(layout, longRows[^1])!, longRows[^1]);
        Assert.StartsWith("Until ", last.Time, StringComparison.Ordinal);

        // Down, down, up: the focus walks the rows and selects their events; Enter asks for the editor.
        c.Command("key:ArrowDown:0");
        Assert.Equal(0, c.ListFocus.Peek());
        Assert.Equal(layout.ListIds[0], c.Timeline.Selected.Peek());
        c.Command("key:ArrowDown:0");
        c.Command("key:ArrowDown:0");
        c.Command("key:ArrowUp:0");
        Assert.Equal(1, c.ListFocus.Peek());
        Assert.Equal(layout.ListIds[1], c.Timeline.Selected.Peek());

        // German words; an empty week says so in the host's words.
        c.Timeline.SetLocale(TimelineLocales.German);
        Assert.Equal("Heute", c.Layout.Value.ListDays.Single(d => d.Date == today).Tag);
        var empty = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = today.AddDays(70), NoEventsText = "Free!" });
        Assert.Empty(empty.Layout.Value.ListDays);
        Assert.Equal(0, empty.Layout.Value.BodyHeight);
    }

    [Fact]
    public void The_list_draws_only_rows_near_the_screen()
    {
        var always = new WorkCalendar(TimeSpan.FromHours(7), TimeSpan.FromHours(21), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(always, new DateTime(2026, 12, 1, 7, 0, 0));
        var r = s.AddResource("A").Id;
        for (var i = 0; i < 3000; i++)
        {
            s.AddEvent("E" + i, r, TimeSpan.FromMinutes(30), new DateTime(2026, 12, 1 + i % 31).AddHours(7 + i % 14));
        }

        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.List, Date = new DateTime(2026, 12, 5), ListSpan = ListSpan.Month });
        var layout = c.Layout.Value;
        Assert.Equal(3000, layout.ListIds.Length);
        int Drawn() => layout.ListDays.Sum(d => c.ListRowsIn(d).Count);
        Assert.InRange(Drawn(), 10, 80);
        c.Command("lscroll:60");
        Assert.InRange(Drawn(), 10, 80);
        // The rows drawn are where the scroll is.
        var y = 60 * CalendarModel.ListChunk;
        foreach (var d in layout.ListDays)
        {
            foreach (var row in c.ListRowsIn(d))
            {
                var at = d.Top + CalendarModel.ListHead + row.Y;
                Assert.InRange(at, y - 2 * CalendarModel.ListChunk, y + 3 * CalendarModel.ListChunk + 800);
            }
        }
    }

    // ---- the year -----------------------------------------------------------------------------------------------------

    // A year's loads, the brute way: for each display day, the events that show on it and their real hours inside it.
    private static (double[] Hours, int[] Count) BruteYear(CalendarModel c, int year)
    {
        var first = new DateTime(year, 1, 1);
        var n = DateTime.IsLeapYear(year) ? 366 : 365;
        var hours = new double[n];
        var count = new int[n];
        for (var i = 0; i < n; i++)
        {
            var day = first.AddDays(i);
            var from = c.Back(day);
            var to = c.Back(day.AddDays(1));
            foreach (var e in c.EventsOn(day))
            {
                count[i]++;
                var a = e.Start > from ? e.Start : from;
                var b = e.End < to ? e.End : to;
                hours[i] += b > a ? (b - a).TotalHours : 0;
            }
        }

        return (hours, count);
    }

    private static Schedule YearSchedule(TimeZoneRules? zone, int seed, int events)
    {
        var always = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(always, new DateTime(2026, 12, 1)) { TimeKind = zone is null ? TimeKind.Local : TimeKind.Utc, DisplayTimeZone = zone };
        var a = s.AddResource("A").Id;
        var b = s.AddResource("B").Id;
        var rnd = new Random(seed);
        for (var i = 0; i < events; i++)
        {
            // Over the whole year and its edges: short, across midnight, several days, milestones.
            var start = new DateTime(2026, 12, 20).AddMinutes(15 * rnd.Next(0, 4 * 24 * 390));
            var kind = rnd.Next(10);
            var work = kind == 0 ? TimeSpan.FromHours(rnd.Next(24, 100)) : kind == 1 ? TimeSpan.Zero : TimeSpan.FromMinutes(15 * rnd.Next(1, 40));
            s.AddEvent("E" + i, i % 3 == 0 ? b : a, work, start);
        }

        s.ScheduleAll();
        return s;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Europe/Stockholm")]
    [InlineData("Pacific/Auckland")]
    public void The_years_loads_match_the_brute_way_in_every_zone(string? zone)
    {
        var s = YearSchedule(zone is null ? null : Zone(zone), 11, 2500);
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1), YearScale = YearScale.Hours() });
        var (hours, count) = c.YearLoadOf(2027);
        var (bh, bc) = BruteYear(c, 2027);
        Assert.Equal(bc, count);
        for (var i = 0; i < bh.Length; i++)
        {
            Assert.True(Math.Abs(bh[i] - hours[i]) < 1e-6, "day " + i + ": " + bh[i] + " against " + hours[i]);
        }

        // The tints: five steps of the busiest day, by hours, by count, by the host's own value.
        CheckLevels(c, bh, 0);
        c.SetYearScale(YearScale.Count());
        CheckLevels(c, bc.Select(x => (double)x).ToArray(), 0);
        c.SetYearScale(YearScale.Count(full: 4));
        CheckLevels(c, bc.Select(x => (double)x).ToArray(), 4);
        c.SetYearScale(YearScale.Custom(d => d.Day % 7, full: 6));
        CheckLevels(c, Enumerable.Range(0, bh.Length).Select(i => (double)(new DateTime(2027, 1, 1).AddDays(i).Day % 7)).ToArray(), 6);

        // One resource only: its events alone.
        c.SetResources([1]);
        var (_, oneCount) = c.YearLoadOf(2027);
        Assert.Equal(BruteYear(c, 2027).Count, oneCount);
        Assert.All(c.EventsOn(new DateTime(2027, 3, 3)), e => Assert.Equal(1, e.ResourceId));
    }

    private static void CheckLevels(CalendarModel c, double[] values, double full)
    {
        var layout = c.Layout.Value;
        Assert.Equal(CalendarViewKind.Year, layout.View);
        Assert.Equal(12, layout.YearMonths.Count);
        var top = full > 0 ? full : values.Max();
        var i = 0;
        foreach (var month in layout.YearMonths)
        {
            Assert.Equal(DateTime.DaysInMonth(month.Date.Year, month.Date.Month), month.Days.Count);
            foreach (var day in month.Days)
            {
                Assert.Equal(i, day.Index);
                var v = values[i];
                var expected = v <= 0 ? 0 : Math.Min(5, 1 + (int)(4.9999 * v / top));
                Assert.Equal(expected, day.Level);
                Assert.InRange(day.Level, 0, 5);
                i++;
            }
        }
    }

    [Fact]
    public void The_years_loads_are_bucketed_once_a_change()
    {
        var s = YearSchedule(null, 3, 600);
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1), YearScale = YearScale.Hours() });
        var first = c.YearLoadOf(2027);
        Assert.Same(first.Hours, c.YearLoadOf(2027).Hours);
        // A month box keeps its object while none of its days changed.
        var march = c.Layout.Value.YearMonths[2];
        c.FocusDay.Value = new DateTime(2027, 3, 4);
        Assert.Same(march, c.Layout.Value.YearMonths[2]);
        // An edit buckets again.
        var e = s.Events.First(x => !x.IsMilestone && c.Shown(x.Start).Year == 2027 && c.Shown(x.Start).Month == 5);
        c.Timeline.MoveCore(e.Id, new DateTime(2027, 3, 10, 9, 0, 0), e.ResourceId, true, "drop");
        Assert.NotSame(first.Hours, c.YearLoadOf(2027).Hours);
        Assert.Equal(BruteYear(c, 2027).Count, c.YearLoadOf(2027).Count);
        Assert.NotSame(march, c.Layout.Value.YearMonths[2]);
    }

    [Fact]
    public void The_year_navigates_titles_opens_days_and_months_and_picks_ranges()
    {
        var s = YearSchedule(null, 4, 300);
        NavLinkArgs? link = null;
        SelectArgs? picked = null;
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1), YearScale = YearScale.Count() },
            new TimelineOptions { OnSelect = a => picked = a });
        Assert.Equal("2027", c.Title);
        Assert.Equal((new DateTime(2027, 1, 1), new DateTime(2028, 1, 1)), c.VisibleRange);
        c.Next();
        Assert.Equal("2028", c.Title);
        Assert.Equal(366, c.Layout.Value.YearMonths.Sum(m => m.Days.Count));
        c.Previous();
        c.Previous();
        Assert.Equal("2026", c.Title);
        c.Timeline.SetLocale(TimelineLocales.Japanese);
        Assert.Equal("2026年", c.Title);
        Assert.Contains("日", c.Layout.Value.YearMonths[2].Days[11].Tip);
        c.Timeline.SetLocale(TimelineLocale.English);
        Assert.Equal("12 March: " + c.Layout.Value.YearMonths[2].Days[11].Count + " events, " + (int)Math.Round(c.Layout.Value.YearMonths[2].Days[11].Hours) + " h",
            c.Layout.Value.YearMonths[2].Days[11].Tip);

        // A day opens (no OnNavLink: the day view); a month's name opens the month.
        c.Command("yday:70:0");
        Assert.Equal(CalendarViewKind.Day, c.View.Peek());
        Assert.Equal(new DateTime(2026, 3, 12), c.Date.Peek());
        c.SetView(CalendarViewKind.Year);
        c.Command("ymonth:4");
        Assert.Equal(CalendarViewKind.Month, c.View.Peek());
        Assert.Equal(new DateTime(2026, 5, 1), c.Date.Peek());

        // A drag over days: OnSelect gets them, and they show picked.
        c.SetView(CalendarViewKind.Year);
        c.Command("yrange:40:33:0");
        Assert.NotNull(picked);
        Assert.Equal(c.Back(new DateTime(2026, 2, 3)), picked!.Start);
        Assert.Equal(c.Back(new DateTime(2026, 2, 11)), picked.End);
        Assert.Equal(8, c.Layout.Value.YearMonths[1].Days.Count(d => d.Picked));
        c.Command("key:Escape:0");
        Assert.Equal(0, c.Layout.Value.YearMonths[1].Days.Count(d => d.Picked));

        // Keys: a day, a week, out of the year and back; Enter opens.
        c.FocusDay.Value = new DateTime(2026, 12, 30);
        c.Command("key:ArrowDown:0");
        Assert.Equal(new DateTime(2027, 1, 6), c.FocusDay.Peek());
        Assert.Equal("2027", c.Title);
        c.Command("key:ArrowLeft:0");
        Assert.Equal(new DateTime(2027, 1, 5), c.FocusDay.Peek());
        c.Command("key:PageDown:0");
        Assert.Equal("2028", c.Title);

        // OnNavLink hears a day and a month.
        var hooked = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1), YearScale = YearScale.Count(), OnNavLink = a => link = a });
        hooked.Command("yday:0:1");
        Assert.Equal((new DateTime(2027, 1, 1), CalendarViewKind.Day), (link!.Date, link.View));
        hooked.Command("ymonth:11");
        Assert.Equal((new DateTime(2027, 12, 1), CalendarViewKind.Month), (link!.Date, link.View));
        Assert.Equal(CalendarViewKind.Year, hooked.View.Peek());

        // No YearScale: no year view (the month instead).
        var plain = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1) });
        Assert.Equal(CalendarViewKind.Month, plain.View.Peek());
        plain.SetView(CalendarViewKind.Week);
        plain.SetView(CalendarViewKind.Year);
        Assert.Equal(CalendarViewKind.Month, plain.View.Peek());
    }

    [Fact]
    public void The_year_of_20000_events_lays_out_quickly()
    {
        var s = YearSchedule(null, 8, 20000);
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Year, Date = new DateTime(2027, 6, 1), YearScale = YearScale.Hours() });
        _ = c.Layout.Value;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 5; i++)
        {
            c.Next();
            _ = c.Layout.Value;
            c.Previous();
            _ = c.Layout.Value;
        }

        // Ten navigations (the bench measures the page: under 16 ms each in the browser).
        Assert.InRange(watch.ElapsedMilliseconds, 0, 1500);
    }

    // ---- resource columns ---------------------------------------------------------------------------------------------

    private static Schedule Rooms(int seed, int resources, int events, bool assignments)
    {
        var always = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(always, new DateTime(2027, 3, 15));
        for (var r = 0; r < resources; r++)
        {
            s.AddResource("R" + r);
        }

        var rnd = new Random(seed);
        for (var i = 0; i < events; i++)
        {
            var e = s.AddEvent("E" + i, rnd.Next(resources), TimeSpan.FromMinutes(15 * rnd.Next(2, 12)), new DateTime(2027, 3, 15).AddMinutes(15 * rnd.Next(0, 4 * 24 * 3 - 12)));
            if (assignments && i % 5 == 0)
            {
                var other = (e.ResourceId + 1 + rnd.Next(resources - 1)) % resources;
                s.AddAssignment(e.Id, other);
            }
        }

        s.ScheduleAll();
        return s;
    }

    private static string Snapshot(Schedule s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var e in s.Events)
        {
            sb.Append(e.Id).Append(e.IsRemoved ? "x" : "").Append(' ').Append(e.Start.Ticks).Append(' ').Append(e.End.Ticks).Append(' ').Append(e.ResourceId).Append(':');
            for (var r = 0; r < s.Resources.Count; r++)
            {
                if (e.IsAssignedTo(r))
                {
                    sb.Append(r).Append('=').Append(e.UnitsOn(r)).Append(',');
                }
            }

            sb.Append('\n');
        }

        return sb.ToString();
    }

    [Fact]
    public void A_drop_in_another_resource_column_is_the_timelines_reassign_and_undoes_exactly()
    {
        var a = Rooms(21, 6, 90, assignments: true);
        var b = Rooms(21, 6, 90, assignments: true);
        var original = Snapshot(a);
        Assert.Equal(original, Snapshot(b));
        var c = Calendar(a, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 3, Date = new DateTime(2027, 3, 15), ResourceColumns = true, SnapMinutes = 15 }, width: 3000);
        var twin = new TimelineModel(b);
        var rnd = new Random(4);
        var moves = 0;
        var undos = 0;
        for (var k = 0; k < 300; k++)
        {
            if (rnd.Next(10) == 0 && c.History.CanUndo)
            {
                c.Timeline.Undo();
                twin.Undo();
                undos++;
                Assert.Equal(Snapshot(b), Snapshot(a));
                continue;
            }

            var layout = c.Layout.Value;
            Assert.Equal(18, layout.Columns.Count);
            Assert.Equal(18, layout.ColumnResources.Length);
            var block = layout.Blocks[rnd.Next(layout.Blocks.Count)];
            var e = a.Events[block.Id];
            var grab = block.Column;
            var column = rnd.Next(layout.Columns.Count);
            var minute = 15 * rnd.Next(0, 4 * 22);
            var axis = layout.Axis!;
            var top = axis.TimeAt(column, minute);
            var pieceStart = e.Start > axis.StartOf(grab) ? e.Start : axis.StartOf(grab);
            var start = top - (pieceStart - e.Start);
            var from = layout.ColumnResources[grab];
            var to = layout.ColumnResources[column];
            Assert.True(e.IsAssignedTo(from), "a block is in a column of a resource it is on");

            // The twin the timeline's way: its own row moves (MoveCore), or one of its assignments (ReassignCore).
            var ex = b.Events[e.Id];
            if (from == to)
            {
                if (start != ex.Start)
                {
                    twin.MoveCore(e.Id, start, ex.ResourceId, true, "drop");
                }
            }
            else if (from == ex.ResourceId)
            {
                twin.MoveCore(e.Id, start, to, true, "drop");
            }
            else
            {
                twin.ReassignCore(e.Id, from, to, start == ex.Start ? null : start);
            }

            c.Command("drop:" + e.Id + ":move:" + column + ":" + minute + ":" + grab);
            Assert.Equal(Snapshot(b), Snapshot(a));
            Assert.Equal(twin.History.UndoCount, c.History.UndoCount);
            if (from != to && !a.Events[e.Id].IsAssignedTo(from))
            {
                Assert.True(a.Events[e.Id].IsAssignedTo(to));
                moves++;
            }
        }

        Assert.InRange(moves, 60, 300);
        Assert.InRange(undos, 10, 60);
        // Every step back: exactly where it began.
        while (c.History.CanUndo)
        {
            c.Timeline.Undo();
        }

        Assert.Equal(original, Snapshot(a));
    }

    [Fact]
    public void Resource_columns_lay_out_each_resource_create_for_it_and_obey_the_flags()
    {
        var s = Rooms(5, 4, 40, assignments: false);
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Day, Date = new DateTime(2027, 3, 16), ResourceColumns = true, ResourceColumnWidth = 150 }, width: 650);
        var layout = c.Layout.Value;
        Assert.Equal([0, 1, 2, 3], layout.ColumnResources);
        Assert.Equal(["R0", "R1", "R2", "R3"], layout.Columns.Select(x => x.ResourceName));
        // At least the least width: the grid scrolls sideways.
        Assert.Equal(150, layout.ColumnWidth);
        foreach (var block in layout.Blocks)
        {
            Assert.True(s.Events[block.Id].IsAssignedTo(layout.ColumnResources[block.Column]));
        }

        Assert.Equal(c.EventsOn(new DateTime(2027, 3, 16)).Count(e => !c.IsAllDay(e)), layout.Blocks.Select(b => b.Id).Distinct().Count());

        // Drawn in R2's column: R2's.
        var n = s.EventCount;
        c.Command("create:2:600:2:660:0");
        Assert.Equal(n + 1, s.EventCount);
        Assert.Equal(2, s.Events[^1].ResourceId);

        // Only some resources: only their columns.
        c.SetResources([1, 3]);
        Assert.Equal([1, 3], c.Layout.Value.ColumnResources);

        // Resources that may not change (ResourceEditable): the drop to another column is refused, nothing changes.
        var locked = Rooms(5, 4, 40, assignments: false);
        var l = Calendar(locked, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 3, Date = new DateTime(2027, 3, 15), ResourceColumns = true },
            new TimelineOptions { ResourceEditable = false }, width: 3000);
        var lb = l.Layout.Value.Blocks.First(b => b.Id == 0);
        var before = Snapshot(locked);
        var other = l.Layout.Value.ColumnResources.Select((r, i) => (r, i)).First(x => x.r != locked.Events[0].ResourceId && l.Layout.Value.Columns[x.i].Date == l.Layout.Value.Columns[lb.Column].Date).i;
        l.Command("drop:0:move:" + other + ":" + lb.TopMinutes + ":" + lb.Column);
        Assert.Equal(before, Snapshot(locked));
        // CanEdit says no to another resource: refused too.
        var vetoed = Rooms(5, 4, 40, assignments: false);
        var v = Calendar(vetoed, new CalendarOptions { View = CalendarViewKind.Day, Date = new DateTime(2027, 3, 15), ResourceColumns = true }, new TimelineOptions { CanEdit = r => r.EventId is not int id || r.ResourceId == vetoed.Events[id].ResourceId }, width: 3000);
        var vb = v.Layout.Value.Blocks[0];
        var vbefore = Snapshot(vetoed);
        v.Command("drop:" + vb.Id + ":move:" + ((vb.Column + 1) % 4) + ":" + vb.TopMinutes + ":" + vb.Column);
        Assert.Equal(vbefore, Snapshot(vetoed));
    }

    [Fact]
    public void A_phone_shows_two_resources_and_a_swipe_moves_by_resource_into_the_next_day()
    {
        var s = Rooms(5, 5, 40, assignments: false);
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 3, Date = new DateTime(2027, 3, 15), ResourceColumns = true }, width: 360);
        Assert.True(c.Narrow.Peek());
        var layout = c.Layout.Value;
        Assert.Equal([0, 1], layout.ColumnResources);
        Assert.All(layout.Columns, x => Assert.Equal(new DateTime(2027, 3, 15), x.Date));
        c.Command("shift:2");
        Assert.Equal([2, 3], c.Layout.Value.ColumnResources);
        c.Command("shift:2");
        // The last window ends on the last resource.
        Assert.Equal([3, 4], c.Layout.Value.ColumnResources);
        c.Command("shift:2");
        Assert.Equal(new DateTime(2027, 3, 16), c.Date.Peek());
        Assert.Equal([0, 1], c.Layout.Value.ColumnResources);
        c.Command("shift:-1");
        Assert.Equal(new DateTime(2027, 3, 15), c.Date.Peek());
        Assert.Equal([3, 4], c.Layout.Value.ColumnResources);
        // Next and Previous move by day.
        c.Next();
        Assert.Equal(new DateTime(2027, 3, 16), c.Date.Peek());
        // 0.9.1: a small phone still has two narrow columns (a calendar from 264 px, a 300 px screen's), so that a drag reaches
        // another person; below, one.
        c.Command("size:316:700");
        Assert.Equal(2, c.Layout.Value.ColumnResources.Length);
        c.Command("size:264:700");
        Assert.Equal(2, c.Layout.Value.ColumnResources.Length);
        c.Command("size:260:700");
        Assert.Single(c.Layout.Value.ColumnResources);
    }

    // ---- days and weeks -----------------------------------------------------------------------------------------------

    [Fact]
    public void Days_and_weeks_titles_and_steps_are_right_for_every_span_in_three_languages()
    {
        var s = Rooms(2, 2, 10, assignments: false);
        Assert.Equal("30 December 2026 to 2 January 2027",
            Calendar(s, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 4, Date = new DateTime(2026, 12, 30) }).Title);
        Assert.Equal("14 to 27 December 2026",
            Calendar(s, new CalendarOptions { View = CalendarViewKind.Weeks, WeekCount = 2, Date = new DateTime(2026, 12, 17) }).Title);
        Assert.Equal("28 December 2026 to 24 January 2027",
            Calendar(s, new CalendarOptions { View = CalendarViewKind.Weeks, WeekCount = 4, Date = new DateTime(2026, 12, 30) }).Title);

        foreach (var locale in new[] { TimelineLocale.English, TimelineLocales.German, TimelineLocales.Japanese })
        {
            var t = new TimelineModel(s, new TimelineOptions { Locale = locale });
            string Day(DateTime d) => locale.DayMonthPattern.Replace("{d}", d.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("{m}", locale.Months[d.Month - 1]);
            string WithYear(DateTime d) => TimelineLocale.Fill(CalendarWords.Of(locale, CalendarText.DateWithYear), Day(d), d.Year.ToString(System.Globalization.CultureInfo.InvariantCulture));
            string Expected(DateTime a, DateTime last) => TimelineLocale.Fill(CalendarWords.Of(locale, CalendarText.TitleRange),
                a.Year != last.Year ? WithYear(a) : a.Month != last.Month ? Day(a) : TimelineLocale.Fill(CalendarWords.Of(locale, CalendarText.DayOnly), a.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                WithYear(last));
            for (var n = 2; n <= 14; n++)
            {
                foreach (var date in new[] { new DateTime(2026, 12, 20), new DateTime(2027, 2, 25), new DateTime(2027, 6, 10) })
                {
                    var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Days, DayCount = n, Date = date });
                    c.Command("size:1200:800");
                    var (start, end) = c.VisibleRange;
                    Assert.Equal((date, date.AddDays(n)), (start, end));
                    Assert.Equal(Expected(start, end.AddDays(-1)), c.Title);
                    Assert.Equal(n, c.Layout.Value.Columns.Count);
                    // On by the span and back.
                    c.Next();
                    Assert.Equal(end, c.VisibleRange.Start);
                    Assert.Equal(Expected(end, end.AddDays(n - 1)), c.Title);
                    c.Previous();
                    Assert.Equal(start, c.VisibleRange.Start);
                }
            }

            for (var w = 2; w <= 8; w++)
            {
                foreach (var date in new[] { new DateTime(2026, 12, 20), new DateTime(2027, 2, 25) })
                {
                    var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Weeks, WeekCount = w, Date = date });
                    c.Command("size:1200:800");
                    var (start, end) = c.VisibleRange;
                    Assert.Equal(c.WeekStart(date), start);
                    Assert.Equal(7 * w, (end - start).Days);
                    Assert.Equal(Expected(start, end.AddDays(-1)), c.Title);
                    var layout = c.Layout.Value;
                    Assert.Equal(CalendarViewKind.Weeks, layout.View);
                    Assert.Equal(w, layout.Weeks.Count);
                    Assert.Equal(7 * w, layout.Cells.Count);
                    Assert.All(layout.Cells, x => Assert.True(x.InMonth));
                    c.Next();
                    Assert.Equal(end, c.VisibleRange.Start);
                    c.Previous();
                    Assert.Equal(start, c.VisibleRange.Start);
                }
            }
        }

        // Hidden weekends: four working days from a Friday are Friday to Wednesday; Next goes on from Thursday.
        var hidden = new TimelineModel(s, new TimelineOptions { HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday] });
        var h = new CalendarModel(hidden, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 4, Date = new DateTime(2027, 3, 19) });
        h.Command("size:1200:800");
        Assert.Equal([new DateTime(2027, 3, 19), new DateTime(2027, 3, 22), new DateTime(2027, 3, 23), new DateTime(2027, 3, 24)], h.Days());
        h.Next();
        Assert.Equal(new DateTime(2027, 3, 25), h.Days()[0]);
        var hw = new CalendarModel(hidden, new CalendarOptions { View = CalendarViewKind.Weeks, WeekCount = 3, Date = new DateTime(2027, 3, 19) });
        hw.Command("size:1200:800");
        Assert.Equal(15, hw.Layout.Value.Cells.Count);
        Assert.Equal("15 March to 4 April 2027", hw.Title);
    }

    // ---- dragged between the calendar and the timeline -------------------------------------------------------------------

    [Fact]
    public void Drops_across_between_calendar_and_timeline_are_the_timelines_moves_each_one_undo()
    {
        var a = Rooms(31, 5, 80, assignments: false);
        var b = Rooms(31, 5, 80, assignments: false);
        var original = Snapshot(a);
        var heard = new List<DragAcrossArgs>();
        var c = Calendar(a, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 3, 15), DragWithTimeline = true, OnDragAcross = heard.Add }, width: 1400);
        const double width = 1400;
        c.Timeline.OnScroll(0, 0, width, 600);
        var twin = new TimelineModel(b);
        var rnd = new Random(8);
        var toTimeline = 0;
        var toCalendar = 0;
        for (var k = 0; k < 300; k++)
        {
            if (rnd.Next(8) == 0 && c.History.CanUndo)
            {
                c.Timeline.Undo();
                twin.Undo();
                Assert.Equal(Snapshot(b), Snapshot(a));
                continue;
            }

            var id = rnd.Next(a.Events.Count);
            var before = c.History.UndoCount;
            var ex = b.Events[id];
            if (rnd.Next(2) == 0)
            {
                // A block onto the timeline: the row under the pointer, the time snapped as a drag snaps.
                var r = rnd.Next(a.Resources.Count);
                var x = rnd.Next(0, (int)width);
                var y = c.Timeline.RowBounds(r).Top + 2;
                var start = c.Timeline.SnappedTimeAt(x);
                c.Command("xq:t:" + id + ":" + x + ":" + y);
                Assert.StartsWith("ok:", CalendarJs.LastSay, StringComparison.Ordinal);
                Assert.Equal(5, CalendarJs.LastSay.Split(':').Length);
                twin.MoveCore(id, start, r, true, "drop");
                c.Command("xd:t:" + id + ":" + x + ":" + y + ":1");
                Assert.True(heard[^1].ToTimeline && heard[^1].Touch && heard[^1].Moved && heard[^1].ResourceId == r);
                toTimeline++;
            }
            else
            {
                // A bar into the week's grid: the slot under the pointer, on its own row.
                var layout = c.Layout.Value;
                var column = rnd.Next(layout.Columns.Count);
                var minute = 15 * rnd.Next(0, 4 * 23);
                var start = layout.Axis!.TimeAt(column, minute);
                c.Command("xq:c:" + id + ":g:" + column + ":" + minute);
                Assert.StartsWith("ok:", CalendarJs.LastSay, StringComparison.Ordinal);
                twin.MoveCore(id, start, ex.ResourceId, true, "drop");
                c.Command("xd:c:" + id + ":g:" + column + ":" + minute + ":0");
                Assert.True(!heard[^1].ToTimeline && !heard[^1].Touch && heard[^1].Moved);
                toCalendar++;
            }

            Assert.Equal(Snapshot(b), Snapshot(a));
            Assert.Equal(before + 1, c.History.UndoCount);
            Assert.Equal(twin.History.UndoCount, c.History.UndoCount);
        }

        Assert.InRange(toTimeline, 80, 200);
        Assert.InRange(toCalendar, 80, 200);
        while (c.History.CanUndo)
        {
            c.Timeline.Undo();
        }

        Assert.Equal(original, Snapshot(a));
    }

    [Fact]
    public void A_drop_across_on_a_day_of_the_month_or_the_strip_keeps_the_time_or_makes_it_all_day()
    {
        var s = Rooms(5, 3, 30, assignments: false);
        var month = Calendar(s, new CalendarOptions { View = CalendarViewKind.Month, Date = new DateTime(2027, 3, 15), DragWithTimeline = true });
        var e = s.Events[4];
        var time = month.Shown(e.Start).TimeOfDay;
        var days = month.Layout.Value.Days;
        var target = 20;
        month.Command("xq:c:4:d:" + target + ":0");
        Assert.StartsWith("ok:", CalendarJs.LastSay, StringComparison.Ordinal);
        month.Command("xd:c:4:d:" + target + ":0:0");
        Assert.Equal(days[target] + time, month.Shown(e.Start));

        var week = Calendar(s, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 3, 15), DragWithTimeline = true });
        var undo = week.History.UndoCount;
        week.Command("xd:c:5:s:2:0:0");
        Assert.True(week.IsAllDay(s.Events[5]));
        Assert.Equal(week.Layout.Value.Columns[2].Date, week.Shown(s.Events[5].Start).Date);
        Assert.Equal(undo + 1, week.History.UndoCount);
    }

    [Fact]
    public void A_drop_across_is_refused_by_the_flags_CanEdit_the_area_and_the_valid_range_and_says_why()
    {
        var s = Rooms(9, 4, 40, assignments: false);
        s.SetEditFlags(1, new EventEditFlags { Editable = false });
        s.SetEditFlags(2, new EventEditFlags { ResourceEditable = false });
        s.SetConstrainTo(3, new EventArea { ResourceIds = [s.Events[3].ResourceId] });
        var heard = new List<DragAcrossArgs>();
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 3, 15), DragWithTimeline = true, OnDragAcross = heard.Add }, new TimelineOptions
        {
            // Nothing onto R3's row.
            CanEdit = r => r.Kind != EditKind.Move || r.ResourceId != 3 || (r.EventId is int id && s.Events[id].ResourceId == 3),
        }, width: 1400);
        c.Timeline.OnScroll(0, 0, 1400, 600);
        var before = Snapshot(s);
        var undo = c.History.UndoCount;

        string Ask(int id, int row, int x = 300)
        {
            c.Command("xq:t:" + id + ":" + x + ":" + (c.Timeline.RowBounds(row).Top + 2));
            return CalendarJs.LastSay;
        }

        void Drop(int id, int row, int x = 300) => c.Command("xd:t:" + id + ":" + x + ":" + (c.Timeline.RowBounds(row).Top + 2) + ":0");

        int Other(int id, int not) => Enumerable.Range(0, 3).First(r => r != s.Events[id].ResourceId && r != not);

        // A locked event: nowhere.
        Assert.StartsWith("no:", Ask(1, s.Events[1].ResourceId), StringComparison.Ordinal);
        Assert.Contains(s.Events[1].Name, c.Status.Peek(), StringComparison.Ordinal);
        Drop(1, s.Events[1].ResourceId);
        Assert.False(heard[^1].Moved);
        Assert.NotNull(heard[^1].Refused);

        // Along its row only: another row is refused, its own is not.
        Assert.StartsWith("no:", Ask(2, Other(2, 3)), StringComparison.Ordinal);
        Assert.StartsWith("ok:", Ask(2, s.Events[2].ResourceId), StringComparison.Ordinal);

        // Its area is its own row.
        Assert.StartsWith("no:", Ask(3, Other(3, 3)), StringComparison.Ordinal);
        Drop(3, Other(3, 3));

        // CanEdit: nothing onto R3.
        var mover = Enumerable.Range(4, 30).First(i => s.Events[i].ResourceId != 3 && s.Events[i].ConstrainTo is null);
        Assert.StartsWith("no:", Ask(mover, 3), StringComparison.Ordinal);
        Drop(mover, 3);
        Assert.Equal(before, Snapshot(s));
        Assert.Equal(undo, c.History.UndoCount);

        // The valid range: a day outside it is refused, in the calendar as on the timeline.
        c.Timeline.SetValidRange(new TimeWindow { Start = new DateTime(2027, 3, 16), End = new DateTime(2027, 3, 30) });
        c.Command("xq:c:" + mover + ":g:0:600");
        Assert.StartsWith("no:", CalendarJs.LastSay, StringComparison.Ordinal);
        c.Command("xd:c:" + mover + ":g:0:600:0");
        Assert.Equal(before, Snapshot(s));
        c.Command("xd:c:" + mover + ":g:2:600:0");
        Assert.True(heard[^1].Moved);
        Assert.Equal(undo + 1, c.History.UndoCount);

        // Read-only: nothing at all.
        c.Timeline.ReadOnly.Value = true;
        c.Command("xq:c:" + mover + ":g:3:600");
        Assert.StartsWith("no:", CalendarJs.LastSay, StringComparison.Ordinal);
    }

    // ---- the calendar and the timeline in step ------------------------------------------------------------------------

    // The browser's part: a scroll asked for is reported back, as many times as it takes to settle (once here).
    private static int Settle(TimelineModel t, double width)
    {
        var asked = 0;
        while (TimelineJs.ScrollTos > 0 && asked < 10)
        {
            TimelineJs.ScrollTos = 0;
            asked++;
            t.OnScroll(Math.Max(0, TimelineJs.LastScrollTo), 0, width, 600);
        }

        return asked;
    }

    [Fact]
    public void A_synced_calendar_and_timeline_follow_each_other_without_a_loop()
    {
        var s = Rooms(3, 3, 60, assignments: false);
        var t = new TimelineModel(s);
        const double width = 1400;
        t.OnScroll(0, 0, width, 600);
        var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 4, 14) });
        c.Command("size:1000:700");
        TimelineJs.ScrollTos = 0;
        DateTime Centre() => c.Shown(t.CentreTime!.Value).Date;
        bool Holds()
        {
            var (a, b) = c.PeekRange();
            return Centre() >= a && Centre() < b;
        }

        using (c.Sync(t))
        {
            // At the start the timeline goes to the calendar's week (once), and that is all.
            Assert.Equal(1, Settle(t, width));
            Assert.Equal(new DateTime(2027, 4, 14), c.Date.Peek());
            Assert.True(Holds());

            var rnd = new Random(12);
            var views = new[] { CalendarViewKind.Week, CalendarViewKind.Day, CalendarViewKind.Month, CalendarViewKind.Days, CalendarViewKind.List, CalendarViewKind.Weeks };
            for (var k = 0; k < 300; k++)
            {
                var date = c.Date.Peek();
                switch (rnd.Next(6))
                {
                    case 0:
                        // The timeline scrolled by hand: the calendar follows, and asks nothing of the timeline back.
                        var x = t.X(t.CentreTime!.Value) - (width - t.GridWidth.Peek()) / 2 + rnd.Next(-3000, 3000);
                        t.OnScroll(Math.Max(0, x), 0, width, 600);
                        Assert.Equal(0, TimelineJs.ScrollTos);
                        break;
                    case 1:
                        c.Next();
                        Assert.InRange(Settle(t, width), 0, 1);
                        Assert.NotEqual(date, c.Date.Peek());
                        break;
                    case 2:
                        c.Previous();
                        Assert.InRange(Settle(t, width), 0, 1);
                        break;
                    case 3:
                        c.SetView(views[rnd.Next(views.Length)]);
                        Assert.InRange(Settle(t, width), 0, 1);
                        break;
                    case 4:
                        c.GoTo(new DateTime(2027, 1, 1).AddDays(rnd.Next(0, 300)));
                        Assert.InRange(Settle(t, width), 0, 1);
                        break;
                    default:
                        // A zoom: the scale changes under the same left edge.
                        t.SetScale(rnd.Next(2) == 0 ? 6 : 40);
                        t.OnScroll(Math.Max(0, t.X(t.CentreTime!.Value) - (width - t.GridWidth.Peek()) / 2), 0, width, 600);
                        Assert.InRange(Settle(t, width), 0, 1);
                        break;
                }

                Assert.True(Holds(), $"step {k}: the timeline's middle {Centre():d} is in the calendar's {c.PeekRange()}");
            }
        }

        // Stopped: neither follows.
        var before = c.Date.Peek();
        t.OnScroll(t.X(t.CentreTime!.Value) + 20000, 0, width, 600);
        Assert.Equal(before, c.Date.Peek());
        c.Next();
        Assert.Equal(0, TimelineJs.ScrollTos);

        // One way only.
        using (c.Sync(t, new CalendarSync { TimelineFollows = false }))
        {
            Assert.True(Holds());
            c.Next();
            c.Next();
            Assert.Equal(0, TimelineJs.ScrollTos);
            Assert.False(Holds());
        }

        using (c.Sync(t, new CalendarSync { CalendarFollows = false }))
        {
            Settle(t, width);
            var at = c.Date.Peek();
            t.OnScroll(t.X(t.CentreTime!.Value) + 20000, 0, width, 600);
            Assert.Equal(at, c.Date.Peek());
        }
    }

    [Fact]
    public void A_sync_made_before_either_is_on_screen_places_the_timeline_at_the_calendars_week()
    {
        // As a page builds them: the calendar has not reported its range, and the timeline's first report has no width.
        var s = Rooms(3, 3, 60, assignments: false);
        var t = new TimelineModel(s);
        var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 4, 14) });
        using var sync = c.Sync(t);
        TimelineJs.ScrollTos = 0;
        t.OnScroll(0, 0, 0, 0);
        Assert.Equal(0, TimelineJs.ScrollTos);
        Assert.Equal(new DateTime(2027, 4, 14), c.Date.Peek());

        // With its width: the timeline goes to the calendar's week, and the calendar stays.
        t.OnScroll(0, 0, 1400, 600);
        Assert.Equal(1, Settle(t, 1400));
        Assert.Equal(new DateTime(2027, 4, 14), c.Date.Peek());
        var centre = c.Shown(t.CentreTime!.Value).Date;
        Assert.InRange(centre, new DateTime(2027, 4, 12), new DateTime(2027, 4, 18));
    }

    // ---- CalendarPrint ----

    private static IEnumerable<string> Texts(string page) =>
        page.Split('\n').Where(l => l.StartsWith("T\t", StringComparison.Ordinal)).Select(l => string.Join("\t", l.Split('\t').Skip(7)));

    private static int Touching(CalendarModel c, Schedule s, DateTime from, DateTime to) =>
        s.Events.Count(e => c.Passes(e) && (e.End > e.Start ? c.Shown(e.Start) < to && c.Shown(e.End) > from : c.Shown(e.Start) >= from && c.Shown(e.Start) < to));

    [Fact]
    public void A_printed_calendar_has_a_page_a_period_with_every_event_on_it()
    {
        var s = Rooms(5, 3, 60, assignments: false);
        var t = new TimelineModel(s, new TimelineOptions { ColourOf = e => e.ResourceId });
        var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Month, Date = new DateTime(2027, 3, 16) });

        // The month: the weeks that hold it, each event counted once; the next month empty.
        var months = CalendarPrint.Pages(c, new CalendarPrintOptions { Periods = 2, Title = "Rooms" });
        Assert.Equal(2, months.Pages.Count);
        Assert.Equal("Rooms · March 2027", months.Pages[0].Title);
        Assert.Equal("April 2027", c.TitleOf(CalendarViewKind.Month, months.Pages[1].From, months.Pages[1].To, new DateTime(2027, 4, 1)));
        Assert.Equal(60, months.Pages[0].Events);
        Assert.Equal(Touching(c, s, months.Pages[1].From, months.Pages[1].To), months.Pages[1].Events);
        Assert.Equal("A4 landscape", months.PageCss);
        Assert.True(months.ChartHeight < months.ContentHeight);

        // A week, a day: what touches them.
        var week = CalendarPrint.Pages(c, new CalendarPrintOptions { View = CalendarViewKind.Week });
        Assert.Equal(new DateTime(2027, 3, 15), week.Pages[0].From);
        Assert.Equal(Touching(c, s, week.Pages[0].From, week.Pages[0].To), week.Pages[0].Events);
        foreach (var day in new[] { 15, 16, 17, 18 })
        {
            var d = new DateTime(2027, 3, day);
            var one = CalendarPrint.Pages(c, new CalendarPrintOptions { View = CalendarViewKind.Day, Date = d });
            Assert.Equal(Touching(c, s, d, d.AddDays(1)), one.Pages[0].Events);
        }

        // Portrait Letter: taller than wide.
        var tall = CalendarPrint.Pages(c, new CalendarPrintOptions { Paper = PaperSize.Letter, Orientation = PageOrientation.Portrait });
        Assert.Equal("letter portrait", tall.PageCss);
        Assert.True(tall.PageHeight > tall.PageWidth);

        // A filter or the resources shown leave events out of the print as out of the view.
        var only = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Month, Date = new DateTime(2027, 3, 16), Resources = [1] });
        Assert.Equal(s.Events.Count(e => e.ResourceId == 1), CalendarPrint.Pages(only).Pages[0].Events);
    }

    [Fact]
    public void A_printed_list_runs_on_over_pages_and_names_every_event()
    {
        var s = Rooms(6, 4, 300, assignments: false);
        var t = new TimelineModel(s, new TimelineOptions { ColourOf = e => e.ResourceId });
        var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.List, Date = new DateTime(2027, 3, 16) });
        var layout = CalendarPrint.Print(c, new CalendarPrintOptions { PreviewInto = "#p" });
        var print = ExportJs.LastPrint!.Value;
        var pages = print.Pages.Split('\f');
        Assert.Equal(layout.Pages.Count, pages.Length);
        Assert.True(pages.Length > 1, "300 events do not fit one page");
        var named = new HashSet<string>(pages.SelectMany(Texts));
        foreach (var e in s.Events)
        {
            Assert.Contains(e.Name, named);
        }

        // Each page: its own title line, the page words and the direction; nothing below the chart's height.
        foreach (var page in pages)
        {
            var head = page[..page.IndexOf('\n')].Split('\t');
            Assert.Equal(5, head.Length);
            Assert.Equal(TimeText.Int(layout.ChartHeight), head[1]);
            Assert.Equal("Page {0} of {1}", head[3]);
            Assert.Equal("0", head[4]);
            foreach (var line in page.Split('\n').Skip(1).Where(l => l.StartsWith("R\t", StringComparison.Ordinal)))
            {
                var f = line.Split('\t');
                Assert.True(int.Parse(f[2]) + int.Parse(f[4]) <= layout.ChartHeight, line);
                Assert.True(int.Parse(f[1]) + int.Parse(f[3]) <= layout.ContentWidth, line);
            }
        }

        Assert.Equal(s.EventCount, layout.Pages.Sum(p => p.Events) - Overlaps(c, s, layout));
    }

    // Events listed on two pages (a day's rows split over a page break, or an event over midnight on both days' pages).
    private static int Overlaps(CalendarModel c, Schedule s, CalendarPrintLayout layout)
    {
        var print = ExportJs.LastPrint!.Value.Pages.Split('\f');
        var count = 0;
        foreach (var e in s.Events)
        {
            count += Math.Max(0, print.Count(p => Texts(p).Contains(e.Name)) - 1);
        }

        return count;
    }

    [Fact]
    public void Printing_a_calendar_tells_OnExport_first_and_the_key_names_the_colours()
    {
        var s = Rooms(7, 3, 40, assignments: false);
        var seen = new List<ExportArgs>();
        var handle = false;
        var t = new TimelineModel(s, new TimelineOptions { ColourOf = e => e.ResourceId, OnExport = a => { seen.Add(a); a.Handled = handle; } });
        var c = new CalendarModel(t, new CalendarOptions { View = CalendarViewKind.Week, Date = new DateTime(2027, 3, 16) });

        CalendarPrint.Print(c, new CalendarPrintOptions { Title = "Rooms", PrintedOn = "today" });
        var a = Assert.Single(seen);
        Assert.Equal(ExportKind.Print, a.Kind);
        Assert.Equal("calendar.pdf", a.FileName);
        var print = ExportJs.LastPrint!.Value;
        Assert.Equal("", print.Preview);
        Assert.Equal("today", print.Date);
        var texts = Texts(print.Pages).ToList();
        Assert.Contains("R0", texts);
        Assert.Contains("R2", texts);
        Assert.StartsWith("Rooms · ", print.Pages.Split('\t')[2]);

        // Named by the app, or no key.
        CalendarPrint.Print(c, new CalendarPrintOptions { LegendName = step => step switch { 1 => "Blue room", 2 => null, _ => "" }, PreviewInto = "#p" });
        texts = Texts(ExportJs.LastPrint!.Value.Pages).ToList();
        Assert.Contains("Blue room", texts);
        Assert.DoesNotContain("R0", texts);
        Assert.Contains("R2", texts);
        CalendarPrint.Print(c, new CalendarPrintOptions { Legend = false, PreviewInto = "#p" });
        Assert.DoesNotContain("R1", Texts(ExportJs.LastPrint!.Value.Pages));
        Assert.Single(seen);

        // Taken over: nothing is printed.
        handle = true;
        var before = ExportJs.LastPrint;
        CalendarPrint.Print(c);
        Assert.Equal(2, seen.Count);
        Assert.Equal(before, ExportJs.LastPrint);

        // Right to left, and in the locale's words.
        t.SetLocale(TimelineLocales.Arabic);
        CalendarPrint.Print(c, new CalendarPrintOptions { PreviewInto = "#p" });
        var head = ExportJs.LastPrint!.Value.Pages.Split('\n')[0].Split('\t');
        Assert.Equal("1", head[4]);
        Assert.NotEqual("Page {0} of {1}", head[3]);
    }
}
