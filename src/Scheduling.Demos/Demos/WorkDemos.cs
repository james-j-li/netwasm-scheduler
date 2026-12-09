using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.6 part 2: several resources on one event (units), effort-driven work, split events and buffers.</summary>
internal static class WorkDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("assignments", DemoCatalog.Work, "Several resources on one event",
            "An event can take several resources, each with its units (1 is full time): it has a bar on every row it uses, and two half-time jobs on one row do not overlap.",
            Assignments,
            new DemoStep("Hover Lift beams: its bars on the other rows are outlined", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id].Name == "Lift beams") { Touch = "Tap Lift beams: its bars on the other rows are outlined" },
            new DemoStep("Drag Lift beams on the Crane row along: all three bars move", (m, p) => p.Moved > 0) { Touch = "Hold Lift beams on the Crane row and drag it along: all three bars move" },
            new DemoStep("Drop its bar on Ben onto Dana: only that one changes rows", (m, p) => Is(m, "Lift beams", e => e.IsAssignedTo(3))) { Touch = "Hold its bar on Ben and drag it onto Dana: only that one changes rows" }),

        new("effort-driven", DemoCatalog.Work, "Effort-driven work",
            "An effort-driven event shares its work between its resources: a second full-time resource halves the time it takes, a half-time one cuts it by a third.",
            EffortDriven,
            new DemoStep("Let Jon help: 16 h of wiring takes 8 h", (m, p) => Is(m, "Wiring", e => e.AssignmentCount > 1 && e.Duration == TimeSpan.FromHours(8))),
            new DemoStep("Make Jon half time: it takes longer again", (m, p) => Is(m, "Wiring", e => e.AssignmentCount > 1 && e.Duration > TimeSpan.FromHours(8))),
            new DemoStep("Switch effort-driven off: more hands, same length", (m, p) => Is(m, "Wiring", e => !e.EffortDriven))),

        new("split-events", DemoCatalog.Work, "Split events",
            "An event can pause and go on later: its parts are bars of their own joined by a dotted line, and the pause is free time another job can use.",
            SplitEvents,
            new DemoStep("Drag the second part of Big order later: its pause grows", (m, p) => Is(m, "Big order", e => e.Splits.Count == 1 && e.Splits[0].Gap > TimeSpan.FromHours(4))) { Touch = "Hold the second part of Big order and drag it later: its pause grows" },
            new DemoStep("Drag that part back onto the first: they join", (m, p) => Is(m, "Big order", e => e.Splits.Count == 0)) { Touch = "Hold that part and drag it back onto the first: they join" },
            new DemoStep("Shift-drag Big order: the whole event moves", (m, p) => m.LastAction.Value.StartsWith("Moved “Big order”", StringComparison.Ordinal)) { Touch = "Tap Big order, press Move whole on next drag, then hold it and drag: the whole event moves" }),

        new("buffers", DemoCatalog.Work, "Buffers",
            "Set-up and clean-up time before and after an event are thin hatched tails: they keep the row busy, so they count for overlaps and levelling, but links ignore them.",
            Buffers,
            new DemoStep("Press Level: Bake B waits for Bake A's cool-down", (m, p) => p.Count("level") > 0 && Is(m, "Bake B", e => !e.Conflict)),
            new DemoStep("Give Bake A longer buffers: they overlap Bake B again", (m, p) => Is(m, "Bake A", e => e.BufferAfter == TimeSpan.FromHours(3)) && Is(m, "Bake B", e => e.Conflict)),
            new DemoStep("Undo, twice", (m, p) => p.Undos > 1)),
    ];

    private static bool Is(TimelineModel m, string name, Func<ScheduledEvent, bool> test) =>
        Kit.IdOf(m.Schedule, name) is var id && id >= 0 && test(m.Schedule.Events[id]);

    /// <summary>Each event: its resources with their units, and when it runs.</summary>
    private static Func<string> Log(Schedule schedule, TimelineModel timeline) => () =>
    {
        _ = timeline.Revision.Value;
        var text = new StringBuilder();
        foreach (var e in schedule.Events)
        {
            text.Append(e.Name.PadRight(12)).Append(Kit.When(e.Start)).Append(" → ").Append(Kit.When(e.End)).Append("  ");
            var first = true;
            foreach (var a in e.Assignments)
            {
                text.Append(first ? "" : " + ").Append(schedule.Resources[a.ResourceId].Name).Append(' ').Append(TimeText.Num(a.Units * 100, 0)).Append('%');
                first = false;
            }

            text.Append(e.EffortDriven ? "  effort-driven, " + Kit.Hours(e.Work) + " of work in " + Kit.Hours(e.Duration) : "").Append(e.Conflict ? "  overlaps" : "").Append('\n');
        }

        return text.ToString();
    };

    private static DemoInstance Assignments(DemoContext ctx)
    {
        // <snippet assignments>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var anna = schedule.AddResource("Anna");
        var ben = schedule.AddResource("Ben");
        var crane = schedule.AddResource("Crane");
        schedule.AddResource("Dana");
        var lift = schedule.AddEvent("Lift beams", anna.Id, TimeSpan.FromHours(12), ctx.Now.AddHours(2));
        schedule.AddAssignment(lift.Id, crane.Id);              // full time
        schedule.AddAssignment(lift.Id, ben.Id, 0.5);           // half time
        var survey = schedule.AddEvent("Survey", ben.Id, TimeSpan.FromHours(14));
        schedule.SetUnits(survey.Id, ben.Id, 0.5);              // two half-time jobs on Ben: no overlap
        var paint = schedule.AddEvent("Paint", anna.Id, TimeSpan.FromHours(10));
        schedule.AddDependency(lift.Id, paint.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 1, DependencyMode = DependencyMode.All });
        // From the host's editor, each one undo step:
        // timeline.AddAssignment(paint.Id, ben.Id, 1); timeline.SetUnits(lift.Id, ben.Id, 1);
        // timeline.Reassign(lift.Id, ben.Id, dana.Id); timeline.RemoveAssignment(lift.Id, crane.Id);
        // </snippet>
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = Log(schedule, timeline),
            Controls =
            [
                new DemoToggle("Ben paints too", () => { _ = timeline.Revision.Value; return schedule.Events[paint.Id].IsAssignedTo(ben.Id); }, on =>
                {
                    if (on) timeline.AddAssignment(paint.Id, ben.Id); else timeline.RemoveAssignment(paint.Id, ben.Id);
                    p.Mark("ben");
                }) { Title = "timeline.AddAssignment(paint.Id, ben.Id)" },
                Kit.Choice("Ben on Lift beams", [("Half time", 0.5), ("Full time", 1.0)],
                    () => { _ = timeline.Revision.Value; return schedule.Events[lift.Id].UnitsOn(ben.Id); },
                    v => { if (schedule.Events[lift.Id].IsAssignedTo(ben.Id)) timeline.SetUnits(lift.Id, ben.Id, v); }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance EffortDriven(DemoContext ctx)
    {
        // <snippet effort-driven>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var ivy = schedule.AddResource("Ivy");
        var jon = schedule.AddResource("Jon");
        var kai = schedule.AddResource("Kai");
        var wiring = schedule.AddEvent("Wiring", ivy.Id, TimeSpan.FromHours(16));
        schedule.SetEffortDriven(wiring.Id, true);              // 16 h of effort, shared by its resources
        var test = schedule.AddEvent("Test", kai.Id, TimeSpan.FromHours(4));
        schedule.AddDependency(wiring.Id, test.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 3, DependencyMode = DependencyMode.All });
        // A second full-time resource halves it (one undo):
        // timeline.AddAssignment(wiring.Id, jon.Id);
        // </snippet>
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = Log(schedule, timeline),
            Controls =
            [
                new DemoToggle("Jon helps", () => { _ = timeline.Revision.Value; return schedule.Events[wiring.Id].IsAssignedTo(jon.Id); }, on =>
                {
                    if (on) timeline.AddAssignment(wiring.Id, jon.Id); else timeline.RemoveAssignment(wiring.Id, jon.Id);
                    p.Mark("jon");
                }) { Title = "timeline.AddAssignment(wiring.Id, jon.Id)" },
                Kit.Choice("Jon", [("Full time", 1.0), ("Half time", 0.5)],
                    () => { _ = timeline.Revision.Value; return schedule.Events[wiring.Id].IsAssignedTo(jon.Id) ? schedule.Events[wiring.Id].UnitsOn(jon.Id) : 1.0; },
                    v => { if (schedule.Events[wiring.Id].IsAssignedTo(jon.Id)) timeline.SetUnits(wiring.Id, jon.Id, v); }),
                new DemoToggle("Effort-driven", () => { _ = timeline.Revision.Value; return schedule.Events[wiring.Id].EffortDriven; },
                    on => timeline.SetEffortDriven(wiring.Id, on)) { Title = "timeline.SetEffortDriven(wiring.Id, on)" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance SplitEvents(DemoContext ctx)
    {
        // <snippet split-events>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var press = schedule.AddResource("Press");
        var finish = schedule.AddResource("Finishing");
        var order = schedule.AddEvent("Big order", press.Id, TimeSpan.FromHours(12));
        var rush = schedule.AddEvent("Rush", press.Id, TimeSpan.FromHours(4), ctx.Now.AddHours(5));
        var trim = schedule.AddEvent("Trim", finish.Id, TimeSpan.FromHours(6));
        schedule.AddDependency(order.Id, trim.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 4, DependencyMode = DependencyMode.All });
        // Big order stops at 13:00 for 4 working hours (one undo); the rush job fits in the pause:
        timeline.Split(order.Id, ctx.Now.AddHours(5), TimeSpan.FromHours(4));
        // </snippet>
        timeline.SetScale(14);
        _ = rush;
        timeline.History.Clear();
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    text.Append(e.Name.PadRight(10));
                    for (var k = 0; k < e.SegmentCount; k++)
                    {
                        text.Append(k == 0 ? "" : "  ·  ").Append(Kit.When(e.SegmentStart(k))).Append(" → ").Append(Kit.When(e.SegmentEnd(k)));
                    }

                    text.Append(e.Conflict ? "  overlaps" : "").Append('\n');
                }

                return text.ToString();
            },
            Controls =
            [
                new DemoAction("Split at 13:00", () => timeline.Split(order.Id, schedule.Events[order.Id].Start.AddHours(5), TimeSpan.FromHours(4)))
                {
                    Title = "timeline.Split(order.Id, at, TimeSpan.FromHours(4))",
                    Enabled = () => { _ = timeline.Revision.Value; return schedule.Events[order.Id].Splits.Count == 0; },
                },
                new DemoAction("Join", () => timeline.Join(order.Id)) { Title = "timeline.Join(order.Id)" },
                Kit.Touch(timeline, "Move whole on next drag", TouchActions.MoveWhole),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Buffers(DemoContext ctx)
    {
        // <snippet buffers>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var oven = schedule.AddResource("Oven");
        var line = schedule.AddResource("Line");
        var a = schedule.AddEvent("Bake A", oven.Id, TimeSpan.FromHours(5), ctx.Now.AddHours(1));
        schedule.SetBuffers(a.Id, TimeSpan.FromHours(1), TimeSpan.FromHours(2)); // pre-heat, cool down
        var b = schedule.AddEvent("Bake B", oven.Id, TimeSpan.FromHours(5), ctx.Now.AddHours(6));
        var pack = schedule.AddEvent("Pack A", line.Id, TimeSpan.FromHours(3));
        schedule.AddDependency(a.Id, pack.Id);                                  // starts when Bake A ends, not its buffer
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 1, DependencyMode = DependencyMode.All });
        // timeline.SetBuffers(a.Id, TimeSpan.FromHours(2), TimeSpan.FromHours(3)); // one undo
        // </snippet>
        timeline.SetScale(20);
        _ = b;
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    text.Append(e.Name.PadRight(8)).Append(Kit.When(e.Start)).Append(" → ").Append(Kit.When(e.End));
                    if (e.BufferStart != e.Start || e.BufferEnd != e.End)
                    {
                        text.Append("  row busy ").Append(Kit.When(e.BufferStart)).Append(" → ").Append(Kit.When(e.BufferEnd));
                    }

                    text.Append(e.Conflict ? "  overlaps" : "").Append('\n');
                }

                return text.ToString();
            },
            Controls =
            [
                Kit.Choice("Bake A buffers", [("None", 0), ("1 h + 2 h", 1), ("2 h + 3 h", 2)],
                    () => { _ = timeline.Revision.Value; return (int)schedule.Events[a.Id].BufferBefore.TotalHours; },
                    v => timeline.SetBuffers(a.Id, TimeSpan.FromHours(v), TimeSpan.FromHours(v == 0 ? 0 : v + 1))),
                new DemoAction("Level", () =>
                {
                    timeline.Level();
                    p.Mark("level");
                }) { Title = "timeline.Level()" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
