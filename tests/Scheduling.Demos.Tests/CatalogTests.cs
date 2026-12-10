using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>Every demo in the catalog builds, schedules and starts with nothing done.</summary>
public class CatalogTests
{
    // A Wednesday: the demos start the Monday after, 08:00.
    private static readonly DateTime Today = new(2027, 3, 10);

    public static TheoryData<string> Ids()
    {
        var data = new TheoryData<string>();
        foreach (var d in DemoCatalog.All)
        {
            data.Add(d.Id);
        }

        return data;
    }

    [Fact]
    public void Ids_are_unique_and_kebab_case()
    {
        var seen = new HashSet<string>();
        foreach (var d in DemoCatalog.All)
        {
            Assert.True(seen.Add(d.Id), $"Two demos are called {d.Id}.");
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", d.Id);
            Assert.Same(d, DemoCatalog.Find(d.Id));
        }

        Assert.Null(DemoCatalog.Find("no-such-demo"));
    }

    [Fact]
    public void IndexOf_and_group_descriptions()
    {
        for (var i = 0; i < DemoCatalog.All.Count; i++)
        {
            Assert.Equal(i, DemoCatalog.IndexOf(DemoCatalog.All[i]));
        }

        foreach (var g in DemoCatalog.Groups)
        {
            var text = DemoCatalog.Description(g);
            Assert.False(string.IsNullOrWhiteSpace(text), $"{g} has no description.");
            Assert.DoesNotContain('\n', text);
        }

        Assert.Equal("", DemoCatalog.Description("No such group"));
    }

    [Fact]
    public void Every_group_has_demos_and_every_demo_a_group()
    {
        foreach (var g in DemoCatalog.Groups)
        {
            Assert.True(DemoCatalog.InGroup(g).Count >= 3, $"{g} has fewer than three demos.");
        }

        foreach (var d in DemoCatalog.All)
        {
            Assert.Contains(d.Group, DemoCatalog.Groups);
        }

        // In group order.
        var last = -1;
        foreach (var d in DemoCatalog.All)
        {
            var g = IndexOf(DemoCatalog.Groups, d.Group);
            Assert.True(g >= last, $"{d.Id} is out of group order.");
            last = g;
        }
    }

