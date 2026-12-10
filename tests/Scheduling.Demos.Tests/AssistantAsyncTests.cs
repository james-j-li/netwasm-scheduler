using Scheduling.Assistant;
using Scheduling.Timeline;
using static Scheduling.Demos.Tests.AssistantQueryTests;

namespace Scheduling.Demos.Tests;

// The 20,000-event runs here are timed (queries) or heavy (proposals): not side by side.
/// <summary>
/// 0.9.1: the asynchronous proposals (a slice a frame) give the same proposal as the one-piece forms; the engine's stepped
/// passes (copy, full reschedule, critical path, levelling) give the same schedule as theirs; cancel, restart, InvokeAsync,
/// a levelling accepted as its result, and ghosts drawn only near the screen.
/// </summary>
[Collection("assistant 20,000")]
public class AssistantAsyncTests
{
    // Slack only where both sides worked the critical path out (it is not kept current otherwise).
    private static string State(Schedule s, bool slack = true) => string.Join("\n", s.Events.Select(e => e.IsRemoved ? "x" + e.Id
        : $"{e.Id} {e.Name} r{e.ResourceId} {e.Start:s} {e.End:s} w{e.Work} c{e.Constraint}{e.ConstraintDate:s} p{e.PinnedStart:s} l{e.Lane} k{e.Conflict} s{(slack ? e.Slack : default)} "
          + string.Join(",", s.PredecessorsOf(e.Id).Select(d => d.From + ":" + d.Lag + d.Type)) + " a" + string.Join(",", e.Assignments.Select(a => a.ResourceId + "/" + a.Units))))
        + $"\nend {s.ProjectEnd:s} conflicts {s.ConflictCount}";

    private static Schedule Drained(Schedule s)
    {
        var box = new Stepped<Schedule>();
        var last = -1.0;
        foreach (var f in s.CopySteps(box))
        {
            Assert.InRange(f, last, 1);
            last = f;
        }

        return box.Value!;
    }

    // Two equal schedules: one for each form, so the ids (p1, p2...) and the state they start from are the same.
    private static (Schedule, Schedule) Twins(int seed, int events = 50, int resources = 4)
    {
        var a = Random(seed, events, resources);
        var b = Random(seed, events, resources);
        var rng = new Random(seed * 7);
        var ha = new EditHistory(a);
        var hb = new EditHistory(b);
        for (var i = 0; i < 6; i++)
        {
            var state = rng.Next();
            RandomEdit(a, ha, new Random(state));
            RandomEdit(b, hb, new Random(state));
        }

        Assert.Equal(State(a), State(b));
        return (a, b);
    }

    private static string Text(Proposal p) => string.Join("\n",
        new[] { p.Id, p.Kind.ToString(), p.Label, p.Summary, p.Refused + " " + p.Reason, $"{p.EndBefore:s} {p.EndAfter:s}" }
            .Concat(p.Changes.Select(c => $"{c.EventId} {c.Name} {c.Kind} {c.KnockOn} {c.Before?.Start:s} {c.Before?.End:s} {c.Before?.ResourceId} {c.After?.Start:s} {c.After?.End:s} {c.After?.ResourceId}"))
            .Concat(p.Removes.Select(c => "- " + c.Key + " " + c.Reason))
            .Concat(p.Creates.Select(c => "+ " + c.Key + " " + c.Reason)));

    [Fact]
    public void The_stepped_engine_passes_give_the_same_schedule()
    {
        for (var seed = 1; seed <= 40; seed++)
        {
            var s = Random(seed, 80, 5);
            var h = new EditHistory(s);
            var rng = new Random(seed);
            for (var i = 0; i < 8; i++)
            {
                RandomEdit(s, h, rng);
            }

            s.TrackCriticalPath = seed % 2 == 0;
            Assert.Equal(State(s.Copy()), State(Drained(s)));

            // Levelling, with each option.
            var options = new LevelOptions
            {
                From = seed % 3 == 0 ? Monday.AddDays(rng.Next(5)) : null,
                To = seed % 4 == 0 ? Monday.AddDays(10 + rng.Next(10)) : null,
                Resources = seed % 5 == 0 ? new[] { 0, 2 } : null,
                RespectPriority = seed % 6 == 0,
                AllowSplits = seed % 7 == 0,
                MaxDelay = seed % 8 == 0 ? TimeSpan.FromHours(16) : null,
            };
            var one = s.Copy();
            var other = s.Copy();
            var r1 = one.Level(options);
            var box = new Stepped<LevelResult>();
            foreach (var _ in other.LevelSteps(options, box))
            {
            }

            Assert.Equal(State(one), State(other));
            Assert.Equal(r1.Delayed, box.Value!.Delayed);
            Assert.Equal(r1.Moves.Select(m => (m.EventId, m.From, m.To, m.Split)), box.Value.Moves.Select(m => (m.EventId, m.From, m.To, m.Split)));

            // A full reschedule after some inputs were set.
            one.ScheduleAll();
            foreach (var _ in other.ScheduleAllSteps())
            {
            }

            Assert.Equal(State(one), State(other));
        }

        var rules = DemoProject.Create(30, 20, 8, seed: 3, rules: true);
        Assert.Equal(State(rules.Copy()), State(Drained(rules)));
        var back = DemoProject.Create(10, 10, 8, seed: 4);
        back.SetDirection(ScheduleDirection.Backward, back.ProjectStart.AddDays(90));
        Assert.Equal(State(back.Copy()), State(Drained(back)));
    }

