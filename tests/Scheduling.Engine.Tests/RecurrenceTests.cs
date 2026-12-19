using Scheduling.Recurrence;

namespace Scheduling.Tests;

/// <summary>0.7.0 part 3: repeat rules against known cases, windowed against full expansion, and edits of one, following and all with undo.</summary>
public class RecurrenceTests
{
    private static DateTime D(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0);

    private static List<DateTime> All(string rule, DateTime start, DateTime? to = null) =>
        RecurrenceRule.Parse(rule).Expand(start, DateTime.MinValue, to ?? start.AddYears(12));

    private static string Days(List<DateTime> list, int n) => string.Join(" ", list.Take(n).Select(d => d.ToString("yyyy-MM-dd")));

    [Fact]
    public void Ordinals_month_ends_and_leap_years()
    {
        Assert.Equal("2027-01-12 2027-02-09 2027-03-09 2027-04-13", Days(All("FREQ=MONTHLY;BYDAY=2TU", D(2027, 1, 12, 9)), 4));
        Assert.Equal("2027-01-29 2027-02-26 2027-03-26 2027-04-30", Days(All("FREQ=MONTHLY;BYDAY=-1FR", D(2027, 1, 29, 9)), 4));
        Assert.Equal("2027-01-31 2027-03-31 2027-05-31 2027-07-31", Days(All("FREQ=MONTHLY", D(2027, 1, 31, 9)), 4));
        Assert.Equal("2027-12-31 2028-01-31 2028-02-29 2028-03-31", Days(All("FREQ=MONTHLY;BYMONTHDAY=-1", D(2027, 12, 31)), 4));
        Assert.Equal("2028-02-29 2032-02-29 2036-02-29", Days(All("FREQ=YEARLY", D(2028, 2, 29)), 3));
        Assert.Equal("2027-08-13 2028-10-13 2029-04-13 2029-07-13", Days(All("FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13", D(2027, 8, 13)), 4));
        Assert.Equal("2027-11-25 2028-11-23 2029-11-22", Days(All("FREQ=YEARLY;BYMONTH=11;BYDAY=4TH", D(2027, 11, 25)), 3));
    }

    [Fact]
    public void Count_until_and_week_start()
    {
        Assert.Equal(5, All("FREQ=DAILY;COUNT=5", D(2027, 1, 1, 8)).Count);
        Assert.Equal(D(2027, 1, 10, 8), All("FREQ=DAILY;UNTIL=20270110T080000", D(2027, 1, 1, 8)).Last());
        Assert.Equal(D(2027, 1, 9, 8), All("FREQ=DAILY;UNTIL=20270110T070000", D(2027, 1, 1, 8)).Last());
        // RFC 5545's WKST example.
        Assert.Equal("1997-08-05 1997-08-10 1997-08-19 1997-08-24", Days(All("FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=MO", D(1997, 8, 5, 9)), 9));
        Assert.Equal("1997-08-05 1997-08-17 1997-08-19 1997-08-31", Days(All("FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU", D(1997, 8, 5, 9)), 9));
        // DTSTART counts as the first even off the rule.
        Assert.Equal("2027-01-05 2027-01-06 2027-01-08", Days(All("FREQ=WEEKLY;BYDAY=WE,FR;COUNT=3", D(2027, 1, 5, 9)), 9));
    }

