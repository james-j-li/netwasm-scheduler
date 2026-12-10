using Scheduling.Locales;
using Scheduling.MySchedule;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.9.0: My schedule: the person's events, the agenda's free time, changed-since marks, progress through the edit rules, requests.</summary>
public class MyScheduleTests
{
    private static readonly WorkCalendar Days = new(TimeSpan.FromHours(8), TimeSpan.FromHours(17), DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday,
        DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday);

    // A random rota for three people over three weeks around `today`: shifts of 30 minutes to 3 hours, some shared, some overlapping.
    private static Schedule Random(int seed, DateTime today)
    {
        var r = new Random(seed);
        var s = new Schedule(r.Next(2) == 0 ? Days : WorkCalendar.Standard(), today.AddDays(-7));
        for (var i = 0; i < 3; i++)
        {
            s.AddResource("P" + i);
        }

        for (var d = -7; d < 14; d++)
        {
            for (var k = r.Next(0, 6); k > 0; k--)
            {
                var e = s.AddEvent("E" + d + "." + k, r.Next(3), TimeSpan.FromMinutes(30 * r.Next(1, 7)), today.AddDays(d).AddHours(7 + r.Next(0, 22) * 0.5));
                if (r.Next(5) == 0)
                {
                    s.AddAssignment(e.Id, (e.ResourceId + 1) % 3);
                }
            }
        }

        if (r.Next(3) == 0)
        {
            s.AddEvent("Milestone", 0, TimeSpan.Zero, today.AddHours(12));
        }

        s.ScheduleAll();
        return s;
    }

    private static MyScheduleModel Model(Schedule s, DateTime now, int person = 0, IMyScheduleCache? cache = null, TimelineOptions? options = null,
        Func<MyScheduleOptions, MyScheduleOptions>? with = null)
    {
        var timeline = new TimelineModel(s, options ?? new TimelineOptions { Now = () => now });
        var o = new MyScheduleOptions { ResourceId = person, Now = () => now, Cache = cache };
        return new MyScheduleModel(timeline, with?.Invoke(o) ?? o);
    }

    [Theory]
    [InlineData(2026, 12, 12)] // a Saturday
    [InlineData(2026, 12, 13)] // a Sunday
    [InlineData(2026, 12, 14)] // a Monday
    public void Events_and_the_agenda_match_a_brute_force_pass_on_random_rotas(int y, int mo, int d)
    {
        var today = new DateTime(y, mo, d);
        for (var seed = 0; seed < 40; seed++)
        {
            var s = Random(seed, today);
            var now = today.AddHours(8 + seed % 10).AddMinutes(seed * 7 % 60);
            var person = seed % 3;
            var my = Model(s, now, person);
            for (var day = today.AddDays(-3); day < today.AddDays(5); day = day.AddDays(1))
            {
                var brute = s.Events.Where(e => !e.IsRemoved && e.IsAssignedTo(person) && e.Start < day.AddDays(1) && (e.End > day || (e.End == day && e.Start == day)))
                    .Select(e => e.Id).OrderBy(x => x).ToArray();
                var mine = my.EventsOn(day).Select(e => e.Id).OrderBy(x => x).ToArray();
                Assert.Equal(brute, mine);

                // The agenda: every event once; free time inside working hours, never over an event, at least MinFree.
                var agenda = my.Agenda(day);
                Assert.Equal(mine, agenda.Where(i => i.EventId >= 0).Select(i => i.EventId).OrderBy(x => x).ToArray());
                var cal = s.Calendar;
                foreach (var f in agenda.Where(i => i.Kind == MyItemKind.Free))
                {
                    Assert.True(f.End - f.Start >= my.Options.MinFree);
                    Assert.True(cal.HoursOf(day).Any(h => f.Start >= day + h.Start && f.End <= day + h.End), "free time inside working hours");
                    Assert.DoesNotContain(my.EventsOn(day), e => !e.IsMilestone && e.Start < f.End && e.End > f.Start);
                }

                Assert.Equal(day == today ? 1 : 0, agenda.Count(i => i.Kind == MyItemKind.Now));
                // Items in time order (time off and all day first).
                var timed = agenda.Where(i => i.Kind is MyItemKind.Event or MyItemKind.Free).ToList();
                for (var i = 1; i < timed.Count; i++)
                {
                    Assert.True(timed[i - 1].Start <= timed[i].Start, "in order");
                }
            }

            // Next up: the first unfinished, timed event that has not ended, within the days ahead.
            var expected = s.Events.Where(e => !e.IsRemoved && e.IsAssignedTo(person) && !e.IsMilestone && e.End > now && e.Start <= now.AddDays(14) && !my.Calendar.IsAllDay(e))
                .OrderBy(e => e.Start).ThenBy(e => e.Id).FirstOrDefault();
            Assert.Equal(expected?.Id, my.NextUp()?.EventId);

            // The week strip: seven days from the locale's first day, today marked, loads 0 to 3.
            var week = my.Week(today);
            Assert.Equal(7, week.Count);
            Assert.Equal(1, week.Count(x => x.Today));
            Assert.All(week, x => Assert.InRange(x.Load, 0, 3));
            Assert.All(week, x => Assert.Equal(my.EventsOn(x.Date).Count, x.Count));
            Assert.Equal(42, my.MonthDays().Count);
        }
    }

