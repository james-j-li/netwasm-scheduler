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

    private static string F(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static TimelineOptions Lifecycle(List<string> calls, Func<DragArgs, bool>? cancel = null, List<DragArgs>? ends = null)
    {
        void Start(DragArgs a)
        {
            a.Cancel = cancel?.Invoke(a) ?? false;
            calls.Add($"start {a.EventId} {a.Edge}{(a.Keyboard ? " k" : "")}{(a.Touch ? " t" : "")}");
        }

        void End(DragArgs a)
        {
            ends?.Add(a);
            calls.Add($"end {a.EventId} {a.Edge} {a.Committed} {a.OldStart:dd HH:mm}>{a.Start:dd HH:mm} {a.OldWork.TotalHours}>{a.Work.TotalHours} r{a.OldResourceId}>r{a.ResourceId}");
        }

        return new TimelineOptions
        {
            OnDragStart = Start,
            OnResizeStart = Start,
            OnDragMove = a => calls.Add($"move {a.EventId} {a.Start:dd HH:mm} r{a.ResourceId}"),
            OnResizeMove = a => calls.Add($"resize {a.EventId} {a.Work.TotalHours}"),
            OnDragEnd = End,
            OnResizeEnd = End,
        };
    }

    [Fact]
    public void A_mouse_drag_reports_start_moves_and_a_committed_end_that_reverts_once()
    {
        var ends = new List<DragArgs>();
        var (s, m, calls) = Callbacks(calls => Lifecycle(calls, ends: ends));
        Assert.Contains("g", m.HookFlags, StringComparison.Ordinal);
        Assert.Contains("m", m.HookFlags, StringComparison.Ordinal);
        var e = s.Events[0];
        var start = e.Start;
        var day = m.X(start.AddDays(1)) - m.X(start);
        m.Command("h:ds:0:move:0");
        Assert.Equal("ok", TimelineJs.LastHookSay);
        m.Command($"h:dm:{F(day)}:0");
        m.Drop($"0,move,{F(day)},0");
        Assert.Equal(start.AddDays(1), e.Start);
        Assert.Equal(["start 0 None", "move 0 16 08:00 r0", "end 0 None True 15 08:00>16 08:00 10>10 r0>r0"], calls);
        Assert.True(ends[0].Revert());
        Assert.Equal(start, e.Start);
        Assert.False(ends[0].Revert());
        Assert.Equal(start, e.Start);
    }

    [Fact]
    public void Cancelled_escaped_refused_and_unmoved_drags_are_not_committed()
    {
        var ends = new List<DragArgs>();
        var (s, m, calls) = Callbacks(calls => Lifecycle(calls, cancel: a => a.EventId == 1, ends: ends));
        var e = s.Events[0];
        var day = m.X(e.Start.AddDays(1)) - m.X(e.Start);
        // Cancelled at the start: no end.
        m.Command("h:ds:1:move:1");
        Assert.Equal("no", TimelineJs.LastHookSay);
        // Escape.
        m.Command("h:ds:0:move:0");
        m.Command("h:de");
        // Let go where it began.
        m.Command("h:ds:0:move:0");
        m.Drop("0,move,0,0");
        Assert.Equal(["start 1 None t", "start 0 None", "end 0 None False 15 08:00>15 08:00 10>10 r0>r0", "start 0 None", "end 0 None False 15 08:00>15 08:00 10>10 r0>r0"], calls);
        Assert.False(ends[0].Revert());

        // A committed drag is not reverted once something else was edited.
        m.Command("h:ds:0:move:0");
        m.Drop($"0,move,{F(day)},0");
        Assert.True(ends[^1].Committed);
        m.Move(1, s.Events[1].Start.AddDays(2), 1);
        Assert.False(ends[^1].Revert());
        Assert.Equal(s.ProjectStart.AddDays(1), e.Start);
    }

    [Fact]
    public void Resizes_drags_to_another_row_and_keyboard_steps_report_their_edges()
    {
        var (s, m, calls) = Callbacks(calls => Lifecycle(calls));
        var e = s.Events[0];
        var hour = m.X(e.Start.AddHours(1)) - m.X(e.Start);
        m.Command("h:ds:0:resize:1");
        m.Command($"h:dm:{F(2 * hour)}:0");
        m.Drop($"0,resize,{F(2 * hour)},0");
        Assert.Equal("start 0 End t", calls[0]);
        Assert.Equal("resize 0 12", calls[1]);
        Assert.StartsWith("end 0 End True", calls[2], StringComparison.Ordinal);
        Assert.EndsWith("10>12 r0>r0", calls[2], StringComparison.Ordinal);

        // Down a row.
        calls.Clear();
        m.Command("h:ds:0:move:0");
        m.Drop($"0,move,0,{F(m.RowTop(1) - m.RowTop(0))}");
        Assert.EndsWith("r0>r1", calls[^1], StringComparison.Ordinal);
        Assert.Equal(1, e.ResourceId);

        // The keyboard: a start and an end around each step, no moves.
        calls.Clear();
        m.Select("0");
        m.Command("key:ArrowUp:");
        m.Command("key:+:");
        Assert.Equal(4, calls.Count);
        Assert.Equal("start 0 None k", calls[0]);
        Assert.EndsWith("r1>r0", calls[1], StringComparison.Ordinal);
        Assert.Equal("start 0 End k", calls[2]);
        Assert.StartsWith("end 0 End True", calls[3], StringComparison.Ordinal);
    }

    [Fact]
    public void The_visible_range_is_reported_once_per_change_and_zooms_ask_for_it()
    {
        var ranges = new List<VisibleRangeArgs>();
        var (s, m, _) = Callbacks(_ => new TimelineOptions { OnVisibleRangeChanged = ranges.Add });
        Assert.Contains("w", m.HookFlags, StringComparison.Ordinal);
        m.OnScroll(0, 0, 1220, 400);
        m.Command("h:vr");
        m.Command("h:vr");
        Assert.Single(ranges);
        Assert.Equal(m.Origin, ranges[0].Start);
        Assert.Equal("Days", ranges[0].Preset);
        TimelineJs.LastHookSay = "";
        m.ZoomToPreset("Hours");
        Assert.Equal("vr", TimelineJs.LastHookSay);
        m.Command("h:vr");
        Assert.Equal(2, ranges.Count);
        Assert.Equal("Hours", ranges[1].Preset);
        Assert.True(ranges[1].End - ranges[1].Start < ranges[0].End - ranges[0].Start);
    }

    [Fact]
    public void Resources_added_renamed_and_removed_are_heard_and_so_are_their_undos()
    {
        var (s, m, calls) = Callbacks(calls => new TimelineOptions
        {
            OnResourceAdded = a => calls.Add("added " + a.Resource.Name),
            OnResourceChanged = a => calls.Add($"renamed {a.OldName}>{a.Resource.Name}"),
            OnResourceRemoved = a => calls.Add("removed " + a.Resource.Name),
        });
        var c = m.AddResource("C")!.Value;
        Assert.True(m.HasRow(c));
        Assert.True(m.RenameResource(c, "Cee"));
        Assert.False(m.RemoveResource(0));
        Assert.Contains("move them first", m.LastAction.Value, StringComparison.Ordinal);
        Assert.True(m.RemoveResource(0, c));
        Assert.False(m.HasRow(0));
        Assert.Equal(c, s.Events[0].ResourceId);
        m.Undo();
        Assert.True(m.HasRow(0));
        Assert.Equal(0, s.Events[0].ResourceId);
        m.Undo();
        m.Undo();
        Assert.False(m.HasRow(c));
        Assert.Equal(["added C", "renamed C>Cee", "removed A", "added A", "renamed Cee>C", "removed C"], calls);
        Assert.Equal("2 rows", m.CountText);
    }

    [Fact]
    public void The_step_two_demos_tick_their_steps()
    {
        var run = DemoCatalog.Find("drag-lifecycle")!.Start(new DemoContext(Today));
        var m = run.Model;
        var e = run.Schedule.Events[0];
        var day = m.X(e.Start.AddDays(1)) - m.X(e.Start);
        m.Command("h:ds:0:move:0");
        m.Drop($"0,move,{F(day)},0");
        Assert.True(run.IsDone(0));
        m.Command("h:ds:0:move:0");
        m.Command("h:de");
        Assert.True(run.IsDone(1));
        ((DemoAction)run.Controls[0]).Run();
        Assert.True(run.IsDone(2));

        run = DemoCatalog.Find("resources")!.Start(new DemoContext(Today));
        m = run.Model;
        ((DemoAction)run.Controls[0]).Run();
        Assert.True(run.IsDone(0));
        m.Select("0");
        ((DemoAction)run.Controls[2]).Run();
        Assert.True(run.IsDone(1));
        ((DemoAction)run.Controls[3]).Run();
        Assert.True(run.IsDone(2));

        run = DemoCatalog.Find("selection-range")!.Start(new DemoContext(Today));
        m = run.Model;
        m.OnScroll(0, 0, 1220, 400);
        m.Command("h:vr");
        m.OnScroll(300, 0, 1220, 400);
        m.Command("h:vr");
        Assert.True(run.IsDone(1));
    }
}