    [Fact]
    public void Text_round_trips_and_bad_parts_warn()
    {
        foreach (var text in new[] { "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE,FR;UNTIL=20271231T170000", "FREQ=MONTHLY;BYDAY=-1FR;COUNT=10", "FREQ=YEARLY;BYMONTHDAY=1,15;BYMONTH=3,9;WKST=SU", "FREQ=DAILY" })
        {
            Assert.Equal(text, RecurrenceRule.Parse(text).ToString());
        }

        var warnings = new List<string>();
        var r = RecurrenceRule.Parse("RRULE:FREQ=WEEKLY;BYSETPOS=1;BYDAY=XX,MO;INTERVAL=zz;garbage", warnings);
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", r.ToString());
        Assert.Equal(4, warnings.Count);
        Assert.False(RecurrenceRule.TryParse("nonsense", out _, out _));
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO,TH", RecurrenceRule.Weekly(new[] { DayOfWeek.Monday, DayOfWeek.Thursday }).ToString());
        Assert.Equal("FREQ=DAILY;INTERVAL=3", RecurrenceRule.EveryNDays(3).ToString());
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=15", RecurrenceRule.MonthlyOn(15).ToString());
    }

    [Fact]
    public void Windowed_expansion_equals_full_expansion()
    {
        var rng = new Random(11);
        var days = Enum.GetValues<DayOfWeek>();
        for (var run = 0; run < 400; run++)
        {
            var freq = (Frequency)rng.Next(4);
            var byDay = new List<WeekdayRule>();
            if (rng.Next(2) == 0)
            {
                for (var i = rng.Next(1, 3); i > 0; i--)
                {
                    var ord = freq is Frequency.Monthly or Frequency.Yearly && rng.Next(2) == 0 ? new[] { 1, 2, 3, 4, -1, -2 }[rng.Next(6)] : 0;
                    byDay.Add(new WeekdayRule(days[rng.Next(7)], ord));
                }
            }

            var byMonthDay = rng.Next(4) == 0 ? new[] { new[] { 1, 15, 28, 31, -1, -3 }[rng.Next(6)] } : null;
            var byMonth = rng.Next(4) == 0 ? new[] { rng.Next(1, 13), rng.Next(1, 13) }.Distinct().ToArray() : null;
            var start = D(2026, 1, 1).AddDays(rng.Next(400)).AddHours(rng.Next(24));
            DateTime? until = rng.Next(3) == 0 ? start.AddDays(rng.Next(30, 2000)) : null;
            var rule = new RecurrenceRule(freq, rng.Next(1, 4), byDay, byMonthDay, byMonth, until: until, weekStart: days[rng.Next(7)]);
            var end = start.AddYears(8);
            var full = rule.Expand(start, DateTime.MinValue, end);
            for (var w = 0; w < 5; w++)
            {
                var from = start.AddDays(rng.Next(-30, 2500)).AddHours(rng.Next(24));
                var to = from.AddDays(rng.Next(1, 200));
                if (to > end)
                {
                    to = end;
                }

                var expected = full.Where(d => d >= from && d < to).ToList();
                Assert.Equal(expected, rule.Expand(start, from, to));
            }

            // Strictly increasing, never before the start.
            for (var i = 1; i < full.Count; i++)
            {
                Assert.True(full[i] > full[i - 1]);
            }
        }
    }

    // ---- the set in a schedule ----------------------------------------------------------------------------

