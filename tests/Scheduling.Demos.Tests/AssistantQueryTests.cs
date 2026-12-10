using System.Diagnostics;
using System.Globalization;
using System.Text;
using Scheduling.Assistant;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

// The 20,000-event runs here are timed (queries) or heavy (proposals): not side by side.
/// <summary>0.9.0: the assistant's queries, each against a brute-force answer on random schedules.</summary>
[Collection("assistant 20,000")]
public class AssistantQueryTests
{
    internal static readonly DateTime Monday = new(2027, 1, 4, 8, 0, 0);

    private static readonly string[] Names = ["Design review", "Café opening", "Testing", "Build engine", "Write notes", "Señal check", "Paint hall", "Ölwechsel", "Design sprint", "Inspect"];

    private static readonly string[] People = ["Ana", "Ben", "Chen", "Dóra", "Emil"];

    /// <summary>A random schedule: whole-hour starts, links, some milestones, deadlines, progress and second resources.</summary>
    internal static Schedule Random(int seed, int events = 60, int resources = 4, bool extras = true)
    {
        var rng = new Random(seed);
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        for (var r = 0; r < resources; r++)
        {
            s.AddResource(People[r % People.Length] + (r >= People.Length ? " " + r : ""),
                r == 2 && extras ? new WorkCalendar(TimeSpan.FromHours(6), TimeSpan.FromHours(14), DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday) : null);
        }

        for (var i = 0; i < events; i++)
        {
            var work = rng.Next(8) == 0 ? TimeSpan.Zero : TimeSpan.FromHours(1 + rng.Next(12));
            var e = s.AddEvent(Names[rng.Next(Names.Length)] + " " + i, rng.Next(resources), work, Monday.AddDays(rng.Next(20)).Date.AddHours(6 + rng.Next(10)));
            if (extras)
            {
                if (rng.Next(5) == 0)
                {
                    s.SetDeadline(e.Id, Monday.AddDays(rng.Next(25)));
                }

                if (rng.Next(3) == 0)
                {
                    s.SetPercentDone(e.Id, rng.Next(5) / 4.0);
                }

                if (rng.Next(9) == 0 && work > TimeSpan.Zero && resources > 1)
                {
                    s.AddAssignment(e.Id, (e.ResourceId + 1) % resources, rng.Next(2) == 0 ? 0.5 : 1);
                }
            }

            if (i > 0 && rng.Next(3) == 0)
            {
                var from = rng.Next(i);
                if (s.TryAddDependency(from, e.Id, TimeSpan.FromHours(rng.Next(3) == 0 ? rng.Next(-2, 4) : 0), (DependencyType)rng.Next(extras ? 4 : 1), out _))
                {
                }
            }
        }

        s.ScheduleAll();
        return s;
    }

    // An independent fold: Unicode decomposition, marks dropped, lower case.
    private static string Fold(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder();
        foreach (var c in d)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return b.ToString().Replace("ø", "o").Replace("ß", "s").Replace("æ", "a").Replace("ð", "d").Replace("þ", "t").Replace("ł", "l").Replace("đ", "d").Replace("ħ", "h").Replace("ı", "i").Replace("œ", "o").Replace("ŀ", "l").Replace("ŧ", "t").Replace("ĳ", "i").Replace("ŋ", "n").Replace("ĸ", "k").Replace("ſ", "s").Replace("ŉ", "n");
    }

    [Fact]
    public void The_fold_table_covers_latin_1_and_extended_a()
    {
        Assert.Equal(0x180 - 0xc0, Words.LatinLength);
        for (var c = 'À'; c <= 'ſ'; c++)
        {
            if (c is '×' or '÷')
            {
                continue;
            }

            var mine = Words.Fold(c.ToString()).Trim();
            var theirs = Fold(c.ToString()).Trim();
            Assert.True(mine == theirs || (theirs.Length > 0 && mine == theirs[..1]), $"U+{(int)c:X4} {c}: {mine} / {theirs}");
        }
    }

