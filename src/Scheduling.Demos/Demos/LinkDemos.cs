using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Links: drawing them, selecting them, the loop refusal, the critical path.</summary>
internal static class LinkDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("link-drag", DemoCatalog.Links, "Link by dragging",
            "Hover or select a bar and a dot appears past its end: drag it onto another bar to make that one wait for it. From the keyboard: L, go to the other, Enter.",
            LinkDrag,
            new DemoStep("Drag the dot at the end of Design onto Build", (m, p) => p.LinksAdded > 0) { Touch = "Tap Design, then drag the dot at its end onto Build" },
            new DemoStep("Select Test, press L, then ] to go to Release, then Enter", (m, p) => p.LinksAdded > 1) { Touch = "Tap Test, then press the L, ] and Enter buttons" },
            new DemoStep("Undo a link with Ctrl+Z", (m, p) => p.LinksAdded > 0 && p.Undos > 0) { Touch = "Undo a link with the Undo button" }),

        new("link-types", DemoCatalog.Links, "Link types",
            "Finish to start, start to start, finish to finish and start to finish, with leads drawn dashed: drag a bar's end dot or its start dot, and drop on the other bar's left half (its start) or right half (its finish). The pill names the type.",
            LinkTypes,
            new DemoStep("Drag the start dot of Pour onto the left half of Screed: start to start", (m, p) => Kit.Links(m.Schedule, DependencyType.StartToStart) > 1) { Touch = "Tap Pour, then drag its start dot onto the left half of Screed: start to start" },
            new DemoStep("Drag the end dot of Cure onto the right half of Seal: finish to finish", (m, p) => Kit.Links(m.Schedule, DependencyType.FinishToFinish) > 1) { Touch = "Tap Cure, then drag its end dot onto the right half of Seal: finish to finish" },
            new DemoStep("Click a line, then give it another type with a button", (m, p) => p.Count("type") > 0) { Touch = "Tap a line, then give it another type with a button" }),

        new("link-select", DemoCatalog.Links, "Select a link",
            "Click a line to select it: a chip shows its lag, Delete removes it, and a double-click (or Enter) asks the page for a lag editor (OnDependencyRequest).",
            LinkSelect,
            new DemoStep("Click a line to select it", (m, p) => m.SelectedDependency.Value is not null) { Touch = "Tap a line to select it" },
            new DemoStep("Double-click it (or press Enter) and give it a lag", (m, p) => p.LagsChanged > 0) { Touch = "Double-tap it and give it a lag" },
            new DemoStep("Select a line and press Delete", (m, p) => p.LinksRemoved > 0) { Touch = "Tap a line and press Delete selected" }),

        new("loop-refusal", DemoCatalog.Links, "Loops are refused",
            "Write → Storyboard → Shoot: making Write wait for Shoot would close a loop, so it is refused. Dragging the dot of Shoot over Write says “Would loop” and lets go.",
            LoopRefusal,
            new DemoStep("Select Shoot and press L to start a link from the keyboard", (m, p) => m.LinkingFrom.Value is not null) { Touch = "Tap Shoot and press the L button to start a link" },
            new DemoStep("Press ↑ twice to reach Write, then Enter: refused, and the status line names the loop", (m, p) => m.LastAction.Value.Contains("would make a loop", StringComparison.Ordinal)) { Touch = "Press ↑ twice to reach Write, then Enter: refused, and the status line names the loop" },
            new DemoStep("Try it from code with the button: Link returns false", (m, p) => p.Count("code") > 0)),

        new("critical-path", DemoCatalog.Links, "The critical path",
            "The chain that decides when the project ends, kept current through every edit; the hover card shows every other event's slack.",
            CriticalPath,
            new DemoStep("Turn on the critical path", (m, p) => m.ShowCritical.Value),
            new DemoStep("Hover a bar that is not critical: the card shows its slack", (m, p) => m.ShowCritical.Value && m.Hovered.Value is int id && !m.Schedule.Events[id].Critical) { Touch = "Tap a bar that is not critical: the card shows its slack" },
            new DemoStep("Make Print longer than its slack: the path moves to it", (m, p) => m.ShowCritical.Value && Kit.IdOf(m.Schedule, "Print") is var id && id >= 0 && m.Schedule.Events[id].Critical) { Touch = "Tap Print and drag its right handle past its slack: the path moves to it" }),
    ];

    private static DemoInstance LinkDrag(DemoContext ctx)
    {
        // <snippet link-drag>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var product = schedule.AddResource("Product");
        var engineering = schedule.AddResource("Engineering");
        var ops = schedule.AddResource("Ops");
        schedule.AddEvent("Design", product.Id, TimeSpan.FromHours(16));
        schedule.AddEvent("Build", engineering.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(2));
        schedule.AddEvent("Test", ops.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(1));
        schedule.AddEvent("Release", ops.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            DependencyMode = DependencyMode.All,   // show every line, not only the hovered chain
        });
        // From code: timeline.Link(from, to, lag: TimeSpan.FromHours(2)) (false on a loop), timeline.Unlink(from, to).
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [Kit.Key(timeline, "L", "l"), Kit.Key(timeline, "]", "]"), Kit.Key(timeline, "Enter", "Enter"), .. Kit.UndoRedo(timeline)],
        };
    }

    private static DemoInstance LinkTypes(DemoContext ctx)
    {
        // <snippet link-types>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var concrete = schedule.AddResource("Concrete crew");
        var finishes = schedule.AddResource("Finishes");
        var site = schedule.AddResource("Site");
        var form = schedule.AddEvent("Formwork", concrete.Id, TimeSpan.FromHours(12));
        var pour = schedule.AddEvent("Pour", concrete.Id, TimeSpan.FromHours(8));
        var cure = schedule.AddEvent("Cure", concrete.Id, TimeSpan.FromHours(18));
        var trowel = schedule.AddEvent("Trowel", finishes.Id, TimeSpan.FromHours(6));
        schedule.AddEvent("Screed", finishes.Id, TimeSpan.FromHours(6), ctx.Now.AddDays(4));
        schedule.AddEvent("Seal", finishes.Id, TimeSpan.FromHours(4), ctx.Now.AddDays(6));
        var inspect = schedule.AddEvent("Inspect", site.Id, TimeSpan.FromHours(3));
        var watch = schedule.AddEvent("Night watch", site.Id, TimeSpan.FromHours(6));
        schedule.AddDependency(form.Id, pour.Id, TimeSpan.FromHours(-2));                                // a lead: pour 2 h before the forms are done
        schedule.AddDependency(pour.Id, trowel.Id, TimeSpan.FromHours(3), DependencyType.StartToStart);  // trowel 3 h after the pour starts
        schedule.AddDependency(pour.Id, cure.Id);
        schedule.AddDependency(cure.Id, inspect.Id, TimeSpan.Zero, DependencyType.FinishToFinish);       // inspected as it finishes curing
        schedule.AddDependency(cure.Id, watch.Id, TimeSpan.Zero, DependencyType.StartToFinish);          // the watch ends when curing starts
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 1, DependencyMode = DependencyMode.All });
        // From code: timeline.Link(from, to, lag, DependencyType.FinishToFinish), timeline.SetDependencyType(from, to, type).
        // </snippet>
        var p = ctx.Probe;
        DemoAction Type(string label, DependencyType type) => new(label, () =>
        {
            if (timeline.SelectedDependency.Value is (int from, int to))
            {
                timeline.SetDependencyType(from, to, type);
                p.Mark("type");
            }
        }) { Title = "timeline.SetDependencyType(from, to, DependencyType." + type + ")" };

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [Type("FS", DependencyType.FinishToStart), Type("SS", DependencyType.StartToStart), Type("FF", DependencyType.FinishToFinish), Type("SF", DependencyType.StartToFinish)],
            Log = () => timeline.SelectedDependency.Value is (int f, int t) && schedule.DependencyOf(f, t) is { } d
                ? "DependencyOf(" + schedule.Events[f].Name + ", " + schedule.Events[t].Name + ") = { Type: " + d.Type + ", Lag: " + TimelineModel.Lag(d.Lag) + " }"
                : "Click or tap a line to see its type.",
        };
    }

    private static DemoInstance LinkSelect(DemoContext ctx)
    {
        // <snippet link-select>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var kitchen = schedule.AddResource("Kitchen");
        var floor = schedule.AddResource("Front of house");
        var prep = schedule.AddEvent("Prep", kitchen.Id, TimeSpan.FromHours(12));
        var cook = schedule.AddEvent("Cook", kitchen.Id, TimeSpan.FromHours(16));
        var lay = schedule.AddEvent("Lay tables", floor.Id, TimeSpan.FromHours(10));
        var serve = schedule.AddEvent("Serve banquet", floor.Id, TimeSpan.FromHours(12));
        schedule.AddDependency(prep.Id, cook.Id);
        schedule.AddDependency(cook.Id, serve.Id, TimeSpan.FromHours(1));
        schedule.AddDependency(lay.Id, serve.Id);
        schedule.ScheduleAll();
        var link = new Signal<DependencyRequestArgs?>(null);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 2,
            DependencyMode = DependencyMode.All,
            // A double-click on a line, or Enter on a selected one: the page's own lag editor.
            OnDependencyRequest = a => link.Value = a,
        });
        // The editor calls timeline.SetLag(a.From, a.To, lag) or timeline.Unlink(a.From, a.To).
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [Kit.Key(timeline, "Delete selected", "Delete"), .. Kit.UndoRedo(timeline)],
            Popup = () => link.Value is { } a ? LagEditor(timeline, a, link) : null,
        };
    }

    private static DemoPopup LagEditor(TimelineModel m, DependencyRequestArgs a, Signal<DependencyRequestArgs?> link)
    {
        var s = m.Schedule;
        var hours = TimeText.Num((s.LagOf(a.From, a.To) ?? TimeSpan.Zero).TotalHours);
        void Close() => link.Value = null;
        return new DemoPopup(s.Events[a.To].Name + " waits for " + s.Events[a.From].Name, a.ClientX, a.ClientY + 10,
        [
            new DemoText("Lag (working hours)", () => hours, v => hours = v),
            new DemoAction("Save", () =>
            {
                Close();
                if (TimeText.TryNum(hours, out var h))
                {
                    m.SetLag(a.From, a.To, TimeSpan.FromMinutes(Math.Round(h * 4) * 15));
                }
            }),
            new DemoAction("Remove link", () =>
            {
                Close();
                m.Unlink(a.From, a.To);
            }),
            new DemoAction("Cancel", Close),
        ], Close);
    }

    private static DemoInstance LoopRefusal(DemoContext ctx)
    {
        // <snippet loop-refusal>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var writers = schedule.AddResource("Writers");
        var art = schedule.AddResource("Art dept");
        var crew = schedule.AddResource("Shoot crew");
        var write = schedule.AddEvent("Write", writers.Id, TimeSpan.FromHours(16));
        var board = schedule.AddEvent("Storyboard", art.Id, TimeSpan.FromHours(16));
        var shoot = schedule.AddEvent("Shoot", crew.Id, TimeSpan.FromHours(16));
        schedule.AddDependency(write.Id, board.Id);
        schedule.AddDependency(board.Id, shoot.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 5, DependencyMode = DependencyMode.All });
        // Write waiting for Shoot would close a loop: timeline.Link(shoot.Id, write.Id) returns false and
        // LastAction names the loop; the engine says so up front:
        var loop = schedule.CycleIfLinked(shoot.Id, write.Id);          // Shoot, Write, Storyboard
        // </snippet>
        var p = ctx.Probe;
        var said = new Signal<string>("");
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => (said.Value.Length > 0 ? said.Value + " " : "") + timeline.LastAction.Value,
            Controls =
            [
                Kit.Key(timeline, "L", "l"), Kit.Key(timeline, "↑", "ArrowUp"), Kit.Key(timeline, "Enter", "Enter"),
                new DemoAction("Link(Shoot, Write) from code", () =>
                {
                    var ok = timeline.Link(shoot.Id, write.Id);
                    said.Value = "Link returned " + (ok ? "true" : "false") + ".";
                    p.Mark("code");
                }) { Title = "timeline.Link(shoot.Id, write.Id)" },
            ],
            Log = () => "CycleIfLinked(Shoot, Write) = [" + Names(schedule, loop) + "]",
        };
    }

    private static string Names(Schedule s, int[] ids)
    {
        var names = "";
        foreach (var id in ids)
        {
            names += (names.Length == 0 ? "" : ", ") + s.Events[id].Name;
        }

        return names;
    }

    private static DemoInstance CriticalPath(DemoContext ctx)
    {
        // <snippet critical-path>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var press = schedule.AddResource("Press");
        var design = schedule.AddResource("Design");
        var bindery = schedule.AddResource("Bindery");
        var art = schedule.AddResource("Illustrator");
        var copy = schedule.AddEvent("Copy edit", design.Id, TimeSpan.FromHours(16));
        var layout = schedule.AddEvent("Layout", design.Id, TimeSpan.FromHours(12));
        var cover = schedule.AddEvent("Cover", art.Id, TimeSpan.FromHours(10));
        var print = schedule.AddEvent("Print", press.Id, TimeSpan.FromHours(12));
        var bind = schedule.AddEvent("Bind", bindery.Id, TimeSpan.FromHours(16));
        schedule.AddDependency(copy.Id, layout.Id);
        schedule.AddDependency(layout.Id, bind.Id);
        schedule.AddDependency(cover.Id, print.Id);
        schedule.AddDependency(print.Id, bind.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, DependencyMode = DependencyMode.All });
        // A toolbar button: returns the ms the first pass took; from then on it is kept current on every edit.
        // double ms = timeline.ToggleCritical();   timeline.ShowCritical.Value says whether it is shown
        // Each event's e.Critical, e.Slack and e.LateStart are filled in.
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                if (!timeline.ShowCritical.Value)
                {
                    return "The critical path is off.";
                }

                _ = timeline.Revision.Value;
                var text = "Slack: ";
                foreach (var e in schedule.Events)
                {
                    text += e.Name + " " + (e.Critical ? "critical" : Kit.Hours(e.Slack)) + " · ";
                }

                return text + "project ends " + TimeText.DateAndTime(schedule.ProjectEnd) + ".";
            },
            Controls =
            [
                new DemoToggle("Critical path", () => timeline.ShowCritical.Value, _ => timeline.ToggleCritical()) { Title = "timeline.ToggleCritical()" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