    [Fact]
    public async Task Async_proposals_equal_the_one_piece_forms_on_random_schedules()
    {
        for (var seed = 1; seed <= 30; seed++)
        {
            var (s1, s2) = Twins(seed);
            var a1 = new ScheduleAssistant(s1, new AssistantOptions { Now = () => Monday });
            var a2 = new ScheduleAssistant(s2, new AssistantOptions { Now = () => Monday });
            var rng = new Random(seed);

            // Levelling: all, a range, some rows.
            DateTime? from = seed % 2 == 0 ? Monday.AddDays(rng.Next(5)) : null;
            DateTime? to = seed % 3 == 0 ? Monday.AddDays(10 + rng.Next(10)) : null;
            int[]? rows = seed % 4 == 0 ? new[] { 0, 1 } : null;
            var reports = new List<double>();
            var sync = a1.ProposeLevel(from, to, rows);
            var async = await a2.ProposeLevelAsync(from, to, rows, new Collect(reports));
            Assert.Equal(Text(sync), Text(async));
            Assert.Equal(1, reports[^1]);
            Assert.Equal(State(s1), State(s2));

            // Resolving each kind of conflict there is (by the conflict and by its key).
            var conflicts = a1.Conflicts().Conflicts;
            foreach (var c in conflicts.GroupBy(c => c.Kind).Select(g => g.First()))
            {
                Assert.Equal(Text(a1.ProposeResolve(c)), Text(await a2.ProposeResolveAsync(a2.Conflicts().Conflicts.First(x => x.Key == c.Key))));
                Assert.Equal(Text(a1.ProposeResolve(c.Key)), Text(await a2.ProposeResolveAsync(c.Key)));
            }

            // Fitting an event into free time.
            var id = s1.Events.First(e => !e.IsRemoved && e.Work > TimeSpan.Zero).Id;
            var query = new FreeTimeQuery { From = Monday.AddDays(rng.Next(4)), To = Monday.AddDays(14) };
            Assert.Equal(Text(a1.ProposeFit(id, query)), Text(await a2.ProposeFitAsync(id, query)));
            Assert.Equal(a1.FindProposal(sync.Id) is null, a2.FindProposal(async.Id) is null);
        }
    }

    [Fact]
    public async Task The_20000_event_levelling_works_in_slices_and_accepts_as_its_result()
    {
        var s1 = DemoProject.Create(1000, 20);
        var s2 = DemoProject.Create(1000, 20);
        var rows = Enumerable.Range(0, 140).ToArray();
        var a1 = new ScheduleAssistant(s1, new AssistantOptions { Now = () => s1.ProjectStart });
        var a2 = new ScheduleAssistant(s2, new AssistantOptions { Now = () => s2.ProjectStart });
        var frames = AssistantFrames.Count;
        var reports = new List<double>();
        var sync = a1.ProposeLevel(s1.ProjectStart, s1.ProjectStart.AddDays(21), rows);
        var async = await a2.ProposeLevelAsync(s2.ProjectStart, s2.ProjectStart.AddDays(21), rows, new Collect(reports));
        Assert.Equal(Text(sync), Text(async));
        Assert.InRange(sync.Changes.Count, 500, 2000);
        Assert.True(AssistantFrames.Count - frames >= 3, "worked over several frames");
        Assert.Equal(reports.OrderBy(x => x), reports);

        // Accepted on the same revision: the delays found are set in one propagation; the result is a full levelling's.
        var before = State(s2, false);
        var levelled = s2.Copy();
        levelled.Level(new LevelOptions { From = s2.ProjectStart, To = s2.ProjectStart.AddDays(21), Resources = rows });
        Assert.True(a2.Accept(async));
        Assert.Equal(State(levelled, false), State(s2, false));
        Assert.Equal(1, a2.History!.UndoCount);
        a2.History.Undo();
        Assert.Equal(before, State(s2, false));
        a2.History.Redo();
        Assert.Equal(State(levelled, false), State(s2, false));
    }

