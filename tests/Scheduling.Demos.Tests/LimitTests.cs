using System.Globalization;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0: per-event edit flags, no overlap and areas, driven like timeline.mjs drives them.</summary>
public class LimitTests
{
    private static readonly DateTime Today = new(2027, 3, 10);

    private static string F(double v) => v.ToString(CultureInfo.InvariantCulture);

    private static int IdOf(Schedule s, string name) => s.Events.First(e => e.Name == name).Id;

    // The bar's classes as the view would draw it.
    private static string Classes(TimelineModel m, int id)
    {
        m.OnScroll(0, 0, 1400, 400);
        foreach (var row in m.VisibleRows())
        {
            foreach (var bar in m.BarsIn(row))
            {
                if (bar.Id == id)
                {
                    return bar.Classes;
                }
            }
        }

        return "";
    }

    private static (Schedule S, TimelineModel M) Two(TimelineOptions? options = null, Action<Schedule>? setup = null)
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 3, 15, 8, 0, 0));
        s.AddResource("A");
        s.AddResource("B");
        s.AddEvent("One", 0, TimeSpan.FromHours(4));
        s.AddEvent("Two", 1, TimeSpan.FromHours(4), s.ProjectStart.AddDays(1));
        setup?.Invoke(s);
        s.ScheduleAll();
        return (s, new TimelineModel(s, options));
    }

    [Fact]
    public void Flags_refuse_before_CanEdit_and_fall_back_to_the_options()
    {
        var asked = 0;
        var (s, m) = Two(new TimelineOptions { CanEdit = _ => { asked++; return true; } }, s => s.SetEditFlags(0, new EventEditFlags { Editable = false }));
        var e = s.Events[0];
        var start = e.Start;
        var day = m.X(start.AddDays(1)) - m.X(start);
        m.Drop($"0,move,{F(day)},0");
        Assert.Equal(start, e.Start);
        Assert.Contains("is locked", m.LastAction.Value, StringComparison.Ordinal);
        Assert.Equal(0, asked);
        Assert.Contains("locked", Classes(m, 0), StringComparison.Ordinal);

        // One undo to unlock; then CanEdit is asked again.
        Assert.True(m.SetEditFlags(0, new EventEditFlags()));
        m.Drop($"0,move,{F(day)},0");
        Assert.Equal(start.AddDays(1), e.Start);
        Assert.Equal(1, asked);
        m.Undo();
        m.Undo();
        Assert.False(e.Editable);
        Assert.Equal(start, e.Start);

        // The defaults: no event may change its work.
        var (s2, m2) = Two(new TimelineOptions { DurationEditable = false });
        var hour = m2.X(s2.ProjectStart.AddHours(1)) - m2.X(s2.ProjectStart);
        m2.Drop($"0,resize,{F(2 * hour)},0");
        Assert.Equal(TimeSpan.FromHours(4), s2.Events[0].Work);
        Assert.Contains("is fixed", m2.LastAction.Value, StringComparison.Ordinal);
        Assert.Contains("lock-e", Classes(m2, 0), StringComparison.Ordinal);
        m2.Drop($"0,move,{F(2 * hour)},0");
        Assert.Equal(s2.ProjectStart.AddHours(2), s2.Events[0].Start);
    }

    [Fact]
    public void Row_and_start_flags_keep_their_part()
    {
        var (s, m) = Two(setup: s =>
        {
            s.SetEditFlags(0, new EventEditFlags { ResourceEditable = false });
            s.SetEditFlags(1, new EventEditFlags { StartEditable = false });
        });
        var down = m.RowTop(1) - m.RowTop(0);
        m.Drop($"0,move,0,{F(down)}");
        Assert.Equal(0, s.Events[0].ResourceId);
        Assert.Contains("stays on A", m.LastAction.Value, StringComparison.Ordinal);
        var hour = m.X(s.ProjectStart.AddHours(1)) - m.X(s.ProjectStart);
        var two = s.Events[1].Start;
        m.Drop($"1,move,{F(3 * hour)},0");
        Assert.Equal(two, s.Events[1].Start);
        m.Drop($"1,start,{F(hour)},0");
        Assert.Equal(two, s.Events[1].Start);
        m.Drop($"1,resize,{F(hour)},0");
        Assert.Equal(TimeSpan.FromHours(5), s.Events[1].Work);
        // The keyboard is refused the same way.
        m.Select("1");
        m.Command("key:ArrowRight:");
        Assert.Equal(two, s.Events[1].Start);
    }

    [Fact]
    public void A_drop_onto_an_event_that_allows_no_overlap_is_undone_without_a_redo()
    {
        var (s, m) = Two(setup: s => s.SetEditFlags(1, new EventEditFlags { AllowOverlap = false }));
        var one = s.Events[0];
        var start = one.Start;
        var day = m.X(start.AddDays(1)) - m.X(start);
        var down = m.RowTop(1) - m.RowTop(0);
        var undos = m.History.UndoCount;
        m.Drop($"0,move,{F(day)},{F(down)}");
        Assert.Equal((start, 0), (one.Start, one.ResourceId));
        Assert.Contains("would overlap “Two”", m.LastAction.Value, StringComparison.Ordinal);
        Assert.Equal(undos, m.History.UndoCount);
        Assert.False(m.History.CanRedo);
        // Beside it is fine.
        m.Drop($"0,move,{F(day * 2)},{F(down)}");
        Assert.Equal(1, one.ResourceId);
        // From code, the rules are the host's: not checked.
        m.Move(0, s.Events[1].Start, 1);
        Assert.True(one.Conflict);
    }

    [Fact]
    public void An_area_tints_where_the_bar_may_go_and_refuses_a_drop_outside()
    {
        var (s, m) = Two(setup: s => s.SetConstrainTo(0, new EventArea { From = s.ProjectStart, To = s.ProjectStart.AddDays(3), ResourceIds = [0] }));
        m.OnScroll(0, 0, 1400, 400);
        var one = s.Events[0];
        var start = one.Start;
        var day = m.X(start.AddDays(1)) - m.X(start);
        Assert.Contains("area", Classes(m, 0), StringComparison.Ordinal);
        m.Command("area:0");
        var rects = TimelineJs.LastArea.Split(';');
        Assert.Single(rects);
        Assert.StartsWith(F(Math.Round(m.X(s.ProjectStart))) + ",0,", rects[0], StringComparison.Ordinal);
        m.Drop($"0,move,{F(day)},0");
        Assert.Equal(start.AddDays(1), one.Start);
        m.Drop($"0,move,{F(day * 4)},0");
        Assert.Equal(start.AddDays(1), one.Start);
        Assert.Contains("must stay", m.LastAction.Value, StringComparison.Ordinal);
        m.Drop($"0,move,0,{F(m.RowTop(1) - m.RowTop(0))}");
        Assert.Equal(0, one.ResourceId);
        Assert.True(m.SetConstrainTo(0, null));
        m.Drop($"0,move,0,{F(m.RowTop(1) - m.RowTop(0))}");
        Assert.Equal(1, one.ResourceId);
    }

    [Fact]
    public void Levelling_leaves_a_locked_event_where_it_is()
    {
        var (s, m) = Two(setup: s =>
        {
            var x = s.AddEvent("Locked", 0, TimeSpan.FromHours(4));
            s.SetEditFlags(x.Id, new EventEditFlags { StartEditable = false });
            s.SetPriority(x.Id, 0);
        });
        var locked = s.Events[2];
        var at = locked.Start;
        m.Level();
        Assert.Equal(at, locked.Start);
        Assert.False(s.Events[0].Conflict);
        Assert.NotEqual(at, s.Events[0].Start);
    }

    [Fact]
    public void The_limit_demos_tick_their_steps()
    {
        var run = DemoCatalog.Find("edit-flags")!.Start(new DemoContext(Today));
        var m = run.Model;
        m.Select(IdOf(run.Schedule, "Audit").ToString(CultureInfo.InvariantCulture));
        Assert.True(run.IsDone(0));
        var mix = IdOf(run.Schedule, "Mixdown");
        var e = run.Schedule.Events[mix];
        var day = m.X(e.Start.AddDays(1)) - m.X(e.Start);
        m.Drop($"{mix},move,{F(day)},0");
        Assert.True(run.IsDone(1));
        var slot = IdOf(run.Schedule, "Booked slot");
        m.Drop($"{slot},resize,{F(day / 8)},0");
        Assert.True(run.IsDone(2));

        run = DemoCatalog.Find("no-overlap")!.Start(new DemoContext(Today));
        m = run.Model;
        var demo = IdOf(run.Schedule, "Demo");
        var up = m.RowTop(0) - m.RowTop(1);
        m.Drop($"{demo},move,0,{F(up)}");
        Assert.True(run.IsDone(0));
        Assert.False(run.IsDone(1));
        m.Drop($"{demo},move,{F(day * 2)},{F(up)}");
        Assert.True(run.IsDone(1));
        ((DemoToggle)run.Controls[0]).Set(true);
        var live = run.Schedule.Events[IdOf(run.Schedule, "Live show")];
        m.Move(demo, live.Start, live.ResourceId);
        Assert.True(run.IsDone(2));

        run = DemoCatalog.Find("constrain-to")!.Start(new DemoContext(Today));
        m = run.Model;
        var fit = IdOf(run.Schedule, "Fitting");
        var hour = m.X(run.Schedule.ProjectStart.AddHours(1)) - m.X(run.Schedule.ProjectStart);
        m.Drop($"{fit},move,{F(hour * 2)},0");
        Assert.True(run.IsDone(0));
        m.Drop($"{fit},move,0,{F(m.RowTop(2) - m.RowTop(0))}");
        Assert.True(run.IsDone(1));
        ((DemoAction)run.Controls[0]).Run();
        Assert.True(run.IsDone(2));
    }
}