    private static EventStatus Status(ScheduledEvent e, DateTime now, TimeSpan margin)
    {
        if (e.PercentDone >= 1)
        {
            return EventStatus.Done;
        }

        var s = EventStatus.None;
        if (e.MissesDeadline || (!e.IsMilestone && e.End <= now) || (e.IsMilestone && e.Start < now))
        {
            s |= EventStatus.Late;
        }

        s |= now < e.Start && e.PercentDone == 0 ? EventStatus.NotStarted : now < e.End || e.PercentDone > 0 ? EventStatus.InProgress : 0;
        if ((s & EventStatus.Late) == 0)
        {
            var behind = now > e.Start && now < e.End && e.PercentDone < (double)(now - e.Start).Ticks / (e.End - e.Start).Ticks - 0.25;
            if (behind || (e.Deadline is DateTime d && d - e.End < margin))
            {
                s |= EventStatus.AtRisk;
            }
        }

        return s == 0 ? EventStatus.NotStarted : s;
    }

    [Fact]
    public void Find_events_matches_a_brute_force_filter()
    {
        var statuses = new[] { EventStatus.None, EventStatus.Late, EventStatus.Done, EventStatus.InProgress, EventStatus.NotStarted, EventStatus.AtRisk, EventStatus.Late | EventStatus.AtRisk };
        for (var seed = 1; seed <= 40; seed++)
        {
            var s = Random(seed);
            var now = Monday.AddDays(seed % 15).AddHours(seed % 9);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => now, MaxResults = 10_000 });
            var rng = new Random(seed * 7);
            for (var q = 0; q < 25; q++)
            {
                var text = rng.Next(3) switch
                {
                    0 => null,
                    1 => Names[rng.Next(Names.Length)].Split(' ')[0].ToUpperInvariant()[..Math.Min(4, Names[rng.Next(Names.Length)].Length)],
                    _ => rng.Next(2) == 0 ? "cafe" : rng.Next(2) == 0 ? "oelw ölw" : People[rng.Next(4)].ToLowerInvariant() + " " + "des",
                };
                var resources = rng.Next(3) == 0 ? new[] { rng.Next(4), rng.Next(4) } : null;
                DateTime? from = rng.Next(2) == 0 ? Monday.AddDays(rng.Next(15)) : null;
                DateTime? to = from is DateTime f && rng.Next(2) == 0 ? f.AddDays(rng.Next(1, 8)) : null;
                var status = statuses[rng.Next(statuses.Length)];
                bool? conflict = rng.Next(4) == 0 ? rng.Next(2) == 0 : null;
                bool? critical = rng.Next(5) == 0 ? rng.Next(2) == 0 : null;
                bool? milestone = rng.Next(5) == 0 ? rng.Next(2) == 0 : null;
                TimeSpan? min = rng.Next(4) == 0 ? TimeSpan.FromHours(rng.Next(12)) : null;
                TimeSpan? max = rng.Next(4) == 0 ? TimeSpan.FromHours(rng.Next(6, 60)) : null;
                var sort = (EventSort)rng.Next(5);
                var query = new EventQuery
                {
                    Text = text, ResourceIds = resources, From = from, To = to, Status = status, HasConflict = conflict, IsCritical = critical,
                    IsMilestone = milestone, MinDuration = min, MaxDuration = max, Sort = sort, Descending = rng.Next(2) == 0,
                };
                var got = a.FindEvents(query);
                s.ComputeCriticalPath();
                var words = text is null ? [] : Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var expected = s.Events.Where(e => !e.IsRemoved
                    && (from is not DateTime f1 || (e.IsMilestone ? e.Start >= f1 : e.End > f1))
                    && (to is not DateTime t1 || e.Start < t1)
                    && (resources is null || resources.Any(r => e.IsAssignedTo(r)))
                    && (status == EventStatus.None || (Status(e, now, TimeSpan.FromDays(1)) & status) != 0)
                    && (conflict is not bool c || e.Conflict == c)
                    && (critical is not bool cr || e.Critical == cr)
                    && (milestone is not bool ms || e.IsMilestone == ms)
                    && (min is not TimeSpan mn || e.End - e.Start >= mn)
                    && (max is not TimeSpan mx || e.End - e.Start <= mx)
                    && words.All(w =>
                    {
                        var hay = Fold(e.Name + " " + s.Resources[e.ResourceId].Name + " " + string.Join(" ", e.Assignments.Select(x => s.Resources[x.ResourceId].Name)));
                        return hay.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(h => h.StartsWith(w, StringComparison.Ordinal));
                    }))
                    .Select(e => e.Id).OrderBy(i => i).ToArray();
                Assert.Equal(expected, got.EventIds.OrderBy(i => i).ToArray());
                Assert.Equal(expected.Length, got.Total);
                Assert.False(string.IsNullOrEmpty(got.Summary));
                // Sorted as asked.
                var list = got.Events.Select(m => s.Events[m.EventId]).ToList();
                for (var i = 1; i < list.Count; i++)
                {
                    var x = query.Descending ? list[i] : list[i - 1];
                    var y = query.Descending ? list[i - 1] : list[i];
                    var c = sort switch
                    {
                        EventSort.End => x.End.CompareTo(y.End),
                        EventSort.Duration => (y.End - y.Start).CompareTo(x.End - x.Start),
                        EventSort.Slack => x.Slack.CompareTo(y.Slack),
                        EventSort.Name => 0,
                        _ => x.Start.CompareTo(y.Start),
                    };
                    Assert.True(c <= 0, $"seed {seed} sort {sort}");
                }
            }
        }
    }

    [Fact]
    public void Find_events_pages_and_limits()
    {
        var s = Random(3, 80);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
        var all = a.FindEvents(new EventQuery { Limit = 1000 });
        Assert.Equal(80, all.Total);
        var page1 = a.FindEvents(new EventQuery { Limit = 10 });
        var page2 = a.FindEvents(new EventQuery { Limit = 10, Offset = 10 });
        Assert.Equal(all.EventIds.Take(20), page1.EventIds.Concat(page2.EventIds));
        Assert.Equal(50, a.FindEvents(new EventQuery()).Events.Count);
        Assert.Equal(1, a.FindEvents(new EventQuery { Where = e => e.Id == 7 }).Total);
    }

    [Fact]
    public void Free_time_equals_a_quarter_hour_scan_and_never_overlaps_work()
    {
        for (var seed = 1; seed <= 30; seed++)
        {
            var s = Random(seed, 40, 4, extras: false);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
            var rng = new Random(seed);
            var ids = Enumerable.Range(0, 4).OrderBy(_ => rng.Next()).Take(1 + rng.Next(3)).ToArray();
            var from = Monday.AddDays(rng.Next(5)).AddHours(rng.Next(-3, 6));
            var to = from.AddDays(3 + rng.Next(5));
            var length = TimeSpan.FromMinutes(15 * (1 + rng.Next(16)));
            HourRange? hours = rng.Next(3) == 0 ? new HourRange(9 + rng.Next(3), 13 + rng.Next(4)) : null;
            var working = rng.Next(4) != 0;
            var got = a.FindFreeTime(new FreeTimeQuery { ResourceIds = ids, From = from, To = to, Duration = length, Hours = hours, WorkingTimeOnly = working, Limit = 1000 });

            // The brute force: every quarter hour, free when it is working time for all (or any time), in the hours, and booked by none.
            bool Free(DateTime t)
            {
                if (hours is HourRange h && (t.Hour < h.From || t.Hour >= h.To))
                {
                    return false;
                }

                foreach (var r in ids)
                {
                    var cal = s.Resources[r].Calendar ?? s.Calendar;
                    if (working && cal.NextWorkingInstant(t) != t)
                    {
                        return false;
                    }

                    if (working && cal.WorkBetween(t, t.AddMinutes(15)) != TimeSpan.FromMinutes(15))
                    {
                        return false;
                    }

                    if (s.Events.Any(e => !e.IsRemoved && !e.IsMilestone && e.IsAssignedTo(r) && e.Start < t.AddMinutes(15) && e.End > t))
                    {
                        return false;
                    }
                }

                return true;
            }

            var expected = new List<(DateTime, DateTime)>();
            DateTime? run = null;
            for (var t = from; t <= to; t = t.AddMinutes(15))
            {
                var free = t < to && Free(t);
                if (free && run is null)
                {
                    run = t;
                }
                else if (!free && run is DateTime st)
                {
                    if (t - st >= length)
                    {
                        expected.Add((st, t));
                    }

                    run = null;
                }
            }

            Assert.Equal(expected, got.Slots.Select(x => (x.Start, x.End)).ToList());
            foreach (var slot in got.Slots)
            {
                Assert.True(slot.Length >= length);
                foreach (var r in ids)
                {
                    Assert.DoesNotContain(s.Events, e => !e.IsRemoved && !e.IsMilestone && e.IsAssignedTo(r) && e.Start < slot.End && e.End > slot.Start);
                }
            }
        }
    }

    [Fact]
    public void Free_time_respects_a_resource_calendar_and_holidays()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var cal = new WorkCalendar([new WorkInterval(TimeSpan.FromHours(8), TimeSpan.FromHours(12)), new WorkInterval(TimeSpan.FromHours(13), TimeSpan.FromHours(17))],
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        cal.AddHoliday(Monday.AddDays(1));
        var ana = s.AddResource("Ana", cal);
        s.AddEvent("Busy", ana.Id, TimeSpan.FromHours(2), Monday);
        s.ScheduleAll();
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
        var got = a.FindFreeTime(new FreeTimeQuery { ResourceIds = [ana.Id], From = Monday, To = Monday.AddDays(3), Duration = TimeSpan.FromHours(1), Limit = 10 });
        Assert.Equal(
        [
            (Monday.AddHours(2), Monday.AddHours(4)), (Monday.AddHours(5), Monday.AddHours(9)),
            (Monday.AddDays(2), Monday.AddDays(2).AddHours(4)), (Monday.AddDays(2).AddHours(5), Monday.AddDays(2).AddHours(9)),
        ], got.Slots.Select(x => (x.Start, x.End)).ToList());
        Assert.Contains("4 free slots", got.Summary);
    }

    [Fact]
    public void Load_summary_adds_up_and_finds_the_days_over_capacity()
    {
        for (var seed = 1; seed <= 15; seed++)
        {
            var s = Random(seed, 80, 4);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
            var from = Monday.Date.AddDays(seed % 4);
            var to = from.AddDays(10);
            var load = a.LoadSummary(from, to);
            Assert.Equal(4, load.Resources.Count);
            foreach (var line in load.Resources)
            {
                var expected = s.LoadOf(line.ResourceId, from, to);
                Assert.Equal(expected.Booked, line.Booked);
                Assert.Equal(expected.Available, line.Capacity);
                var days = Enumerable.Range(0, 10).Select(d => from.AddDays(d))
                    .Where(d => s.LoadOf(line.ResourceId, d, d.AddDays(1)) is var l && l.Booked > l.Available + TimeSpan.FromMinutes(1)).ToArray();
                Assert.Equal(days, line.OverloadedDays);
            }

            Assert.Equal(load.Resources.Aggregate(TimeSpan.Zero, (x, l) => x + l.Booked), load.TotalBooked);
            Assert.Equal(load.Resources.Where(l => l.Capacity > TimeSpan.Zero).MaxBy(l => (double)l.Booked.Ticks / l.Capacity.Ticks)!.ResourceId, load.Busiest!.ResourceId);
            Assert.Equal(2, a.LoadSummary(from, to, [1, 3]).Resources.Count);
        }
    }

    [Fact]
    public void Conflicts_match_a_brute_force_search()
    {
        for (var seed = 1; seed <= 40; seed++)
        {
            var s = Random(seed, 50, 3);
            if (seed % 3 == 0)
            {
                // Break some links with pins, so broken links show.
                foreach (var e in s.Events.Where(e => s.PredecessorsOf(e.Id).Count > 0).Take(3))
                {
                    s.Pin(e.Id, Monday);
                }

                s.ScheduleAll();
            }

            var valid = new TimeWindow { Start = Monday.AddDays(1), End = Monday.AddDays(20) };
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday, ValidRange = valid });
            var got = a.Conflicts();
            var overlaps = new HashSet<(int, int, int)>();
            for (var r = 0; r < s.Resources.Count; r++)
            {
                var on = s.Events.Where(e => !e.IsRemoved && !e.IsMilestone && e.IsAssignedTo(r)).ToList();
                foreach (var x in on)
                {
                    foreach (var y in on)
                    {
                        if (x.Id < y.Id && x.Start < y.End && y.Start < x.End && x.UnitsOn(r) + y.UnitsOn(r) > 1 + 1e-9)
                        {
                            overlaps.Add((x.Id, y.Id, r));
                        }
                    }
                }
            }

            Assert.Equal(overlaps.OrderBy(o => o).ToArray(),
                got.Conflicts.Where(c => c.Kind == ScheduleConflictKind.Overlap).Select(c => (c.EventIds[0], c.EventIds[1], c.ResourceId!.Value)).OrderBy(o => o).ToArray());
            var links = s.Events.Where(e => !e.IsRemoved).SelectMany(e => s.PredecessorsOf(e.Id)).Where(d => s.LinkSlip(d.From, d.To) > TimeSpan.Zero).Select(d => (d.From, d.To)).OrderBy(x => x).ToArray();
            Assert.Equal(links, got.Conflicts.Where(c => c.Kind == ScheduleConflictKind.BrokenLink).Select(c => (c.EventIds[0], c.EventIds[1])).OrderBy(x => x).ToArray());
            Assert.Equal(s.Events.Where(e => !e.IsRemoved && e.MissesDeadline).Select(e => e.Id).Order().ToArray(),
                got.Conflicts.Where(c => c.Kind == ScheduleConflictKind.MissedDeadline).Select(c => c.EventIds[0]).Order().ToArray());
            Assert.Equal(s.Events.Where(e => !e.IsRemoved && (e.Start < valid.Start || e.End > valid.End)).Select(e => e.Id).Order().ToArray(),
                got.Conflicts.Where(c => c.Kind == ScheduleConflictKind.OutsideRange).Select(c => c.EventIds[0]).Order().ToArray());
            Assert.All(got.Conflicts, c => Assert.False(string.IsNullOrEmpty(c.Reason)));

            // A range keeps the ones that touch it.
            var from = Monday.AddDays(5);
            var to = from.AddDays(3);
            Assert.Equal(got.Conflicts.Where(c => c.End > from && c.Start < to || (c.Start == c.End && c.Start >= from && c.Start < to)).Select(c => c.Key).Order(),
                a.Conflicts(from, to).Conflicts.Select(c => c.Key).Order());
        }
    }

    [Fact]
    public void Critical_path_lists_the_critical_events_in_order()
    {
        for (var seed = 1; seed <= 15; seed++)
        {
            var s = Random(seed, 40, 3);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
            var got = a.CriticalPath();
            s.ComputeCriticalPath();
            Assert.Equal(s.Events.Where(e => !e.IsRemoved && e.Critical).Select(e => e.Id).Order(), got.Chain.Select(c => c.EventId).Order());
            Assert.True(got.Chain.Zip(got.Chain.Skip(1)).All(p => p.First.Start <= p.Second.Start));
            Assert.Equal(s.ProjectEnd, got.ProjectEnd);
            Assert.All(got.NearlyCritical, c => Assert.False(c.Critical));
        }
    }

    [Fact]
    public void What_changed_matches_a_snapshot_compare_after_random_edits()
    {
        for (var seed = 1; seed <= 30; seed++)
        {
            var s = Random(seed, 40, 3);
            var h = new EditHistory(s);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
            var rng = new Random(seed);
            for (var i = 0; i < 5; i++)
            {
                RandomEdit(s, h, rng);
            }

            var since = s.Revision;
            var snapshot = s.Events.Select(e => e.IsRemoved ? ((string, int, DateTime, DateTime)?)null : (e.Name, e.ResourceId, e.Start, e.End)).ToArray();
            for (var i = 0; i < 1 + rng.Next(8); i++)
            {
                RandomEdit(s, h, rng);
            }

            var got = a.WhatChanged(since);
            var expected = new Dictionary<int, ChangeKinds>();
            for (var id = 0; id < s.Events.Count; id++)
            {
                var before = id < snapshot.Length ? snapshot[id] : null;
                var e = s.Events[id];
                (string Name, int Res, DateTime S, DateTime E)? after = e.IsRemoved ? null : (e.Name, e.ResourceId, e.Start, e.End);
                var k = ChangeKinds.None;
                if (before is null && after is not null)
                {
                    k = ChangeKinds.Created;
                }
                else if (before is not null && after is null)
                {
                    k = ChangeKinds.Removed;
                }
                else if (before is { } b && after is { } x)
                {
                    if (b.Item3 != x.S) k |= ChangeKinds.Moved;
                    if (b.Item4 - b.Item3 != x.E - x.S) k |= ChangeKinds.Resized;
                    if (b.Item2 != x.Res) k |= ChangeKinds.Reassigned;
                    if (b.Item1 != x.Name) k |= ChangeKinds.Renamed;
                }

                if (k != ChangeKinds.None)
                {
                    expected[id] = k;
                }
            }

            Assert.Equal(expected.OrderBy(p => p.Key).ToArray(), got.Changes.Select(c => KeyValuePair.Create(c.EventId, c.Kinds)).OrderBy(p => p.Key).ToArray());
            Assert.All(got.Changes, c => Assert.StartsWith("“", c.Text));
            Assert.Equal(s.Revision, got.Revision);
            Assert.Empty(a.WhatChanged(s.Revision).Changes);
        }
    }

    internal static void RandomEdit(Schedule s, EditHistory h, Random rng)
    {
        var live = s.Events.Where(e => !e.IsRemoved).Select(e => e.Id).ToArray();
        var id = live[rng.Next(live.Length)];
        switch (rng.Next(7))
        {
            case 0: h.Move(id, Monday.AddDays(rng.Next(15)).AddHours(rng.Next(9)), Row(s, id, rng)); break;
            case 1: h.SetWork(id, TimeSpan.FromHours(rng.Next(1, 10))); break;
            case 2: h.Rename(id, "Renamed " + rng.Next(100)); break;
            case 3: h.AddEvent("New " + rng.Next(100), rng.Next(s.Resources.Count), TimeSpan.FromHours(rng.Next(1, 6))); break;
            case 4: if (live.Length > 5) h.RemoveEvent(id); break;
            case 5: if (h.CanUndo) h.Undo(); break;
            default: h.Move(id, null, Row(s, id, rng)); break;
        }
    }

    // A row the event may move to: its own, or one it is not on.
    internal static int Row(Schedule s, int id, Random rng)
    {
        var r = rng.Next(s.Resources.Count);
        return r == s.Events[id].ResourceId || !s.Events[id].IsAssignedTo(r) ? r : s.Events[id].ResourceId;
    }

    [Fact]
    public void Explain_names_the_link_that_drives_an_event_and_what_it_holds_up()
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var ana = s.AddResource("Ana");
        var ben = s.AddResource("Ben");
        var design = s.AddEvent("Design", ana.Id, TimeSpan.FromHours(6));
        var build = s.AddEvent("Build", ben.Id, TimeSpan.FromHours(16));
        var test = s.AddEvent("Testing", ana.Id, TimeSpan.FromHours(4));
        var docs = s.AddEvent("Docs", ben.Id, TimeSpan.FromHours(2), Monday.AddDays(1));
        s.AddDependency(design.Id, build.Id);
        s.AddDependency(build.Id, test.Id);
        s.SetDeadline(test.Id, Monday.AddDays(2));
        s.ScheduleAll();
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });

        var x = a.Explain(build.Id);
        Assert.Equal(design.Id, x.DrivenBy);
        Assert.Contains(x.Facts, f => f.Kind == FactKind.WaitsFor && f.EventId == design.Id && f.Sentence.Contains("Design") && f.Sentence.Contains("finish to start"));
        Assert.Contains(x.Facts, f => f.Kind == FactKind.Span);
        Assert.Equal([test.Id], x.Blocks);
        Assert.True(x.Critical);
        Assert.StartsWith("“Build” runs from", x.Summary);

        var t = a.Explain(test.Id);
        Assert.Contains(t.Facts, f => f.Kind == FactKind.Deadline && f.Sentence.Contains("misses"));
        Assert.Contains(t.Conflicts, c => c.Kind == ScheduleConflictKind.MissedDeadline);
        Assert.True((t.Status & EventStatus.Late) != 0);

        var d = a.Explain(docs.Id);
        Assert.Null(d.DrivenBy);
        Assert.Contains(d.Facts, f => f.Kind == FactKind.NotBefore);
        Assert.Contains(d.Facts, f => f.Kind == FactKind.Slack);

        var first = a.Explain(design.Id);
        Assert.Contains(first.Facts, f => f.Kind == FactKind.ProjectStart);
        Assert.Equal("There is no event 99", a.Explain(99).Summary);
    }

    [Fact]
    public void Every_query_answers_20000_events_quickly_after_the_first()
    {
        var s = DemoProject.Create(100, 200, 52, rules: true);
        Assert.Equal(20_000, s.EventCount);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => new DateTime(2027, 3, 1, 10, 0, 0) });
        var queries = new (string, Action)[]
        {
            ("find text", () => a.FindEvents(new EventQuery { Text = "job 12 insp" })),
            ("find late", () => a.FindEvents(new EventQuery { Status = EventStatus.Late, Sort = EventSort.End })),
            ("find conflict critical", () => a.FindEvents(new EventQuery { HasConflict = true, IsCritical = true })),
            ("free time", () => a.FindFreeTime(new FreeTimeQuery { ResourceIds = [1, 2, 3], Duration = TimeSpan.FromHours(2), From = new DateTime(2027, 3, 1), To = new DateTime(2027, 4, 1) })),
            ("load", () => a.LoadSummary(new DateTime(2027, 3, 1), new DateTime(2027, 4, 1))),
            ("conflicts", () => a.Conflicts(new DateTime(2027, 3, 1), new DateTime(2027, 3, 8))),
            ("critical", () => a.CriticalPath()),
            ("what changed", () => a.WhatChanged(0)),
            ("explain", () => a.Explain(12_345)),
        };
        foreach (var (name, run) in queries)
        {
            run();
            // The best of seven (the tests run in parallel on a shared machine); native .NET. The browser's budget (16 ms) is checked in bench/assistant.mjs.
            var best = double.MaxValue;
            for (var i = 0; i < 7; i++)
            {
                var sw = Stopwatch.StartNew();
                run();
                best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
            }

            Assert.True(best < 16, name + " took " + best + " ms");
        }
    }
}
