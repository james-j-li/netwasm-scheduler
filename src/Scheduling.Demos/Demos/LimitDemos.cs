using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Limits (0.7.0): what a user may do to each event, and where.</summary>
internal static class LimitDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("edit-flags", DemoCatalog.Limits, "Per-event edit flags",
            "Editable, StartEditable, DurationEditable and ResourceEditable on an event (null: the TimelineOptions default of the same name): a locked edge has no handle, a bar that cannot move shows a lock.",
            EditFlags,
            new DemoStep("Select Audit: it is locked, and shows a lock", (m, p) => Is(m, "Audit", e => m.Selected.Value == e.Id)) { Touch = "Tap Audit: it is locked, and shows a lock" },
            new DemoStep("Drag Mixdown later: it moves along its row only", (m, p) => Is(m, "Mixdown", e => e.NotBefore != m.Schedule.ProjectStart.AddDays(1) && e.ResourceId == 0)) { Touch = "Hold Mixdown and drag it later: it moves along its row only" },
            new DemoStep("Drag the end of Booked slot: its work changes, its start cannot", (m, p) => Is(m, "Booked slot", e => e.Work != TimeSpan.FromHours(6))) { Touch = "Tap Booked slot and drag its right handle: its work changes, its start cannot" }),

        new("no-overlap", DemoCatalog.Limits, "No-overlap events",
            "AllowOverlap = false on an event: a drop over it (or of it over another) is refused, the bar goes back and the status line says why.",
            NoOverlap,
            new DemoStep("Drag Demo onto Live show: refused, and the status says why", (m, p) => m.LastAction.Value.Contains("would overlap", StringComparison.Ordinal)) { Touch = "Hold Demo and drag it onto Live show: refused, and the status says why" },
            new DemoStep("Drag Demo next to Live show instead", (m, p) => Is(m, "Demo", e => e.NotBefore != m.Schedule.ProjectStart.AddDays(1))) { Touch = "Hold Demo and drag it next to Live show instead" },
            new DemoStep("Turn on Live show may overlap, and drop Demo onto it", (m, p) => Is(m, "Live show", e => e.Conflict)) { Touch = "Turn on Live show may overlap, then hold Demo and drag it onto Live show" }),

        new("constrain-to", DemoCatalog.Limits, "Constrain to a window",
            "ConstrainTo gives an event an area: a time window, some resources, a calendar. While it is dragged the area is tinted and the rest dimmed; a drop outside is refused.",
            ConstrainTo,
            new DemoStep("Drag Fitting inside the tinted area: it moves", (m, p) => Is(m, "Fitting", e => e.NotBefore != m.Schedule.ProjectStart.AddHours(1) && e.ConstrainTo is not null)) { Touch = "Hold Fitting and drag it inside the tinted area: it moves" },
            new DemoStep("Drop it outside the area (past Thursday, or on Workshop): refused", (m, p) => m.LastAction.Value.Contains("must stay", StringComparison.Ordinal) && m.LastAction.Value.StartsWith("Not allowed", StringComparison.Ordinal)) { Touch = "Hold it and drop it outside the area (past Thursday, or on Workshop): refused" },
            new DemoStep("Press Lift the limit: it may go anywhere", (m, p) => Is(m, "Fitting", e => e.ConstrainTo is null))),
    ];

    private static bool Is(TimelineModel m, string name, Func<ScheduledEvent, bool> test) =>
        Kit.IdOf(m.Schedule, name) is var id && id >= 0 && test(m.Schedule.Events[id]);

    private static DemoInstance EditFlags(DemoContext ctx)
    {
        // <snippet edit-flags>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Studio A");
        var b = schedule.AddResource("Studio B");
        var audit = schedule.AddEvent("Audit", a.Id, TimeSpan.FromHours(5));
        var mix = schedule.AddEvent("Mixdown", a.Id, TimeSpan.FromHours(8), ctx.Now.AddDays(1));
        var slot = schedule.AddEvent("Booked slot", b.Id, TimeSpan.FromHours(6), ctx.Now.AddHours(2));
        schedule.AddEvent("Free session", b.Id, TimeSpan.FromHours(6), ctx.Now.AddDays(2));
        schedule.SetEditFlags(audit.Id, new EventEditFlags { Editable = false });                    // nothing: a lock
        schedule.SetEditFlags(mix.Id, new EventEditFlags { ResourceEditable = false });              // along its row only
        schedule.SetEditFlags(slot.Id, new EventEditFlags { StartEditable = false });                // its end only
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 1 });
        // From code, one undo: timeline.SetEditFlags(id, new EventEditFlags { Editable = false });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoToggle("Audit locked", () =>
                {
                    _ = timeline.Revision.Value;
                    return schedule.Events[audit.Id].Editable == false;
                }, v => timeline.SetEditFlags(audit.Id, new EventEditFlags { Editable = v ? false : null }))
                { Title = "timeline.SetEditFlags(id, new EventEditFlags { Editable = false })" },
            ],
        };
    }

    private static DemoInstance NoOverlap(DemoContext ctx)
    {
        // <snippet no-overlap>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var stage = schedule.AddResource("Stage");
        var hall = schedule.AddResource("Hall");
        var live = schedule.AddEvent("Live show", stage.Id, TimeSpan.FromHours(6), ctx.Now.AddDays(1));
        schedule.AddEvent("Demo", hall.Id, TimeSpan.FromHours(4), ctx.Now.AddDays(1));
        schedule.AddEvent("Sound check", stage.Id, TimeSpan.FromHours(3));
        schedule.SetEditFlags(live.Id, new EventEditFlags { AllowOverlap = false });
        schedule.ScheduleAll();
        // Or for every event: new TimelineOptions { AllowOverlap = false }.
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 3 });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoToggle("Live show may overlap", () =>
                {
                    _ = timeline.Revision.Value;
                    return schedule.Events[live.Id].AllowOverlap != false;
                }, v => timeline.SetEditFlags(live.Id, new EventEditFlags { AllowOverlap = v ? null : false }))
                { Title = "timeline.SetEditFlags(id, new EventEditFlags { AllowOverlap = false })" },
            ],
        };
    }

    private static DemoInstance ConstrainTo(DemoContext ctx)
    {
        // <snippet constrain-to>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Fitting room A");
        var b = schedule.AddResource("Fitting room B");
        var shop = schedule.AddResource("Workshop");
        var fitting = schedule.AddEvent("Fitting", a.Id, TimeSpan.FromHours(4), ctx.Now.AddHours(1));
        schedule.AddEvent("Alterations", shop.Id, TimeSpan.FromHours(10));
        schedule.AddEvent("Pick-up", b.Id, TimeSpan.FromHours(2), ctx.Now.AddDays(2));
        // Between now and Thursday evening, in either fitting room.
        schedule.SetConstrainTo(fitting.Id, new EventArea
        {
            From = ctx.Now.Date,
            To = ctx.Now.Date.AddDays(((int)DayOfWeek.Thursday - (int)ctx.Now.DayOfWeek + 7) % 7).AddHours(17),
            ResourceIds = [a.Id, b.Id],
        });
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 5 });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Lift the limit", () => timeline.SetConstrainTo(fitting.Id, null)) { Title = "timeline.SetConstrainTo(id, null)" },
            ],
        };
    }
}
