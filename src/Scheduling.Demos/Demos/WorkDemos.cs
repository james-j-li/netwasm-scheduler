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
            new DemoStep("Hover Lift beams: its bars on the other rows are outlined", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id].Name == "Lift beams"),
            new DemoStep("Drag Lift beams on the Crane row along: all three bars move", (m, p) => p.Moved > 0),
            new DemoStep("Drop its bar on Ben onto Dana: only that one changes rows", (m, p) => Is(m, "Lift beams", e => e.IsAssignedTo(3)))),

        new("effort-driven", DemoCatalog.Work, "Effort-driven work",
            "An effort-driven event shares its work between its resources: a second full-time resource halves the time it takes, a half-time one cuts it by a third.",
            EffortDriven,
            new DemoStep("Let Jon help: 16 h of wiring takes 8 h", (m, p) => Is(m, "Wiring", e => e.AssignmentCount > 1 && e.Duration == TimeSpan.FromHours(8))),
            new DemoStep("Make Jon half time: it takes longer again", (m, p) => Is(m, "Wiring", e => e.AssignmentCount > 1 && e.Duration > TimeSpan.FromHours(8))),
            new DemoStep("Switch effort-driven off: more hands, same length", (m, p) => Is(m, "Wiring", e => !e.EffortDriven))),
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
}