    [Fact]
    public void Changed_since_marks_new_moved_and_removed_and_clears_them()
    {
        var today = new DateTime(2026, 12, 12);
        var now = today.AddHours(9);
        var s = Random(7, today);
        var cache = MyScheduleCache.Memory();
        var my = Model(s, now, 0, cache);
        Assert.Empty(my.Changes());                                           // the first look sees everything

        var later = s.Events.Where(e => e.ResourceId == 0 && e.Start > now).OrderBy(e => e.Start).ToList();
        var moved = later[0];
        var gone = later[1];
        var oldStart = moved.Start;
        my.Timeline.Edit(moved.Id, notBefore: moved.Start.AddHours(2));
        my.Timeline.History.RemoveEvent(gone.Id);
        var added = my.Timeline.History.AddEvent("Added", 0, TimeSpan.FromHours(1), today.AddDays(1).AddHours(10));
        var far = my.Timeline.History.AddEvent("Far away", 0, TimeSpan.FromHours(1), today.AddDays(60).AddHours(10));
        var other = my.Timeline.History.AddEvent("Someone else's", 1, TimeSpan.FromHours(1), today.AddDays(1).AddHours(10));

        var changes = my.Changes();
        Assert.Contains(changes, c => c.Kind == MyChangeKind.Moved && c.EventId == moved.Id && c.OldStart == oldStart);
        Assert.Contains(changes, c => c.Kind == MyChangeKind.Removed && c.Name == gone.Name);
        Assert.Contains(changes, c => c.Kind == MyChangeKind.New && c.EventId == added.Id);
        Assert.DoesNotContain(changes, c => c.EventId == far.Id);             // outside what she had seen
        Assert.DoesNotContain(changes, c => c.EventId == other.Id);           // not hers
        Assert.Equal(MyChangeKind.Moved, my.MarkOf(moved.Id)!.Kind);
        Assert.Contains(my.Agenda(moved.Start.Date), i => i.EventId == moved.Id && i.Mark == "Moved" && i.Was.Length > 0);

        // Another visit reads the same marks from the cache.
        var again = Model(s, now, 0, cache);
        Assert.Equal(changes.Select(c => c.Key + c.Kind).OrderBy(x => x), again.Changes().Select(c => c.Key + c.Kind).OrderBy(x => x));

        // Got it clears one (and tells the host); Mark all seen clears the rest, and the next visit has none.
        var told = 0;
        var acked = Model(s, now, 0, cache, with: o => new MyScheduleOptions { ResourceId = 0, Now = o.Now, Cache = cache, OnAcknowledge = a => told++ });
        Assert.True(acked.Acknowledge(moved.Id));
        Assert.Equal(1, told);
        Assert.Null(acked.MarkOf(moved.Id));
        Assert.Equal(changes.Count - 1, acked.Changes().Count);
        acked.MarkSeen();
        Assert.Empty(acked.Changes());
        Assert.Empty(Model(s, now, 0, cache).Changes());
        Assert.Equal("No changes since you last looked", acked.ChangesText());
    }

