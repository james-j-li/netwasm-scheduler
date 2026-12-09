using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Phones and touch (0.6.1): the gestures, the long press delays, the compact grid and selection mode.</summary>
internal static class TouchDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("touch-gestures", DemoCatalog.Touch, "Touch gestures",
            "A finger scrolls first. A tap selects and shows the bar's handles and dots; a long press lifts a bar to move it, or marks empty space to draw a new event; held still and let go, it opens the menu.",
            Gestures,
            new DemoStep("Select a bar", (m, p) => m.Selected.Value is not null) { Touch = "Tap a bar: its handles, dots and card appear" },
            new DemoStep("Drag a bar later", (m, p) => p.Moved > 0) { Touch = "Hold a bar until it lifts, then drag it" },
            new DemoStep("Drag across empty space to add an event", (m, p) => p.EventsAdded > 0) { Touch = "Hold empty space until it marks, then drag along the row" }),

        new("long-press-settings", DemoCatalog.Touch, "Long press settings",
            "Three delays: LongPressDelay for both, EventLongPressDelay for a bar and SelectLongPressDelay for empty space; SetLongPressDelays changes them while the timeline runs.",
            LongPressSettings,
            new DemoStep("Make the bar's long press 800 ms", (m, p) => m.LongPressDelays.Event == 800),
            new DemoStep("Make empty space's long press 250 ms", (m, p) => m.LongPressDelays.Select == 250),
            new DemoStep("Drag a bar to another time", (m, p) => p.Moved > 0) { Touch = "Hold a bar for the new delay until it lifts, then drag it" }),

        new("compact-grid", DemoCatalog.Touch, "Compact grid on small screens",
            "Below CompactBelow (640 px) the grid keeps only its first column, narrow, so the bars have the room; › at its edge opens it over the bars and ‹ folds it again.",
            CompactGrid,
            new DemoStep("Turn on Narrow (or open this on a phone): the grid folds to its names", (m, p) => m.Compact.Value),
            new DemoStep("Open the grid with › at its edge", (m, p) => m.GridExpanded.Value),
            new DemoStep("Drag the open grid sideways (or Shift+wheel): its six columns scroll under the first", (m, p) => m.GridScroll.Value > 0) { Touch = "Swipe the open grid sideways: its six columns scroll under the first" }),

        new("multi-select-mode", DemoCatalog.Touch, "Multi-select mode",
            "Selection mode stands in for Ctrl+click: a long press on a bar turns it on, then each tap adds an event or takes it out; the host shows how many and a Done button.",
            MultiSelectMode,
            new DemoStep("Turn on selection mode", (m, p) => m.SelectionMode.Value) { Touch = "Hold a bar still, then let go" },
            new DemoStep("Click two more bars: three selected", (m, p) => m.Selection.Value.Count >= 3) { Touch = "Tap two more bars: three selected" },
            new DemoStep("Drag one of them: they all move", (m, p) => p.LastChange is { } c && c.EventsUpdated.Count >= 3 && p.Tried(EditKind.Move) >= 3) { Touch = "Hold one of them until it lifts and drag it: they all move" }),
    ];

    private static Schedule Crews(DemoContext ctx, string[] crews, string[] jobs)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        for (var i = 0; i < crews.Length; i++)
        {
            var r = schedule.AddResource(crews[i]);
            schedule.AddEvent(jobs[i % jobs.Length], r.Id, TimeSpan.FromHours(8 + i % 3 * 4), ctx.Now.AddDays(i % 3));
            schedule.AddEvent(jobs[(i + 2) % jobs.Length], r.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3 + i % 2));
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance Gestures(DemoContext ctx)
    {
        // <snippet touch-gestures>
        var schedule = Crews(ctx, ["Kitchen", "Bar", "Floor", "Delivery"], ["Prep", "Stock take", "Lunch service", "Deep clean", "Van run"]);
        var menu = new Signal<ContextMenuArgs?>(null);
        // Nothing to switch on: each pointer decides for itself. A mouse drags at once, as before; a finger scrolls,
        // taps to select, holds to lift a bar or draw on empty space, and holds still for the menu.
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 1,
            // a.Touch: it came from a finger; a.Actions: what RunTouchAction can do there (Ctrl, Alt and Shift's stand-ins).
            OnContextMenu = a => menu.Value = a,
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = Kit.UndoRedo(timeline),
            Popup = () => Kit.ActionsMenu(timeline, menu),
        };
    }

    private static DemoInstance LongPressSettings(DemoContext ctx)
    {
        // <snippet long-press-settings>
        var schedule = Crews(ctx, ["Ward A", "Ward B", "Theatre"], ["Rounds", "Handover", "Clinic", "Audit"]);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 3,
            LongPressDelay = 450,          // both, unless one of the next two says otherwise
            EventLongPressDelay = 450,     // a bar: lift it, select several, its menu
            SelectLongPressDelay = 450,    // empty space: draw a new event, its menu
        });
        // While it runs (a settings page): timeline.SetLongPressDelays(eventDelay: 800, selectDelay: 250);
        // </snippet>
        (string, int)[] delays = [("250 ms", 250), ("450 ms", 450), ("800 ms", 800)];
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "On a bar " + TimeText.Int(timeline.LongPressDelays.Event) + " ms, on empty space " + TimeText.Int(timeline.LongPressDelays.Select) + " ms. "
                + timeline.LastAction.Value,
            Controls =
            [
                Kit.Choice("On a bar", delays, () => timeline.LongPressDelays.Event, v => timeline.SetLongPressDelays(eventDelay: v)),
                Kit.Choice("On empty space", delays, () => timeline.LongPressDelays.Select, v => timeline.SetLongPressDelays(selectDelay: v)),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance CompactGrid(DemoContext ctx)
    {
        // <snippet compact-grid>
        var schedule = Crews(ctx, ["North depot", "South depot", "Harbour yard", "Airport cargo"], ["Load", "Sort", "Dispatch", "Return"]);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            CompactBelow = 640,   // 0: never compact
            // Six columns or more: opened on a narrow screen they keep their widths and scroll sideways.
            Columns =
            [
                TimelineColumn.Name("Depot", 170),
                new() { Id = "load", Header = "Load", Width = 96, Kind = ColumnKind.Load },
                new() { Id = "shift", Header = "Shift", Width = 90, Value = r => r.Id % 2 == 0 ? "Early" : "Late" },
                new() { Id = "crew", Header = "Crew", Width = 70, Kind = ColumnKind.Number, Value = r => TimeText.Int(4 + r.Id * 3) },
                new() { Id = "status", Header = "Status", Width = 100, Kind = ColumnKind.Badge, Value = r => r.Id == 2 ? "Short" : "Ready", Tone = r => r.Id == 2 ? RangeTone.Warning : RangeTone.Neutral },
                new() { Id = "lead", Header = "Lead", Width = 110, Value = r => r.Id switch { 0 => "A. Okafor", 1 => "M. Rossi", 2 => "J. Park", _ => "S. Lind" } },
            ],
        });
        // timeline.Compact is true while it is narrow; timeline.SetGridExpanded(true) opens the grid as › does.
        // timeline.GridScroll is how far its columns are scrolled sideways.
        // </snippet>
        var narrow = new Signal<bool>(false);
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => (timeline.Compact.Value ? timeline.GridExpanded.Value ? "Compact, grid open." : "Compact: the grid shows names only." : "Full width: every column.")
                + " " + timeline.LastAction.Value,
            Css = () => narrow.Value ? "[data-demo-box] { max-width: 360px; }" : "",
            Controls =
            [
                new DemoToggle("Narrow (360 px)", () => narrow.Value, v => narrow.Value = v) { Title = "The demo's box at a phone's width" },
                new DemoAction("Open the grid from code", () => timeline.SetGridExpanded(!timeline.GridExpanded.Value)) { Title = "timeline.SetGridExpanded(true)", Enabled = () => timeline.Compact.Value },
            ],
        };
    }

    private static DemoInstance MultiSelectMode(DemoContext ctx)
    {
        // <snippet multi-select-mode>
        var schedule = Crews(ctx, ["Court 1", "Court 2", "Court 3", "Court 4"], ["Lesson", "Match", "Repair", "Junior club", "League"]);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 5 });
        // The host shows the mode and leaves it:
        // timeline.SelectionMode.Value ? $"{timeline.Selection.Value.Count} selected · Done" : "";
        // timeline.SetSelectionMode(true);   // a "Select" button; Done is timeline.ClearSelection()
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => (timeline.SelectionMode.Value ? "Selection mode: " + TimeText.Int(timeline.Selection.Value.Count) + " selected. " : "") + timeline.LastAction.Value,
            Controls =
            [
                new DemoToggle("Selection mode", () => timeline.SelectionMode.Value, timeline.SetSelectionMode) { Title = "timeline.SetSelectionMode(on)" },
                new DemoAction("Done", timeline.ClearSelection) { Title = "timeline.ClearSelection()", Enabled = () => timeline.SelectionMode.Value },
                Kit.Key(timeline, "Delete selected", "Delete"),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
