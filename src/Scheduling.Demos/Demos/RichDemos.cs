using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Rich events: time ranges, progress, milestones, several at once, the clipboard.</summary>
internal static class RichDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("time-ranges", DemoCatalog.RichEvents, "Time ranges and deadlines",
            "Named stretches of time behind the bars: across every row, a deadline (a range with no length), or on one resource; four tones, each with its own switch.",
            TimeRanges,
            new DemoStep("Hide the warning tone (the maintenance window)", (m, p) => !m.IsToneVisible(RangeTone.Warning)),
            new DemoStep("Hide every range", (m, p) => !m.ShowRanges.Value)),

        new("progress", DemoCatalog.RichEvents, "Progress",
            "The done part of a bar is filled with a mid tone of its colour; on the selected bar a grip drags it in 5% steps, and , and . change it by 5%.",
            Progress,
            new DemoStep("Select a bar and drag the grip at the edge of its done part", (m, p) => p.Tried(EditKind.Progress) > 0 && p.ProgressChanged > 0) { Touch = "Tap a bar and drag the grip at the edge of its done part" },
            new DemoStep("Press . until a bar is full (100%)", (m, p) => p.ProgressChanged > 0 && AnyFull(m.Schedule)) { Touch = "Press the . button until a bar is full (100%)" }),

        new("milestones", DemoCatalog.RichEvents, "Milestones",
            "An event with no work is a milestone: a diamond at its instant. Alt+click on empty space makes one; they move like bars, and links attach to them.",
            Milestones,
            new DemoStep("Alt+click on empty space to add a milestone", (m, p) => Kit.Milestones(m.Schedule) > 1) { Touch = "Hold empty space still, let go, and pick Add a milestone here" },
            new DemoStep("Drag a diamond to another day", (m, p) => p.LastRequest is { Kind: EditKind.Move } r && r.Work == TimeSpan.Zero && p.Moved > 0) { Touch = "Hold a diamond and drag it to another day" },
            new DemoStep("Link a bar to a milestone with the dot at its end", (m, p) => p.LinksAdded > 0) { Touch = "Tap a bar and drag the dot at its end onto a milestone" }),

        new("multi-select", DemoCatalog.RichEvents, "Several at once",
            "Ctrl+click adds a bar, Shift+click selects a run on a row, Shift+drag draws a band; then drag, the arrow keys or Delete act on all of them as one undo.",
            MultiSelect,
            new DemoStep("Select two or more bars (Ctrl+click, or Shift+drag on empty space)", (m, p) => m.Selection.Value.Count >= 2) { Touch = "Hold a bar still and let go, then tap another (or hold empty space and drag a box)" },
            new DemoStep("Drag one of them: they all move", (m, p) => p.LastChange is { } c && c.EventsUpdated.Count >= 2 && p.Tried(EditKind.Move) >= 2) { Touch = "Hold one of them and drag it: they all move" },
            new DemoStep("Press Delete to delete them all, then Ctrl+Z", (m, p) => p.EventsRemoved >= 2 && p.Undos > 0) { Touch = "Press Delete selected, then Undo" }),

        new("clipboard", DemoCatalog.RichEvents, "Copy, cut and paste",
            "Ctrl+C copies the selected events with the links among them; Ctrl+V pastes them where the pointer is, on its row; Ctrl+X cuts.",
            Clipboard,
            new DemoStep("Select Cut and Weld (Ctrl+click both) and press Ctrl+C", (m, p) => m.CanPaste) { Touch = "Hold Cut still and let go, tap Weld, then press Copy" },
            new DemoStep("Point at an empty day and press Ctrl+V: the link comes too", (m, p) => p.EventsAdded >= 2 && p.LinksAdded >= 1) { Touch = "Hold an empty day still, let go and pick Paste here: the link comes too" },
            new DemoStep("Select a bar and press Ctrl+X to cut it", (m, p) => m.LastAction.Value.StartsWith("Cut ", StringComparison.Ordinal)) { Touch = "Tap a bar and press Cut" }),
    ];

    private static bool AnyFull(Schedule s)
    {
        foreach (var e in s.Events)
        {
            if (!e.IsRemoved && !e.IsMilestone && e.PercentDone >= 1)
            {
                return true;
            }
        }

        return false;
    }

    private static DemoInstance TimeRanges(DemoContext ctx)
    {
        // <snippet time-ranges>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var line1 = schedule.AddResource("Line 1");
        var line2 = schedule.AddResource("Line 2");
        var line3 = schedule.AddResource("Line 3");
        schedule.AddEvent("Batch 41", line1.Id, TimeSpan.FromHours(14));
        schedule.AddEvent("Batch 42", line2.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        schedule.AddEvent("Batch 43", line3.Id, TimeSpan.FromHours(16));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 1 });
        var day = ctx.Now.Date;
        // Shown behind the bars, never scheduled, not undoable.
        timeline.AddRange(new TimeRange("service", "Maintenance", day.AddDays(2).AddHours(8), day.AddDays(2).AddHours(17), Tone: RangeTone.Warning));
        timeline.AddRange(new TimeRange("ship", "Ship by", day.AddDays(4).AddHours(12), day.AddDays(4).AddHours(12), Tone: RangeTone.Danger));
        timeline.AddRange(new TimeRange("audit", "Audit", day.AddDays(3).AddHours(8), day.AddDays(3).AddHours(17), ResourceId: line1.Id, Tone: RangeTone.Accent));
        timeline.AddRange(new TimeRange("training", "Training", day.AddDays(3), day.AddDays(4), ResourceId: line3.Id));
        // timeline.ShowRanges.Value = false; timeline.SetToneVisible(RangeTone.Warning, false);
        // </snippet>
        DemoToggle Tone(string label, RangeTone tone) => new(label, () => timeline.IsToneVisible(tone), v => timeline.SetToneVisible(tone, v));
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => timeline.ShowRanges.Value ? "A range with no length is a deadline: a line with a flag. A resource's range is hatched inside its row." : "Ranges are hidden.",
            Controls =
            [
                new DemoToggle("Ranges", () => timeline.ShowRanges.Value, v => timeline.ShowRanges.Value = v) { Title = "timeline.ShowRanges.Value" },
                Tone("Warning", RangeTone.Warning),
                Tone("Danger", RangeTone.Danger),
                Tone("Accent", RangeTone.Accent),
            ],
        };
    }

    private static DemoInstance Progress(DemoContext ctx)
    {
        // <snippet progress>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var framers = schedule.AddResource("Framers");
        var roofers = schedule.AddResource("Roofers");
        var sparks = schedule.AddResource("Electricians");
        var frame = schedule.AddEvent("Frame walls", framers.Id, TimeSpan.FromHours(16));
        var roof = schedule.AddEvent("Roof", roofers.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(1));
        var wire = schedule.AddEvent("First fix", sparks.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(2));
        schedule.ScheduleAll();
        schedule.SetPercentDone(frame.Id, 0.6);     // 0 to 1: shown, never scheduled
        schedule.SetPercentDone(roof.Id, 0.25);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 3 });
        // Undoable from code: timeline.SetPercentDone(wire.Id, 0.5);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                _ = timeline.Revision.Value;
                return frame.Name + " " + TimeText.Num(frame.PercentDone * 100, 0) + "% · " + roof.Name + " " + TimeText.Num(roof.PercentDone * 100, 0) + "% · "
                    + wire.Name + " " + TimeText.Num(wire.PercentDone * 100, 0) + "% done.";
            },
            Controls = [Kit.Key(timeline, ". (more done)", "."), .. Kit.UndoRedo(timeline)],
        };
    }

    private static DemoInstance Milestones(DemoContext ctx)
    {
        // <snippet milestones>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var dev = schedule.AddResource("Development");
        var release = schedule.AddResource("Release");
        var build = schedule.AddEvent("Feature freeze build", dev.Id, TimeSpan.FromHours(14));
        var rc = schedule.AddEvent("RC 1", release.Id, TimeSpan.Zero);     // no work: a milestone
        schedule.AddDependency(build.Id, rc.Id);
        schedule.AddEvent("Docs", dev.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        var menu = new Signal<ContextMenuArgs?>(null);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.IsMilestone ? 6 : e.ResourceId,
            DependencyMode = DependencyMode.All,
            // A long press on empty space (no Alt key on a phone): the menu offers a.Actions, Milestone among them.
            OnContextMenu = a => menu.Value = a,
        });
        // From code: timeline.Create(release.Id, start.AddDays(4), TimeSpan.Zero, "Go live");
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Add “Go live” from code", () => timeline.Create(release.Id, ctx.Now.AddDays(4), TimeSpan.Zero, "Go live")) { Title = "timeline.Create(resource, at, TimeSpan.Zero, name)" },
                .. Kit.UndoRedo(timeline),
            ],
            Popup = () => Kit.ActionsMenu(timeline, menu),
        };
    }

    private static DemoInstance MultiSelect(DemoContext ctx)
    {
        // <snippet multi-select>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        string[] vans = ["Van 1", "Van 2", "Van 3", "Van 4"];
        string[] stops = ["Depot", "North", "Harbour", "Market"];
        for (var v = 0; v < vans.Length; v++)
        {
            var van = schedule.AddResource(vans[v]);
            for (var d = 0; d < 3; d++)
            {
                schedule.AddEvent(stops[(v + d) % stops.Length] + " run", van.Id, TimeSpan.FromHours(10 + (v + d) % 3 * 2), ctx.Now.AddDays(d * 2).AddHours(v % 2 * 4));
            }
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        // From code: timeline.SelectMany(ids); timeline.Selection.Value; timeline.DeleteSelection();
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => TimeText.Int(timeline.Selection.Value.Count) + " selected. " + timeline.LastAction.Value,
            Controls =
            [
                new DemoAction("Select Van 2's runs", () =>
                {
                    var ids = new List<int>();
                    foreach (var e in schedule.EventsOn(1))
                    {
                        ids.Add(e.Id);
                    }

                    timeline.SelectMany(ids);
                }) { Title = "timeline.SelectMany(ids)" },
                new DemoAction("Clear", timeline.ClearSelection),
                new DemoToggle("Selection mode", () => timeline.SelectionMode.Value, timeline.SetSelectionMode) { Title = "timeline.SetSelectionMode(true): taps add and take away" },
                Kit.Key(timeline, "Delete selected", "Delete"),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Clipboard(DemoContext ctx)
    {
        // <snippet clipboard>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var shop = schedule.AddResource("Shop floor");
        var yard = schedule.AddResource("Yard");
        var cut = schedule.AddEvent("Cut", shop.Id, TimeSpan.FromHours(12));
        var weld = schedule.AddEvent("Weld", shop.Id, TimeSpan.FromHours(16));
        schedule.AddDependency(cut.Id, weld.Id);
        schedule.AddEvent("Load out", yard.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        var menu = new Signal<ContextMenuArgs?>(null);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 4, DependencyMode = DependencyMode.All, OnContextMenu = a => menu.Value = a });
        // From code: timeline.SelectMany([cut.Id, weld.Id]); timeline.Copy();
        // timeline.Paste(yard.Id, start.AddDays(2));   // the copies, linked like the originals; one undo
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Copy Cut and Weld, paste on Yard (code)", () =>
                {
                    timeline.SelectMany([cut.Id, weld.Id]);
                    timeline.Copy();
                    timeline.Paste(yard.Id, ctx.Now.AddDays(1));
                }) { Title = "SelectMany, Copy, Paste" },
                new DemoAction("Copy", () => timeline.Command("copy")) { Title = "Ctrl+C" },
                new DemoAction("Cut", () => timeline.Command("cut")) { Title = "Ctrl+X" },
                .. Kit.UndoRedo(timeline),
            ],
            Popup = () => Kit.ActionsMenu(timeline, menu),
        };
    }
}