    private static (Schedule S, EditHistory H) NewSchedule()
    {
        var cal = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>());
        var s = new Schedule(cal, D(2027, 1, 4));
        s.AddResource("Room A");
        s.AddResource("Room B");
        return (s, new EditHistory(s));
    }

    private static string Snapshot(SeriesSet set) => string.Join("\n", set.Series.Select(x =>
        $"{x.Id}|{x.Name}|{x.ResourceId}|{x.Start:s}|{x.Work}|{x.Rule}|ex:{string.Join(",", x.Exceptions.OrderBy(d => d).Select(d => d.ToString("s")))}" +
        $"|ov:{string.Join(",", x.Overrides.OrderBy(p => p.Key).Select(p => $"{p.Key:s}>{p.Value.Start:s}/{p.Value.Work}/{p.Value.Name}/{p.Value.ResourceId}"))}"));

    // Events in the range shown (an edit may leave occurrences held further out, each where its series says: Check sees to that).
    private static string Events(Schedule s, DateTime? before = null) => string.Join("\n", s.Events.Where(e => !e.IsRemoved && (before is null || e.Start < before)).OrderBy(e => e.Start).ThenBy(e => e.Name)
        .Select(e => $"{e.Name}|{e.ResourceId}|{e.Start:s}|{e.End:s}|{e.SeriesId}|{e.OccurrenceDate:s}"));

    [Fact]
    public void Only_the_range_shown_is_held_and_far_ones_go()
    {
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h);
        set.AddSeries(new RecurringSeries("daily", "Stand-up", 0, D(2027, 1, 4, 9), TimeSpan.FromMinutes(30), RecurrenceRule.EveryNDays(1)));
        Assert.Equal(0, set.Held);
        set.ShowRange(D(2027, 1, 4), D(2027, 1, 11));
        Assert.InRange(set.Held, 7, 15);
        for (var week = 0; week < 260; week++)
        {
            set.ShowRange(D(2027, 1, 4).AddDays(7 * week), D(2027, 1, 11).AddDays(7 * week));
            Assert.InRange(set.Held, 7, 30);
        }

        Assert.True(s.Events.Count < 200, $"slots stay bounded ({s.Events.Count})");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(RecurringEditChoice.ThisOne)]
    [InlineData(RecurringEditChoice.ThisAndFollowing)]
    [InlineData(RecurringEditChoice.All)]
    public void An_edit_of_one_occurrence_and_its_undo(RecurringEditChoice? choice)
    {
        var (s, h) = NewSchedule();
        var asked = 0;
        var set = new SeriesSet(s, h, new SeriesSetOptions
        {
            OnRecurringEdit = choice is { } c ? a => { asked++; a.Apply(c); } : null,
        });
        set.AddSeries(new RecurringSeries("weekly", "Review", 0, D(2027, 1, 4, 10), TimeSpan.FromHours(2), RecurrenceRule.Weekly(new[] { DayOfWeek.Monday, DayOfWeek.Wednesday })));
        set.ShowRange(D(2027, 1, 4), D(2027, 2, 1));
        h.Clear();
        var series0 = Snapshot(set);
        var events0 = Events(s);
        var third = set.EventOf("weekly", D(2027, 1, 11, 10));
        Assert.True(third >= 0);

        h.Move(third, D(2027, 1, 11, 13), 1);
        Assert.Equal(choice is null ? 0 : 1, asked);
        Assert.Equal(1, h.UndoCount);
        var moved = s.Events[third];
        Assert.Equal(D(2027, 1, 11, 13), moved.Start);
        var after = Snapshot(set);
        Assert.NotEqual(series0, after);
        switch (choice)
        {
            case null or RecurringEditChoice.ThisOne:
                Assert.Single(set.Series);
                Assert.Equal(D(2027, 1, 13, 10), s.Events[set.EventOf("weekly", D(2027, 1, 13, 10))].Start);
                break;
            case RecurringEditChoice.ThisAndFollowing:
                Assert.Equal(2, set.Series.Count);
                Assert.Equal(D(2027, 1, 6, 10), s.Events[set.EventOf("weekly", D(2027, 1, 6, 10))].Start);
                var later = set.Series[1];
                Assert.Equal(1, s.Events[set.EventOf(later.Id, D(2027, 1, 13, 13))].ResourceId);
                break;
            case RecurringEditChoice.All:
                Assert.Equal(1, s.Events[set.EventOf("weekly", D(2027, 1, 6, 13))].ResourceId);
                Assert.Equal(D(2027, 1, 4, 13), set.Series[0].Start);
                break;
        }

        h.Undo();
        Assert.Equal(series0, Snapshot(set));
        Assert.Equal(events0, Events(s));
        h.Redo();
        Assert.Equal(after, Snapshot(set));
        h.Undo();
        Assert.Equal(series0, Snapshot(set));
        Assert.Equal(events0, Events(s));
    }

    [Theory]
    [InlineData(RecurringEditChoice.ThisOne)]
    [InlineData(RecurringEditChoice.ThisAndFollowing)]
    [InlineData(RecurringEditChoice.All)]
    public void Deleting_an_occurrence_and_its_undo(RecurringEditChoice choice)
    {
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h, new SeriesSetOptions { OnRecurringEdit = a => a.Apply(choice) });
        set.AddSeries(new RecurringSeries("d", "Check", 0, D(2027, 1, 4, 8), TimeSpan.FromHours(1), RecurrenceRule.Parse("FREQ=DAILY;COUNT=10")));
        set.ShowRange(D(2027, 1, 4), D(2027, 1, 20));
        h.Clear();
        var series0 = Snapshot(set);
        var events0 = Events(s);
        h.RemoveEvent(set.EventOf("d", D(2027, 1, 8, 8)));
        var left = s.Events.Count(e => !e.IsRemoved);
        Assert.Equal(choice switch { RecurringEditChoice.ThisOne => 9, RecurringEditChoice.ThisAndFollowing => 4, _ => 0 }, left);
        h.Undo();
        Assert.Equal(series0, Snapshot(set));
        Assert.Equal(events0, Events(s));
    }

    [Fact]
    public void Cancel_takes_the_edit_back_and_detach_keeps_the_event()
    {
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h, new SeriesSetOptions { OnRecurringEdit = a => a.Cancel() });
        set.AddSeries(new RecurringSeries("d", "Check", 0, D(2027, 1, 4, 8), TimeSpan.FromHours(1), RecurrenceRule.EveryNDays(2)));
        set.ShowRange(D(2027, 1, 4), D(2027, 1, 20));
        h.Clear();
        var events0 = Events(s);
        var id = set.EventOf("d", D(2027, 1, 6, 8));
        h.Move(id, D(2027, 1, 6, 12), 0);
        Assert.Equal(events0, Events(s));
        Assert.False(h.CanUndo);

        Assert.True(set.Detach(id));
        Assert.Null(s.Events[id].SeriesId);
        Assert.Contains(D(2027, 1, 6, 8), set.Series[0].Exceptions);
        h.Undo();
        Assert.Equal("d", s.Events[id].SeriesId);
        Assert.Empty(set.Series[0].Exceptions);
    }

    // Every held occurrence is where its series says, under its own date.
    private static void Check(Schedule s, SeriesSet set, List<string> log, string when)
    {
        foreach (var e in s.Events)
        {
            if (e.IsRemoved || e.SeriesId is null)
            {
                continue;
            }

            var series = set.Find(e.SeriesId);
            Assert.True(series is not null, when + ": no series " + e.SeriesId + "\n" + string.Join("\n", log));
            Assert.True(set.EventOf(e.SeriesId, e.OccurrenceDate!.Value) == e.Id, when + ": not held under its date " + e + "\n" + string.Join("\n", log));
            var o = series!.OccurrenceAt(e.OccurrenceDate!.Value);
            Assert.True(o.Start == e.NotBefore && o.Work == e.Work && o.Name == e.Name, when + ": " + e + " vs " + o.Start + " " + o.Work + "\n" + string.Join("\n", log));
        }
    }

    [Fact]
    public void Random_edits_undo_to_the_exact_original()
    {
        var rng = new Random(5);
        for (var run = 0; run < 60; run++)
        {
            var (s, h) = NewSchedule();
            var choice = RecurringEditChoice.ThisOne;
            var set = new SeriesSet(s, h, new SeriesSetOptions { OnRecurringEdit = a => a.Apply(a.Choices.Contains(choice) ? choice : RecurringEditChoice.ThisOne) });
            set.AddSeries(new RecurringSeries("a", "Alpha", 0, D(2027, 1, 4, 9), TimeSpan.FromHours(3), RecurrenceRule.Weekly(new[] { DayOfWeek.Monday, DayOfWeek.Thursday })));
            set.AddSeries(new RecurringSeries("b", "Beta", 1, D(2027, 1, 5, 14), TimeSpan.FromHours(1), RecurrenceRule.Parse("FREQ=DAILY;INTERVAL=2;COUNT=30")));
            set.ShowRange(D(2027, 1, 4), D(2027, 2, 15));
            h.Clear();
            var series0 = Snapshot(set);
            var events0 = Events(s, D(2027, 2, 16));
            var steps = 0;
            var log = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                var held = s.Events.Where(e => !e.IsRemoved && e.SeriesId is not null).ToList();
                if (held.Count == 0)
                {
                    break;
                }

                var e = held[rng.Next(held.Count)];
                choice = (RecurringEditChoice)rng.Next(3);
                var op = rng.Next(4);
                log.Add($"{e.Name}@{e.OccurrenceDate:s} op{op} {choice}");
                switch (op)
                {
                    case 0: h.Move(e.Id, (e.NotBefore ?? e.Start).AddHours(rng.Next(-30, 30)), rng.Next(2)); break;
                    case 1: h.SetWork(e.Id, TimeSpan.FromHours(rng.Next(1, 5))); break;
                    case 2: h.Rename(e.Id, "R" + i); break;
                    default: h.RemoveEvent(e.Id); break;
                }

                steps++;
                Check(s, set, log, "after " + i);
            }

            for (var i = 0; i < steps; i++)
            {
                h.Undo();
                Check(s, set, log, "undo " + i);
            }

            Assert.True(series0 == Snapshot(set), "run " + run + "\n" + string.Join("\n", log) + "\n" + Snapshot(set));
            var events1 = Events(s, D(2027, 2, 16));
            Assert.True(events0 == events1, "run " + run + "\n" + string.Join("\n", log) + "\nMISSING\n" + string.Join("\n", events0.Split('\n').Except(events1.Split('\n'))) + "\nEXTRA\n" + string.Join("\n", events1.Split('\n').Except(events0.Split('\n'))));
        }
    }

    [Fact]
    public void Loaded_series_count_as_saved_and_edits_are_what_to_save()
    {
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h, new SeriesSetOptions { OnRecurringEdit = a => a.Apply(RecurringEditChoice.ThisAndFollowing) });
        var daily = new RecurringSeries("d", "Daily", 0, D(2027, 1, 4, 9), TimeSpan.FromHours(1), RecurrenceRule.EveryNDays(1));
        Assert.True(set.LoadSeries(daily));
        Assert.True(set.LoadSeries(daily.WithName("Daily")));
        Assert.False(h.CanUndo);
        set.ShowRange(D(2027, 1, 4), D(2027, 1, 18));
        Assert.True(set.Changes().IsEmpty);

        h.Move(set.EventOf("d", D(2027, 1, 11, 9)), D(2027, 1, 11, 10), 0);
        var c = set.Changes();
        Assert.Equal("d-20270111", Assert.Single(c.Added).Id);
        Assert.Equal("d", Assert.Single(c.Updated).Id);

        // A changed series is not replaced by the store's copy until saved.
        Assert.False(set.LoadSeries(daily));
        set.MarkSaved();
        Assert.True(set.Changes().IsEmpty);
        h.Undo();
        Assert.Equal("d-20270111", Assert.Single(set.Changes().Removed));
        Assert.Single(set.Series);
    }

    [Fact]
    public void Showing_a_piece_at_a_time_holds_the_same_as_all_at_once()
    {
        var rng = new Random(11);
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h);
        set.AddSeries(new RecurringSeries("d", "Daily", 0, D(2027, 1, 4, 9), TimeSpan.FromHours(1), RecurrenceRule.EveryNDays(1)));
        set.AddSeries(new RecurringSeries("w", "Weekly", 1, D(2027, 1, 5, 13), TimeSpan.FromHours(2), RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=TU,FR")));
        var at = D(2027, 2, 1);
        for (var step = 0; step < 200; step++)
        {
            at = at.AddDays(rng.Next(-20, 40));
            var span = TimeSpan.FromDays(rng.Next(3, 30));
            var done = set.ShowRange(at, at + span, 0.01);
            for (var guard = 0; !done && guard < 10_000; guard++)
            {
                done = set.ContinueShowing(0.01);
            }

            Assert.True(done);
            var pad = span; // Margin 1: at least half of it is held each side (more is not expanded while the screen is inside it)
            foreach (var x in set.Series)
            {
                foreach (var o in x.OccurrencesIn(at - pad / 2, at + span + pad / 2))
                {
                    Assert.True(set.EventOf(x.Id, o.Date) >= 0, $"step {step}: {x.Id} {o.Date:s} not held for {at:s} + {span.TotalDays} days");
                }
            }

            foreach (var e in s.Events.Where(e => !e.IsRemoved && e.SeriesId is not null))
            {
                Assert.InRange(e.OccurrenceDate!.Value, at - 11 * pad, at + span + 11 * pad); // bounded: a few screens (what a recent range of at most twice the size held)
                Assert.Equal(e.Id, set.EventOf(e.SeriesId!, e.OccurrenceDate!.Value));
            }
        }
    }

    // ---- 0.9.2: the review's low findings (Fable, 16 Dec 2026) ----------------------------------------------------------------

    [Theory]
    [InlineData("FREQ=DAILY;UNTIL=20270110T-10000")]
    [InlineData("FREQ=DAILY;UNTIL=20270110T10-000")]
    [InlineData("FREQ=DAILY;UNTIL=20270110T1000-1")]
    [InlineData("FREQ=DAILY;UNTIL=202701+1")]
    [InlineData("FREQ=DAILY;UNTIL=+0270110")]
    [InlineData("FREQ=DAILY;UNTIL=2027-110")]
    [InlineData("FREQ=DAILY;UNTIL=20270110X100000")]
    public void A_signed_number_in_until_is_left_out_with_a_warning_and_never_throws(string text)
    {
        var warnings = new List<string>();
        var rule = RecurrenceRule.Parse(text, warnings);
        Assert.Null(rule.Until);
        Assert.Contains(warnings, w => w.StartsWith("Left out UNTIL=", StringComparison.Ordinal));
        Assert.True(RecurrenceRule.TryParse(text, out var r, out _));
        Assert.Null(r!.Until);
    }

    [Theory]
    [InlineData("FREQ=HOURLY;COUNT=8")]
    [InlineData("FREQ=MINUTELY;INTERVAL=15")]
    [InlineData("FREQ=SECONDLY")]
    [InlineData("FREQ=FORTNIGHTLY")]
    [InlineData("COUNT=3")]
    [InlineData("")]
    public void TryParse_refuses_a_frequency_it_does_not_support(string text)
    {
        Assert.False(RecurrenceRule.TryParse(text, out var rule, out var warnings));
        Assert.Null(rule);
        Assert.NotEmpty(warnings);
        // Parse still answers (as daily), with one warning that says why.
        var list = new List<string>();
        Assert.Equal(Frequency.Daily, RecurrenceRule.Parse(text, list).Frequency);
        Assert.Single(list, w => w.Contains("FREQ", StringComparison.Ordinal));
    }

    [Fact]
    public void TryParse_accepts_the_four_frequencies_in_any_case()
    {
        foreach (var f in new[] { "DAILY", "weekly", "Monthly", "YEARLY" })
        {
            Assert.True(RecurrenceRule.TryParse("FREQ=" + f + ";COUNT=2", out var rule, out var warnings));
            Assert.NotNull(rule);
            Assert.Empty(warnings);
        }
    }

    [Theory]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30;COUNT=5")]
    [InlineData("FREQ=MONTHLY;BYMONTH=4;BYMONTHDAY=31;COUNT=5")]
    [InlineData("FREQ=WEEKLY;BYMONTH=2;BYMONTHDAY=31;BYDAY=MO;COUNT=5")]
    [InlineData("FREQ=DAILY;BYMONTH=6;BYMONTHDAY=31;COUNT=5")]
    [InlineData("FREQ=MONTHLY;BYMONTH=2;BYDAY=5SU;BYMONTHDAY=1;COUNT=3")]
    public void A_counted_rule_that_never_matches_stops_early(string text)
    {
        var rule = RecurrenceRule.Parse(text);
        var start = D(2027, 1, 4, 9);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
        {
            var list = rule.Expand(start, start, start.AddYears(50));
            Assert.Equal(new[] { start }, list); // DTSTART alone
        }

        Assert.True(watch.ElapsedMilliseconds < 5_000, $"20 expansions took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void A_rule_that_matches_rarely_is_not_cut_short()
    {
        // Friday the 13th in February: years apart (2015, 2026, 2032, 2037).
        var list = All("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=13;BYDAY=FR;COUNT=4", D(2015, 2, 13, 9), D(2100, 1, 1));
        Assert.Equal("2015-02-13 2026-02-13 2032-02-13 2037-02-13", Days(list, 9));
        // 29 February on a Monday, every 28 years or so.
        Assert.Equal(3, All("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29;BYDAY=MO;COUNT=3", D(2016, 2, 29), D(2200, 1, 1)).Count);
    }

    [Theory]
    [InlineData("FREQ=DAILY;INTERVAL=999999999;COUNT=5")]
    [InlineData("FREQ=WEEKLY;INTERVAL=999999999;COUNT=5")]
    [InlineData("FREQ=MONTHLY;INTERVAL=999999999;COUNT=5")]
    [InlineData("FREQ=YEARLY;INTERVAL=999999999;COUNT=5")]
    [InlineData("FREQ=MONTHLY;INTERVAL=715827883")]
    [InlineData("FREQ=YEARLY;INTERVAL=429496730")]
    public void A_huge_interval_gives_dtstart_alone_and_never_wraps(string text)
    {
        var start = D(2027, 1, 4, 9);
        var rule = RecurrenceRule.Parse(text);
        Assert.Equal(new[] { start }, rule.Expand(start, DateTime.MinValue, DateTime.MaxValue));
        Assert.Equal(new[] { start }, rule.Expand(start, start, start.AddYears(100)));
        Assert.Empty(rule.Expand(start, start.AddDays(1), start.AddYears(100)));
    }

    [Fact]
    public void A_date_only_until_keeps_that_days_occurrence()
    {
        // RFC 5545: UNTIL is inclusive; a date alone is the whole day, so the 09:00 occurrence on the 10th is kept.
        Assert.Equal(D(2027, 1, 10, 9), All("FREQ=DAILY;UNTIL=20270110", D(2027, 1, 1, 9)).Last());
        Assert.Equal(D(2027, 1, 10, 23, 30), All("FREQ=DAILY;UNTIL=20270110", D(2027, 1, 1, 23, 30)).Last());
        Assert.Equal(D(2027, 1, 10), All("FREQ=DAILY;UNTIL=20270110", D(2027, 1, 1)).Last());
        Assert.Equal(D(2027, 1, 13, 9), All("FREQ=WEEKLY;BYDAY=WE;UNTIL=20270113", D(2027, 1, 6, 9)).Last());
        Assert.Equal(D(2027, 1, 10, 9), All("FREQ=DAILY;UNTIL=20270110Z", D(2027, 1, 1, 9)).Last());
        // With a time it is that time, as before.
        Assert.Equal(D(2027, 1, 9, 9), All("FREQ=DAILY;UNTIL=20270110T000000", D(2027, 1, 1, 9)).Last());
        Assert.Equal(new DateTime(2027, 1, 10, 23, 59, 59).AddTicks(9_999_999), RecurrenceRule.Parse("FREQ=DAILY;UNTIL=20270110").Until);
        Assert.Equal(DateTime.MaxValue, RecurrenceRule.Parse("FREQ=DAILY;UNTIL=99991231").Until);
    }

    [Theory]
    [InlineData("FREQ=DAILY;UNTIL=20270110", "FREQ=DAILY;UNTIL=20270110")]
    [InlineData("FREQ=DAILY;UNTIL=20270110T000000", "FREQ=DAILY;UNTIL=20270110T000000")]
    [InlineData("FREQ=DAILY;UNTIL=20270110T083000", "FREQ=DAILY;UNTIL=20270110T083000")]
    public void Until_reads_back_as_written(string text, string written)
    {
        var rule = RecurrenceRule.Parse(text);
        Assert.Equal(written, rule.ToString());
        Assert.Equal(rule.Until, RecurrenceRule.Parse(rule.ToString()).Until);
    }

    [Fact]
    public void A_midnight_until_from_code_is_written_with_its_time()
    {
        // An Until made in code at midnight means that instant; written as a date alone it would read back as the whole day.
        var rule = RecurrenceRule.EveryNDays(1, D(2027, 1, 10));
        Assert.Equal("FREQ=DAILY;UNTIL=20270110T000000", rule.ToString());
        Assert.Equal(D(2027, 1, 10), RecurrenceRule.Parse(rule.ToString()).Until);
        // EndingBefore (the last tick before a date) is that date's eve as a whole day.
        var before = RecurrenceRule.EveryNDays(1).EndingBefore(D(2027, 1, 10));
        Assert.Equal("FREQ=DAILY;UNTIL=20270109", before.ToString());
        Assert.Equal(before.Until, RecurrenceRule.Parse(before.ToString()).Until);
    }

    [Fact]
    public void A_disposed_series_set_lets_go_of_the_schedule_and_history()
    {
        var (s, h) = NewSchedule();
        var asked = 0;
        var keys = new KeysBefore();
        s.EventKeys = keys;
        var set = new SeriesSet(s, h, new SeriesSetOptions { OnRecurringEdit = a => { asked++; a.Apply(RecurringEditChoice.ThisOne); } });
        Assert.Same(set, s.EventKeys);
        set.AddSeries(new RecurringSeries("daily", "Stand-up", 0, D(2027, 1, 4, 9), TimeSpan.FromMinutes(30), RecurrenceRule.EveryNDays(1)));
        set.ShowRange(D(2027, 1, 4), D(2027, 1, 11));
        var held = set.Held;
        Assert.True(held > 0);
        var one = s.Events.First(e => !e.IsRemoved && e.SeriesId == "daily");
        h.Move(one.Id, one.Start.AddHours(1), one.ResourceId);
        Assert.Equal(1, asked);

        set.Dispose();
        set.Dispose(); // again: nothing
        Assert.True(set.IsDisposed);
        Assert.Same(keys, s.EventKeys); // the holder before it answers again
        var count = s.Events.Count;
        Assert.True(set.ShowRange(D(2028, 1, 3), D(2028, 1, 10), 0));
        Assert.True(set.ContinueShowing(0));
        Assert.Equal(count, s.Events.Count); // nothing expanded
        var two = s.Events.Last(e => !e.IsRemoved && e.SeriesId == "daily");
        h.Move(two.Id, two.Start.AddHours(1), two.ResourceId);
        Assert.Equal(1, asked); // the history's steps are no longer scanned
        h.Undo();
        h.Undo();
    }

    [Fact]
    public void A_series_set_disposed_after_another_holder_took_over_leaves_the_keys_alone()
    {
        var (s, h) = NewSchedule();
        var set = new SeriesSet(s, h);
        var later = new KeysBefore();
        s.EventKeys = later;
        set.Dispose();
        Assert.Same(later, s.EventKeys);
    }

    private sealed class KeysBefore : IEventKeys
    {
        public string? KeyOf(int eventId) => "k" + eventId;

        public string? SourceOf(int eventId) => "before";
    }
}
