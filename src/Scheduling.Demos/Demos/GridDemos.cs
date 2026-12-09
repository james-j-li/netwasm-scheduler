using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>What a demo knows about a crew, kept on the resource (<see cref="Resource.Tag"/>): anything you like.</summary>
internal sealed class Crew(string department, string role, string lead, int hours, string status, RangeTone tone)
{
    public string Department { get; } = department;

    public string Role { get; } = role;

    public string Lead { get; } = lead;

    public int Hours { get; } = hours;

    public string Status { get; } = status;

    public RangeTone Tone { get; } = tone;

    public override string ToString() => Department;
}

/// <summary>Grid: columns, filters, groups, a tree, layouts.</summary>
internal static class GridDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("columns", DemoCatalog.Grid, "Grid columns",
            "The resource grid on the left takes columns of six kinds (name, text, number, badge, avatar, load): click a header to sort, drag its edge to resize.",
            Columns,
            new DemoStep("Click the Role header to sort by it", (m, p) => m.SortColumn.Value is not null) { Touch = "Open the grid with › at its edge, then tap the Role header to sort by it" },
            new DemoStep("Click it again for descending", (m, p) => m.SortDirection.Value == SortDirection.Descending) { Touch = "Tap it again for descending" },
            new DemoStep("Drag a header's right edge to resize its column", (m, p) => Resized(m))),

        new("filter", DemoCatalog.Grid, "Filters",
            "A text filter over the rows (names and text columns), and an event filter that hides what it leaves out or dims it to 25%.",
            Filter,
            new DemoStep("Type “weld” in the row filter", (m, p) => { _ = m.RowList.Value; return m.FilterText is { Length: > 0 }; }),
            new DemoStep("Show only unfinished events", (m, p) => m.EventFilter.Value is not null),
            new DemoStep("Dim them instead of hiding them", (m, p) => m.EventFilter.Value is not null && m.FilterMode.Value == FilterMode.Dim)),

        new("groups", DemoCatalog.Grid, "Groups",
            "GroupBy puts a header row over each group, with a chevron, a count and a load strip across the time; folding glides the rows.",
            Groups,
            new DemoStep("Fold a group with its chevron", (m, p) => { _ = m.RowList.Value; return m.IsCollapsed("Welding") || m.IsCollapsed("Paint") || m.IsCollapsed("Assembly"); }) { Touch = "Tap a group's chevron to fold it" },
            new DemoStep("Group by role instead", (m, p) => p.Count("role") > 0)),

        new("tree", DemoCatalog.Grid, "A tree of resources",
            "ParentOf indents each resource under its parent, three levels here: a production, its units and their crews; a chevron folds a branch.",
            Tree,
            new DemoStep("Fold a unit with its chevron", (m, p) => { _ = m.RowList.Value; return m.IsCollapsed(1) || m.IsCollapsed(2) || m.IsCollapsed(0) || m.IsCollapsed(7); }) { Touch = "Tap a unit's chevron to fold it" },
            new DemoStep("Sort by name: children stay under their parents", (m, p) => m.SortColumn.Value is not null)),

        new("row-menu", DemoCatalog.Grid, "Row menu",
            "OnRowContextMenu reports a right-click on a crew in the grid or on a group header, with the row and the pointer, for the page's own row menu.",
            RowMenu,
            new DemoStep("Right-click a crew's name in the grid", (m, p) => p.LastRowMenu is { ResourceId: not null }) { Touch = "Hold a crew's name in the grid" },
            new DemoStep("Right-click a group header", (m, p) => p.LastRowMenu is { Group: not null }) { Touch = "Hold a group header" },
            new DemoStep("Fold a group from its menu", (m, p) => p.Count("fold") > 0)),

        new("layouts", DemoCatalog.Grid, "Layouts for overlaps",
            "Stack gives overlapping events a lane each and the row grows; Pack keeps the row's height with thinner lanes; Overlap draws them over each other.",
            Layouts,
            new DemoStep("Try Pack", (m, p) => m.EventLayout.Value == EventLayout.Pack),
            new DemoStep("Try Overlap", (m, p) => m.EventLayout.Value == EventLayout.Overlap)),
    ];

    private static bool Resized(TimelineModel m)
    {
        foreach (var c in m.Columns)
        {
            if (m.ColumnWidth(c.Id).Value != c.Width)
            {
                return true;
            }
        }

        return false;
    }

    private static Schedule Workshop(DateTime start)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), start);
        (string Name, Crew Info)[] crews =
        [
            ("Weld bay 1", new("Welding", "Lead", "Ana Ruiz", 38, "Active", RangeTone.Accent)),
            ("Weld bay 2", new("Welding", "Technician", "Ben Ito", 30, "Overtime", RangeTone.Warning)),
            ("Paint booth", new("Paint", "Specialist", "Cleo Park", 24, "Active", RangeTone.Accent)),
            ("Spray line", new("Paint", "Operator", "Dev Shah", 16, "Away", RangeTone.Danger)),
            ("Assembly A", new("Assembly", "Lead", "Eli Moss", 40, "Active", RangeTone.Accent)),
            ("Assembly B", new("Assembly", "Apprentice", "Fay Lund", 20, "Training", RangeTone.Neutral)),
        ];
        for (var i = 0; i < crews.Length; i++)
        {
            var r = schedule.AddResource(crews[i].Name);
            r.Tag = crews[i].Info;
            var a = schedule.AddEvent("Job " + TimeText.Int(101 + i), r.Id, TimeSpan.FromHours(12 + i % 3 * 2), start.AddHours(i % 2 * 26));
            var b = schedule.AddEvent("Job " + TimeText.Int(111 + i), r.Id, TimeSpan.FromHours(10 + i % 2 * 4), start.AddDays(2 + i % 2));
            schedule.SetPercentDone(a.Id, i % 3 == 0 ? 1 : 0.5);
            schedule.SetPercentDone(b.Id, i % 4 == 1 ? 1 : 0);
        }

        // Two jobs over each other on the spray line: an over-booked crew.
        schedule.AddEvent("Rush order", 3, TimeSpan.FromHours(12), start.AddHours(2));
        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance Columns(DemoContext ctx)
    {
        var schedule = Workshop(ctx.Now); // snippet-hide
        // <snippet columns>
        // Crew is your own class, kept on each resource: r.Tag = new Crew("Welding", "Lead", "Ana Ruiz", 38, ...).
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Columns =
            [
                TimelineColumn.Name("Crew", 130),   // the name, its calendar, conflicts and lanes
                new() { Id = "lead", Header = "Lead", Width = 140, Kind = ColumnKind.Avatar, Value = r => ((Crew)r.Tag!).Lead, Detail = r => ((Crew)r.Tag!).Role },
                new() { Id = "role", Header = "Role", Width = 96, Kind = ColumnKind.Text, Value = r => ((Crew)r.Tag!).Role },
                new() { Id = "hours", Header = "Hours", Width = 76, Kind = ColumnKind.Number, Value = r => TimeText.Int(((Crew)r.Tag!).Hours) },
                new() { Id = "status", Header = "Status", Width = 92, Kind = ColumnKind.Badge, Value = r => ((Crew)r.Tag!).Status, Tone = r => ((Crew)r.Tag!).Tone },
                new() { Id = "load", Header = "Load", Width = 96, Kind = ColumnKind.Load },   // booked over available, on screen
            ],
        });
        // From code: timeline.Sort("role", SortDirection.Ascending); timeline.SetColumnWidth("role", 140);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [new DemoAction("Sort by hours (code)", () => timeline.Sort("hours", SortDirection.Descending)) { Title = "timeline.Sort(\"hours\", SortDirection.Descending)" }],
        };
    }

    private static DemoInstance Filter(DemoContext ctx)
    {
        var schedule = Workshop(ctx.Now); // snippet-hide
        // <snippet filter>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Columns = [TimelineColumn.Name("Crew", 150), new() { Id = "role", Header = "Role", Width = 100, Value = r => ((Crew)r.Tag!).Role }],
        });
        // The rows: matched against the name and the text columns; null clears it.
        // timeline.FilterResources("weld");
        // The events: hidden, or drawn at 25% and left out of the rubber band.
        Func<ScheduledEvent, bool> unfinished = e => e.PercentDone < 1;
        // timeline.EventFilter.Value = unfinished; timeline.FilterMode.Value = FilterMode.Dim;
        // </snippet>
        var text = "";
        var which = new Signal<string>("All");
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.RowList.Value; return timeline.CountText + ". " + timeline.LastAction.Value; },
            Controls =
            [
                new DemoText("Filter rows", () => text, v =>
                {
                    text = v;
                    timeline.FilterResources(v.Length == 0 ? null : v);
                }) { Placeholder = "weld, paint, lead…", Title = "timeline.FilterResources(text)" },
                new DemoChoice("Events", ["All", "Unfinished", "Overlapping"], () => which.Value, v =>
                {
                    which.Value = v;
                    timeline.EventFilter.Value = v switch
                    {
                        "Unfinished" => unfinished,
                        "Overlapping" => e => e.Conflict,
                        _ => null,
                    };
                }),
                Kit.Choice("Others", [("Hide", FilterMode.Hide), ("Dim", FilterMode.Dim)], () => timeline.FilterMode.Value, v => timeline.FilterMode.Value = v),
            ],
        };
    }

    private static DemoInstance Groups(DemoContext ctx)
    {
        var schedule = Workshop(ctx.Now); // snippet-hide
        // <snippet groups>
        Func<Resource, string> department = r => ((Crew)r.Tag!).Department;
        Func<Resource, string> role = r => ((Crew)r.Tag!).Role;
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Columns = [TimelineColumn.Name("Crew", 180), new() { Id = "load", Header = "Load", Width = 96, Kind = ColumnKind.Load }],
            GroupBy = department,       // a header row per department: chevron, count, load strip
        });
        // Live: timeline.SetGroupBy(role); timeline.Collapse("Paint"); timeline.ExpandAll();
        // </snippet>
        var p = ctx.Probe;
        var by = new Signal<string>("Department");
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoChoice("Group by", ["None", "Department", "Role"], () => by.Value, v =>
                {
                    by.Value = v;
                    timeline.SetGroupBy(v switch { "Department" => department, "Role" => role, _ => null });
                    if (v == "Role")
                    {
                        p.Mark("role");
                    }
                }),
                new DemoAction("Collapse all", timeline.CollapseAll),
                new DemoAction("Expand all", timeline.ExpandAll),
            ],
        };
    }

    private static DemoInstance RowMenu(DemoContext ctx)
    {
        var schedule = Workshop(ctx.Now); // snippet-hide
        var p = ctx.Probe; // snippet-hide
        // <snippet row-menu>
        var menu = new Signal<RowContextMenuArgs?>(null);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Columns = [TimelineColumn.Name("Crew", 170), new() { Id = "role", Header = "Role", Width = 100, Value = r => ((Crew)r.Tag!).Role }],
            GroupBy = r => ((Crew)r.Tag!).Department,
            // A right-click on a grid row (a.ResourceId) or a group header (a.Group): your menu at a.ClientX, a.ClientY.
            OnRowContextMenu = a => menu.Value = a,
        });
        // The menu calls timeline.Collapse(a.Group), timeline.Sort(...), timeline.FilterResources(...), ...
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = p.Version.Value;
                return p.LastRowMenu is { } a
                    ? "OnRowContextMenu(ResourceId: " + (a.ResourceId is int id ? TimeText.Int(id) : "null") + ", Group: " + (a.Group is { } g ? "\"" + g + "\"" : "null")
                        + ", ClientX: " + TimeText.Num(a.ClientX, 0) + ", ClientY: " + TimeText.Num(a.ClientY, 0) + ")"
                    : "The hook's arguments show here.";
            },
            Popup = () => menu.Value is { } a ? RowPopup(timeline, a, menu, p) : null,
        };
    }

    private static DemoPopup RowPopup(TimelineModel m, RowContextMenuArgs a, Signal<RowContextMenuArgs?> menu, DemoProbe p)
    {
        void Close() => menu.Value = null;
        DemoAction Item(string label, Action run) => new(label, () =>
        {
            Close();
            run();
        });

        if (a.Group is { } group)
        {
            var folded = m.IsCollapsed(group);
            return new DemoPopup(group, a.ClientX, a.ClientY,
            [
                Item(folded ? "Unfold this group" : "Fold this group", () =>
                {
                    if (folded)
                    {
                        m.Expand(group);
                    }
                    else
                    {
                        m.Collapse(group);
                        p.Mark("fold");
                    }
                }),
                Item("Fold every group", () =>
                {
                    m.CollapseAll();
                    p.Mark("fold");
                }),
            ], Close);
        }

        var crew = m.Schedule.Resources[a.ResourceId ?? 0];
        return new DemoPopup(crew.Name, a.ClientX, a.ClientY,
        [
            Item("Only this crew", () => m.FilterResources(crew.Name)),
            Item("Show every crew", () => m.FilterResources(null)),
            Item("Sort crews by role", () => m.Sort("role", SortDirection.Ascending)),
        ], Close);
    }

    private static DemoInstance Tree(DemoContext ctx)
    {
        // <snippet tree>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        // Name and parent (an index in this list; -1 at the top).
        (string Name, int Parent)[] rows =
        [
            ("Production", -1), ("Unit A", 0), ("Unit B", 0), ("Camera A", 1), ("Sound A", 1),
            ("Camera B", 2), ("Grip B", 2), ("Post", -1), ("Edit", 7), ("VFX", 7),
        ];
        var parents = new int?[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var r = schedule.AddResource(rows[i].Name);
            parents[r.Id] = rows[i].Parent < 0 ? null : rows[i].Parent;
            if (i is 3 or 4 or 5 or 6 or 8 or 9)
            {
                schedule.AddEvent(rows[i].Name + " day", r.Id, TimeSpan.FromHours(12 + i % 3 * 4), ctx.Now.AddDays(i % 4));
            }
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Columns = [TimelineColumn.Name("Unit", 200)],
            ParentOf = r => parents[r.Id],     // children indented under their parent; wins over GroupBy
        });
        // timeline.Collapse(resourceId); timeline.Expand(resourceId); timeline.IsCollapsed(resourceId)
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls = [new DemoAction("Collapse all", timeline.CollapseAll), new DemoAction("Expand all", timeline.ExpandAll)],
        };
    }

    private static DemoInstance Layouts(DemoContext ctx)
    {
        // <snippet layouts>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        string[] rooms = ["Studio 1", "Studio 2", "Studio 3"];
        foreach (var name in rooms)
        {
            var room = schedule.AddResource(name);
            // Three bookings over each other in each room, on purpose.
            schedule.AddEvent(name + ": podcast", room.Id, TimeSpan.FromHours(12));
            schedule.AddEvent(name + ": voice-over", room.Id, TimeSpan.FromHours(16), ctx.Now.AddHours(4));
            schedule.AddEvent(name + ": mix", room.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.Id % 3,
            Layout = EventLayout.Stack,    // Pack: thinner lanes in one row height; Overlap: drawn over each other
        });
        // Live: timeline.SetLayout(EventLayout.Pack);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Revision.Value; return TimeText.Int(schedule.ConflictCount) + " overlapping events: the red edge and the corner notch mark them in every layout."; },
            Controls =
            [
                Kit.Choice("Layout", [("Stack", EventLayout.Stack), ("Pack", EventLayout.Pack), ("Overlap", EventLayout.Overlap)], () => timeline.EventLayout.Value, timeline.SetLayout),
            ],
        };
    }
}
