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
            new DemoStep("Drag the end of Booked slot: its work changes, its start cannot", (m, p) => Is(m, "Booked slot", e => e.Work != TimeSpan.FromHours(7))) { Touch = "Tap Booked slot and drag its right handle: its work changes, its start cannot" }),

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

        new("valid-range", DemoCatalog.Limits, "Valid range",
            "ValidRange keeps the axis inside a window: scrolling, zooming out, GoTo, Today and ZoomToFit stop at its ends, the rest is hatched (on the minimap too).",
            ValidRange,
            new DemoStep("Scroll right to the end of the shoot: it stops at the hatch", (m, p) => p.Count("end") > 0) { Touch = "Swipe left to the end of the shoot: it stops at the hatch" },
            new DemoStep("Press Today: it is outside the range, so the view stays", (m, p) => m.LastAction.Value.Contains("outside the valid range", StringComparison.Ordinal)),
            new DemoStep("Press Open the end: now it scrolls on to the edit", (m, p) => m.ValidRange is { End: null })),

        new("hidden-days", DemoCatalog.Limits, "Hidden days",
            "HiddenDays gives days of the week no width: the weekend goes, and an event placed on it shows as a seam mark between Friday and Monday.",
            HiddenDays,
            new DemoStep("Click the seam mark between Friday and Monday: Weekend delivery", (m, p) => Is(m, "Weekend delivery", e => m.Selected.Value == e.Id)) { Touch = "Tap the seam mark between Friday and Monday: Weekend delivery" },
            new DemoStep("Drag Wrap-up past the seam: it lands on Monday", (m, p) => Is(m, "Wrap-up", e => e.Start.DayOfWeek == DayOfWeek.Monday)) { Touch = "Hold Wrap-up and drag it past the seam: it lands on Monday" },
            new DemoStep("Turn off Hide the weekend", (m, p) => m.HiddenDays is null)),

        new("visible-hours", DemoCatalog.Limits, "Visible hours",
            "VisibleHours folds the night away at Hours and Days zoom: 08 to 18 here, stretched over the day, so a drag past the fold lands the next morning.",
            VisibleHours,
            new DemoStep("Press Hours: only 08 to 18 show", (m, p) => m.Preset.Value?.Name == "Hours") { Touch = "Tap Hours: only 08 to 18 show" },
            new DemoStep("Drag Late call past the fold: it lands the next morning", (m, p) => Is(m, "Late call", e => e.Start.Date != m.Schedule.ProjectStart.Date)) { Touch = "Hold Late call and drag it past the fold: it lands the next morning" },
            new DemoStep("Pick 06–22 in Visible hours", (m, p) => m.VisibleHours is { From: 6 })),
    ];

    private static bool Is(TimelineModel m, string name, Func<ScheduledEvent, bool> test) =>
        Kit.IdOf(m.Schedule, name) is var id && id >= 0 && test(m.Schedule.Events[id]);

    private static DemoInstance EditFlags(DemoContext ctx)
    {
        // <snippet edit-flags>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Studio A");
        var b = schedule.AddResource("Studio B");
        var audit = schedule.AddEvent("Audit", a.Id, TimeSpan.FromHours(9));
        var mix = schedule.AddEvent("Mixdown", a.Id, TimeSpan.FromHours(8), ctx.Now.AddDays(1));
        var slot = schedule.AddEvent("Booked slot", b.Id, TimeSpan.FromHours(7), ctx.Now.AddHours(1));
        schedule.AddEvent("Free session", b.Id, TimeSpan.FromHours(8), ctx.Now.AddDays(2));
        schedule.SetEditFlags(audit.Id, new EventEditFlags { Editable = false });                    // nothing: a lock
        schedule.SetEditFlags(mix.Id, new EventEditFlags { ResourceEditable = false });              // along its row only
        schedule.SetEditFlags(slot.Id, new EventEditFlags { StartEditable = false });                // its end only
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 1 });
        timeline.SetScale(12);                                                                         // snippet-hide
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
        schedule.AddEvent("Sound check", stage.Id, TimeSpan.FromHours(8));
        schedule.SetEditFlags(live.Id, new EventEditFlags { AllowOverlap = false });
        schedule.ScheduleAll();
        // Or for every event: new TimelineOptions { AllowOverlap = false }.
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 3 });
        timeline.SetScale(14);                                                       // snippet-hide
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
        var fitting = schedule.AddEvent("Fitting", a.Id, TimeSpan.FromHours(5), ctx.Now.AddHours(1));
        schedule.AddEvent("Alterations", shop.Id, TimeSpan.FromHours(10));
        schedule.AddEvent("Pick-up", b.Id, TimeSpan.FromHours(8), ctx.Now.AddDays(2));
        // Between now and Thursday evening, in either fitting room.
        schedule.SetConstrainTo(fitting.Id, new EventArea
        {
            From = ctx.Now.Date,
            To = ctx.Now.Date.AddDays(((int)DayOfWeek.Thursday - (int)ctx.Now.DayOfWeek + 7) % 7).AddHours(17),
            ResourceIds = [a.Id, b.Id],
        });
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 5 });
        timeline.SetScale(10);                                                       // snippet-hide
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

    private static DemoInstance ValidRange(DemoContext ctx)
    {
        Action reachedTheEnd = () => ctx.Probe.Mark("end");
        // <snippet valid-range>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var camera = schedule.AddResource("Camera");
        var sound = schedule.AddResource("Sound");
        var edit = schedule.AddResource("Edit suite");
        schedule.AddEvent("Recce", camera.Id, TimeSpan.FromHours(16));
        schedule.AddEvent("Shoot, week 1", camera.Id, TimeSpan.FromHours(40), ctx.Now.AddDays(7));
        schedule.AddEvent("Sound, week 1", sound.Id, TimeSpan.FromHours(40), ctx.Now.AddDays(7));
        schedule.AddEvent("Shoot, week 2", camera.Id, TimeSpan.FromHours(32), ctx.Now.AddDays(14));
        schedule.AddEvent("Pick-ups", sound.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(16));
        schedule.AddEvent("Assembly edit", edit.Id, TimeSpan.FromHours(40), ctx.Now.AddDays(21));
        schedule.ScheduleAll();
        var shootEnd = ctx.Now.Date.AddDays(19);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 1,
            // The two weeks of the shoot: Monday of week 1 to Friday night of week 2.
            ValidRange = new TimeWindow { Start = ctx.Now.Date.AddDays(7), End = shootEnd },
            OnVisibleRangeChanged = a =>
            {
                if (a.End >= shootEnd)
                {
                    reachedTheEnd();
                }
            },
        });
        // Later, from code (the middle of the screen stays put): timeline.SetValidRange(new TimeWindow { Start = from });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Today", timeline.GoToToday) { Title = "timeline.GoToToday()" },
                new DemoAction("Zoom to fit", () => timeline.ZoomToFit()) { Title = "timeline.ZoomToFit(): the range, not the whole project" },
                new DemoAction("Open the end", () => timeline.SetValidRange(new TimeWindow { Start = ctx.Now.Date.AddDays(7) }))
                { Title = "timeline.SetValidRange(new TimeWindow { Start = from })" },
            ],
        };
    }

    private static DemoInstance HiddenDays(DemoContext ctx)
    {
        // <snippet hidden-days>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var crew = schedule.AddResource("Crew");
        var everyDay = new WorkCalendar(TimeSpan.FromHours(8), TimeSpan.FromHours(17),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday);
        var vans = schedule.AddResource("Vans", everyDay);
        schedule.AddEvent("Build", crew.Id, TimeSpan.FromHours(24));
        schedule.AddEvent("Wrap-up", crew.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(4));   // Friday to Monday
        schedule.AddEvent("Weekend delivery", vans.Id, TimeSpan.FromHours(5), ctx.Now.AddDays(5));   // Saturday: hidden
        schedule.AddEvent("Collection", vans.Id, TimeSpan.FromHours(4), ctx.Now.AddDays(7));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 2,
            HiddenDays = new[] { DayOfWeek.Saturday, DayOfWeek.Sunday },
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoToggle("Hide the weekend", () =>
                {
                    _ = timeline.Revision.Value;
                    return timeline.HiddenDays is not null;
                }, v => timeline.SetHiddenDays(v ? new[] { DayOfWeek.Saturday, DayOfWeek.Sunday } : null))
                { Title = "timeline.SetHiddenDays(new[] { DayOfWeek.Saturday, DayOfWeek.Sunday })" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance VisibleHours(DemoContext ctx)
    {
        // <snippet visible-hours>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var late = new WorkCalendar(TimeSpan.FromHours(8), TimeSpan.FromHours(22),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        var studio = schedule.AddResource("Studio", late);
        var desk = schedule.AddResource("Desk");
        schedule.AddEvent("Morning show", studio.Id, TimeSpan.FromHours(3));
        schedule.AddEvent("Late call", studio.Id, TimeSpan.FromHours(2), ctx.Now.AddHours(8));     // 16:00
        schedule.AddEvent("Planning", desk.Id, TimeSpan.FromHours(4), ctx.Now.AddHours(1));
        schedule.AddEvent("Next day", desk.Id, TimeSpan.FromHours(6), ctx.Now.AddDays(1));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 4,
            VisibleHours = new HourRange(8, 18),
        });
        timeline.SetScale(15);                                                       // snippet-hide
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Days", () => timeline.ZoomToPreset("Days")) { Title = "timeline.ZoomToPreset(\"Days\"): a day as wide as without the fold" },
                new DemoAction("Hours", () => timeline.ZoomToPreset("Hours")) { Title = "timeline.ZoomToPreset(\"Hours\")" },
                Kit.Choice("Visible hours", [("08–18", "8"), ("06–22", "6"), ("All", "")], () =>
                {
                    _ = timeline.Revision.Value;
                    return timeline.VisibleHours is { } h ? TimeText.Int(h.From) : "";
                }, v => timeline.SetVisibleHours(v == "" ? null : v == "8" ? new HourRange(8, 18) : new HourRange(6, 22))),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
