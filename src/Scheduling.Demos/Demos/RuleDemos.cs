using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Scheduling rules: constraints, deadlines, pinned events, backward and as late as possible.</summary>
internal static class RuleDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("constraints", DemoCatalog.Rules, "Constraints",
            "Each event can have a date rule: finish no earlier than (an opening bracket at the date), start or finish no later than (a closing one), or must start or finish on (a filled pin); “start no earlier than”, which every drag sets, is not marked. Links come first: a rule they break is drawn in the conflict colour.",
            Constraints,
            new DemoStep("Drag Frame later: Inspect can no longer start by its date, and its bracket turns red", (m, p) => Is(m, "Inspect", e => e.ConstraintViolated)) { Touch = "Hold Frame and drag it later: Inspect can no longer start by its date, and its bracket turns red" },
            new DemoStep("Hover Inspect: the card names its rule and says it is not met", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id].Name == "Inspect") { Touch = "Tap Inspect: the card names its rule and says it is not met" },
            new DemoStep("Give the selected event a rule with a button", (m, p) => p.Count("rule") > 0)),

        new("deadlines", DemoCatalog.Rules, "Deadlines",
            "A deadline is a flag on the bar, not a rule the engine schedules by: when the event ends after it, the flag and the late part of the bar turn to the conflict colour, and the card says by how much.",
            Deadlines,
            new DemoStep("Make Paint longer, past its flag", (m, p) => Is(m, "Paint", e => e.MissesDeadline)) { Touch = "Tap Paint and drag its right handle past its flag" },
            new DemoStep("Hover Paint: the card says how late it is", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id] is { Name: "Paint", MissesDeadline: true }) { Touch = "Tap Paint: the card says how late it is" },
            new DemoStep("Move the deadline with the button", (m, p) => p.Count("deadline") > 0)),

        new("pinned", DemoCatalog.Rules, "Pinned events",
            "A pinned event stays where it is put, whatever its links say. Alt-drag a bar to pin it where you let go (one undo); a link it breaks is drawn dashed in the conflict colour, and its card says by how much.",
            Pinned,
            new DemoStep("Alt-drag Roof to the left, before Walls ends: pinned, and the link turns dashed red", (m, p) => Is(m, "Roof", e => e.IsPinned) && Kit.IdOf(m.Schedule, "Walls") is var w && m.Schedule.LinkSlip(w, Kit.IdOf(m.Schedule, "Roof")) > TimeSpan.Zero) { Touch = "Tap Roof, press Pin on next drop, then hold Roof and drag it left, before Walls ends: the link turns dashed red" },
            new DemoStep("Hover Roof: its card gives how far the link is broken", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id] is { Name: "Roof", IsPinned: true }) { Touch = "Tap Roof: its card gives how far the link is broken" },
            new DemoStep("Undo once: the move and the pin go back together", (m, p) => p.Undos > 0 && Is(m, "Roof", e => !e.IsPinned))),

        new("backward", DemoCatalog.Rules, "Backward scheduling",
            "Scheduled back from a deadline: every event is as late as what waits for it allows, and the marker at the end of the project becomes its start. A drag sets “start no later than”.",
            Backward,
            new DemoStep("Make Rehearse longer: what comes before it moves earlier, the opening holds", (m, p) => p.Resized > 0) { Touch = "Tap Rehearse and drag its right handle: what comes before it moves earlier, the opening holds" },
            new DemoStep("Switch the project to forward and back again", (m, p) => p.Count("direction") > 1)),

        new("alap", DemoCatalog.Rules, "As late as possible",
            "In a forward project, an event set “as late as possible” uses its slack: it sits against what waits for it (or the project's end), and never delays anything.",
            AsLateAsPossible,
            new DemoStep("Make Fit-out longer: Order signs, as late as possible, moves later with Open", (m, p) => Is(m, "Fit-out", f => f.Work > TimeSpan.FromHours(18)) && Is(m, "Order signs", e => e.Constraint == ConstraintType.AsLateAsPossible && e.End == m.Schedule.Events[Kit.IdOf(m.Schedule, "Open")].Start)) { Touch = "Tap Fit-out and drag its right handle: Order signs, as late as possible, moves later with Open" },
            new DemoStep("Switch Order signs to as soon as possible with the button", (m, p) => Is(m, "Order signs", e => e.Constraint == ConstraintType.AsSoonAsPossible))),

        .. ConflictDemos.All(),
    ];

    private static bool Is(TimelineModel m, string name, Func<ScheduledEvent, bool> test) =>
        Kit.IdOf(m.Schedule, name) is var id && id >= 0 && test(m.Schedule.Events[id]);

    private static DemoInstance Constraints(DemoContext ctx)
    {
        // <snippet constraints>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var build = schedule.AddResource("Build crew");
        var trades = schedule.AddResource("Trades");
        var office = schedule.AddResource("Office");
        var frame = schedule.AddEvent("Frame", build.Id, TimeSpan.FromHours(9));
        var inspect = schedule.AddEvent("Inspect", trades.Id, TimeSpan.FromHours(6));
        var wire = schedule.AddEvent("Wire", trades.Id, TimeSpan.FromHours(10));
        var order = schedule.AddEvent("Order tiles", office.Id, TimeSpan.FromHours(7));
        var deliver = schedule.AddEvent("Delivery", office.Id, TimeSpan.Zero);
        schedule.AddDependency(frame.Id, inspect.Id);
        schedule.AddDependency(inspect.Id, wire.Id);
        schedule.SetConstraint(inspect.Id, ConstraintType.StartNoLaterThan, ctx.Now.AddDays(1).AddHours(2));  // "]"
        schedule.SetConstraint(wire.Id, ConstraintType.FinishNoEarlierThan, ctx.Now.AddDays(2).AddHours(8)); // "["
        schedule.SetConstraint(order.Id, ConstraintType.MustStartOn, ctx.Now.AddDays(1).AddHours(2));       // a pin
        schedule.SetConstraint(deliver.Id, ConstraintType.FinishNoLaterThan, ctx.Now.AddDays(2).AddHours(9));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 3, DependencyMode = DependencyMode.All });
        // From code: timeline.SetConstraint(id, ConstraintType.MustFinishOn, date) (one undo); e.ConstraintViolated.
        // </snippet>
        timeline.SetScale(11);
        var p = ctx.Probe;
        DemoAction Rule(string label, ConstraintType type, int days) => new(label, () =>
        {
            if (timeline.Selected.Value is int id)
            {
                var e = schedule.Events[id];
                timeline.SetConstraint(id, type, type == ConstraintType.AsSoonAsPossible ? null : e.Start.Date.AddDays(days).AddHours(type == ConstraintType.FinishNoLaterThan ? 17 : 8));
                p.Mark("rule");
            }
        }) { Title = "timeline.SetConstraint(id, ConstraintType." + type + ", date)", Enabled = () => timeline.Selected.Value is not null };

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                Rule("No earlier than +1 day", ConstraintType.StartNoEarlierThan, 1),
                Rule("Finish no later than today", ConstraintType.FinishNoLaterThan, 0),
                Rule("Must start on +2 days", ConstraintType.MustStartOn, 2),
                Rule("Clear", ConstraintType.AsSoonAsPossible, 0),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Deadlines(DemoContext ctx)
    {
        // <snippet deadlines>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var shop = schedule.AddResource("Paint shop");
        var fit = schedule.AddResource("Fitters");
        var prep = schedule.AddEvent("Prep", shop.Id, TimeSpan.FromHours(8));
        var paint = schedule.AddEvent("Paint", shop.Id, TimeSpan.FromHours(10));
        var hang = schedule.AddEvent("Hang doors", fit.Id, TimeSpan.FromHours(12));
        var trim = schedule.AddEvent("Trim", fit.Id, TimeSpan.FromHours(6));
        schedule.AddDependency(prep.Id, paint.Id);
        schedule.AddDependency(hang.Id, trim.Id);
        schedule.SetDeadline(paint.Id, ctx.Now.AddDays(2).AddHours(6));   // Wednesday 14:00: met (it ends Tuesday)
        schedule.SetDeadline(trim.Id, ctx.Now.AddDays(1).AddHours(6));    // Tuesday 14:00: missed
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 6, DependencyMode = DependencyMode.All });
        // From code: timeline.SetDeadline(id, date) (one undo); e.MissesDeadline.
        // </snippet>
        timeline.SetScale(11);
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Trim's deadline a day later", () =>
                {
                    timeline.SetDeadline(trim.Id, schedule.Events[trim.Id].Deadline?.AddDays(1));
                    p.Mark("deadline");
                }) { Title = "timeline.SetDeadline(trim.Id, deadline.AddDays(1))" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Pinned(DemoContext ctx)
    {
        // <snippet pinned>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var masons = schedule.AddResource("Masons");
        var roofers = schedule.AddResource("Roofers");
        var crane = schedule.AddResource("Crane");
        var walls = schedule.AddEvent("Walls", masons.Id, TimeSpan.FromHours(9));
        var roof = schedule.AddEvent("Roof", roofers.Id, TimeSpan.FromHours(9));
        var gutters = schedule.AddEvent("Gutters", roofers.Id, TimeSpan.FromHours(6));
        var lift = schedule.AddEvent("Crane lift", crane.Id, TimeSpan.FromHours(7));
        schedule.AddDependency(walls.Id, roof.Id);
        schedule.AddDependency(roof.Id, gutters.Id);
        schedule.Pin(lift.Id, ctx.Now.AddDays(1).AddHours(1));   // booked: it stays there
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 1, DependencyMode = DependencyMode.All });
        // From code: timeline.Pin(id, start), timeline.Unpin(id); schedule.LinkSlip(from, to) is how far a link is broken.
        // </snippet>
        timeline.SetScale(11);
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                Kit.Touch(timeline, "Pin on next drop", TouchActions.PinHere),
                new DemoAction("Unpin the selected event", () =>
                {
                    if (timeline.Selected.Value is int id)
                    {
                        timeline.Unpin(id);
                    }
                }) { Title = "timeline.Unpin(id)" },
                .. Kit.UndoRedo(timeline),
            ],
            Log = () =>
            {
                _ = timeline.Revision.Value;
                return "LinkSlip(Walls, Roof) = " + Kit.Hours(schedule.LinkSlip(walls.Id, roof.Id));
            },
        };
    }

    private static DemoInstance Backward(DemoContext ctx)
    {
        // <snippet backward>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var cast = schedule.AddResource("Cast");
        var crew = schedule.AddResource("Stage crew");
        var front = schedule.AddResource("Front of house");
        var learn = schedule.AddEvent("Learn lines", cast.Id, TimeSpan.FromHours(16));
        var rehearse = schedule.AddEvent("Rehearse", cast.Id, TimeSpan.FromHours(14));
        var set = schedule.AddEvent("Build set", crew.Id, TimeSpan.FromHours(20));
        var tickets = schedule.AddEvent("Sell tickets", front.Id, TimeSpan.FromHours(12));
        var open = schedule.AddEvent("Opening night", front.Id, TimeSpan.Zero);
        schedule.AddDependency(learn.Id, rehearse.Id);
        schedule.AddDependency(rehearse.Id, open.Id);
        schedule.AddDependency(set.Id, open.Id);
        schedule.AddDependency(tickets.Id, open.Id);
        // Back from Friday, 17:00: everything as late as the opening allows.
        schedule.SetDirection(ScheduleDirection.Backward, ctx.Now.AddDays(4).AddHours(9));
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 4, DependencyMode = DependencyMode.All });
        // </snippet>
        var p = ctx.Probe;
        var deadline = ctx.Now.AddDays(4).AddHours(9);
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                Kit.Choice("Direction", [("Backward", ScheduleDirection.Backward), ("Forward", ScheduleDirection.Forward)],
                    () =>
                    {
                        _ = timeline.Revision.Value;
                        return schedule.Direction;
                    },
                    d =>
                    {
                        schedule.SetDirection(d, d == ScheduleDirection.Backward ? deadline : null);
                        p.Mark("direction");
                    }),
                .. Kit.UndoRedo(timeline),
            ],
            Log = () =>
            {
                _ = timeline.Revision.Value;
                return schedule.Direction == ScheduleDirection.Backward
                    ? "Direction = Backward, ProjectDeadline = " + Kit.When(deadline) + ", FirstStart = " + Kit.When(schedule.FirstStart)
                    : "Direction = Forward, ProjectEnd = " + Kit.When(schedule.ProjectEnd);
            },
        };
    }

    private static DemoInstance AsLateAsPossible(DemoContext ctx)
    {
        // <snippet alap>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var builders = schedule.AddResource("Builders");
        var office = schedule.AddResource("Office");
        var fitout = schedule.AddEvent("Fit-out", builders.Id, TimeSpan.FromHours(18));
        var open = schedule.AddEvent("Open", builders.Id, TimeSpan.Zero);
        var signs = schedule.AddEvent("Order signs", office.Id, TimeSpan.FromHours(8));
        var flyers = schedule.AddEvent("Print flyers", office.Id, TimeSpan.FromHours(8));
        schedule.AddDependency(fitout.Id, open.Id);
        schedule.AddDependency(signs.Id, open.Id);
        schedule.AddDependency(flyers.Id, open.Id);
        schedule.SetConstraint(signs.Id, ConstraintType.AsLateAsPossible);   // just in time for the opening
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 2, DependencyMode = DependencyMode.All });
        // </snippet>
        timeline.SetScale(11);
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                Kit.Choice("Order signs", [("As late as possible", ConstraintType.AsLateAsPossible), ("As soon as possible", ConstraintType.AsSoonAsPossible)],
                    () =>
                    {
                        _ = timeline.Revision.Value;
                        return schedule.Events[signs.Id].Constraint;
                    },
                    c => timeline.SetConstraint(signs.Id, c)),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
