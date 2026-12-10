using Scheduling.Calendar;
using Scheduling.Locales;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.8.0: the calendar: its layouts, titles and ranges, edits through the timeline's routes, daylight saving days.</summary>
public class CalendarTests
{
    // Monday 14 December 2026, 08:00.
    private static readonly DateTime Monday = new(2026, 12, 14, 8, 0, 0);

    private static TimeZoneRules Zone(string id) => TimeZones.TimeZones.Find(id) ?? throw new InvalidOperationException("No zone " + id);

    private static CalendarModel Calendar(Schedule s, CalendarOptions? options = null, TimelineOptions? timeline = null, int width = 1200)
    {
        var t = new TimelineModel(s, timeline);
        var c = new CalendarModel(t, options ?? new CalendarOptions { Date = Monday.Date });
        c.Command("size:" + width + ":800");
        return c;
    }

    private static Schedule Plan(int events = 12, int seed = 1)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var a = s.AddResource("A");
        var b = s.AddResource("B");
        var rnd = new Random(seed);
        for (var i = 0; i < events; i++)
        {
            s.AddEvent("E" + i, i % 2 == 0 ? a.Id : b.Id, TimeSpan.FromMinutes(30 * rnd.Next(1, 12)), Monday.AddDays(rnd.Next(0, 5)).AddHours(rnd.Next(0, 8)));
        }

