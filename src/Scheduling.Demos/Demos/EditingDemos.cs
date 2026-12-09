using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Editing: create and delete, rename, move and resize, the keyboard, undo, read-only and vetoes, the hooks.</summary>
internal static class EditingDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("create-delete", DemoCatalog.Editing, "Create and delete",
            "Drag across empty space to add an event, type its name, and press Delete to take one away: each is one undo.",
            CreateDelete,
            new DemoStep("Drag across empty space on a row to add an event, then type its name", (m, p) => p.EventsAdded > 0) { Touch = "Hold empty space on a row until it marks, then drag along the row to add an event" },
            new DemoStep("Select an event and press Delete", (m, p) => p.EventsRemoved > 0) { Touch = "Tap an event, then press Delete selected" },
            new DemoStep("Press Ctrl+Z: it comes back with the same id", (m, p) => p.Undos > 0 && p.EventsRemoved > 0) { Touch = "Press Undo: it comes back with the same id" }),

        new("rename", DemoCatalog.Editing, "Rename in place",
            "F2 or a double-click opens a box on the bar itself; Enter keeps the new name and Escape lets it be.",
            Rename,
            new DemoStep("Select a bar, press F2, type a new name and press Enter", (m, p) => p.Renamed > 0) { Touch = "Tap a bar, tap it again, type a new name and press Enter" },
            new DemoStep("Double-click another bar and rename it too", (m, p) => p.Renamed > 1) { Touch = "Tap another bar twice and rename it too" },
            new DemoStep("Undo a rename with Ctrl+Z", (m, p) => p.Renamed > 0 && p.Undos > 0) { Touch = "Undo a rename with the Undo button" }),

        new("move-resize", DemoCatalog.Editing, "Move and resize",
            "Drag a bar in time or onto another row, and either edge: the right edge changes its work, the left edge its start. Drags snap to the zoom's step.",
            MoveResize,
            new DemoStep("Drag a bar later in time", (m, p) => p.Tried(EditKind.Move) > 0 && p.Moved > 0) { Touch = "Hold a bar until it lifts, then drag it later" },
            new DemoStep("Drag the right edge of a bar to change its work", (m, p) => p.Tried(EditKind.Resize) > 0 && p.Resized > 0) { Touch = "Tap a bar, then drag the handle at its right end" },
            new DemoStep("Drag a bar onto another row", (m, p) => p.Reassigned > 0) { Touch = "Hold a bar and drag it onto another row" }),

        new("keyboard", DemoCatalog.Editing, "The keyboard",
            "Click a bar and every edit has a key: arrows move it, + and − change its work, [ and ] walk its row; each key is one undo.",
            Keyboard,
            new DemoStep("Click a bar and press → (Shift+→ moves a day)", (m, p) => p.Tried(EditKind.Move) > 0 && p.Moved > 0) { Touch = "Tap a bar, then press the → Later button" },
            new DemoStep("Press ↓ to move it to the row below", (m, p) => p.Reassigned > 0) { Touch = "Press ↓ Row below" },
            new DemoStep("Press + to give it another hour of work", (m, p) => p.Tried(EditKind.Resize) > 0 && p.Resized > 0) { Touch = "Press + Hour of work" }),

        new("undo-redo", DemoCatalog.Editing, "Undo and redo",
            "Every edit is a step in EditHistory, with a label: the list below is the history as you edit, undo and redo.",
            UndoRedo,
            new DemoStep("Make two edits: drag a bar, resize one, rename one", (m, p) => m.History.UndoCount + m.History.RedoCount >= 2) { Touch = "Make two edits: hold and drag a bar, drag a bar's handle, or tap a selected bar to rename it" },
            new DemoStep("Undo one (Ctrl+Z or the Undo button)", (m, p) => p.Undos > 0) { Touch = "Undo one with the Undo button" },
            new DemoStep("Redo it (Ctrl+Shift+Z or Redo)", (m, p) => p.Redos > 0) { Touch = "Redo it with Redo" }),

        new("read-only-veto", DemoCatalog.Editing, "Read-only and vetoes",
            "CanEdit is asked before every edit the user makes; here nothing may start before Wednesday. ReadOnly refuses everything.",
            ReadOnlyVeto,
            new DemoStep("Drag a bar onto Monday or Tuesday: it shakes and stays", (m, p) => p.Refused > 0) { Touch = "Hold a bar and drag it onto Monday or Tuesday: it shakes and stays" },
            new DemoStep("Turn on Read-only, select a bar and press Delete", (m, p) => m.ReadOnly.Value && m.LastAction.Value.StartsWith("The timeline is read-only", StringComparison.Ordinal)) { Touch = "Turn on Read-only, tap a bar and press Delete selected" }),

        new("hooks", DemoCatalog.Editing, "Menu and editor hooks",
            "The timeline brings no menus or forms: it calls OnContextMenu and OnEditRequest, and the page draws its own (here, a plain one).",
            Hooks,
            new DemoStep("Right-click a bar (or select it and press Shift+F10)", (m, p) => p.ContextMenus > 0) { Touch = "Hold a bar still, then let go: the menu" },
            new DemoStep("Select a bar and press Shift+Enter for the editor", (m, p) => p.EditRequests > 0) { Touch = "Tap a bar, then tap it again for the editor" },
            new DemoStep("Change the work in the editor and Save", (m, p) => p.EditRequests > 0 && (p.Resized > 0 || p.Renamed > 0))),
    ];

    private static DemoInstance CreateDelete(DemoContext ctx)
    {
        // <snippet create-delete>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var (crew, job, day, hours) in new[]
        {
            ("Bench", "Cut panels", 0, 12), ("Saw", "Rip boards", 1, 10),
            ("Paint booth", "Prime doors", 2, 14), ("Assembly", "Fit hinges", 3, 12),
        })
        {
            var r = schedule.AddResource(crew);
            schedule.AddEvent(job, r.Id, TimeSpan.FromHours(hours), ctx.Now.AddDays(day));
        }

        schedule.ScheduleAll();
        // Dragging on empty space creates an event and opens its name; Delete removes the selected one.
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        // From code, the same edits, each one undo:
        // int? id = timeline.Create(resourceId, start, TimeSpan.FromHours(4), "Inspect");
        // timeline.Delete(id.Value);
        // </snippet>
        return new DemoInstance(schedule, timeline) { Notes = Kit.Status(timeline), Controls = [Kit.Key(timeline, "Delete selected", "Delete"), .. Kit.UndoRedo(timeline)] };
    }

    private static DemoInstance Rename(DemoContext ctx)
    {
        // <snippet rename>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var okafor = schedule.AddResource("Dr Okafor");
        var lindqvist = schedule.AddResource("Dr Lindqvist");
        var patel = schedule.AddResource("Nurse Patel");
        var consult = schedule.AddEvent("Consult: Ana", okafor.Id, TimeSpan.FromHours(16));
        schedule.AddEvent("Follow-up: Ben", okafor.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(2));
        schedule.AddEvent("Scan review: Cleo", lindqvist.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(1));
        schedule.AddEvent("Vaccine clinic", patel.Id, TimeSpan.FromHours(18));
        schedule.AddEvent("Blood tests", patel.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        // F2 or a double-click renames in place (EditOnDoubleClick = true would call OnEditRequest instead).
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 1 });
        // From code: timeline.Rename(consult.Id, "Consult: Ana (video)"), or open the box:
        // timeline.StartRename(consult.Id);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Rename “Consult: Ana” from code", () => timeline.StartRename(consult.Id)) { Title = "timeline.StartRename(id)" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance MoveResize(DemoContext ctx)
    {
        // <snippet move-resize>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var welder = schedule.AddResource("Welder");
        var fitter = schedule.AddResource("Fitter");
        var painter = schedule.AddResource("Painter");
        var inspector = schedule.AddResource("Inspector");
        var frame = schedule.AddEvent("Weld frame", welder.Id, TimeSpan.FromHours(10));
        var fit = schedule.AddEvent("Fit panels", fitter.Id, TimeSpan.FromHours(16));
        var coat = schedule.AddEvent("Top coat", painter.Id, TimeSpan.FromHours(14));
        var check = schedule.AddEvent("Final check", inspector.Id, TimeSpan.FromHours(10));
        schedule.AddDependency(frame.Id, fit.Id);
        schedule.AddDependency(fit.Id, coat.Id);
        schedule.AddDependency(coat.Id, check.Id);
        schedule.ScheduleAll();
        // A dropped bar is rescheduled with everything that waits for it; a bar cannot start before
        // what it waits for ends. Drags snap to 15 minutes at Days zoom, 5 minutes from 120 px an hour.
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, DependencyMode = DependencyMode.All });
        // From code: timeline.Move(fit.Id, start.AddDays(2), fitter.Id); timeline.SetWork(fit.Id, TimeSpan.FromHours(8));
        // timeline.SetStart(fit.Id, start.AddDays(1).AddHours(2));   // keeps the end
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "Drags snap to " + TimeText.Int(timeline.SnapStepMinutes) + " minutes at this zoom. " + timeline.LastAction.Value,
            Controls =
            [
                Kit.Choice("Zoom", [("Days", "Days"), ("Hours", "Hours")], () => timeline.Preset.Value?.Name ?? "", v => timeline.ZoomToPreset(v)),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Keyboard(DemoContext ctx)
    {
        // <snippet keyboard>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var backend = schedule.AddResource("Backend");
        var frontend = schedule.AddResource("Frontend");
        var qa = schedule.AddResource("QA");
        schedule.AddEvent("Auth API", backend.Id, TimeSpan.FromHours(12));
        schedule.AddEvent("Billing API", backend.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(2));
        schedule.AddEvent("Sign-in page", frontend.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(1));
        schedule.AddEvent("Smoke tests", qa.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        // Nothing to wire: once the timeline has focus, the keys work on the selected event.
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 2 });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                var sel = timeline.Selected.Value is int id ? "Selected: " + schedule.Events[id].Name : "Click or tap a bar to select it.";
                return sel + "\n"
                    + "← →      move it an hour (Shift: a day)\n"
                    + "↑ ↓      move it to the row above or below\n"
                    + "+ −      an hour more or less work\n"
                    + "[ ]      the previous or next event on its row\n"
                    + "Enter    bring it to the middle; F2 rename; Delete; Escape lets go\n"
                    + "Ctrl+Z   undo (Ctrl+Shift+Z redo)";
            },
            // On a phone the same keys as buttons: each sends the key's command, so the edit and its undo are the same.
            Controls = [Kit.Key(timeline, "→ Later", "ArrowRight"), Kit.Key(timeline, "↓ Row below", "ArrowDown"), Kit.Key(timeline, "+ Hour of work", "+"), .. Kit.UndoRedo(timeline)],
        };
    }

    private static DemoInstance UndoRedo(DemoContext ctx)
    {
        // <snippet undo-redo>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var studio = schedule.AddResource("Studio A");
        var edit = schedule.AddResource("Edit suite");
        var record = schedule.AddEvent("Record voice-over", studio.Id, TimeSpan.FromHours(10));
        var mix = schedule.AddEvent("Mix", edit.Id, TimeSpan.FromHours(12));
        schedule.AddEvent("Foley", studio.Id, TimeSpan.FromHours(18), ctx.Now.AddDays(3));
        schedule.AddDependency(record.Id, mix.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 3 });
        // timeline.History is an EditHistory: every edit is one labelled step.
        Func<string> history = () =>
        {
            _ = timeline.Revision.Value;    // History is not a signal: read Revision to follow it
            var h = timeline.History;
            var text = new StringBuilder("Undo, newest first:\n");
            for (var i = 0; i < h.UndoCount; i++) text.Append("  ").Append(h.UndoLabel(i)).Append('\n');
            text.Append("Redo:\n");
            for (var i = 0; i < h.RedoCount; i++) text.Append("  ").Append(h.RedoLabel(i)).Append('\n');
            return text.ToString();
        };
        // Buttons: timeline.Undo(), timeline.Redo(); enabled by h.CanUndo, h.CanRedo; tooltips h.NextUndo, h.NextRedo.
        // </snippet>
        return new DemoInstance(schedule, timeline) { Notes = Kit.Status(timeline), Log = history, Controls = Kit.UndoRedo(timeline) };
    }

    private static DemoInstance ReadOnlyVeto(DemoContext ctx)
    {
        // <snippet read-only-veto>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var design = schedule.AddResource("Design");
        var backend = schedule.AddResource("Backend");
        var qa = schedule.AddResource("QA");
        var wednesday = ctx.Now.Date.AddDays(2);
        schedule.AddEvent("Release notes", design.Id, TimeSpan.FromHours(16), wednesday.AddHours(8));
        schedule.AddEvent("Hotfix 2.1.1", backend.Id, TimeSpan.FromHours(12), wednesday.AddDays(1).AddHours(8));
        schedule.AddEvent("Regression run", qa.Id, TimeSpan.FromHours(10), wednesday.AddHours(10));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            // Asked before every edit the user makes; false refuses it (the bar shakes, LastAction says why).
            CanEdit = request => request.Start >= wednesday,
            ReadOnly = false,     // or timeline.ReadOnly.Value = true at any time
        });
        timeline.AddRange(new TimeRange("frozen", "Frozen: nothing before Wednesday", ctx.Now.Date, wednesday, Tone: RangeTone.Danger));
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [new DemoToggle("Read-only", () => timeline.ReadOnly.Value, v => timeline.ReadOnly.Value = v) { Title = "timeline.ReadOnly.Value" }, Kit.Key(timeline, "Delete selected", "Delete")],
        };
    }

    private static DemoInstance Hooks(DemoContext ctx)
    {
        // <snippet hooks>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var room1 = schedule.AddResource("Room 1");
        var room2 = schedule.AddResource("Room 2");
        schedule.AddEvent("Knee surgery list", room1.Id, TimeSpan.FromHours(18));
        schedule.AddEvent("Cataract list", room1.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(2));
        schedule.AddEvent("Hip reviews", room2.Id, TimeSpan.FromHours(14), ctx.Now.AddDays(1));
        schedule.ScheduleAll();
        var menu = new Signal<ContextMenuArgs?>(null);
        var editor = new Signal<EditRequestArgs?>(null);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 4,
            // Right-click, a long press, the Menu key or Shift+F10: draw a menu at a.ClientX, a.ClientY.
            OnContextMenu = a => { editor.Value = null; menu.Value = a; },
            // Shift+Enter, Enter twice or timeline.RequestEdit(id): an editor beside the bar (a.Left, a.Top...).
            OnEditRequest = a => { menu.Value = null; editor.Value = a; },
        });
        // The menu calls timeline.StartRename(id), timeline.RequestEdit(id), timeline.Delete(id) or
        // timeline.Create(a.ResourceId, a.Time, ...); the editor saves with timeline.Edit(id, name:, work:).
        // </snippet>
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = p.Version.Value;
                var text = "";
                if (p.LastMenu is { } a)
                {
                    text += "OnContextMenu(EventId: " + (a.EventId is int id ? TimeText.Int(id) : "null") + ", ResourceId: " + TimeText.Int(a.ResourceId)
                        + ", Time: " + TimeText.DateAndTime(a.Time) + ", ClientX: " + TimeText.Num(a.ClientX, 0) + ", ClientY: " + TimeText.Num(a.ClientY, 0) + ")\n";
                }

                if (p.LastEdit is { } r)
                {
                    text += "OnEditRequest(EventId: " + TimeText.Int(r.EventId) + ", Left: " + TimeText.Num(r.Left, 0) + ", Top: " + TimeText.Num(r.Top, 0)
                        + ", Width: " + TimeText.Num(r.Width, 0) + ", Height: " + TimeText.Num(r.Height, 0) + ")\n";
                }

                return text.Length == 0 ? "The hooks' arguments show here." : text;
            },
            Popup = () => menu.Value is { } a ? MenuPopup(timeline, a, menu) : editor.Value is { } r ? EditorPopup(timeline, r, editor) : null,
        };
    }

    private static DemoPopup MenuPopup(TimelineModel m, ContextMenuArgs a, Signal<ContextMenuArgs?> menu)
    {
        void Close() => menu.Value = null;
        DemoAction Item(string label, Action run) => new(label, () =>
        {
            Close();
            run();
        });

        if (a.EventId is int id)
        {
            return new DemoPopup(m.Schedule.Events[id].Name, a.ClientX, a.ClientY,
            [
                Item("Rename (F2)", () => m.StartRename(id)),
                Item("Edit… (Shift+Enter)", () => m.RequestEdit(id)),
                Item("Delete", () => m.Delete(id)),
            ], Close);
        }

        var at = new DateTime(a.Time.Year, a.Time.Month, a.Time.Day, a.Time.Hour, 0, 0);
        return new DemoPopup(m.Schedule.Resources[a.ResourceId].Name + ", " + Kit.When(at), a.ClientX, a.ClientY,
        [
            Item("New event here (2 h)", () => m.Create(a.ResourceId, at, TimeSpan.FromHours(2), "New case")),
        ], Close);
    }

    private static DemoPopup EditorPopup(TimelineModel m, EditRequestArgs a, Signal<EditRequestArgs?> editor)
    {
        var e = m.Schedule.Events[a.EventId];
        var name = e.Name;
        var hours = TimeText.Num(e.Work.TotalHours);
        void Close() => editor.Value = null;
        return new DemoPopup("Edit " + e.Name, a.Left, a.Top + a.Height + 6,
        [
            new DemoText("Name", () => name, v => name = v),
            new DemoText("Work (hours)", () => hours, v => hours = v),
            new DemoAction("Save", () =>
            {
                Close();
                TimeSpan? work = TimeText.TryNum(hours, out var h) && h >= 0 ? TimeSpan.FromMinutes(Math.Round(h * 4) * 15) : null;
                m.Edit(a.EventId, name: name, work: work);
            }),
            new DemoAction("Cancel", Close),
        ], Close);
    }
}