    [Fact]
    public void Every_snippet_belongs_to_a_demo_and_every_demo_with_a_timeline_has_one()
    {
        foreach (var id in DemoSnippets.Ids)
        {
            Assert.NotNull(DemoCatalog.Find(id));
        }

        foreach (var d in DemoCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Code), $"{d.Id} has no code.");
            var lines = d.Code.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.InRange(lines, 3, 34);
            // Written as a user writes it: no demo plumbing.
            Assert.DoesNotContain("ctx.", d.Code);
            Assert.DoesNotContain("DemoInstance", d.Code);
            if (d.HasTimeline)
            {
                Assert.Contains("new TimelineModel(", d.Code);
            }
        }
    }

    [Fact]
    public void The_plan_starts_on_the_next_monday_at_eight()
    {
        Assert.Equal(new DateTime(2027, 3, 15, 8, 0, 0), new DemoContext(Today).Now);
        Assert.Equal(new DateTime(2027, 3, 15, 8, 0, 0), new DemoContext(new DateTime(2027, 3, 15, 13, 0, 0)).Now);
        Assert.Equal(new DateTime(2027, 3, 15, 8, 0, 0), new DemoContext(new DateTime(2027, 3, 14)).Now);
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Builds_schedules_and_starts_with_no_step_done(string id)
    {
        var demo = DemoCatalog.Find(id)!;
        Assert.False(string.IsNullOrWhiteSpace(demo.Title));
        Assert.False(string.IsNullOrWhiteSpace(demo.Summary));
        Assert.InRange(demo.Steps.Count, 0, 3);
        Assert.InRange(demo.Height, 200, 600);

        var wrapped = 0;
        var run = demo.Start(new DemoContext(Today, o =>
        {
            wrapped++;
            return o;
        }));
        if (demo.HasTimeline)
        {
            // The rows fit the box with room for a scrollbar, so nothing starts hidden.
            Assert.InRange(TimelineModel.HeaderHeight + run.Model.Height + 20, 0, demo.Height);
        }
        Assert.Same(demo, run.Demo);
        Assert.Equal(1, wrapped);
        var s = run.Schedule;
        Assert.Same(s, run.Model.Schedule);
        Assert.InRange(s.Resources.Count, 1, 30);
        // 0.7.0 part 2: a Sources demo starts empty: its events are loaded for the time on screen once it is shown (0.9.0: and My schedule's week strip, from a source).
        var lazy = demo.Group == DemoCatalog.Sources || demo.Id == "my-week";
        Assert.InRange(s.EventCount, demo.HasTimeline && !lazy ? 1 : 0, 199);
        Assert.True(lazy || demo.HasTimeline == run.Model.Schedule.EventCount > 0, $"{id}: a demo with a timeline has events, the card has none.");

        // Scheduled, and without a loop: a full pass gives the same starts.
        var starts = new List<DateTime>();
        foreach (var e in s.Events)
        {
            starts.Add(e.Start);
            Assert.True(e.IsRemoved || e.Start >= s.ProjectStart, $"{id}: {e.Name} starts before the project.");
        }

        s.ScheduleAll();
        for (var i = 0; i < starts.Count; i++)
        {
            Assert.Equal(starts[i], s.Events[i].Start);
        }

        for (var i = 0; i < demo.Steps.Count; i++)
        {
            Assert.False(run.IsDone(i), $"{id}: step {i + 1} is done before anything happened.");
            Assert.False(string.IsNullOrWhiteSpace(demo.Steps[i].Text));
        }

        // The controls answer.
        foreach (var c in run.Controls)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Label));
            switch (c)
            {
                case DemoToggle t:
                    _ = t.Get();
                    break;
                case DemoChoice ch:
                    Assert.Contains(ch.Get(), ch.Options);
                    break;
                case DemoText x:
                    Assert.NotNull(x.Get());
                    break;
                case DemoSlider sl:
                    Assert.InRange(sl.Get(), sl.Min, sl.Max);
                    break;
            }
        }

        _ = run.Notes?.Invoke();
        _ = run.Log?.Invoke();
        _ = run.Css?.Invoke();
        Assert.Null(run.Popup?.Invoke());
    }

    [Fact]
    public void A_step_ticks_when_its_edit_is_made_and_stays_ticked()
    {
        var demo = DemoCatalog.Find("create-delete")!;
        var run = demo.Start(new DemoContext(Today));
        var m = run.Model;
        Assert.False(run.IsDone(0));
        var id = m.Create(0, run.Schedule.ProjectStart.AddDays(4), TimeSpan.FromHours(2), "Inspect");
        Assert.True(run.IsDone(0));
        Assert.False(run.IsDone(1));
        m.Delete(id!.Value);
        Assert.True(run.IsDone(1));
        m.Undo();
        Assert.True(run.IsDone(2));
        m.Undo();
        Assert.True(run.IsDone(0));
        Assert.Equal(3, run.DoneCount);
    }

    [Fact]
    public void The_probe_counts_links_renames_and_refusals()
    {
        var run = DemoCatalog.Find("read-only-veto")!.Start(new DemoContext(Today));
        var m = run.Model;
        var e = run.Schedule.Events[0];
        // From code, CanEdit is not asked; from the timeline it is (a drop is the user's route).
        m.Drop($"{e.Id},move,-2000,0");
        Assert.True(run.IsDone(0));
        Assert.Equal(1, run.Probe.Refused);

        var links = DemoCatalog.Find("link-drag");
        if (links is not null)
        {
            var r = links.Start(new DemoContext(Today));
            Assert.True(r.Model.Link(0, 1));
            r.Probe.Sync();
            Assert.Equal(1, r.Probe.LinksAdded);
            r.Model.Rename(0, "Design, again");
            r.Probe.Sync();
            Assert.Equal(1, r.Probe.Renamed);
        }
    }

    [Fact]
    public void A_long_press_starts_selection_mode_and_more_long_presses_add_to_it()
    {
        var run = DemoCatalog.Find("multi-select-mode")!.Start(new DemoContext(Today));
        var m = run.Model;
        m.Command("press:0:10:10:100:100");
        Assert.True(m.SelectionMode.Value);
        Assert.True(run.IsDone(0));
        m.Command("press:1:10:10:100:100");
        m.Command("press:2:10:10:100:100");
        Assert.Equal(3, m.Selection.Value.Count);
        Assert.True(run.IsDone(1));
        // Taking the last one out, or Done, ends the mode.
        m.ClearSelection();
        Assert.False(m.SelectionMode.Value);
    }

    [Fact]
    public void Long_press_delays_come_from_the_options_and_change_while_running()
    {
        var run = DemoCatalog.Find("long-press-settings")!.Start(new DemoContext(Today));
        var m = run.Model;
        Assert.Equal((450, 450), m.LongPressDelays);
        m.SetLongPressDelays(eventDelay: 800);
        Assert.Equal((800, 450), m.LongPressDelays);
        Assert.True(run.IsDone(0));
        m.SetLongPressDelays(selectDelay: 20);
        Assert.Equal((800, 100), m.LongPressDelays);   // at least 100 ms: a tap is not a long press
    }

    [Fact]
    public void Touch_actions_stand_in_for_the_modifier_keys()
    {
        var run = DemoCatalog.Find("touch-gestures")!.Start(new DemoContext(Today));
        var m = run.Model;
        var s = run.Schedule;

        // A long press on empty space: the menu, from a finger, with a milestone to add (nothing to paste yet).
        m.Command("press:-1:4:10:200:300");
        var empty = run.Probe.LastMenu!;
        Assert.True(empty.Touch);
        Assert.Null(empty.EventId);
        Assert.Equal(TouchActions.Milestone, empty.Actions);
        var before = s.Events.Count;
        Assert.True(m.RunTouchAction(TouchActions.Milestone, empty));
        Assert.Equal(before + 1, s.Events.Count);
        Assert.True(s.Events[^1].IsMilestone);

        // On a bar: copy, then paste is offered on empty space; pin arms the next drag, and one undo takes a paste back.
        var bar = m.TouchActionsFor(0);
        Assert.True((bar & (TouchActions.SelectSeveral | TouchActions.Copy | TouchActions.Cut | TouchActions.Delete | TouchActions.PinHere)) != 0);
        m.SelectMany([0]);
        Assert.True(m.RunTouchAction(TouchActions.Copy));
        Assert.True((m.TouchActionsFor(null) & TouchActions.Paste) != 0);
        var count = s.Events.Count;
        Assert.True(m.RunTouchAction(TouchActions.Paste, empty));
        Assert.Equal(count + 1, s.Events.Count);
        m.Undo();
        m.SelectMany([0]);
        Assert.True(m.RunTouchAction(TouchActions.PinHere));
        Assert.Contains("pinned", m.LastAction.Value, StringComparison.Ordinal);

        // Read-only: only what changes nothing is left.
        m.ReadOnly.Value = true;
        Assert.Equal(TouchActions.SelectSeveral | TouchActions.Copy, m.TouchActionsFor(0));
        Assert.Equal(TouchActions.None, m.TouchActionsFor(null));
    }

    [Fact]
    public void A_narrow_timeline_folds_its_grid_and_keeps_popups_on_screen()
    {
        var run = DemoCatalog.Find("compact-grid")!.Start(new DemoContext(Today));
        var m = run.Model;
        var full = m.GridWidth.Value;
        m.OnScrollMessage("0,0,360,500,360,700");
        Assert.True(m.Compact.Value);
        Assert.True(m.GridWidth.Value < full);
        Assert.True(run.IsDone(0));
        m.SetGridExpanded(true);
        Assert.True(m.GridExpanded.Value);
        Assert.Equal(Math.Min(full, 360 - 44), m.GridWidth.Value);
        Assert.True(run.IsDone(1));
        m.OnScrollMessage("0,0,1000,500,1000,700");
        Assert.False(m.Compact.Value);
        Assert.False(m.GridExpanded.Value);
        Assert.Equal(full, m.GridWidth.Value);

        // A menu asked for near the right edge of a 360 px window opens where 320 px fit.
        m.OnScrollMessage("0,0,360,500,360,700");
        var menus = DemoCatalog.Find("touch-gestures")!.Start(new DemoContext(Today));
        menus.Model.OnScrollMessage("0,0,360,500,360,700");
        menus.Model.Command("press:0:10:10:350:690");
        var a = menus.Probe.LastMenu!;
        Assert.Equal(360 - 320 - 8, a.ClientX);
        Assert.Equal(700 - 300 - 8, a.ClientY);
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return -1;
    }
}
