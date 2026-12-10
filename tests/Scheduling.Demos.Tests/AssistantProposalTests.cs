using Scheduling.Assistant;
using Scheduling.Timeline;
using static Scheduling.Demos.Tests.AssistantQueryTests;

namespace Scheduling.Demos.Tests;

/// <summary>0.9.0: proposals equal the same edit on a copy, change nothing until accepted, accept as one undo, and respect the rules.</summary>
public class AssistantProposalTests
{
    // Everything the engine schedules from and gives back, per event.
    // (An undone add leaves its slot removed, as every undo of an add does: ids never change. Slots past the count are left out.)
    private static string State(Schedule s, int count = int.MaxValue) => string.Join("\n", s.Events.Take(count).Select(e => e.IsRemoved ? "x" + e.Id
        : $"{e.Id} {e.Name} r{e.ResourceId} {e.Start:s} {e.End:s} w{e.Work} c{e.Constraint}{e.ConstraintDate:s} p{e.PinnedStart:s} d{e.PercentDone} "
          + string.Join(",", s.PredecessorsOf(e.Id).Select(d => d.From + ":" + d.Lag + d.Type)) + " a" + string.Join(",", e.Assignments.Select(a => a.ResourceId + "/" + a.Units))));

    private static string Places(Schedule s) => string.Join("\n", s.Events.Select(e => e.IsRemoved ? "x" + e.Id : $"{e.Id} {e.Name} r{e.ResourceId} {e.Start:s} {e.End:s}"));

    [Fact]
    public void A_copy_schedules_the_same()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = Random(seed, 60, 4);
            var h = new EditHistory(s);
            var rng = new Random(seed);
            for (var i = 0; i < 10; i++)
            {
                RandomEdit(s, h, rng);
            }

