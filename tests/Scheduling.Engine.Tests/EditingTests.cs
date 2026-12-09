using Scheduling;

namespace Scheduling.Tests;

/// <summary>0.4: batches, dependency edits with undo, progress, milestones and the change log.</summary>
public class EditingTests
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

    /// <summary>Every input and result of the live events, their dependencies with lags, and the resources.</summary>
    private static string Snapshot(Schedule s) => string.Join(";", s.Events.Where(e => !e.IsRemoved).Select(e =>
            $"{e.Id},{e.Name},{e.ResourceId},{e.Start:O},{e.End:O},{e.Lane},{e.Conflict},{e.NotBefore:O},{e.Work},{e.PercentDone}," +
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

    // ---- batches -----------------------------------------------------------------------------------

    [Fact]
    public void A_batch_is_one_undo_step_and_nested_batches_join_it()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 1, H(2));
        s.ScheduleAll();
        var original = Snapshot(s);
        var history = new EditHistory(s);
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;

        using (history.Batch("Move two"))
        {
            history.Move(a.Id, D(5, 8), 1);
            using (history.Batch("ignored inner label"))
            {
                history.SetWork(b.Id, H(3));
                history.Rename(b.Id, "bee");
            }

            Assert.False(history.CanUndo);
            Assert.Throws<InvalidOperationException>(() => history.Undo());
        }

        Assert.Single(sets);
        Assert.Equal(new[] { a.Id, b.Id }, sets[0].EventsUpdated);
        Assert.Equal("Move two", history.NextUndo);
        var edited = Snapshot(s);

        history.Undo();
        Assert.Equal(original, Snapshot(s));
        Assert.False(history.CanUndo);
        Assert.Equal(2, sets.Count);
        history.Redo();
        Assert.Equal(edited, Snapshot(s));

        // An empty batch leaves no step and raises nothing.
        history.Batch("nothing", () => { });
        Assert.Equal("Move two", history.NextUndo);
        Assert.Equal(3, sets.Count);

        // The history list: labels newest first, both ways.
        history.Rename(a.Id, "ay");
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(history.NextUndo, history.UndoLabel(0));
        Assert.Equal("Move two", history.UndoLabel(1));
        history.Undo();
        history.Undo();
        Assert.Equal(0, history.UndoCount);
        Assert.Equal(2, history.RedoCount);
        Assert.Equal("Move two", history.RedoLabel(0));
        Assert.Equal(history.NextRedo, history.RedoLabel(0));
    }

    [Fact]
    public void JoinLast_makes_an_edit_and_its_fix_one_step_even_at_the_limit()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));
        s.ScheduleAll();
        var history = new EditHistory(s, 2);
        history.Rename(a.Id, "one");
        var before = Snapshot(s);
        history.SetWork(a.Id, H(6));
        var recorded = history.Recorded;
        history.Rename(a.Id, "fixed");
        Assert.Equal(recorded + 1, history.Recorded);
        Assert.Equal(2, history.UndoCount);       // at the limit: the oldest step was dropped
        history.JoinLast(2, "Resize a (fix)");
        Assert.Equal(1, history.UndoCount);
        Assert.Equal("Resize a (fix)", history.NextUndo);
        history.Undo();
        Assert.Equal(before, Snapshot(s));
        history.Redo();
        Assert.Equal("fixed", s.Events[a.Id].Name);
        history.JoinLast(5, "too many");
        Assert.Equal("Resize a (fix)", history.NextUndo);
    }

    // ---- dependencies --------------------------------------------------------------------------------

    [Fact]
    public void Links_and_lags_are_undoable_and_a_loop_is_refused()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 1, H(2));
        var c = s.AddEvent("c", 1, H(2), notBefore: D(4, 8));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();
        var original = Snapshot(s);
        var history = new EditHistory(s);

        history.AddDependency(b.Id, c.Id, H(1));
        Assert.Equal(D(4, 15), c.Start); // b ends Mon 14:00, plus an hour of lag
        Assert.StartsWith("Link b", history.NextUndo);

        // c -> a would close a -> b -> c -> a.
        var ex = Assert.Throws<DependencyCycleException>(() => history.AddDependency(c.Id, a.Id));
        Assert.Equal(new[] { c.Id, a.Id, b.Id }, ex.EventIds);
        Assert.Equal(2, s.DependencyCount);
        Assert.False(s.TryAddDependency(c.Id, a.Id, TimeSpan.Zero, out var cycle));
        Assert.Equal(new[] { c.Id, a.Id, b.Id }, cycle);
        Assert.Throws<InvalidOperationException>(() => history.AddDependency(a.Id, b.Id));

        history.SetLag(b.Id, c.Id, H(2));
        Assert.Equal(D(4, 16), c.Start);
        Assert.Equal(H(2), s.LagOf(b.Id, c.Id));
        history.RemoveDependency(a.Id, b.Id);
        Assert.Equal(D(4, 8), b.Start);
        Assert.Null(s.LagOf(a.Id, b.Id));

        history.Undo();
        Assert.Equal(D(4, 12), b.Start);
        history.Undo();
        Assert.Equal(H(1), s.LagOf(b.Id, c.Id));
        history.Undo();
        Assert.Equal(original, Snapshot(s));
    }

    [Fact]
    public void TryAddDependency_agrees_with_the_cycle_exception_on_random_graphs()
    {
        var rng = new Random(11);
        for (var round = 0; round < 200; round++)
        {
            var n = 3 + rng.Next(10);
            var edges = new List<(int, int)>();
            // An acyclic start: edges only forward in a random order of the events.
            var order = Enumerable.Range(0, n).OrderBy(_ => rng.Next()).ToArray();
            for (var k = 0; k < n + rng.Next(2 * n); k++)
            {
                var i = rng.Next(n);
                var j = rng.Next(n);
                if (i < j)
                {
                    edges.Add((order[i], order[j]));
                }
            }

            Schedule Build()
            {
                var s = NewSchedule(1);
                for (var i = 0; i < n; i++)
                {
                    s.AddEvent("e" + i, 0, H(1));
                }

                foreach (var (f, t) in edges)
                {
                    s.AddDependency(f, t);
                }

                return s;
            }

            var tried = Build();
            if (rng.Next(2) == 0)
            {
                tried.ScheduleAll(); // with a current order, and without one
            }

            var from = rng.Next(n);
            var to = rng.Next(n);
            var count = tried.DependencyCount;
            var added = tried.TryAddDependency(from, to, TimeSpan.Zero, out var cycle);

            var reference = Build();
            var loops = from == to;
            if (!loops)
            {
                reference.AddDependency(from, to);
                try
                {
                    reference.ScheduleAll();
                }
                catch (DependencyCycleException)
                {
                    loops = true;
                }
            }

            Assert.Equal(!loops, added);
            Assert.Equal(added ? count + 1 : count, tried.DependencyCount);
            if (!added)
            {
                // The loop it names is real: from -> to, then edges back round to from.
                Assert.Equal(from, cycle[0]);
                for (var i = 1; i < cycle.Length; i++)
                {
                    Assert.NotNull(i == 1 ? (TimeSpan?)TimeSpan.Zero : tried.LagOf(cycle[i - 1], cycle[i]));
                }

                Assert.NotNull(cycle.Length == 1 ? TimeSpan.Zero : tried.LagOf(cycle[^1], from));
            }
            else
            {
                Assert.Empty(cycle);
                tried.ScheduleAll(); // no exception
            }
        }
    }

    // ---- progress and milestones -----------------------------------------------------------------------

    [Fact]
    public void Progress_is_clamped_undoable_and_moves_nothing()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(4));
        s.ScheduleAll();
        var history = new EditHistory(s);
        var (start, end) = (a.Start, a.End);

        history.SetPercentDone(a.Id, 0.6);
        Assert.Equal(0.6, a.PercentDone);
        Assert.Equal((start, end), (a.Start, a.End));
        history.SetPercentDone(a.Id, 7);
        Assert.Equal(1, a.PercentDone);
        s.SetPercentDone(a.Id, double.NaN);
        Assert.Equal(0, a.PercentDone);
        s.SetPercentDone(a.Id, 1);
        history.Undo();
        Assert.Equal(0.6, a.PercentDone);
        history.Undo();
        Assert.Equal(0, a.PercentDone);
    }

    [Fact]
    public void A_milestone_is_an_instant_that_overlaps_nothing()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(9));                  // Mon 08-17
        var ship = s.AddEvent("ship", 0, TimeSpan.Zero);   // waits for a: Mon 17:00, not Tue 08:00
        var b = s.AddEvent("b", 0, H(2));
        var inside = s.AddEvent("check", 0, TimeSpan.Zero, notBefore: D(4, 10)); // inside a
        s.AddDependency(a.Id, ship.Id);
        s.AddDependency(ship.Id, b.Id);
        s.ScheduleAll();

        Assert.True(ship.IsMilestone);
        Assert.Equal((D(4, 17), D(4, 17)), (ship.Start, ship.End));
        Assert.Equal(D(5, 8), b.Start);
        Assert.Equal((D(4, 10), D(4, 10)), (inside.Start, inside.End));
        Assert.False(inside.Conflict || a.Conflict || ship.Conflict);
        Assert.Equal(0, s.ConflictCount);
        Assert.Equal(1, s.Resources[0].LaneCount);

        // The critical path runs through it as a node of no length.
        s.ComputeCriticalPath();
        Assert.True(a.Critical && ship.Critical && b.Critical);
        Assert.Equal(TimeSpan.Zero, ship.Slack);

        // On a weekend "not before", it goes to the next working morning.
        s.Move(inside.Id, D(9, 12), 0); // Saturday
        Assert.Equal(D(11, 8), inside.Start);

        // Levelling leaves it alone, and the window query finds it.
        Assert.Empty(s.Level());
        var hits = new List<ScheduledEvent>();
        s.EventsInWindow(0, D(4, 17), D(4, 18), hits);
        Assert.Contains(ship, hits);

        // Work can go to zero and back.
        s.SetWork(b.Id, TimeSpan.Zero);
        Assert.Equal(b.Start, b.End);
        s.SetWork(b.Id, H(1));
        Assert.Equal(b.Start + H(1), b.End);
    }

    [Fact]
    public void Milestones_keep_incremental_results_equal_to_a_full_pass()
    {
        var tracked = DemoProject.Create(resources: 20, eventsPerResource: 12, seed: 23, shifts: true);
        var full = DemoProject.Create(resources: 20, eventsPerResource: 12, seed: 23, shifts: true);
        tracked.TrackCriticalPath = true;
        var rng = new Random(9);
        for (var step = 0; step < 250; step++)
        {
            var id = LiveEvent(tracked, rng);
            switch (rng.Next(4))
            {
                case 0:
                {
                    var work = rng.Next(3) == 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(15 * (1 + rng.Next(40)));
                    tracked.SetWork(id, work);
                    full.SetWork(id, work);
                    break;
                }

                case 1:
                {
                    var resource = rng.Next(tracked.Resources.Count);
                    var notBefore = tracked.ProjectStart.AddDays(rng.Next(60)).AddHours(rng.Next(24));
                    var e = tracked.AddEvent("m", resource, TimeSpan.Zero, notBefore);
                    full.AddEvent("m", resource, TimeSpan.Zero, notBefore);
                    tracked.Reschedule(e.Id);
                    break;
                }

                default:
                {
                    var to = tracked.ProjectStart.AddDays(rng.Next(60)).AddHours(rng.Next(24));
                    var resource = rng.Next(tracked.Resources.Count);
                    tracked.Move(id, to, resource);
                    full.Move(id, to, resource);
                    break;
                }
            }

            full.ScheduleAll();
            full.ComputeCriticalPath();
            Assert.Equal(full.ConflictCount, tracked.ConflictCount);
            Assert.Equal(full.ProjectEnd, tracked.ProjectEnd);
            for (var i = 0; i < full.Events.Count; i++)
            {
                var (a, b) = (tracked.Events[i], full.Events[i]);
                Assert.True(
                    (b.Start, b.End, b.Lane, b.Conflict, b.Critical) == (a.Start, a.End, a.Lane, a.Conflict, a.Critical),
                    $"step {step}, event {i}: tracked {a} lane {a.Lane} {a.Critical}, full {b} lane {b.Lane} {b.Critical}");
            }
        }

        var levelled = tracked.Level();
        Assert.Equal(0, tracked.ConflictCount);
        Assert.DoesNotContain(levelled, id => tracked.Events[id].IsMilestone);
    }

    [Fact]
    public void MoveMany_is_one_propagation_one_undo_and_matches_moving_one_at_a_time()
    {
        var many = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 41, shifts: true);
        var single = DemoProject.Create(resources: 30, eventsPerResource: 12, seed: 41, shifts: true);
        many.TrackCriticalPath = true;
        single.TrackCriticalPath = true;
        var original = Snapshot(many);
        var history = new EditHistory(many);
        var rng = new Random(12);
        var ids = Enumerable.Range(0, 60).Select(_ => rng.Next(many.Events.Count)).Distinct().ToList();
        var moves = ids.Select(i => (i, (DateTime?)many.Events[i].Start.AddHours(13), Math.Min(many.Events[i].ResourceId + 1, many.Resources.Count - 1))).ToList();
        var sets = new List<ChangeSet>();
        many.Changed += sets.Add;

        var changed = history.MoveMany(moves);
        foreach (var (id, notBefore, resource) in moves)
        {
            single.Move(id, notBefore, resource);
        }

        Assert.Single(sets);
        Assert.Equal(Snapshot(single), Snapshot(many));
        Assert.Superset(new HashSet<int>(changed.Where(id => ids.Contains(id))), new HashSet<int>(sets[0].EventsUpdated));
        many.ComputeCriticalPath();
        single.ComputeCriticalPath();
        Assert.Equal(single.Events.Select(e => e.Critical), many.Events.Select(e => e.Critical));

        history.Undo();
        Assert.Equal(original, Snapshot(many));
        Assert.False(history.CanUndo);
        Assert.Throws<ArgumentException>(() => history.MoveMany(new[] { (ids[0], (DateTime?)null, 0), (ids[0], (DateTime?)null, 1) }));
    }

    // ---- undo of everything, and the change log ---------------------------------------------------------

    /// <summary>One random edit through the history: any kind, a batch of several, an undo or a redo.</summary>
    private static void RandomEdit(Schedule s, EditHistory history, Random rng, int step, bool allowSteps)
    {
        var id = LiveEvent(s, rng);
        var e = s.Events[id];
        switch (rng.Next(allowSteps ? 15 : 13))
        {
            case 0:
                history.SetWork(id, rng.Next(4) == 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(15 * (1 + rng.Next(60))));
                break;
            case 1:
                history.RemoveEvent(id);
                break;
            case 2:
                history.AddEvent("new " + step, rng.Next(s.Resources.Count), rng.Next(3) == 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(15 * (1 + rng.Next(40))),
                    rng.Next(2) == 0 ? null : s.ProjectStart.AddDays(rng.Next(50)).AddHours(rng.Next(9)));
                break;
            case 3:
                history.Rename(id, "renamed " + step);
                break;
            case 4:
                history.Update(id, e.Start.AddHours(rng.Next(5)), e.ResourceId, TimeSpan.FromMinutes(15 * rng.Next(30)));
                break;
            case 5:
                history.SetPercentDone(id, rng.Next(21) * 0.05);
                break;
            case 6:
            {
                var to = LiveEvent(s, rng);
                if (to != id && s.LagOf(id, to) is null && s.CycleIfLinked(id, to).Length == 0)
                {
                    history.AddDependency(id, to, TimeSpan.FromHours(rng.Next(3)));
                }

                break;
            }

            case 7 when s.PredecessorsOf(id).Count > 0:
                history.RemoveDependency(s.PredecessorsOf(id)[0].From, id);
                break;
            case 8 when s.SuccessorsOf(id).Count > 0:
                history.SetLag(id, s.SuccessorsOf(id)[0].To, TimeSpan.FromHours(rng.Next(6)));
                break;
            case 9 or 10:
                using (history.Batch("batch " + step))
                {
                    for (var k = 0; k < 2 + rng.Next(3); k++)
                    {
                        RandomEdit(s, history, rng, step * 100 + k, allowSteps: false);
                    }
                }

                break;
            case 11:
            {
                // A group drag: several distinct events, each shifted and maybe onto another row.
                var shift = TimeSpan.FromHours(rng.Next(-6, 30));
                var rows = rng.Next(-1, 2);
                var ids = Enumerable.Range(0, 2 + rng.Next(6)).Select(_ => LiveEvent(s, rng)).Distinct().ToList();
                history.MoveMany(ids.Select(i => (i, (DateTime?)(s.Events[i].Start + shift), Math.Clamp(s.Events[i].ResourceId + rows, 0, s.Resources.Count - 1))));
                break;
            }

            case 13 when history.CanUndo:
                history.Undo();
                break;
            case 14 when history.CanRedo:
                history.Redo();
                break;
            default:
                history.Move(id, rng.Next(5) == 0 ? null : s.ProjectStart.AddDays(rng.Next(50)).AddHours(rng.Next(9)), rng.Next(s.Resources.Count));
                break;
        }
    }

    [Fact]
    public void Undoing_random_edits_with_links_lags_progress_milestones_and_batches_gives_back_the_original()
    {
        var s = DemoProject.Create(resources: 25, eventsPerResource: 12, seed: 31, shifts: true);
        s.TrackCriticalPath = true;
        var original = Snapshot(s);
        var history = new EditHistory(s);
        var rng = new Random(4);
        for (var step = 0; step < 250; step++)
        {
            RandomEdit(s, history, rng, step, allowSteps: false);
        }

        var edited = Snapshot(s);
        Assert.NotEqual(original, edited);

        while (history.CanUndo)
        {
            history.Undo();
        }

        Assert.Equal(original, Snapshot(s));
        while (history.CanRedo)
        {
            history.Redo();
        }

        Assert.Equal(edited, Snapshot(s));

        // And what is now on screen is what a full pass would give.
        var incremental = s.Events.Select(e => (e.Start, e.End, e.Lane, e.Conflict, e.Critical)).ToArray();
        s.ScheduleAll();
        s.ComputeCriticalPath();
        Assert.Equal(incremental, s.Events.Select(e => (e.Start, e.End, e.Lane, e.Conflict, e.Critical)).ToArray());
    }

    [Fact]
    public void Replaying_the_change_log_on_a_copy_gives_the_same_schedule()
    {
        var s = DemoProject.Create(resources: 20, eventsPerResource: 12, seed: 41, shifts: true);
        var copy = DemoProject.Create(resources: 20, eventsPerResource: 12, seed: 41, shifts: true);
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        var history = new EditHistory(s);
        var rng = new Random(17);
        long revision = s.Revision;
        for (var step = 0; step < 300; step++)
        {
            var before = sets.Count;
            RandomEdit(s, history, rng, step, allowSteps: true);
            Assert.True(sets.Count - before <= 1, "one change set per edit, batch, undo or redo");
            foreach (var set in sets.Skip(before))
            {
                Assert.True(set.Revision > revision);
                revision = set.Revision;
                Apply(s, copy, set);
            }

            if (step % 25 == 24)
            {
                copy.ScheduleAll();
                Assert.Equal(Snapshot(s), Snapshot(copy));
            }
        }

        copy.ScheduleAll();
        Assert.Equal(Snapshot(s), Snapshot(copy));
        Assert.Contains(sets, x => x.DependenciesAdded.Count > 0);
        Assert.Contains(sets, x => x.DependenciesRemoved.Count > 0);
        Assert.Contains(sets, x => x.DependenciesUpdated.Count > 0);
        Assert.Contains(sets, x => x.EventsAdded.Count > 0);
        Assert.Contains(sets, x => x.EventsRemoved.Count > 0);
    }

    /// <summary>Applies one change set from <paramref name="source"/> to <paramref name="copy"/>: inputs only, as a remote copy would.</summary>
    private static void Apply(Schedule source, Schedule copy, ChangeSet set)
    {
        foreach (var (from, to) in set.DependenciesRemoved)
        {
            if (!copy.Events[from].IsRemoved && !copy.Events[to].IsRemoved && copy.LagOf(from, to) is not null)
            {
                copy.RemoveDependency(from, to);
            }
        }

        foreach (var id in set.EventsRemoved)
        {
            copy.RemoveEvent(id);
        }

        foreach (var id in set.EventsAdded)
        {
            var e = source.Events[id];
            if (id >= copy.Events.Count)
            {
                Assert.Equal(id, copy.Events.Count);
                copy.AddEvent(e.Name, e.ResourceId, e.Work, e.NotBefore);
            }
            else
            {
                copy.RestoreEvent(id, Array.Empty<Dependency>());
            }
        }

        foreach (var id in set.EventsAdded.Concat(set.EventsUpdated))
        {
            var e = source.Events[id];
            copy.SetInputs(id, e.ResourceId, e.Work, e.NotBefore);
            if (copy.Events[id].Name != e.Name)
            {
                copy.Rename(id, e.Name);
            }

            copy.SetPercentDone(id, e.PercentDone);
        }

        foreach (var (from, to) in set.DependenciesAdded)
        {
            copy.AddDependency(from, to, source.LagOf(from, to)!.Value);
        }

        foreach (var (from, to) in set.DependenciesUpdated)
        {
            copy.SetLag(from, to, source.LagOf(from, to)!.Value);
        }
    }

    [Fact]
    public void Nobody_listening_costs_no_change_sets_but_the_revision_still_moves()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(1));
        s.ScheduleAll();
        var r = s.Revision;
        s.Move(a.Id, D(5, 8), 0);
        Assert.True(s.Revision > r);
    }
}