    [Fact]
    public async Task A_stale_levelling_levels_again_when_accepted()
    {
        var s = DemoProject.Create(20, 25, 8, seed: 5);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => s.ProjectStart });
        var p = await a.ProposeLevelAsync();
        var h = a.EnsureHistory();
        h.Rename(3, "Renamed");
        Assert.True(p.IsStale);
        var expected = s.Copy();
        expected.Level(new LevelOptions());
        Assert.True(a.Accept(p));
        Assert.Equal(State(expected, false), State(s, false));
    }

    [Fact]
    public async Task Cancelled_it_stops_between_slices_and_nothing_changes()
    {
        var s = DemoProject.Create(300, 20);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => s.ProjectStart });
        var before = State(s);
        using var cancel = new CancellationTokenSource();
        var reports = new List<double>();
        var task = a.ProposeLevelAsync(progress: new Collect(reports, _ => cancel.Cancel()), cancel: cancel.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Single(reports);
        Assert.Equal(before, State(s));

        var tools = new ScheduleTools(a);
        using var gone = new CancellationTokenSource();
        gone.Cancel();
        Assert.Contains("\"code\":\"cancelled\"", await tools.InvokeAsync("propose_level", "{}", gone.Token));
    }

    [Fact]
    public async Task An_edit_while_it_works_starts_it_again_from_the_new_state()
    {
        var (s1, s2) = (DemoProject.Create(300, 20), DemoProject.Create(300, 20));
        var a1 = new ScheduleAssistant(s1, new AssistantOptions { Now = () => s1.ProjectStart });
        var a2 = new ScheduleAssistant(s2, new AssistantOptions { Now = () => s2.ProjectStart });
        var edited = false;
        var h2 = a2.EnsureHistory();
        var p2 = await a2.ProposeLevelAsync(progress: new Collect(new List<double>(), _ =>
        {
            if (!edited)
            {
                edited = true;
                h2.Move(5, s2.ProjectStart.AddDays(3), 1);
            }
        }));
        Assert.True(edited);
        Assert.False(p2.IsStale);
        a1.EnsureHistory().Move(5, s1.ProjectStart.AddDays(3), 1);
        var p1 = a1.ProposeLevel();
        Assert.Equal(Text(p1).Split('\n').Skip(1), Text(p2).Split('\n').Skip(1));   // the same but its id (the first try was dropped)
    }

    [Fact]
    public async Task InvokeAsync_answers_as_Invoke()
    {
        var (s1, s2) = Twins(11, 60, 4);
        var t1 = new ScheduleTools(new ScheduleAssistant(s1, new AssistantOptions { Now = () => Monday }));
        var t2 = new ScheduleTools(new ScheduleAssistant(s2, new AssistantOptions { Now = () => Monday }));
        var key = t1.Assistant.Conflicts().Conflicts.FirstOrDefault()?.Key ?? "overlap:0:1";
        var id = s1.Events.First(e => !e.IsRemoved && e.Work > TimeSpan.Zero).Id;
        foreach (var (name, json) in new[]
        {
            ("propose_level", "{}"), ("propose_level", """{"from":"2027-01-05","to":"2027-01-20","resources":["Ana","Ben"]}"""),
            ("propose_resolve", "{\"conflict\":\"" + key + "\"}"), ("propose_resolve", """{"conflict":"nothing:1"}"""),
            ("propose_fit", "{\"event\":" + id + ",\"from\":\"2027-01-06\"}"), ("propose_fit", """{"event":1,"day_from_hour":12,"day_to_hour":9}"""),
            ("find_events", """{"text":"design"}"""), ("propose_move", """{"event":2,"start":"2027-01-07T10:00"}"""),
            ("nope", "{}"), ("propose_level", "[1]"), ("propose_level", "{\"from\":3}"),
        })
        {
            Assert.Equal(t1.Invoke(name, json), await t2.InvokeAsync(name, json));
        }
    }

    [Fact]
    public void Ghosts_are_drawn_only_in_the_rendered_window()
    {
        var s = DemoProject.Create(300, 20);
        var m = new TimelineModel(s, new TimelineOptions());
        var a = new ScheduleAssistant(m, new AssistantOptions { Now = () => s.ProjectStart });
        var p = a.ProposeLevel(s.ProjectStart, s.ProjectStart.AddDays(21), Enumerable.Range(0, 140).ToArray());
        var preview = m.Preview(p);
        var all = preview.TimelineBoxes(m).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var near = preview.TimelineBoxes(m, new RenderWindow(0, 40, 0, 3000)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(all.Length > 500);
        Assert.InRange(near.Length, 1, all.Length / 3);
        // Every box wholly inside the window is there.
        static double[] Box(string line) => line.Split('\u001f').Take(4).Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var inside = all.Where(l => Box(l) is var b && b[0] + b[2] < 2900 && b[1] + b[3] < m.RowTop(m.ResourceOfRow(40)!.Value)).ToArray();
        Assert.NotEmpty(inside);
        Assert.Empty(inside.Except(near));
        var lower = preview.TimelineBoxes(m, new RenderWindow(100, 140, 0, 3000)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(lower);
        Assert.Empty(near.Intersect(lower));
        preview.Reject();
    }

    private sealed class Collect(List<double> into, Action<double>? then = null) : IProgress<double>
    {
        public void Report(double value)
        {
            into.Add(value);
            then?.Invoke(value);
        }
    }
}
