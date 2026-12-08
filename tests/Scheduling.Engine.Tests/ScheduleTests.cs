using Scheduling;

namespace Scheduling.Tests;

public class ScheduleTests
{
    private static DateTime D(int day, int hour) => new(2027, 1, day, hour, 0, 0); // 2027-01-04 is a Monday

    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    private static Schedule NewSchedule(int resources = 2)
    {
        var s = new Schedule(WorkCalendar.Standard(), D(4, 8));
        for (var i = 0; i < resources; i++)
        {
            s.AddResource("R" + i);
        }

        return s;
    }

    [Fact]
    public void A_chain_runs_one_after_another_in_working_time()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(6));
        var b = s.AddEvent("b", 1, H(5));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();

        Assert.Equal((D(4, 8), D(4, 14)), (a.Start, a.End));
        Assert.Equal((D(4, 14), D(5, 10)), (b.Start, b.End)); // 3h Monday, 2h Tuesday
    }

    [Fact]
    public void Lag_is_working_time_and_the_latest_predecessor_wins()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(2));
        var b = s.AddEvent("b", 0, H(4), notBefore: D(4, 8));
        var c = s.AddEvent("c", 1, H(1));
        s.AddDependency(a.Id, c.Id, lag: H(8)); // a ends Mon 10:00, +8h -> Tue 09:00
        s.AddDependency(b.Id, c.Id);            // b ends Mon 12:00
        s.ScheduleAll();

        Assert.Equal(D(5, 9), c.Start);
    }

    [Fact]
    public void Moving_an_event_pushes_its_successors_and_reports_them()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 1, H(4));
        var unrelated = s.AddEvent("x", 1, H(1), notBefore: D(20, 8));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();

        var changed = s.Move(a.Id, D(6, 8), 1);

        Assert.Equal(1, a.ResourceId);
        Assert.Equal((D(6, 8), D(6, 12)), (a.Start, a.End));
        Assert.Equal((D(6, 12), D(6, 16)), (b.Start, b.End));
        Assert.Contains(a.Id, changed);
        Assert.Contains(b.Id, changed);
        Assert.DoesNotContain(unrelated.Id, changed);
        Assert.Equal(new[] { a, b, unrelated }, s.EventsOn(1));
        Assert.Empty(s.EventsOn(0));
    }

    [Fact]
    public void A_successor_dropped_before_its_predecessor_ends_waits_for_it()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(9));
        var b = s.AddEvent("b", 1, H(2));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();

        s.Move(b.Id, D(4, 9), 1);

        Assert.Equal(D(5, 8), b.Start); // a ends Monday 17:00
    }

    [Fact]
    public void Resizing_changes_the_end_and_pushes_successors()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(2));
        var b = s.AddEvent("b", 0, H(2));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();

        s.SetWork(a.Id, H(11));

        Assert.Equal(D(5, 10), a.End);
        Assert.Equal(D(5, 10), b.Start);
    }

    [Fact]
    public void Overlaps_on_one_resource_are_flagged_and_cleared_when_moved_apart()
    {
        var s = NewSchedule();
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 0, H(4), notBefore: D(4, 10));
        var c = s.AddEvent("c", 0, H(1), notBefore: D(4, 15));
        var other = s.AddEvent("d", 1, H(4));
        s.ScheduleAll();

        Assert.True(a.Conflict);
        Assert.True(b.Conflict);
        Assert.False(c.Conflict);
        Assert.False(other.Conflict); // same time, different resource
        Assert.Equal(2, s.ConflictCount);

        var changed = s.Move(b.Id, D(5, 8), 0);

        Assert.False(a.Conflict);
        Assert.False(b.Conflict);
        Assert.Contains(a.Id, changed); // its flag changed although it did not move
        Assert.Equal(0, s.ConflictCount);
    }

    [Fact]
    public void An_event_inside_a_long_one_is_a_conflict_for_both()
    {
        var s = NewSchedule(1);
        var longOne = s.AddEvent("long", 0, H(9));
        var mid = s.AddEvent("mid", 0, H(1), notBefore: D(4, 11));
        var later = s.AddEvent("later", 0, H(1), notBefore: D(4, 14));
        s.ScheduleAll();

        Assert.True(longOne.Conflict && mid.Conflict && later.Conflict);
    }

    [Fact]
    public void The_critical_path_is_the_longest_chain()
    {
        // start -> (long | short) -> end: the long branch is critical, the short one has slack.
        var s = NewSchedule(3);
        var start = s.AddEvent("start", 0, H(2));
        var longBranch = s.AddEvent("long", 1, H(9));
        var shortBranch = s.AddEvent("short", 2, H(3));
        var end = s.AddEvent("end", 0, H(2));
        s.AddDependency(start.Id, longBranch.Id);
        s.AddDependency(start.Id, shortBranch.Id);
        s.AddDependency(longBranch.Id, end.Id);
        s.AddDependency(shortBranch.Id, end.Id);
        s.ScheduleAll();
        s.ComputeCriticalPath();

        Assert.True(start.Critical);
        Assert.True(longBranch.Critical);
        Assert.True(end.Critical);
        Assert.False(shortBranch.Critical);
        Assert.Equal(H(6), shortBranch.Slack);
        Assert.Equal(s.ProjectEnd, end.End);
    }

    [Fact]
    public void A_dependency_cycle_is_reported_with_its_events()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(1));
        var b = s.AddEvent("b", 0, H(1));
        var c = s.AddEvent("c", 0, H(1));
        var free = s.AddEvent("free", 0, H(1));
        s.AddDependency(a.Id, b.Id);
        s.AddDependency(b.Id, c.Id);
        s.AddDependency(c.Id, a.Id);

        var ex = Assert.Throws<DependencyCycleException>(s.ScheduleAll);
        Assert.Equal(new[] { a.Id, b.Id, c.Id }, ex.EventIds);
        Assert.DoesNotContain(free.Id, ex.EventIds);
        Assert.Throws<ArgumentException>(() => s.AddDependency(a.Id, a.Id));
    }

    [Fact]
    public void The_window_query_finds_long_events_that_started_before_it()
    {
        var s = NewSchedule(1);
        var longOne = s.AddEvent("long", 0, H(45));                      // Mon 08 - Fri 17
        var before = s.AddEvent("before", 0, H(1), notBefore: D(4, 8));   // Mon 08-09
        var inside = s.AddEvent("inside", 0, H(1), notBefore: D(6, 10));  // Wed 10-11
        var after = s.AddEvent("after", 0, H(1), notBefore: D(7, 12));     // Thu 12-13
        s.ScheduleAll();

        var hits = new List<ScheduledEvent>();
        s.EventsInWindow(0, D(6, 8), D(6, 17), hits);

        Assert.Equal(new[] { longOne, inside }, hits.OrderBy(e => e.Id));
        Assert.DoesNotContain(before, hits);
        Assert.DoesNotContain(after, hits);
    }

    [Fact]
    public void The_window_query_agrees_with_a_full_scan_on_a_generated_project()
    {
        var s = DemoProject.Create(resources: 40, eventsPerResource: 20, seed: 7);
        var hits = new List<ScheduledEvent>();
        for (var day = 0; day < 80; day += 3)
        {
            var from = s.ProjectStart.AddDays(day).AddHours(1);
            var to = from.AddHours(30);
            for (var r = 0; r < s.Resources.Count; r++)
            {
                hits.Clear();
                s.EventsInWindow(r, from, to, hits);
                var expected = s.Events.Where(e => e.ResourceId == r && e.Start < to && e.End > from).Select(e => e.Id).OrderBy(i => i);
                Assert.Equal(expected, hits.Select(e => e.Id).OrderBy(i => i));
            }
        }
    }

    [Fact]
    public void An_incremental_move_ends_where_a_full_reschedule_would()
    {
        var incremental = DemoProject.Create(resources: 50, eventsPerResource: 20, seed: 3);
        var full = DemoProject.Create(resources: 50, eventsPerResource: 20, seed: 3);
        var moves = new[] { (12, 3, 7), (400, 9, 0), (13, 20, 41), (999, 1, 22) };

        foreach (var (id, days, resource) in moves)
        {
            var to = incremental.ProjectStart.AddDays(days);
            incremental.Move(id, to, resource);
            full.Move(id, to, resource);
        }

        full.ScheduleAll();
        for (var i = 0; i < full.Events.Count; i++)
        {
            var (a, b) = (incremental.Events[i], full.Events[i]);
            Assert.Equal((b.Start, b.End, b.ResourceId, b.Conflict), (a.Start, a.End, a.ResourceId, a.Conflict));
        }

        Assert.Equal(full.ConflictCount, incremental.ConflictCount);
        Assert.Equal(full.ProjectEnd, incremental.ProjectEnd);
    }

    [Fact]
    public void The_rules_project_has_every_rule_and_incremental_moves_match_a_full_reschedule()
    {
        var incremental = DemoProject.Create(resources: 40, eventsPerResource: 12, seed: 5, shifts: true, rules: true);
        var full = DemoProject.Create(resources: 40, eventsPerResource: 12, seed: 5, shifts: true, rules: true);
        var events = incremental.Events;
        Assert.Contains(events, e => e.AssignmentCount > 1 && e.EffortDriven);
        Assert.Contains(events, e => e.AssignmentCount > 1 && !e.EffortDriven);
        Assert.Contains(events, e => e.SegmentCount > 1);
        Assert.Contains(events, e => e.BufferBefore > TimeSpan.Zero && e.BufferAfter > TimeSpan.Zero);
        Assert.Contains(events, e => e.IsPinned);
        Assert.Contains(events, e => e.Deadline is not null);

        var rng = new Random(9);
        for (var step = 0; step < 120; step++)
        {
            var id = rng.Next(events.Count);
            var to = incremental.ProjectStart.AddDays(rng.Next(60)).AddHours(rng.Next(9));
            incremental.Move(id, to, events[id].ResourceId);
            full.Move(id, to, events[id].ResourceId);
        }

        full.ScheduleAll();
        for (var i = 0; i < events.Count; i++)
        {
            var (a, b) = (incremental.Events[i], full.Events[i]);
            Assert.Equal((b.Start, b.End, b.BufferStart, b.BufferEnd, b.Conflict, b.Lane), (a.Start, a.End, a.BufferStart, a.BufferEnd, a.Conflict, a.Lane));
            foreach (var x in b.Assignments)
            {
                Assert.Equal((b.LaneOn(x.ResourceId), b.ConflictOn(x.ResourceId)), (a.LaneOn(x.ResourceId), a.ConflictOn(x.ResourceId)));
            }
        }

        Assert.Equal(full.ConflictCount, incremental.ConflictCount);
    }

    [Fact]
    public void A_tracked_critical_path_matches_a_full_pass_after_every_move_and_resize()
    {
        // Crews on different calendars: moving an event to another resource changes its late start too.
        var tracked = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 11, shifts: true);
        var full = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 11, shifts: true);
        tracked.TrackCriticalPath = true;
        var rng = new Random(4);

        for (var step = 0; step < 300; step++)
        {
            var id = rng.Next(tracked.Events.Count);
            var before = tracked.Events.Select(e => e.Critical).ToArray();
            IReadOnlyCollection<int> reported;
            if (rng.Next(3) == 0)
            {
                var work = TimeSpan.FromMinutes(15 * (1 + rng.Next(80)));
                reported = tracked.SetWork(id, work);
                full.SetWork(id, work);
            }
            else
            {
                // Mostly small nudges, now and then far past the end (which moves the project end).
                var days = rng.Next(10) == 0 ? 120 + rng.Next(30) : rng.Next(60);
                var to = tracked.ProjectStart.AddDays(days).AddHours(rng.Next(9));
                var resource = rng.Next(tracked.Resources.Count);
                reported = tracked.Move(id, to, resource);
                full.Move(id, to, resource);
            }

            full.ComputeCriticalPath();
            for (var i = 0; i < full.Events.Count; i++)
            {
                var (a, b) = (tracked.Events[i], full.Events[i]);
                Assert.True(
                    (b.LateStart, b.Slack, b.Critical) == (a.LateStart, a.Slack, a.Critical),
                    $"step {step}, event {i}: tracked {a.LateStart:u} {a.Slack} {a.Critical}, full {b.LateStart:u} {b.Slack} {b.Critical}");
                if (before[i] != a.Critical)
                {
                    Assert.Contains(i, reported);
                }
            }
        }
    }

    [Fact]
    public void Overlapping_events_get_lanes_and_the_resource_counts_them()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4), notBefore: D(4, 8));   // Mon 08-12
        var b = s.AddEvent("b", 0, H(2), notBefore: D(4, 9));   // Mon 09-11, under a
        var c = s.AddEvent("c", 0, H(2), notBefore: D(4, 10));  // Mon 10-12, under a and b
        var d = s.AddEvent("d", 0, H(1), notBefore: D(4, 11));  // Mon 11-12: b has ended, its lane is free
        var alone = s.AddEvent("alone", 1, H(1));
        s.ScheduleAll();

        Assert.Equal((0, 1, 2, 1), (a.Lane, b.Lane, c.Lane, d.Lane));
        Assert.Equal(3, s.Resources[0].LaneCount);
        Assert.Equal((0, 1), (alone.Lane, s.Resources[1].LaneCount));

        var version = s.LayoutVersion;
        var changed = s.Move(c.Id, D(5, 8), 0);
        Assert.Equal(2, s.Resources[0].LaneCount);
        Assert.True(s.LayoutVersion > version);
        Assert.Equal(0, c.Lane);
        Assert.Contains(c.Id, changed);
    }

    [Fact]
    public void Lanes_never_hold_two_overlapping_events_after_moves()
    {
        var s = DemoProject.Create(resources: 20, eventsPerResource: 25, seed: 9);
        var rng = new Random(2);
        for (var step = 0; step < 100; step++)
        {
            s.Move(rng.Next(s.Events.Count), s.ProjectStart.AddDays(rng.Next(40)), rng.Next(20));
        }

        foreach (var r in s.Resources)
        {
            var events = s.EventsOn(r.Id);
            Assert.All(events, e => Assert.InRange(e.Lane, 0, r.LaneCount - 1));
            foreach (var lane in events.GroupBy(e => e.Lane))
            {
                var inLane = lane.OrderBy(e => e.Start).ToList();
                for (var i = 1; i < inLane.Count; i++)
                {
                    Assert.True(inLane[i].Start >= inLane[i - 1].End, $"{inLane[i - 1]} and {inLane[i]} share lane {lane.Key}");
                }
            }
        }
    }

    [Fact]
    public void Undoing_every_edit_gives_back_the_original_schedule_and_redo_replays_them()
    {
        var s = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 21);
        var original = Snapshot(s);
        var history = new EditHistory(s);
        var rng = new Random(8);
        for (var step = 0; step < 150; step++)
        {
            var id = LiveEvent(s, rng);
            switch (rng.Next(8))
            {
                case 0 or 1:
                    history.SetWork(id, TimeSpan.FromMinutes(15 * (1 + rng.Next(60))));
                    break;
                case 2:
                    history.RemoveEvent(id);
                    break;
                case 3:
                    history.AddEvent("new " + step, rng.Next(s.Resources.Count), TimeSpan.FromMinutes(15 * (1 + rng.Next(40))),
                        rng.Next(2) == 0 ? null : s.ProjectStart.AddDays(rng.Next(50)).AddHours(rng.Next(9)));
                    break;
                case 4:
                    history.Rename(id, "renamed " + step);
                    break;
                case 5:
                    // A bar's start moved, its end kept: new "not before" and new work, one undo.
                    var e = s.Events[id];
                    history.Update(id, e.Start.AddHours(rng.Next(5)), e.ResourceId, TimeSpan.FromMinutes(15 * (1 + rng.Next(30))));
                    break;
                default:
                    history.Move(id, s.ProjectStart.AddDays(rng.Next(50)).AddHours(rng.Next(9)), rng.Next(s.Resources.Count));
                    break;
            }
        }

        var edited = Snapshot(s);
        Assert.NotEqual(original, edited);

        while (history.CanUndo)
        {
            history.Undo();
        }

        Assert.Equal(original, Snapshot(s));
        Assert.Empty(history.Undo());

        while (history.CanRedo)
        {
            history.Redo();
        }

        Assert.Equal(edited, Snapshot(s));
    }

    [Fact]
    public void A_new_edit_after_an_undo_forgets_what_could_have_been_redone()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(2));
        s.ScheduleAll();
        var history = new EditHistory(s);

        history.Move(a.Id, D(5, 8), 1);
        Assert.Equal("Move a", history.NextUndo);
        history.Undo();
        Assert.Equal((0, D(4, 8), (DateTime?)null), (a.ResourceId, a.Start, a.NotBefore));
        Assert.True(history.CanRedo);

        history.SetWork(a.Id, H(3));
        Assert.False(history.CanRedo);
        Assert.Equal(D(4, 11), a.End);
    }

    /// <summary>Everything about the live events (removed slots are left out), their dependencies and the resources.</summary>
    private static string Snapshot(Schedule s) => string.Join(";", s.Events.Where(e => !e.IsRemoved).Select(e =>
            $"{e.Id},{e.Name},{e.ResourceId},{e.Start:O},{e.End:O},{e.Lane},{e.Conflict},{e.NotBefore:O},{e.Work}," +
            string.Join("/", s.PredecessorsOf(e.Id).Select(d => $"{d.From}+{d.Lag}").OrderBy(x => x, StringComparer.Ordinal))))
        + "|" + string.Join(",", s.Resources.Select(r => $"{r.LaneCount}:{r.ConflictCount}")) + "|" + s.ConflictCount + "|" + s.DependencyCount
        + "|" + s.EventCount + "|" + s.ProjectEnd.ToString("O");

    private static int LiveEvent(Schedule s, Random rng)
    {
        while (true)
        {
            var id = rng.Next(s.Events.Count);
            if (!s.Events[id].IsRemoved)
            {
                return id;
            }
        }
    }

    [Fact]
    public void Adding_removing_and_renaming_undo_and_redo_to_the_exact_schedule()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 0, H(2));
        var c = s.AddEvent("c", 1, H(3));
        s.AddDependency(a.Id, b.Id);
        s.AddDependency(b.Id, c.Id, lag: H(1));
        s.ScheduleAll();
        var original = Snapshot(s);
        var history = new EditHistory(s);

        // Removing b: c no longer waits (it starts at the project start), and b's slot stays.
        history.RemoveEvent(b.Id);
        Assert.True(b.IsRemoved);
        Assert.Equal((3, 2), (s.Events.Count, s.EventCount));
        Assert.Equal(0, s.DependencyCount);
        Assert.Equal(D(4, 8), c.Start);
        Assert.DoesNotContain(b, s.EventsOn(0));
        Assert.Empty(s.PredecessorsOf(c.Id));
        Assert.Equal("Delete b", history.NextUndo);
        Assert.Throws<InvalidOperationException>(() => s.Move(b.Id, null, 0));

        history.Undo();
        Assert.Equal(original, Snapshot(s));
        Assert.False(b.IsRemoved);

        // Adding: scheduled at once, on top of a (an overlap), and an undo removes it again.
        var added = history.AddEvent("d", 0, H(2), notBefore: D(4, 9));
        Assert.Equal(3, added.Id);
        Assert.Equal((D(4, 9), D(4, 11)), (added.Start, added.End));
        Assert.True(added.Conflict && a.Conflict);
        Assert.Equal(2, s.Resources[0].ConflictCount);
        var withD = Snapshot(s);
        history.Undo();
        Assert.True(added.IsRemoved);
        Assert.Equal(original, Snapshot(s));
        history.Redo();
        Assert.False(added.IsRemoved);
        Assert.Equal(withD, Snapshot(s));

        history.Rename(added.Id, "Delivery");
        Assert.Equal("Delivery", added.Name);
        history.Undo();
        Assert.Equal("d", added.Name);
        Assert.Equal(withD, Snapshot(s));
        history.Redo();
        var renamed = Snapshot(s);

        // Back to the start, and forward to the end again.
        while (history.CanUndo)
        {
            history.Undo();
        }

        Assert.Equal(original, Snapshot(s));
        Assert.Equal(4, s.Events.Count); // d's slot is still there, removed
        while (history.CanRedo)
        {
            history.Redo();
        }

        Assert.Equal(renamed, Snapshot(s));
    }

    [Fact]
    public void Moving_the_start_keeps_the_end_where_the_calendar_allows()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(8)); // Mon 08-16
        s.ScheduleAll();
        var history = new EditHistory(s);

        // The start to 12:00, the end kept at 16:00: not before 12:00 and 4 h of work, one undo.
        var end = a.End;
        history.Update(a.Id, D(4, 12), 0, s.CalendarOf(a).WorkBetween(D(4, 12), end), "Resize start of a");
        Assert.Equal((D(4, 12), end, H(4)), (a.Start, a.End, a.Work));
        history.Undo();
        Assert.Equal((D(4, 8), end, H(8), (DateTime?)null), (a.Start, a.End, a.Work, a.NotBefore));
    }

    [Fact]
    public void Removing_and_adding_keep_lanes_conflicts_and_the_tracked_critical_path_equal_to_a_full_pass()
    {
        var tracked = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 17, shifts: true);
        var full = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 17, shifts: true);
        tracked.TrackCriticalPath = true;
        var rng = new Random(6);

        for (var step = 0; step < 300; step++)
        {
            var id = LiveEvent(tracked, rng);
            var before = tracked.Events.Select(e => e.Critical).ToArray();
            IReadOnlyCollection<int> reported;
            switch (rng.Next(6))
            {
                case 0:
                    reported = tracked.RemoveEvent(id);
                    full.RemoveEvent(id);
                    break;
                case 1:
                {
                    var resource = rng.Next(tracked.Resources.Count);
                    var work = TimeSpan.FromMinutes(15 * (1 + rng.Next(60)));
                    var notBefore = rng.Next(3) == 0 ? (DateTime?)null : tracked.ProjectStart.AddDays(rng.Next(70)).AddHours(rng.Next(9));
                    var e = tracked.AddEvent("new", resource, work, notBefore);
                    full.AddEvent("new", resource, work, notBefore);
                    reported = tracked.Reschedule(e.Id);
                    full.Reschedule(e.Id);
                    break;
                }

                case 2:
                {
                    var work = TimeSpan.FromMinutes(15 * (1 + rng.Next(80)));
                    reported = tracked.SetWork(id, work);
                    full.SetWork(id, work);
                    break;
                }

                case 3 when tracked.PredecessorsOf(id).Count > 0:
                {
                    var from = tracked.PredecessorsOf(id)[0].From;
                    reported = tracked.RemoveDependency(from, id);
                    full.RemoveDependency(from, id);
                    break;
                }

                default:
                {
                    var days = rng.Next(10) == 0 ? 120 + rng.Next(30) : rng.Next(60);
                    var to = tracked.ProjectStart.AddDays(days).AddHours(rng.Next(9));
                    var resource = rng.Next(tracked.Resources.Count);
                    reported = tracked.Move(id, to, resource);
                    full.Move(id, to, resource);
                    break;
                }
            }

            full.ScheduleAll();
            full.ComputeCriticalPath();
            Assert.Equal(full.ConflictCount, tracked.ConflictCount);
            Assert.Equal(full.ProjectEnd, tracked.ProjectEnd);
            Assert.Equal(full.EventCount, tracked.EventCount);
            Assert.Equal(full.Resources.Select(r => (r.LaneCount, r.ConflictCount)), tracked.Resources.Select(r => (r.LaneCount, r.ConflictCount)));
            for (var i = 0; i < full.Events.Count; i++)
            {
                var (a, b) = (tracked.Events[i], full.Events[i]);
                Assert.Equal(b.IsRemoved, a.IsRemoved);
                if (a.IsRemoved)
                {
                    Assert.False(a.Critical || a.Conflict);
                    continue;
                }

                Assert.True(
                    (b.Start, b.End, b.Lane, b.Conflict) == (a.Start, a.End, a.Lane, a.Conflict),
                    $"step {step}, event {i}: tracked {a}, lane {a.Lane}, full {b}, lane {b.Lane}");
                Assert.True(
                    (b.LateStart, b.Slack, b.Critical) == (a.LateStart, a.Slack, a.Critical),
                    $"step {step}, event {i}: tracked {a.LateStart:u} {a.Slack} {a.Critical}, full {b.LateStart:u} {b.Slack} {b.Critical}");
                if (i < before.Length && before[i] != a.Critical)
                {
                    Assert.Contains(i, reported);
                }
            }

            foreach (var r in tracked.Resources)
            {
                Assert.All(tracked.EventsOn(r.Id), e => Assert.False(e.IsRemoved));
            }
        }
    }

    [Fact]
    public void A_resource_on_its_own_calendar_counts_work_and_lag_in_it()
    {
        var s = NewSchedule(1);
        var night = s.AddResource("night", new WorkCalendar(TimeSpan.FromHours(18), TimeSpan.FromHours(23), DayOfWeek.Monday, DayOfWeek.Tuesday));
        var day = s.AddEvent("day", 0, H(4));            // Mon 08-12 on the standard calendar
        var late = s.AddEvent("late", night.Id, H(7));   // waits for day; Mon 18-23, then Tue 18-20
        s.AddDependency(day.Id, late.Id, lag: H(1));     // the lag is the night crew's hour: Mon 18-19
        s.ScheduleAll();

        Assert.Equal((D(4, 19), D(5, 21)), (late.Start, late.End));

        // Moved to the day crew, the same work takes the day calendar's hours.
        s.Move(late.Id, null, 0);
        Assert.Equal((D(4, 13), D(5, 11)), (late.Start, late.End));
    }

    [Fact]
    public void Levelling_removes_every_overlap_and_keeps_every_dependency()
    {
        var s = DemoProject.Create(resources: 40, eventsPerResource: 20, seed: 13, shifts: true);
        Assert.True(s.ConflictCount > 0);
        var endBefore = s.ProjectEnd;

        var delayed = s.Level();

        Assert.NotEmpty(delayed);
        Assert.Equal(0, s.ConflictCount);
        Assert.All(s.Resources, r => Assert.Equal(1, r.LaneCount));
        foreach (var e in s.Events)
        {
            foreach (var d in s.SuccessorsOf(e.Id))
            {
                Assert.True(s.Events[d.To].Start >= e.End, $"{s.Events[d.To]} starts before {e} ends");
            }
        }

        Assert.True(s.ProjectEnd >= endBefore);

        // It is stored as inputs: rescheduling from scratch gives the same, and levelling again does nothing.
        var levelled = s.Events.Select(e => (e.Start, e.End)).ToArray();
        s.ScheduleAll();
        Assert.Equal(levelled, s.Events.Select(e => (e.Start, e.End)));
        Assert.Empty(s.Level());
    }

    [Fact]
    public void Levelling_is_one_undo()
    {
        var s = DemoProject.Create(resources: 20, eventsPerResource: 20, seed: 4);
        var original = Snapshot(s);
        var history = new EditHistory(s);

        history.Level();
        Assert.Equal(0, s.ConflictCount);
        Assert.Equal("Level resources", history.NextUndo);
        var levelled = Snapshot(s);

        history.Undo();
        Assert.Equal(original, Snapshot(s));
        history.Redo();
        Assert.Equal(levelled, Snapshot(s));
    }

    [Fact]
    public void The_demo_project_is_the_same_every_time()
    {
        var a = DemoProject.Create(100, 20, seed: 5);
        var b = DemoProject.Create(100, 20, seed: 5);

        Assert.Equal(2000, a.Events.Count);
        Assert.Equal(1500, a.DependencyCount);
        Assert.Equal(a.Events.Select(e => (e.ResourceId, e.Start, e.End)), b.Events.Select(e => (e.ResourceId, e.Start, e.End)));
    }
}
