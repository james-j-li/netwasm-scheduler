using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0: the host callbacks, driven the way timeline.mjs drives them (commands), and their demos' steps.</summary>
public class CallbackTests
{
    private static readonly DateTime Today = new(2027, 3, 10);

    private static (Schedule S, TimelineModel M, List<string> Calls) Callbacks(Func<List<string>, TimelineOptions> options)
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 3, 15, 8, 0, 0));
        var a = s.AddResource("A");
        var b = s.AddResource("B");
        s.AddEvent("One", a.Id, TimeSpan.FromHours(10));
        s.AddEvent("Two", b.Id, TimeSpan.FromHours(10), s.ProjectStart.AddDays(1));
        s.ScheduleAll();
        var calls = new List<string>();
        return (s, new TimelineModel(s, options(calls)), calls);
    }

    [Fact]
    public void Clicks_double_clicks_and_hovers_reach_the_host_with_their_place()
    {
        var (s, m, calls) = Callbacks(calls => new TimelineOptions
        {
            OnEventClick = a => calls.Add($"click {a.EventId} r{a.ResourceId} {(a.Touch ? "t" : "m")}{(a.Shift ? "S" : "")}"),
            OnEventDoubleClick = a => { calls.Add($"double {a.EventId} {(a.Touch ? "t" : "m")}"); a.Handled = true; },
            OnEventHover = a => calls.Add($"hover {a.EventId} {a.Entered}"),
        });
        Assert.Contains("c", m.HookFlags, StringComparison.Ordinal);
        m.Select("0");
        m.Command("h:click:0:20:10:300:200:1:0");
        m.Command("dblclick:0:20:10:300:200:0");
        // Handled: no rename box, no edit request.
        Assert.DoesNotContain("Renaming", m.LastAction.Value, StringComparison.Ordinal);
        m.Command("hover:0:300:200");
        m.Command("hover:1:300:240");
        m.Command("hover:-1:300:400");
        m.Command("tapsel:1:20:40:300:240");
        Assert.Equal(["click 0 r0 mS", "double 0 m", "hover 0 True", "hover 0 False", "hover 1 True", "hover 1 False", "double 1 t"], calls);
    }

    [Fact]
    public void A_click_on_empty_space_is_a_date_click_with_working_time()
    {
        var (s, m, calls) = Callbacks(calls => new TimelineOptions
        {
            OnDateClick = a => calls.Add($"{a.ResourceId} {a.Time:HH:mm} {a.SnappedTime:HH:mm} {a.IsWorkingTime} {a.Touch}"),
        });
        var nine = m.X(s.ProjectStart.Date.AddHours(9).AddMinutes(7));
        m.Command($"click:{nine.ToString(System.Globalization.CultureInfo.InvariantCulture)}:50:10:10:1:0");
        var night = m.X(s.ProjectStart.Date.AddHours(22));
        m.Command($"click:{night.ToString(System.Globalization.CultureInfo.InvariantCulture)}:10:10:10:1t:0");
        Assert.Equal(2, calls.Count);
        Assert.StartsWith("1 09:0", calls[0], StringComparison.Ordinal);
        Assert.EndsWith("09:00 True False", calls[0], StringComparison.Ordinal);
        Assert.Equal("0 22:00 22:00 False True", calls[1]);
    }

    [Fact]
    public void Report_mode_keeps_the_range_vetoes_refuse_it_and_clearing_unselects()
    {
        var (s, m, calls) = Callbacks(calls => new TimelineOptions
        {
            SelectMode = SelectMode.Report,
            CanSelect = a => a.End <= a.Start.Date.AddHours(17),
            OnSelect = a => calls.Add($"select {a.ResourceId} {a.Start:HH:mm}-{a.End:HH:mm} {a.Width}"),
            OnUnselect = a => calls.Add("unselect"),
        });
        var x = (Func<int, string>)(h => m.X(s.ProjectStart.Date.AddHours(h)).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var count = s.Events.Count;
        m.Command($"h:sq:{x(9)}:{x(12)}:10");
        Assert.Equal("ok", TimelineJs.LastHookSay);
        m.Command($"h:sq:{x(9)}:{x(20)}:10");
        Assert.Equal("no", TimelineJs.LastHookSay);
        // A refused range let go: cleared, nothing reported.
        m.Command($"h:sel:{x(9)}:{x(20)}:10:0:0:50:20:0");
        Assert.Equal("clear", TimelineJs.LastHookSay);
        Assert.Empty(calls);
        m.Command($"h:sel:{x(9)}:{x(12)}:10:100:50:120:24:0");
        Assert.Equal(["select 0 09:00-12:00 120"], calls);
        Assert.NotNull(m.SelectionRange);
        // Create in Report mode makes nothing; Escape clears.
        m.Command($"create:{x(9)}:{x(12)}:10");
        Assert.Equal(count, s.Events.Count);
        m.Command("key:Escape:");
        Assert.Equal(["select 0 09:00-12:00 120", "unselect"], calls);
        Assert.Null(m.SelectionRange);
        m.Command($"h:sel:{x(9)}:{x(11)}:50:100:50:120:24:1");
        m.ClearSelectionRange();
        Assert.Equal("unselect", calls[^1]);
    }

    [Fact]
    public void Create_mode_with_a_veto_makes_nothing_when_refused()
    {
        var (s, m, _) = Callbacks(_ => new TimelineOptions { CanSelect = a => a.ResourceId == 1 });
        var x0 = m.X(s.ProjectStart.Date.AddHours(9)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var x1 = m.X(s.ProjectStart.Date.AddHours(12)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var count = s.Events.Count;
        m.Command($"create:{x0}:{x1}:10");
        Assert.Equal(count, s.Events.Count);
        m.Command($"create:{x0}:{x1}:50");
        Assert.Equal(count + 1, s.Events.Count);
    }

    [Fact]
    public void Without_callbacks_nothing_is_built()
    {
        var (_, m, _) = Callbacks(_ => new TimelineOptions());
        Assert.Equal("", m.HookFlags);
        Assert.Null(m.SelectionRange);
        m.ClearSelectionRange();
    }

    [Fact]
    public void The_callback_demos_tick_their_steps()
    {
        var run = DemoCatalog.Find("click-hover")!.Start(new DemoContext(Today));
        var m = run.Model;
        m.Command("h:click:0:20:10:300:200:0:0");
        Assert.True(run.IsDone(0));
        m.Command("dblclick:0:20:10:300:200:0");
        Assert.True(run.IsDone(1));
        m.Command("hover:0:1:1");
        m.Command("hover:-1:1:1");
        Assert.True(run.IsDone(2));

        run = DemoCatalog.Find("date-click")!.Start(new DemoContext(Today));
        m = run.Model;
        var night = m.X(run.Schedule.ProjectStart.Date.AddHours(23)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        m.Command($"click:{night}:10:10:10:1:0");
        Assert.True(run.IsDone(0));
        Assert.True(run.IsDone(1));

        run = DemoCatalog.Find("range-select")!.Start(new DemoContext(Today));
        m = run.Model;
        var day = run.Schedule.ProjectStart.Date;
        string X(DateTime t) => m.X(t).ToString(System.Globalization.CultureInfo.InvariantCulture);
        m.Command($"h:sq:{X(day.AddHours(9))}:{X(day.AddDays(6))}:10");
        Assert.True(run.IsDone(1));
        m.Command($"h:sel:{X(day.AddHours(9))}:{X(day.AddHours(13))}:10:100:50:120:24:0");
        Assert.True(run.IsDone(0));
        var popup = run.Popup!()!;
        Assert.StartsWith("Book", popup.Title, StringComparison.Ordinal);
        ((DemoAction)popup.Items[1]).Run();
        Assert.True(run.IsDone(2));
        Assert.Null(m.SelectionRange);
    }
}
