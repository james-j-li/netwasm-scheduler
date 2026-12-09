using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Callbacks (0.7.0): what the timeline tells its host, each with its own small demo.</summary>
internal static class CallbackDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("click-hover", DemoCatalog.Callbacks, "Click and hover callbacks",
            "OnEventClick, OnEventDoubleClick and OnEventHover tell the host what the pointer does on a bar; the log shows each call with its arguments.",
            ClickHover,
            new DemoStep("Click a bar", (m, p) => p.Count("click") > 0) { Touch = "Tap a bar" },
            new DemoStep("Double-click a bar", (m, p) => p.Count("double") > 0) { Touch = "Tap the selected bar again" },
            new DemoStep("Point at a bar, then move off it", (m, p) => p.Count("left") > 0) { Touch = "Tap a bar, then tap empty space" }),

        new("date-click", DemoCatalog.Callbacks, "Date click",
            "OnDateClick hears a click or tap on empty space: the exact and snapped time, the row, and whether that is working time there.",
            DateClick,
            new DemoStep("Click empty space on a row", (m, p) => p.Count("date") + p.Count("off") > 0) { Touch = "Tap empty space on a row" },
            new DemoStep("Click in the evening or at the weekend: not working time", (m, p) => p.Count("off") > 0) { Touch = "Tap in the evening or at the weekend: not working time" },
            new DemoStep("Add an event where you clicked", (m, p) => p.EventsAdded > 0) { Touch = "Press Add 2 h here" }),

        new("range-select", DemoCatalog.Callbacks, "Range select",
            "With SelectMode.Report a drag on empty space only draws a range and calls OnSelect; CanSelect refuses ranges over a weekend; the page opens its own small form by the range.",
            RangeSelect,
            new DemoStep("Drag across empty space on a row: a form opens by the range", (m, p) => p.Count("select") > 0) { Touch = "Hold empty space until it marks, then drag along the row: a form opens" },
            new DemoStep("Drag across a weekend: the range turns red and nothing opens", (m, p) => p.Count("veto") > 0) { Touch = "Hold and drag across a weekend: the range turns red" },
            new DemoStep("Name the booking and press Book", (m, p) => p.EventsAdded > 0)),

        new("drag-lifecycle", DemoCatalog.Callbacks, "Drag lifecycle",
            "OnDragStart, OnDragMove and OnDragEnd (and the OnResize three) follow a bar from its first movement to the drop, with its old and new place; Revert() undoes a committed one.",
            DragLifecycle,
            new DemoStep("Drag a bar to another day or row", (m, p) => p.Count("committed") > 0) { Touch = "Hold a bar until it lifts, then drag it to another day" },
            new DemoStep("Start a drag and press Escape (or let go where it began): Committed = false", (m, p) => p.Count("not committed") > 0) { Touch = "Lift a bar and put it back where it was: Committed = false" },
            new DemoStep("Press Revert last", (m, p) => p.Count("revert") > 0)),

        new("selection-range", DemoCatalog.Callbacks, "Selection and visible range callbacks",
            "OnSelectionChanged reports the selected events, the primary one, a selected link and the touch selection mode; OnVisibleRangeChanged reports the time on screen once a scroll or zoom settles.",
            SelectionRange,
            new DemoStep("Select a bar, then Ctrl+click another", (m, p) => p.Count("several") > 0) { Touch = "Long-press a bar and let go, then tap another bar" },
            new DemoStep("Scroll or zoom the chart", (m, p) => p.Count("range") > 1) { Touch = "Swipe the chart sideways" },
            new DemoStep("Click empty space: nothing is selected", (m, p) => p.Count("none") > 0) { Touch = "Tap empty space (twice, to leave selection mode)" }),

        new("resources", DemoCatalog.Callbacks, "Add and remove resources",
            "AddResource, RenameResource and RemoveResource change the rows from code, one undo each; OnResourceAdded, OnResourceChanged and OnResourceRemoved hear them, undo included.",
            Resources,
            new DemoStep("Press Add resource", (m, p) => p.Count("added") > 0),
            new DemoStep("Select a bar and press Remove its row: its events move to another row", (m, p) => p.Count("removed") > 0) { Touch = "Tap a bar and press Remove its row: its events move to another row" },
            new DemoStep("Press Undo: the row and its events come back", (m, p) => p.Count("back") > 0)),
    ];

    /// <summary>A log of the last few calls, newest first, for a demo's Log.</summary>
    private sealed class CallLog(DemoProbe probe)
    {
        private readonly List<string> _lines = new();

        public void Add(string mark, string line)
        {
            _lines.Insert(0, line);
            if (_lines.Count > 6)
            {
                _lines.RemoveAt(6);
            }

            probe.Mark(mark);
        }

        public Func<string> Text(string empty) => () =>
        {
            _ = probe.Version.Value;
            return _lines.Count == 0 ? empty : string.Join("\n", _lines);
        };
    }

    private static string T(bool touch) => touch ? " (touch)" : "";

    private static string B(bool value) => value ? "true" : "false";

    private static string Keys(EventClickArgs a) => (a.Shift ? " Shift" : "") + (a.Ctrl ? " Ctrl" : "") + (a.Alt ? " Alt" : "");

    private static Schedule Studio(DemoContext ctx)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Studio A");
        var b = schedule.AddResource("Studio B");
        var edit = schedule.AddResource("Edit suite");
        schedule.AddEvent("Podcast record", a.Id, TimeSpan.FromHours(12));
        schedule.AddEvent("Voice-over", a.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3));
        schedule.AddEvent("Band session", b.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(1));
        schedule.AddEvent("Rough cut", edit.Id, TimeSpan.FromHours(14), ctx.Now.AddDays(2));
        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance ClickHover(DemoContext ctx)
    {
        var log = new CallLog(ctx.Probe);
        var handled = new Signal<bool>(true);
        // <snippet click-hover>
        var schedule = Studio(ctx);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 1,
            // After the bar is selected; a.Touch: a finger tapped it.
            OnEventClick = a => log.Add("click", $"OnEventClick “{a.Event.Name}” at {Kit.When(a.Time)}{T(a.Touch)}{Keys(a)}"),
            // Or a tap on the selected bar. Handled = true: no rename (or OnEditRequest).
            OnEventDoubleClick = a =>
            {
                a.Handled = handled.Peek();
                log.Add("double", $"OnEventDoubleClick “{a.Event.Name}”{T(a.Touch)}, Handled = {B(a.Handled)}");
            },
            // Entered true, then false; a finger: selected, then let go.
            OnEventHover = a => log.Add(a.Entered ? "hover" : "left", $"OnEventHover “{a.Event.Name}”, Entered = {B(a.Entered)}{T(a.Touch)}"),
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = log.Text("Click, double-click or point at a bar: each callback shows here."),
            Controls = [new DemoToggle("Handled (no rename)", () => handled.Value, v => handled.Value = v) { Title = "OnEventDoubleClick sets a.Handled" }],
        };
    }

    private static DemoInstance DateClick(DemoContext ctx)
    {
        var log = new CallLog(ctx.Probe);
        var last = new Signal<DateClickArgs?>(null);
        // <snippet date-click>
        var schedule = Studio(ctx);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 2,
            // A click or tap on empty space (not on a bar or a line).
            OnDateClick = a =>
            {
                last.Value = a;
                var what = a.IsWorkingTime ? "working time" : "not working time";
                log.Add(a.IsWorkingTime ? "date" : "off", $"OnDateClick {schedule.Resources[a.ResourceId].Name}, {Kit.When(a.Time)} (snapped {TimeText.Clock(a.SnappedTime)}), {what}{T(a.Touch)}");
            },
        });
        // Then, say: timeline.Create(a.ResourceId, a.SnappedTime, TimeSpan.FromHours(2), "Booking");
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = log.Text("Click empty space: the time, the row and whether it is working time show here."),
            Controls =
            [
                new DemoAction("Add 2 h here", () =>
                {
                    if (last.Peek() is { } a)
                    {
                        timeline.Create(a.ResourceId, a.SnappedTime, TimeSpan.FromHours(2), "Booking");
                    }
                })
                { Enabled = () => last.Value is not null, Title = "timeline.Create(a.ResourceId, a.SnappedTime, ...)" },
            ],
        };
    }

    private static DemoInstance RangeSelect(DemoContext ctx)
    {
        var probe = ctx.Probe;
        var form = new Signal<SelectArgs?>(null);
        var name = "Booking";
        bool Veto()
        {
            probe.Mark("veto");
            return false;
        }

        // <snippet range-select>
        var schedule = Studio(ctx);
        static bool OverWeekend(DateTime from, DateTime to)
        {
            for (var d = from.Date; d < to; d = d.AddDays(1))
            {
                if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                {
                    return true;
                }
            }

            return false;
        }

        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 3,
            // A drag on empty space only draws the range: nothing is made.
            SelectMode = SelectMode.Report,
            // Asked while it is drawn: a refused range turns red, and letting go does nothing.
            // snippet-show: CanSelect = a => !OverWeekend(a.Start, a.End),
            CanSelect = a => !OverWeekend(a.Start, a.End) || Veto(), // snippet-hide
            // Let go: the range stays drawn; a.Left, a.Top, a.Width, a.Height place the form by it.
            OnSelect = a =>
            {
                form.Value = a;
                probe.Mark("select"); // snippet-hide
            },
            // Escape, a click elsewhere or timeline.ClearSelectionRange().
            OnUnselect = a => form.Value = null,
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () => form.Value is { } a
                ? $"OnSelect {schedule.Resources[a.ResourceId].Name}, {Kit.When(a.Start)} – {Kit.When(a.End)}{(a.Touch ? " (touch)" : "")}"
                : "Drag across empty space on a row (a long press and a drag with a finger).",
            Popup = () =>
            {
                if (form.Value is not { } a)
                {
                    return null;
                }

                return new DemoPopup("Book " + schedule.Resources[a.ResourceId].Name, a.Left, a.Top + a.Height + 6,
                [
                    new DemoText("Name", () => name, v => name = v),
                    new DemoAction("Book", () =>
                    {
                        var cal = schedule.Calendar;
                        timeline.Create(a.ResourceId, a.Start, cal.WorkBetween(cal.NextWorkingInstant(a.Start), a.End), name);
                        timeline.ClearSelectionRange();
                    }),
                    new DemoAction("Cancel", timeline.ClearSelectionRange),
                ], timeline.ClearSelectionRange);
            },
        };
    }

    private static string Moved(DragArgs a) =>
        a.Edge == DragEdge.None ? $"{Kit.When(a.OldStart)} → {Kit.When(a.Start)}" : $"{Kit.Hours(a.OldWork)} → {Kit.Hours(a.Work)}";

    private static DemoInstance DragLifecycle(DemoContext ctx)
    {
        var log = new CallLog(ctx.Probe);
        var moving = new Signal<string>("");
        var last = new Signal<DragArgs?>(null);
        // <snippet drag-lifecycle>
        var schedule = Studio(ctx);
        string Row(int id) => schedule.Resources[id].Name;
        void Started(DragArgs a) => log.Add("start", $"Start “{a.Event.Name}”{(a.Edge == DragEdge.None ? "" : " " + a.Edge + " edge")}{T(a.Touch)}{(a.Keyboard ? " (keys)" : "")}");
        void Ended(DragArgs a)
        {
            moving.Value = "";
            if (a.Committed)
            {
                last.Value = a; // a.Revert() undoes it, once
            }

            var rows = a.Edge == DragEdge.None ? $", {Row(a.OldResourceId)} → {Row(a.ResourceId)}" : "";
            log.Add(a.Committed ? "committed" : "not committed", $"End “{a.Event.Name}” {Moved(a)}{rows}, Committed = {B(a.Committed)}");
        }

        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 4,
            OnDragStart = Started,
            OnResizeStart = Started,
            // At most once a frame, where it would land if let go now.
            OnDragMove = a => moving.Value = $"Move: {Kit.When(a.Start)} on {Row(a.ResourceId)}",
            OnResizeMove = a => moving.Value = $"Resize: {Kit.Hours(a.Work)} of work",
            OnDragEnd = Ended,
            OnResizeEnd = Ended,
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                var lines = log.Text("Drag a bar or an edge: start, moves and end show here.")();
                return moving.Value.Length == 0 ? lines : moving.Value + "\n" + lines;
            },
            Controls =
            [
                new DemoAction("Revert last", () =>
                {
                    if (last.Peek() is { } a && a.Revert())
                    {
                        log.Add("revert", $"Revert() “{a.Event.Name}”: back to {Kit.When(a.OldStart)} on {Row(a.OldResourceId)}");
                    }

                    last.Value = null;
                })
                { Enabled = () => last.Value is not null, Title = "DragArgs.Revert(): one undo, only if nothing was edited since" },
            ],
        };
    }

    private static DemoInstance SelectionRange(DemoContext ctx)
    {
        var log = new CallLog(ctx.Probe);
        // <snippet selection-range>
        var schedule = Studio(ctx);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 5,
            // Every change: by mouse, finger, keyboard or code.
            OnSelectionChanged = a =>
            {
                var names = string.Join(", ", a.EventIds.Select(id => schedule.Events[id].Name));
                var link = a.SelectedLink is { } l ? $", link {l.From} → {l.To}" : "";
                log.Add(a.EventIds.Count > 1 ? "several" : a.EventIds.Count == 0 ? "none" : "one",
                    $"OnSelectionChanged [{names}]{link}{(a.SelectionMode ? ", selection mode" : "")}{(a.Touch ? ", by touch" : "")}");
            },
            // Once the scroll or zoom has rested, and once at the start.
            OnVisibleRangeChanged = a => log.Add("range", $"OnVisibleRangeChanged {Kit.When(a.Start)} – {Kit.When(a.End)}, {a.Preset ?? "custom"} zoom{(a.Touch ? ", by touch" : "")}"),
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = log.Text("Select bars, scroll or zoom: each callback shows here."),
        };
    }

    private static DemoInstance Resources(DemoContext ctx)
    {
        var log = new CallLog(ctx.Probe);
        var removed = false;
        var added = 0;
        // <snippet resources>
        var schedule = Studio(ctx);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 6,
            // Called after each method below, and after an undo or redo of one.
            OnResourceAdded = a =>
            {
                log.Add(removed ? "back" : "added", $"OnResourceAdded {a.Resource.Name} (id {a.ResourceId})");
                removed = false; // snippet-hide
            },
            OnResourceChanged = a => log.Add("renamed", $"OnResourceChanged {a.OldName} → {a.Resource.Name}"),
            OnResourceRemoved = a =>
            {
                removed = true; // snippet-hide
                log.Add("removed", $"OnResourceRemoved {a.Resource.Name}");
            },
        });

        // The selected bar's row, or the last row.
        int Target() => timeline.Selected.Peek() is int id ? schedule.Events[id].ResourceId : schedule.Resources.Last(r => !r.IsRemoved).Id;
        int? Other(int r) => schedule.Resources.FirstOrDefault(o => !o.IsRemoved && o.Id != r)?.Id;
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = log.Text("Add, rename or remove a row: each callback shows here."),
            Controls =
            [
                new DemoAction("Add resource", () => timeline.AddResource("Studio " + (char)('C' + added++))) { Title = "timeline.AddResource(name)" },
                new DemoAction("Rename", () => timeline.RenameResource(Target(), schedule.Resources[Target()].Name + " ✓")) { Title = "timeline.RenameResource(id, name)" },
                new DemoAction("Remove its row", () => timeline.RemoveResource(Target(), Other(Target()))) { Title = "timeline.RemoveResource(id, moveEventsTo)" },
                new DemoAction("Undo", timeline.Undo),
            ],
        };
    }
}