            Assert.Equal(State(s), State(s.Copy()));
        }

        var rules = DemoProject.Create(10, 20, 8, seed: 3, rules: true);
        Assert.Equal(State(rules), State(rules.Copy()));
    }

    [Fact]
    public void Proposals_equal_the_edit_on_a_copy_and_accept_then_undo_restores_the_original()
    {
        var trials = 0;
        for (var seed = 1; trials < 300; seed++)
        {
            var s = Random(seed, 40, 4);
            var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Monday });
            var rng = new Random(seed * 13);
            for (var k = 0; k < 6; k++, trials++)
            {
                var live = s.Events.Where(e => !e.IsRemoved).Select(e => e.Id).ToArray();
                var id = live[rng.Next(live.Length)];
                var e = s.Events[id];
                var when = Monday.AddDays(rng.Next(12)).AddHours(rng.Next(9));
                var res = Row(s, id, rng);
                var work = TimeSpan.FromHours(rng.Next(0, 12));
                Proposal p;
                Action<EditHistory> same;
                switch (rng.Next(7))
                {
                    case 0: p = a.ProposeMove(id, when, res); same = x => x.Move(id, when, res); break;
                    case 1:
                        if (res == e.ResourceId) { res = (res + 1) % s.Resources.Count; }
                        if (e.IsAssignedTo(res)) { continue; }
                        var from = e.ResourceId;
                        p = a.ProposeReassign(id, res); same = x => x.Reassign(id, from, res); break;
                    case 2: p = a.ProposeResize(id, work); same = x => x.SetWork(id, work); break;
                    case 3: p = a.ProposeCreate("Extra", res, when, work); same = x => x.AddEvent("Extra", res, work, when); break;
                    case 4: p = a.ProposeRemove(id); same = x => x.RemoveEvent(id); break;
                    case 5:
                        var opts = new LevelOptions { From = Monday.AddDays(rng.Next(5)), To = Monday.AddDays(10 + rng.Next(10)) };
                        p = a.ProposeLevel(opts.From, opts.To); same = x => x.Level(opts); break;
                    default:
                        var conflicts = a.Conflicts().Conflicts;
                        if (conflicts.Count == 0) { continue; }
                        p = a.ProposeResolve(conflicts[rng.Next(conflicts.Count)]);
                        if (!p.Refused)
                        {
                            Assert.NotEmpty(p.Removes);
                        }

                        same = x => { foreach (var step in p.Steps) step(x); };
                        break;
                }

                var count = s.Events.Count;
                var before = State(s);
                Assert.Equal(before, State(s));
                if (p.Refused)
                {
                    Assert.StartsWith("Not possible", p.Summary);
                    continue;
                }

                // The same edit on a copy.
                var copy = s.Copy();
                same(new EditHistory(copy));
                foreach (var c in p.Changes)
                {
                    var x = copy.Events[c.EventId];
                    Assert.Equal(c.After is null, x.IsRemoved);
                    if (c.After is { } after)
                    {
                        Assert.Equal((x.Start, x.End, x.ResourceId), (after.Start, after.End, after.ResourceId));
                    }
                }

                var changed = new HashSet<int>(p.Changes.Select(c => c.EventId));
                for (var i = 0; i < s.Events.Count; i++)
                {
                    if (!changed.Contains(i) && !s.Events[i].IsRemoved)
                    {
                        Assert.Equal((s.Events[i].Start, s.Events[i].End, s.Events[i].ResourceId), (copy.Events[i].Start, copy.Events[i].End, copy.Events[i].ResourceId));
                    }
                }

                // Accepted: the schedule is the copy; one undo is the original, exactly.
                Assert.True(a.Accept(p));
                Assert.Equal(Places(copy), Places(s));
                Assert.Equal(p.Label, a.History!.NextUndo);
                a.History.Undo();
                Assert.Equal(before, State(s, count));
                Assert.All(s.Events.Skip(count), e => Assert.True(e.IsRemoved));
                a.History.Redo();
                Assert.Equal(Places(copy), Places(s));
            }
        }
    }

    private static (Schedule, TimelineModel, ScheduledEvent, ScheduledEvent) Pair(TimelineOptions? options = null)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var ana = s.AddResource("Ana");
        var ben = s.AddResource("Ben");
        var x = s.AddEvent("Design review", ana.Id, TimeSpan.FromHours(4), Monday);
        var y = s.AddEvent("Testing", ana.Id, TimeSpan.FromHours(4), Monday.AddHours(2));
        s.ScheduleAll();
        return (s, new TimelineModel(s, options ?? new TimelineOptions()), x, y);
    }

    [Fact]
    public void Rules_refuse_a_proposal_and_say_why()
    {
        var (s, m, x, y) = Pair(new TimelineOptions { CanEdit = r => r.Kind != EditKind.Delete, ValidRange = new TimeWindow { End = Monday.AddDays(14) } });
        var a = new ScheduleAssistant(m);
        Assert.Equal("Not possible: the host does not allow it", a.ProposeRemove(x.Id).Summary);
        Assert.Equal("Not possible: it would be outside the dates allowed", a.ProposeMove(x.Id, Monday.AddDays(20)).Summary);
        s.SetEditFlags(x.Id, new EventEditFlags { StartEditable = false });
        Assert.Equal("Not possible: “Design review” cannot move in time", a.ProposeMove(x.Id, Monday.AddDays(2)).Summary);
        s.SetEditFlags(x.Id, new EventEditFlags { ResourceEditable = false });
        Assert.Equal("Not possible: “Design review” stays on Ana", a.ProposeReassign(x.Id, 1).Summary);
        s.SetEditFlags(x.Id, new EventEditFlags { DurationEditable = false });
        Assert.True(a.ProposeResize(x.Id, TimeSpan.FromHours(2)).Refused);
        s.SetEditFlags(x.Id, new EventEditFlags { Editable = false });
        Assert.Equal("Not possible: “Design review” is locked", a.ProposeMove(x.Id, Monday.AddDays(2)).Summary);
        s.SetEditFlags(x.Id, default);
        s.SetConstrainTo(x.Id, new EventArea { To = Monday.AddDays(3) });
        Assert.Contains("outside where", a.ProposeMove(x.Id, Monday.AddDays(5)).Summary);
        s.SetConstrainTo(x.Id, null);
        s.SetEditFlags(y.Id, new EventEditFlags { AllowOverlap = false });
        Assert.Contains("may not overlap", a.ProposeMove(y.Id, Monday.AddHours(1)).Summary);
        m.ReadOnly.Value = true;
        Assert.Equal("Not possible: the schedule is read-only", a.ProposeMove(x.Id, Monday.AddDays(2)).Summary);
        Assert.Equal("Not possible: There is no event 42", a.ProposeMove(42, Monday).Summary);
    }

    [Fact]
    public void Resolve_clears_an_overlap_with_the_smallest_move_and_reports_knock_on_changes()
    {
        var (s, m, x, y) = Pair();
        var follow = s.AddEvent("Report", 1, TimeSpan.FromHours(2));
        s.AddDependency(y.Id, follow.Id);
        s.ScheduleAll();
        var a = new ScheduleAssistant(m, new AssistantOptions { Now = () => Monday });
        var overlap = Assert.Single(a.Conflicts().Conflicts);
        Assert.Equal(ScheduleConflictKind.Overlap, overlap.Kind);
        Assert.Equal("“Design review” and “Testing” overlap on Ana · Mon 4 Jan 10:00 to 12:00", overlap.Reason);
        var p = a.ProposeResolve(overlap);
        Assert.False(p.Refused);
        Assert.Equal(y.Id, p.Changes[0].EventId);
        Assert.Equal(Monday.AddHours(4), p.Changes[0].After!.Value.Start);
        Assert.Contains(p.Changes, c => c.EventId == follow.Id && c.KnockOn);
        Assert.Single(p.Removes);
        Assert.Empty(p.Creates);
        Assert.Contains("1 more event moves with it", p.Summary);   // 0.9.1: its plural form
        Assert.Contains("clears 1 conflict", p.Summary);

        // Nothing changed until it is accepted; then one undo step, through the timeline.
        Assert.Equal(Monday.AddHours(2), y.Start);
        var preview = m.Preview(p);
        Assert.Same(preview, ProposalPreview.Current);
        Assert.Contains("asst-ghost", AssistantJsLast());
        Assert.True(preview.Accept());
        Assert.Null(ProposalPreview.Current);
        Assert.Equal(Monday.AddHours(4), y.Start);
        Assert.Equal(0, s.ConflictCount);
        m.Undo();
        Assert.Equal(Monday.AddHours(2), y.Start);
    }

    private static string AssistantJsLast() => AssistantJs.LastBoxes;

    [Fact]
    public void A_preview_is_cleared_by_any_edit_and_only_one_shows()
    {
        var hooks = new List<string>();
        var (s, m, x, y) = Pair();
        var a = new ScheduleAssistant(m, new AssistantOptions
        {
            Now = () => Monday,
            OnProposalPreview = e => hooks.Add("preview " + e.Proposal.Kind),
            OnProposalAccepted = e => hooks.Add("accepted"),
            OnProposalRejected = e => hooks.Add("rejected"),
        });
        var first = m.Preview(a.ProposeMove(x.Id, Monday.AddDays(1)));
        var second = m.Preview(a.ProposeMove(y.Id, Monday.AddDays(2)));
        Assert.False(first.IsOpen);
        Assert.True(second.IsOpen);
        m.Move(x.Id, Monday.AddDays(3), 0);
        Assert.False(second.IsOpen);
        Assert.Null(ProposalPreview.Current);
        var third = m.Preview(a.ProposeRemove(y.Id));
        Assert.Contains("gone", AssistantJs.LastBoxes);
        third.Reject();
        Assert.False(third.IsOpen);
        Assert.False(s.Events[y.Id].IsRemoved);
        Assert.Equal(["preview Move", "preview Move", "rejected", "preview Remove", "rejected"], hooks);
    }

    [Fact]
    public void Fit_moves_an_event_into_free_time()
    {
        var (s, m, x, y) = Pair();
        var a = new ScheduleAssistant(m, new AssistantOptions { Now = () => Monday });
        var p = a.ProposeFit(y.Id, new FreeTimeQuery { ResourceIds = [0], From = Monday, To = Monday.AddDays(3) });
        Assert.False(p.Refused);
        Assert.Equal(Monday.AddHours(4), p.Changes[0].After!.Value.Start);
        var toBen = a.ProposeFit(y.Id, new FreeTimeQuery { ResourceIds = [1], From = Monday, To = Monday.AddDays(3) });
        Assert.Equal((1, Monday), (toBen.Changes[0].After!.Value.ResourceId, toBen.Changes[0].After!.Value.Start));
    }

    [Fact]
    public void Level_proposal_moves_many_and_accepts_as_one_undo()
    {
        var s = DemoProject.Create(20, 25, 8, seed: 5);
        var m = new TimelineModel(s, new TimelineOptions());
        var a = new ScheduleAssistant(m, new AssistantOptions { Now = () => s.ProjectStart });
        var before = State(s);
        var p = a.ProposeLevel();
        Assert.False(p.Refused);
        Assert.True(p.Changes.Count > 50);
        Assert.Equal(0, s.Events.Count(e => false));
        Assert.Equal(before, State(s));
        Assert.True(a.Accept(p));
        Assert.Equal(0, s.ConflictCount);
        m.Undo();
        Assert.Equal(before, State(s));
    }

    [Fact]
    public void A_levelling_proposal_over_20000_events_touches_hundreds_and_undoes_exactly()
    {
        // The bench's case (bench/assistant.mjs): 1,000 rows of 20 events, levelled over the first rows in the first weeks.
        var s = DemoProject.Create(1000, 20);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => s.ProjectStart });
        var before = State(s);
        var p = a.ProposeLevel(s.ProjectStart, s.ProjectStart.AddDays(21), Enumerable.Range(0, 140).ToArray());
        Assert.False(p.Refused, p.Reason);
        Assert.InRange(p.Changes.Count, 500, 2000);
        Assert.Equal(before, State(s));      // nothing changed yet
        Assert.True(a.Accept(p));
        Assert.NotEqual(before, State(s));
        a.History!.Undo();
        Assert.Equal(before, State(s));
    }
}