        s.ScheduleAll();
        return s;
    }

    // ---- the overlap layout -------------------------------------------------------------------------------------------

    [Fact]
    public void Overlapping_events_never_share_a_column_and_spread_only_over_free_ones()
    {
        var rnd = new Random(42);
        for (var trial = 0; trial < 600; trial++)
        {
            var n = rnd.Next(1, 40);
            var top = new int[n];
            var bottom = new int[n];
            for (var i = 0; i < n; i++)
            {
                top[i] = rnd.Next(0, 1000);
                bottom[i] = top[i] + rnd.Next(1, trial % 3 == 0 ? 400 : 120);
            }

            var order = new int[n];
            var column = new int[n];
            var columns = new int[n];
            var span = new int[n];
            CalendarLayout.Columns(n, top, bottom, order, column, columns, span);
            for (var i = 0; i < n; i++)
            {
                Assert.InRange(column[i], 0, columns[i] - 1);
                Assert.True(span[i] >= 1 && column[i] + span[i] <= columns[i], $"trial {trial}: item {i} spans past its cluster");
                for (var j = 0; j < n; j++)
                {
                    if (i == j || top[i] >= bottom[j] || top[j] >= bottom[i])
                    {
                        continue;
                    }

                    // Overlapping: one cluster, and their columns (with the spread) apart.
                    Assert.Equal(columns[i], columns[j]);
                    var apart = column[i] + span[i] <= column[j] || column[j] + span[j] <= column[i];
                    Assert.True(apart, $"trial {trial}: items {i} and {j} overlap in time and in columns");
                }
            }

            // Each item takes the first column free at its start: no item could sit further left.
            for (var i = 0; i < n; i++)
            {
                for (var c = 0; c < column[i]; c++)
                {
                    var taken = false;
                    for (var j = 0; j < n && !taken; j++)
                    {
                        taken = j != i && column[j] == c && top[j] < bottom[i] && top[i] < bottom[j];
                    }

                    Assert.True(taken, $"trial {trial}: item {i} could have taken column {c}");
                }
            }
        }
    }

    [Fact]
    public void Lanes_are_first_fit_and_never_shared_on_a_day()
    {
        var rnd = new Random(7);
        for (var trial = 0; trial < 600; trial++)
        {
            var n = rnd.Next(1, 30);
            var first = new int[n];
            var last = new int[n];
            for (var i = 0; i < n; i++)
            {
                first[i] = rnd.Next(0, 7);
                last[i] = Math.Min(6, first[i] + (rnd.Next(4) == 0 ? rnd.Next(0, 7) : 0));
            }

            var cap = rnd.Next(1, 6);
            var lane = new int[n];
            var used = CalendarLayout.Lanes(n, first, last, 7, cap, lane);
            Assert.True(used <= cap);
            for (var i = 0; i < n; i++)
            {
                Assert.InRange(lane[i], -1, cap - 1);
                for (var j = 0; j < i; j++)
                {
                    var share = first[i] <= last[j] && first[j] <= last[i];
                    Assert.False(share && lane[i] >= 0 && lane[i] == lane[j], $"trial {trial}: {i} and {j} share lane {lane[i]}");
                }

                // The lowest lane free on all its days (or none, when every lane is taken somewhere).
                var expect = -1;
                for (var l = 0; l < cap && expect < 0; l++)
                {
                    var free = true;
                    for (var j = 0; j < i && free; j++)
                    {
                        free = !(lane[j] == l && first[i] <= last[j] && first[j] <= last[i]);
                    }

                    if (free)
                    {
                        expect = l;
                    }
                }

                Assert.Equal(expect, lane[i]);
            }
        }

        Assert.Equal(3, CalendarLayout.VisibleLanes(3, 3));
        Assert.Equal(2, CalendarLayout.VisibleLanes(4, 3));
    }

    [Fact]
    public void A_month_counts_every_event_of_a_day_in_its_bars_and_its_more()
    {
        for (var seed = 1; seed <= 6; seed++)
        {
            var s = new Schedule(WorkCalendar.Standard(), Monday);
            var a = s.AddResource("A");
            var rnd = new Random(seed);
            for (var i = 0; i < 160; i++)
            {
                var day = Monday.Date.AddDays(rnd.Next(-20, 30));
                var work = rnd.Next(5) == 0 ? TimeSpan.FromHours(9 * rnd.Next(1, 6)) : TimeSpan.FromMinutes(30 * rnd.Next(1, 6));
                s.AddEvent("M" + i, a.Id, work, day.AddHours(8 + rnd.Next(0, 8)));
            }

            s.ScheduleAll();
            var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Month, Date = Monday.Date, MaxEventsPerDay = seed % 2 == 0 ? 3 : null });
            var layout = c.Layout.Value;
            Assert.Equal(42, layout.Days.Count);
            Assert.Equal(6, layout.Weeks.Count);
            Assert.Equal(42, layout.Cells.Count);
            foreach (var cell in layout.Cells)
            {
                var brute = c.EventsOn(cell.Date).Count;
                Assert.Equal(brute, cell.Count);
                var shown = layout.Bars.Count(b => b.Day0 <= cell.Index && cell.Index <= b.Day1);
                var more = layout.StripMore.Where(m => m.Index == cell.Index).Sum(m => m.More);
                Assert.Equal(brute, shown + more);
                if (more > 0)
                {
                    Assert.Contains(layout.StripMore, m => m.Index == cell.Index && m.Label == "+" + more + " more");
                }
            }

            // The quiet days are the other months'.
            Assert.All(layout.Cells, cell => Assert.Equal(cell.Date.Month == Monday.Month, cell.InMonth));
        }
    }

    [Fact]
    public void The_week_strip_says_how_many_more_all_day_events_a_day_has()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var a = s.AddResource("A");
        for (var i = 0; i < 6; i++)
        {
            s.AddEvent("Day " + i, a.Id, TimeSpan.FromHours(9), Monday.AddDays(1));
        }

        s.ScheduleAll();
        // Six one-day events on Tuesday, one after the other: the engine moves them on (one resource, no overlap in work).
        var c = Calendar(s);
        var layout = c.Layout.Value;
        var allDay = s.Events.Count(e => c.IsAllDay(e) && layout.Days.Contains(c.Shown(e.Start).Date));
        Assert.True(allDay >= 4);
        var shownBars = layout.StripBars.Select(b => b.Id).Distinct().Count();
        var more = layout.StripMore.Sum(m => m.More);
        Assert.Equal(allDay, shownBars + more);
        Assert.DoesNotContain(layout.Blocks, b => c.IsAllDay(s.Events[b.Id]));
    }

    // ---- titles and ranges --------------------------------------------------------------------------------------------

    [Fact]
    public void Titles_and_ranges_across_month_and_year_ends_in_three_languages()
    {
        TimelineLocales.RegisterAll();
        var s = Plan();
        var en = Calendar(s, new CalendarOptions { Date = new DateTime(2026, 12, 30) });
        Assert.Equal(DayOfWeek.Monday, en.Timeline.Locale.FirstDayOfWeek);
        Assert.Equal((new DateTime(2026, 12, 28), new DateTime(2027, 1, 4)), en.VisibleRange);
        Assert.Equal("28 December 2026 to 3 January 2027", en.Title);
        en.GoTo(new DateTime(2026, 12, 2));
        Assert.Equal("30 November to 6 December 2026", en.Title);
        en.GoTo(new DateTime(2026, 12, 9));
        Assert.Equal("7 to 13 December 2026", en.Title);
        en.Next();
        Assert.Equal("14 to 20 December 2026", en.Title);
        en.Next();
        en.Next();
        Assert.Equal((new DateTime(2026, 12, 28), new DateTime(2027, 1, 4)), en.VisibleRange);
        en.Next();
        Assert.Equal("4 to 10 January 2027", en.Title);
        en.SetView(CalendarViewKind.Day);
        Assert.Equal((en.Date.Peek(), en.Date.Peek().AddDays(1)), en.VisibleRange);
        Assert.StartsWith(en.Timeline.Locale.Days[(int)en.Date.Peek().DayOfWeek] + " ", en.Title, StringComparison.Ordinal);
        en.SetView(CalendarViewKind.Month);
        en.GoTo(new DateTime(2027, 1, 31));
        Assert.Equal("January 2027", en.Title);
        en.Next();
        Assert.Equal("February 2027", en.Title);
        Assert.Equal(new DateTime(2027, 2, 28), en.Date.Peek());
        // February 2027 starts on a Monday: so do the six weeks.
        Assert.Equal((new DateTime(2027, 2, 1), new DateTime(2027, 3, 15)), en.VisibleRange);
        en.Previous();
        en.Previous();
        Assert.Equal("December 2026", en.Title);

        // German: Monday first.
        var de = Calendar(s, new CalendarOptions { Date = new DateTime(2026, 12, 31) }, new TimelineOptions { Locale = TimelineLocales.German });
        Assert.Equal((new DateTime(2026, 12, 28), new DateTime(2027, 1, 4)), de.VisibleRange);
        Assert.Equal("28. Dezember 2026 bis 3. Januar 2027", de.Title);
        de.GoTo(Monday.Date);
        Assert.Equal("14. bis 20. Dezember 2026", de.Title);
        de.SetView(CalendarViewKind.Month);
        de.GoTo(new DateTime(2027, 2, 10));
        Assert.Equal("Februar 2027", de.Title);
        // February 2027 starts on a Monday: so does the grid.
        Assert.Equal((new DateTime(2027, 2, 1), new DateTime(2027, 3, 15)), de.VisibleRange);

        // Japanese.
        var ja = Calendar(s, new CalendarOptions { Date = Monday.Date }, new TimelineOptions { Locale = TimelineLocales.Japanese });
        var (jaStart, _) = ja.VisibleRange;
        Assert.Equal(DayOfWeek.Sunday, jaStart.DayOfWeek);
        Assert.Equal("13日～2026年12月19日", ja.Title);
        ja.SetView(CalendarViewKind.Day);
        Assert.Equal("月曜日 2026年12月14日", ja.Title);

        // A first day set on the locale moves the week.
        var sunday = Calendar(s, new CalendarOptions { Date = new DateTime(2026, 12, 30) }, new TimelineOptions { Locale = TimelineLocale.English.Copy(firstDay: DayOfWeek.Sunday) });
        Assert.Equal((new DateTime(2026, 12, 27), new DateTime(2027, 1, 3)), sunday.VisibleRange);
        Assert.Equal("27 December 2026 to 2 January 2027", sunday.Title);
        sunday.SetView(CalendarViewKind.Month);
        sunday.GoTo(new DateTime(2027, 2, 1));
        Assert.Equal((new DateTime(2027, 1, 31), new DateTime(2027, 3, 14)), sunday.VisibleRange);
    }

    [Fact]
    public void Every_navigation_reports_the_visible_range()
    {
        var s = Plan();
        var seen = new List<CalendarRangeArgs>();
        var c = Calendar(s, new CalendarOptions { Date = Monday.Date, OnVisibleRangeChanged = seen.Add });
        var start = seen.Count;
        c.Next();
        c.Previous();
        c.SetView(CalendarViewKind.Month);
        c.SetView(CalendarViewKind.Day);
        c.Today();
        c.Shift(1);
        Assert.True(seen.Count - start >= 5, "reports: " + (seen.Count - start));
        Assert.Equal(CalendarViewKind.Day, seen[^1].View);
        Assert.Equal(seen[^1].Start.AddDays(1), seen[^1].End);
    }

    [Fact]
    public void Week_numbers_iso_and_by_the_locale()
    {
        var s = Plan();
        var iso = Calendar(s, new CalendarOptions { Date = Monday.Date, WeekNumbers = WeekNumbering.Iso });
        Assert.Equal(51, iso.WeekNumber(new DateTime(2026, 12, 14)));
        Assert.Equal(53, iso.WeekNumber(new DateTime(2026, 12, 31)));
        Assert.Equal(53, iso.WeekNumber(new DateTime(2027, 1, 3)));
        Assert.Equal(1, iso.WeekNumber(new DateTime(2027, 1, 4)));
        var us = Calendar(s, new CalendarOptions { Date = Monday.Date, WeekNumbers = WeekNumbering.Locale }, new TimelineOptions { Locale = TimelineLocale.English.Copy(firstDay: DayOfWeek.Sunday) });
        // Sunday first, week 1 holds 1 January.
        Assert.Equal(1, us.WeekNumber(new DateTime(2026, 12, 31)));
        Assert.Equal(1, us.WeekNumber(new DateTime(2027, 1, 2)));
        Assert.Equal(2, us.WeekNumber(new DateTime(2027, 1, 3)));
        Assert.Equal(51, us.WeekNumber(new DateTime(2026, 12, 14)));
    }

    // ---- edits ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Calendar_edits_equal_the_timelines_and_undo_restores_the_plan()
    {
        var a = Plan(20, 3);
        var b = Plan(20, 3);
        var cal = Calendar(a);
        var tl = new TimelineModel(b);
        string Snapshot(Schedule s) => string.Join("\n", s.Events.Where(e => !e.IsRemoved).Select(e => e.Id + " " + e.Name + " " + e.ResourceId + " " + e.Start.ToString("o") + " " + e.End.ToString("o") + " " + e.Work));
        var original = Snapshot(a);
        Assert.Equal(original, Snapshot(b));
        var rnd = new Random(11);
        var steps = 0;
        for (var i = 0; i < 300; i++)
        {
            var ids = a.Events.Where(e => !e.IsRemoved).Select(e => e.Id).ToArray();
            var id = ids[rnd.Next(ids.Length)];
            var e = a.Events[id];
            var before = cal.History.UndoCount;
            switch (rnd.Next(4))
            {
                case 0:
                    var to = Monday.Date.AddDays(rnd.Next(-3, 10)).AddMinutes(15 * rnd.Next(0, 96));
                    cal.MoveTo(id, to);
                    tl.Move(id, to, b.Events[id].ResourceId);
                    break;
                case 1:
                    var end = e.Start.AddMinutes(15 * rnd.Next(1, 40));
                    cal.ResizeTo(id, end);
                    var cal0 = b.CalendarOf(b.Events[id]);
                    var work = TimeSpan.FromMinutes(Math.Max(15, Math.Round(cal0.WorkBetween(b.Events[id].Start, end).TotalMinutes / 15) * 15));
                    tl.SetWork(id, work);
                    break;
                case 2:
                    var start = e.Start.AddMinutes(15 * rnd.Next(-8, 8));
                    if (start >= e.End)
                    {
                        continue;
                    }

                    cal.Timeline.SetStart(id, start);
                    tl.SetStart(id, start);
                    break;
                default:
                    var s0 = Monday.Date.AddDays(rnd.Next(0, 5)).AddHours(9 + rnd.Next(0, 6));
                    var made = cal.Create(s0, s0.AddMinutes(30 * rnd.Next(1, 5)), e.ResourceId, "New " + i);
                    if (made is int mid)
                    {
                        tl.Create(e.ResourceId, s0, a.Events[mid].Work, "New " + i);
                    }

                    break;
            }

            Assert.Equal(Snapshot(b), Snapshot(a));
            Assert.InRange(cal.History.UndoCount - before, 0, 1);
            steps += cal.History.UndoCount - before;
        }

        Assert.True(steps > 200, "edits made: " + steps);
        while (cal.History.CanUndo)
        {
            cal.Timeline.Undo();
        }

        Assert.Equal(original, Snapshot(a));
    }

    [Fact]
    public void A_drop_on_the_grid_moves_resizes_and_makes_all_day_in_one_undo_each()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var r = s.AddResource("A");
        var job = s.AddEvent("Job", r.Id, TimeSpan.FromHours(2), Monday.AddHours(1));
        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { Date = Monday.Date, ScrollToHour = 0 });
        var layout = c.Layout.Value;
        var monday = layout.Days.ToList().IndexOf(Monday.Date);
        Assert.True(monday >= 0);
        var before = c.History.UndoCount;

        // Move: Wednesday 13:00 (the block's top dropped there).
        c.Command($"drop:{job.Id}:move:{monday + 2}:{13 * 60 - (layout.Axis!.From)}:{monday}");
        Assert.Equal(Monday.Date.AddDays(2).AddHours(13), job.Start);
        Assert.Equal(before + 1, c.History.UndoCount);

        // Its bottom edge to 16:30: two and a half hours of work... 3.5 h.
        c.Command($"drop:{job.Id}:end:{monday + 2}:{16 * 60 + 30 - layout.Axis.From}:{monday + 2}");
        Assert.Equal(Monday.Date.AddDays(2).AddHours(16.5), job.End);
        Assert.Equal(TimeSpan.FromHours(3.5), job.Work);
        Assert.Equal(before + 2, c.History.UndoCount);

        // Into the all-day strip on Thursday: the whole working day.
        c.Command($"drop:{job.Id}:allday:{monday + 3}:0:0");
        Assert.Equal(Monday.Date.AddDays(3).AddHours(8), job.Start);
        Assert.Equal(Monday.Date.AddDays(3).AddHours(17), job.End);
        Assert.True(c.IsAllDay(job));
        Assert.Equal(before + 3, c.History.UndoCount);

        // Back into the grid at 10:00 on Friday: an hour.
        c.Command($"drop:{job.Id}:timed:{monday + 4}:{10 * 60 - layout.Axis.From}:0");
        Assert.Equal(Monday.Date.AddDays(4).AddHours(10), job.Start);
        Assert.Equal(TimeSpan.FromHours(1), job.Work);
        Assert.Equal(before + 4, c.History.UndoCount);

        c.Timeline.Undo();
        c.Timeline.Undo();
        Assert.Equal(Monday.Date.AddDays(2).AddHours(16.5), job.End);

        // Drawn on Tuesday 10:00 to 11:30: an event of an hour and a half.
        var count = s.Events.Count;
        c.Command($"create:{monday + 1}:{10 * 60 - layout.Axis.From}:{monday + 1}:{11 * 60 + 30 - layout.Axis.From}:0");
        Assert.Equal(count + 1, s.Events.Count);
        Assert.Equal(Monday.Date.AddDays(1).AddHours(10), s.Events[^1].Start);
        Assert.Equal(TimeSpan.FromHours(1.5), s.Events[^1].Work);
    }

    [Fact]
    public void Read_only_and_locked_events_refuse_calendar_drops()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var r = s.AddResource("A");
        var job = s.AddEvent("Job", r.Id, TimeSpan.FromHours(2), Monday.AddHours(1));
        s.ScheduleAll();
        var c = Calendar(s, timeline: new TimelineOptions { CanEdit = req => req.Kind != EditKind.Move });
        var start = job.Start;
        var layout = c.Layout.Value;
        var monday = layout.Days.ToList().IndexOf(Monday.Date);
        c.Command($"drop:{job.Id}:move:{monday + 1}:{12 * 60 - layout.Axis!.From}:{monday}");
        Assert.Equal(start, job.Start);
        Assert.Equal(0, c.History.UndoCount);
        c.Timeline.ReadOnly.Value = true;
        c.Command($"drop:{job.Id}:end:{monday}:{16 * 60 - layout.Axis.From}:{monday}");
        Assert.Equal(TimeSpan.FromHours(2), job.Work);
    }

    [Fact]
    public void A_month_drop_keeps_the_time_of_day()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var r = s.AddResource("A");
        var job = s.AddEvent("Job", r.Id, TimeSpan.FromHours(1), Monday.AddHours(2.5));
        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { View = CalendarViewKind.Month, Date = Monday.Date });
        Assert.Equal(Monday.Date.AddHours(10.5), job.Start);
        c.Command($"mdrop:{job.Id}:move:9");
        Assert.Equal(Monday.Date.AddDays(9).AddHours(10.5), job.Start);
        Assert.Equal(1, c.History.UndoCount);
    }

    [Fact]
    public void Keys_move_the_focus_and_the_selected_event()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var r = s.AddResource("A");
        var job = s.AddEvent("Job", r.Id, TimeSpan.FromHours(1), Monday.AddHours(2));
        s.ScheduleAll();
        var c = Calendar(s);
        var day = c.FocusDay.Peek();
        c.Command("key:ArrowRight:0");
        Assert.Equal(day.AddDays(1), c.FocusDay.Peek());
        c.Timeline.Select(job.Id.ToString());
        var start = job.Start;
        c.Command("key:ArrowDown:0");
        Assert.Equal(start.AddMinutes(c.Options.SnapMinutes), job.Start);
        c.Command("key:z:2");
        Assert.Equal(start, job.Start);
    }

    // ---- daylight saving -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Europe/Berlin", 2026, 3, 29, 1)]
    [InlineData("Europe/Berlin", 2026, 10, 25, -1)]
    [InlineData("America/New_York", 2026, 3, 8, 1)]
    [InlineData("America/New_York", 2026, 11, 1, -1)]
    [InlineData("Australia/Sydney", 2026, 4, 5, -1)]
    [InlineData("Australia/Sydney", 2026, 10, 4, 1)]
    public void Daylight_saving_days_are_23_or_25_hours_on_the_axis(string zone, int y, int m, int d, int kind)
    {
        var z = Zone(zone);
        var day = new DateTime(y, m, d);
        var always = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(always, z.ToUtc(day.AddDays(-3))) { TimeKind = TimeKind.Utc, DisplayTimeZone = z };
        var r = s.AddResource("A");
        // An event over the change: 00:30 to 05:30 by the wall clock (four or six hours).
        var ev = s.AddEvent("Night", r.Id, TimeSpan.FromHours(5 - kind), z.ToUtc(day.AddMinutes(30)));
        s.ScheduleAll();
        var c = Calendar(s, new CalendarOptions { Date = day, View = CalendarViewKind.Week, ScrollToHour = 0 });
        var layout = c.Layout.Value;
        var axis = layout.Axis!;
        var col = layout.Days.ToList().IndexOf(day);
        Assert.True(col >= 0);
        Assert.Equal(kind, axis.Kind(col));
        Assert.Equal(kind == 1 ? 23 : 25, (axis.EndOf(col) - axis.StartOf(col)).TotalHours);
        if (kind == 1)
        {
            Assert.NotNull(axis.Skipped(col));
            Assert.Equal(60, axis.Skipped(col)!.Value.Length);
            Assert.Equal(1440, axis.Minutes);
        }
        else
        {
            Assert.Equal(1500, axis.Minutes);
            Assert.Contains(layout.Gutter, g => g.Repeated);
            // The plain days beside it lack that hour: hatched.
            Assert.NotNull(axis.Empty(col == 0 ? 1 : 0));
        }

        // The event's block runs from 00:30 to 05:30 on the wall clock: over the hatched hour a short day skips (five hours
        // of axis for four real ones), or over both turns of the hour a long day repeats (six for six).
        var block = layout.Blocks.Single(b => b.Id == ev.Id);
        var px = c.Options.HourHeight;
        Assert.Equal((int)(0.5 * px), block.Y);
        var axisHours = kind == 1 ? 5 : 6;
        Assert.InRange(block.Height, axisHours * px - 2, axisHours * px + 2);
        // Every axis minute maps to an instant and back (but the hour a short day skips: a time in it is the one an hour later, as the zone rules have it).
        for (var minute = 0; minute < axis.Minutes; minute += 15)
        {
            if (axis.Skipped(col) is { } skip && minute >= skip.Top && minute < skip.Top + skip.Length)
            {
                Assert.Equal(axis.TimeAt(col, minute + skip.Length), axis.TimeAt(col, minute));
                continue;
            }

            var t = axis.TimeAt(col, minute);
            Assert.Equal(minute, axis.AxisOf(col, t), 3);
        }
    }

    [Fact]
    public void The_status_never_shows_the_timelines_opening_hint_in_any_language()
    {
        var c = Calendar(Plan());
        var t = c.Timeline;
        Assert.Equal(t.Locale[TimelineText.MouseHint], t.LastAction.Peek());
        Assert.NotEqual(t.LastAction.Peek(), c.Status.Peek());
        t.SetLocale(TimelineLocales.German);
        Assert.Equal(TimelineLocales.German[TimelineText.MouseHint], t.LastAction.Peek());
        Assert.NotEqual(t.LastAction.Peek(), c.Status.Peek());
        t.LastAction.Value = "Something happened";
        Assert.Equal("Something happened", c.Status.Peek());
    }
}