    [Fact]
    public void Progress_goes_through_the_edit_rules_and_is_one_undo_step_each()
    {
        var today = new DateTime(2026, 12, 13);
        var now = today.AddHours(9);
        var s = Random(3, today);
        var mine = s.Events.Where(e => e.ResourceId == 0 && !e.IsMilestone).Take(3).ToArray();
        s.SetEditFlags(mine[1].Id, new EventEditFlags { Editable = false });
        var progressed = new List<double>();
        var timeline = new TimelineModel(s, new TimelineOptions
        {
            Now = () => now,
            CanEdit = r => !(r.Kind == EditKind.Progress && r.EventId == mine[2].Id),
        });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions { ResourceId = 0, Now = () => now, OnProgress = a => progressed.Add(a.PercentDone) });

        var undo = timeline.History.UndoCount;
        Assert.True(my.Start(mine[0].Id));
        Assert.Equal(0.1, mine[0].PercentDone, 6);
        Assert.True(my.SetProgress(mine[0].Id, 0.5));
        Assert.True(my.Finish(mine[0].Id));
        Assert.Equal(1, mine[0].PercentDone);
        Assert.Equal(undo + 3, timeline.History.UndoCount);                  // one step each
        Assert.Equal([0.1, 0.5, 1], progressed);
        Assert.False(my.Start(mine[1].Id));                                   // the flags lock it
        Assert.False(my.Start(mine[2].Id));                                   // the host's CanEdit refuses it
        Assert.Equal(0, mine[1].PercentDone);
        Assert.Equal(0, mine[2].PercentDone);
        Assert.Equal(undo + 3, timeline.History.UndoCount);
        timeline.Undo();
        Assert.Equal(0.5, mine[0].PercentDone, 6);
        timeline.ReadOnly.Value = true;
        Assert.False(my.Finish(mine[0].Id));                                   // read-only
        Assert.Equal(0.5, mine[0].PercentDone, 6);
        timeline.ReadOnly.Value = false;
        Assert.False(new MyScheduleModel(timeline, new MyScheduleOptions { ResourceId = 0, Now = () => now, Progress = false }).Finish(mine[0].Id));
    }

    [Fact]
    public void Swaps_time_off_notes_and_upcoming_go_through_the_hooks()
    {
        var today = new DateTime(2026, 12, 14);
        var now = today.AddHours(9);
        var s = Random(11, today);
        var swaps = new Dictionary<int, MyRequestState>();
        var off = new List<MyTimeOff>();
        var notes = new Dictionary<int, string>();
        var upcoming = new List<(int, int)>();
        var my = Model(s, now, 0, with: o => new MyScheduleOptions
        {
            ResourceId = 0,
            Now = o.Now,
            OnSwapRequest = a => swaps[a.EventId] = MyRequestState.Pending,
            SwapStateOf = id => swaps.TryGetValue(id, out var x) ? x : MyRequestState.None,
            OnTimeOffRequest = a => off.Add(new MyTimeOff(a.Start, a.End, MyRequestState.Pending, a.Reason)),
            TimeOff = () => off,
            OnNote = a => notes[a.EventId] = a.Text,
            NoteOf = id => notes.TryGetValue(id, out var t) ? t : null,
            OnUpcoming = (e, minutes) => upcoming.Add((e.EventId, minutes)),
            UpcomingMinutes = 90,
        });
        var e = s.Events.First(x => x.ResourceId == 0 && x.Start > now);
        Assert.True(my.AskSwap(e.Id, "dentist"));
        Assert.Equal(MyRequestState.Pending, my.SwapState(e.Id));
        swaps[e.Id] = MyRequestState.Approved;
        my.Refresh();
        Assert.Contains(my.Agenda(e.Start.Date), i => i.EventId == e.Id && i.State.Contains("Swap: Approved", StringComparison.Ordinal));

        Assert.True(my.SaveNote(e.Id, "  Bring the forms "));
        Assert.Equal("Bring the forms", my.NoteOf(e.Id));

        // Time off: pending, then approved: the day is off and the agenda has no free time.
        var day = today.AddDays(3);
        Assert.True(my.AskTimeOff(day, day, "Moving house"));
        Assert.Single(off);
        Assert.Equal(day.AddDays(1), off[0].End);
        Assert.True(my.Week(day).Single(x => x.Date == day).Pending);
        Assert.Contains(my.Timeline.Ranges.Peek(), r => r.Id.StartsWith("my-off-", StringComparison.Ordinal) && r.Tone == RangeTone.Warning);
        off[0] = new MyTimeOff(off[0].Start, off[0].End, MyRequestState.Approved, off[0].Reason);
        my.Refresh();
        Assert.True(my.Week(day).Single(x => x.Date == day).Off);
        Assert.DoesNotContain(my.Agenda(day), i => i.Kind == MyItemKind.Free);
        Assert.Contains(my.Agenda(day), i => i.Kind == MyItemKind.TimeOff && i.Request == MyRequestState.Approved);
        Assert.Contains(my.Timeline.Ranges.Peek(), r => r.Id.StartsWith("my-off-", StringComparison.Ordinal) && r.Tone == RangeTone.Neutral && r.ResourceId == 0);

        // Upcoming: each event starting within the lead, once.
        my.Tick();
        my.Tick();
        var soon = s.Events.Where(x => x.IsAssignedTo(0) && x.Start > now && x.Start <= now.AddMinutes(90)).Select(x => x.Id).OrderBy(x => x);
        Assert.Equal(soon, upcoming.Select(u => u.Item1).OrderBy(x => x));
        Assert.All(upcoming, u => Assert.InRange(u.Item2, 1, 90));
    }

    [Fact]
    public void Words_come_from_the_locale_and_the_person_file_has_only_their_events()
    {
        var today = new DateTime(2026, 12, 14);
        var s = Random(5, today);
        var timeline = new TimelineModel(s, new TimelineOptions { Now = () => today.AddHours(9), Locale = TimelineLocales.Japanese });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions { ResourceId = 0, Now = () => today.AddHours(9) });
        Assert.Equal("マイスケジュール", my.Word(MyText.Title));
        Assert.Equal(DayOfWeek.Sunday, my.WeekStart(today).DayOfWeek);
        Assert.Equal("1 h 30 min", Model(s, today).Duration(TimeSpan.FromMinutes(90)));
        timeline.SetLocale(TimelineLocales.Arabic);
        Assert.True(my.Rtl);
        Assert.Equal(DayOfWeek.Saturday, my.WeekStart(today).DayOfWeek);

        var ics = Ics.ExportPerson(s, 0, new IcsRange(today.AddDays(-7), today.AddDays(14)));
        var count = s.Events.Count(e => !e.IsRemoved && e.IsAssignedTo(0) && e.Start < today.AddDays(14) && e.End > today.AddDays(-7));
        Assert.Equal(count, ics.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains("X-WR-CALNAME:P0", ics);
    }

    [Fact]
    public void Days_load_from_a_source_as_they_are_shown_and_are_not_new()
    {
        var today = new DateTime(2026, 12, 12);
        var s = new Schedule(Days, today.AddDays(-35));
        s.AddResource("Maya");
        s.ScheduleAll();
        var asked = new List<SourceRange>();
        var loader = new SourceLoader(s);
        loader.MapResource("maya", 0);
        loader.Add(new FunctionSource("rota", r =>
        {
            asked.Add(r);
            var list = new List<SourceEvent>();
            for (var d = r.Start.Date; d < r.End; d = d.AddDays(1))
            {
                if (d.AddHours(9) >= r.Start && d.AddHours(9) < r.End)
                {
                    list.Add(new SourceEvent(TimeText.Iso(d), "Shift", "maya", d.AddHours(9), TimeSpan.FromHours(4)));
                }
            }

            return list;
        }));
        var timeline = new TimelineModel(s, new TimelineOptions { Now = () => today.AddHours(8) });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            Now = () => today.AddHours(8),
            OnRangeNeeded = loader.Show,
            EventKey = e => loader.KeyOf(e.Id),
            StartView = MyScheduleTab.Week,
        });
        SourcesJs.Pump();
        Assert.NotEmpty(asked);
        Assert.Single(my.EventsOn(today));
        Assert.Empty(my.Changes());
        var n = asked.Count;
        my.ShiftWeek(3);
        SourcesJs.Pump();
        Assert.True(asked.Count > n, "the new week is asked for");
        Assert.Single(my.EventsOn(my.Day.Peek()));
        Assert.Empty(my.Changes());
        my.ShiftWeek(-3);
        SourcesJs.Pump();
        Assert.Single(my.EventsOn(today));
    }
}
