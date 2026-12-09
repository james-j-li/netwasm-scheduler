using System.Globalization;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 2, step 2: ExternalDrag's drops (the browser side is external.mjs; here its commands are sent by hand).</summary>
[Collection("external drag")]
public class ExternalDragTests
{
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);

    private static TimelineModel Model(bool transfer = false, Action<EventTransferArgs>? leave = null, Action<EventTransferArgs>? receive = null)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var a = s.AddResource("North crew");
        s.AddResource("South crew");
        s.AddEvent("Survey", a.Id, TimeSpan.FromHours(3));
        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions { AllowEventTransfer = transfer, OnEventLeave = leave, OnEventReceive = receive });
        m.OnScroll(0, 0, 1400, 400);
        return m;
    }

    private static string F(double v) => v.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void A_drop_makes_the_event_with_one_undo()
    {
        var m = Model();
        ExternalDropArgs? seen = null;
        using var drag = ExternalDrag.Make(".jobs li", key => "payload " + key, new ExternalDragOptions
        {
            Target = m,
            OnExternalDrop = a =>
            {
                seen = a;
                a.Create = new ExternalCreate("Fit kitchen", TimeSpan.FromHours(4));
            },
        });
        var x = m.X(Monday.AddDays(1).AddHours(2)); // Tuesday 10:00
        var y = m.RowBounds(1).Top + 5;               // South crew
        var before = m.Schedule.EventCount;
        var undo = m.History.UndoCount;
        ExternalDrag.Command("begin:" + TypeId(drag) + ":job-7:0:Fit kitchen");
        ExternalDrag.Command("over:" + m.InstanceKey + ":" + F(x) + ":" + F(y));
        Assert.Contains(ExternalJs.Calls, c => c.StartsWith("show " + m.InstanceKey + " ", StringComparison.Ordinal) && c.EndsWith("Fit kitchen", StringComparison.Ordinal));
        ExternalDrag.Command("drop:" + m.InstanceKey + ":" + F(x) + ":" + F(y));
        Assert.NotNull(seen);
        Assert.Equal("payload job-7", seen!.Payload);
        Assert.Equal(1, seen.ResourceId);
        Assert.Equal(Monday.AddDays(1).AddHours(2), seen.SnappedTime);
        Assert.Equal(before + 1, m.Schedule.EventCount);
        var made = m.Schedule.Events[seen.CreatedId!.Value];
        Assert.Equal("Fit kitchen", made.Name);
        Assert.Equal(TimeSpan.FromHours(4), made.Work);
        Assert.Equal(undo + 1, m.History.UndoCount);
        m.History.Undo();
        Assert.Equal(before, m.Schedule.EventCount);
    }

    [Fact]
    public void A_refused_place_draws_refused_and_a_drop_there_makes_nothing()
    {
        var m = Model();
        var entered = 0;
        var left = 0;
        using var drag = ExternalDrag.Make(".jobs li", (object?)null, new ExternalDragOptions
        {
            Target = m,
            AcceptDrop = a => a.ResourceId == 0,
            OnExternalDragEnter = _ => entered++,
            OnExternalDragLeave = _ => left++,
        });
        var x = F(m.X(Monday.AddHours(4)));
        ExternalDrag.Command("begin:" + TypeId(drag) + ":a:1:Job");
        ExternalJs.Calls.Clear();
        ExternalDrag.Command("over:" + m.InstanceKey + ":" + x + ":" + F(m.RowBounds(1).Top + 5));
        Assert.Contains(ExternalJs.Calls, c => c.Contains(" refused ", StringComparison.Ordinal));
        var before = m.Schedule.EventCount;
        ExternalDrag.Command("drop:" + m.InstanceKey + ":" + x + ":" + F(m.RowBounds(1).Top + 5));
        Assert.Equal(before, m.Schedule.EventCount);
        Assert.Equal(1, entered);
        Assert.Equal(1, left);
    }

    [Fact]
    public void Without_a_drop_callback_the_item_becomes_an_event_of_the_preview_length()
    {
        var m = Model();
        using var drag = ExternalDrag.Make(".jobs li", (object?)null, new ExternalDragOptions { Target = m, Work = TimeSpan.FromHours(3) });
        var before = m.Schedule.EventCount;
        ExternalDrag.Command("kpick:" + TypeId(drag) + ":k1:Paint hall");
        Assert.Contains(ExternalJs.Calls, c => c.StartsWith("say Picked up Paint hall", StringComparison.Ordinal));
        ExternalDrag.Command("kmove:1:1");
        ExternalDrag.Command("kdrop");
        Assert.Equal(before + 1, m.Schedule.EventCount);
        var made = m.Schedule.Events[^1];
        Assert.Equal("Paint hall", made.Name);
        Assert.Equal(1, made.ResourceId);
        Assert.Equal(TimeSpan.FromHours(3), made.Work);
    }

    [Fact]
    public void Transfer_moves_an_event_with_one_undo_on_each_side_only_when_both_allow_it()
    {
        EventTransferArgs? left = null, received = null;
        var a = Model(transfer: true, leave: e => left = e);
        var b = Model(transfer: true, receive: e => received = e);
        var closed = Model(transfer: false);
        ExternalDrag.Connect(a, b, closed);
        var x = F(b.X(Monday.AddDays(2)));
        var y = F(b.RowBounds(1).Top + 5);
        ExternalDrag.Command("t:" + a.InstanceKey + ":0:0:Survey");
        var targets = ExternalJs.Calls.Last(c => c.StartsWith("targets ", StringComparison.Ordinal))[8..].Split(',');
        Assert.Contains(b.InstanceKey.ToString(CultureInfo.InvariantCulture), targets);
        Assert.DoesNotContain(closed.InstanceKey.ToString(CultureInfo.InvariantCulture), targets);  // it does not allow transfer
        ExternalDrag.Command("drop:" + b.InstanceKey + ":" + x + ":" + y);
        Assert.True(a.Schedule.Events[0].IsRemoved);
        Assert.Equal(2, b.Schedule.EventCount);
        Assert.NotNull(left);
        Assert.Same(left, received);
        Assert.Equal("Survey", received!.Name);
        Assert.Equal(1, received.ResourceId);
        Assert.Equal(1, a.History.UndoCount);
        Assert.Equal(1, b.History.UndoCount);
        a.History.Undo();
        Assert.False(a.Schedule.Events[0].IsRemoved);

        ExternalDrag.Command("t:" + closed.InstanceKey + ":0:0:Survey");
        ExternalDrag.Command("drop:" + b.InstanceKey + ":" + x + ":" + y);
        Assert.False(closed.Schedule.Events[0].IsRemoved);
        Assert.Equal(2, b.Schedule.EventCount);
    }

    // The source id ExternalDrag gave the selector (the last "source" call is the newest).
    private static int TypeId(ExternalDrag drag) => (int)typeof(ExternalDrag).GetField("_id", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(drag)!;
}
