using Scheduling.Calendar;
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
}
