using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.6 part 2: levelling with options (priorities, a range, resources, splits, a longest delay).</summary>
internal static class LevelDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("level-options", DemoCatalog.Engine, "Levelling options",
            "Levelling can respect priorities (the higher keeps its place), touch only some resources, split work around what is in the way and cap how far anything is delayed; the list says what moved and by how much.",
            LevelOptionsDemo,
            new DemoStep("Press Level: Repair, priority 900, keeps its place", (m, p) => p.Count("level") > 0 && m.Schedule.ConflictCount == 0),
            new DemoStep("Undo, allow splits and level again: Batch B works around Repair", (m, p) => p.Count("split") > 0),
            new DemoStep("Undo, choose Lathe only and level: the Mill keeps its overlaps", (m, p) => p.Count("lathe") > 0)),
    ];

    private static DemoInstance LevelOptionsDemo(DemoContext ctx)
    {
        // <snippet level-options>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var mill = schedule.AddResource("Mill");
        var lathe = schedule.AddResource("Lathe");
        var batchA = schedule.AddEvent("Batch A", mill.Id, TimeSpan.FromHours(6));
        var batchB = schedule.AddEvent("Batch B", mill.Id, TimeSpan.FromHours(8));
        var repair = schedule.AddEvent("Repair", mill.Id, TimeSpan.FromHours(3), ctx.Now.AddHours(3));
        schedule.AddEvent("Shafts", lathe.Id, TimeSpan.FromHours(5));
        schedule.AddEvent("Gears", lathe.Id, TimeSpan.FromHours(4), ctx.Now.AddHours(2));
        schedule.SetPriority(repair.Id, 900);                    // 0 to 1,000; 500 by default
        schedule.SetPriority(batchA.Id, 300);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 2 });
        var options = new LevelOptions { RespectPriority = true, AllowSplits = false, MaxDelay = null, Resources = null };
        // One undo; the result lists every event that moved, from where to where:
        // LevelResult? result = timeline.Level(options);
        // </snippet>
        _ = (batchB, lathe);
        timeline.SetScale(20);
        var p = ctx.Probe;
        var splits = new Signal<bool>(false);
        var priority = new Signal<bool>(true);
        var only = new Signal<int>(-1);
        var last = new Signal<LevelResult?>(null);
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Revision.Value; return TimeText.Int(schedule.ConflictCount) + " overlapping. " + timeline.LastAction.Value; },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                if (last.Value is { } r)
                {
                    foreach (var m in r.Moves)
                    {
                        text.Append(schedule.Events[m.EventId].Name.PadRight(9)).Append(Kit.When(m.From)).Append(" → ").Append(Kit.When(m.To))
                            .Append("  +").Append(Kit.Hours(m.Delay)).Append(m.Split ? ", split" : "").Append('\n');
                    }
                }

                return text.Length == 0 ? "Press Level: what moves, and by how much, is listed here." : "Moved:\n" + text;
            },
            Controls =
            [
                new DemoToggle("Respect priority", () => priority.Value, on => priority.Value = on) { Title = "options.RespectPriority" },
                new DemoToggle("Allow splits", () => splits.Value, on => splits.Value = on) { Title = "options.AllowSplits" },
                Kit.Choice("Resources", [("All", -1), ("Mill", 0), ("Lathe", 1)], () => only.Value, v => only.Value = v),
                new DemoAction("Level", () =>
                {
                    options.RespectPriority = priority.Peek();
                    options.AllowSplits = splits.Peek();
                    options.Resources = only.Peek() < 0 ? null : new[] { only.Peek() };
                    var result = timeline.Level(options);
                    last.Value = result;
                    p.Mark("level");
                    foreach (var m in result?.Moves ?? Array.Empty<LevelMove>())
                    {
                        if (m.Split)
                        {
                            p.Mark("split");
                            break;
                        }
                    }

                    if (only.Peek() == 1 && result is { Moves.Count: > 0 })
                    {
                        p.Mark("lathe");
                    }
                }) { Title = "timeline.Level(options)" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
