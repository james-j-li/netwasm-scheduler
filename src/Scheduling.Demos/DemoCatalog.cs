namespace Scheduling.Demos;

/// <summary>
/// Every feature demo, in order, by group. A host lists <see cref="All"/> (or <see cref="Groups"/> with
/// <see cref="InGroup"/>), finds one by its URL id with <see cref="Find"/> and builds it with
/// <see cref="FeatureDemo.Start"/>.
/// </summary>
/// <example><code>
/// var demo = DemoCatalog.Find("link-drag")!;
/// var run = demo.Start(new DemoContext(today));           // or new DemoContext(today, chrome.Options)
/// Div(H2(demo.Title), P(demo.Summary),
///     Div(Style($"height:{demo.Height}px;display:flex;flex-direction:column"), Attr("data-demo-box", ""),
///         new TimelineView(run.Model).Render()));
/// </code></example>
public static class DemoCatalog
{
    public const string Editing = "Editing";
    public const string Look = "Look";
    public const string Links = "Links";
    public const string Rules = "Rules";
    public const string RichEvents = "Rich events";
    public const string Work = "Work";
    public const string Engine = "Engine";
    public const string Grid = "Grid";
    public const string Navigation = "Navigation";
    public const string Touch = "Touch";
    public const string Callbacks = "Callbacks";
    public const string Limits = "Limits";
    public const string Sources = "Sources";
    public const string ExternalDrag = "Drag in";
    public const string ImportExport = "Import and export";
    public const string Repeating = "Repeating";
    public const string TimeAndLanguage = "Time and language";
    public const string Calendars = "Calendar";
    public const string Assistant = "Assistant";
    public const string MySchedule = "My schedule";

    private static FeatureDemo[]? s_all;

    /// <summary>The groups, in order.</summary>
    public static IReadOnlyList<string> Groups { get; } = [Editing, Look, Links, Rules, RichEvents, Work, Engine, Grid, Navigation, Touch, Callbacks, Limits, Sources, ExternalDrag, ImportExport, Repeating, TimeAndLanguage, Calendars, Assistant, MySchedule];

    /// <summary>Every demo, in order: by group, then as the group lists them.</summary>
    public static IReadOnlyList<FeatureDemo> All => s_all ??=
    [
        .. EditingDemos.All(),
        .. LookDemos.All(),
        .. LinkDemos.All(),
        .. RuleDemos.All(),
        .. RichDemos.All(),
        .. WorkDemos.All(),
        .. EngineDemos.All(),
        .. GridDemos.All(),
        .. NavigationDemos.All(),
        .. TouchDemos.All(),
        .. CallbackDemos.All(),
        .. LimitDemos.All(),
        .. SourceDemos.All(),
        .. ExternalDemos.All(),
        .. IcsDemos.All(),
        .. ExportDemos.All(),
        .. RepeatDemos.All(),
        .. ZoneDemos.All(),
        .. LanguageDemos.All(),
        .. CalendarViewDemos.All(),
        .. AssistantDemos.All(),
        .. MyScheduleDemos.All(),
    ];

    /// <summary>The demo with this id, or null.</summary>
    public static FeatureDemo? Find(string? id)
    {
        foreach (var d in All)
        {
            if (d.Id == id)
            {
                return d;
            }
        }

        return null;
    }

    /// <summary>One line about a group, for a heading or a card ("" for a name that is not a group).</summary>
    public static string Description(string group) => group switch
    {
        Editing => "Make, change and take back events: by mouse, by keyboard and from the host's own menus.",
        Look => "How bars, rows and lines are drawn, and how the timeline takes the page's theme.",
        Links => "Dependencies: drawing them, the four link types, selecting one, loops refused, and the critical path.",
        Rules => "Dates the engine schedules by: constraints, deadlines, pinned events, backward from a deadline and as late as possible.",
        RichEvents => "More than a bar: time ranges, progress, milestones, several events at once and the clipboard.",
        Work => "Who does the work and how: several resources on one event, effort shared between them, events split into parts, buffers.",
        Engine => "The scheduling engine underneath: calendars, levelling, the change log and the same code on a server.",
        Grid => "The resource grid on the left: columns, filters, groups, a tree and how overlaps are laid out.",
        Navigation => "Getting around a big schedule: zoom, the minimap, the summary row, histograms and find.",
        Touch => "Phones and tablets: a finger scrolls first, a tap selects, a long press lifts or draws; the delays, the compact grid and selection mode.",
        Callbacks => "What the timeline tells its host: clicks, hovers and taps, ranges drawn on empty space, drags as they happen, the selection, the visible range and the resources.",
        Limits => "What a user may do, and where: events and edges locked, no overlap, an area per event, a valid range, hidden days and folded hours.",
        Sources => "Events loaded from event sources for the time on screen only: functions, JSON feeds, slow and failing servers, several sources, and saving by the sources' own ids.",
        ExternalDrag => "Things dragged onto the timeline from outside it: a list of jobs, a drop the host accepts or refuses, and events moved between two timelines.",
        ImportExport => "Data out and in: iCalendar files, CSV, a picture of the chart, and a print layout that the browser saves as PDF.",
        Repeating => "Events that repeat: weekly patterns that never end, rules with exclusions, an edit of one, the following or all, and calendar files with repeats.",
        TimeAndLanguage => "Schedules kept in UTC and shown in a time zone, two zones in the header, daylight saving days, languages, the week and the clock, and right to left.",
        Calendars => "Week, day and month views on the timeline's own model: one selection, one undo, the same rules and hooks; an all-day strip, events side by side, “+n more”, week numbers and phones.",
        Assistant => "Questions and proposals over a schedule, with no model inside: find events, free time, load and conflicts, why an event sits where it does, a change previewed as ghosts and accepted as one undo step, and tools a host hands its own model.",
        MySchedule => "One person's own schedule on a phone: the next thing up, today's agenda with the free time between, a week strip and a month, what changed since they last looked, and progress, swaps and time off through the host's hooks.",
        _ => "",
    };

    /// <summary>Where <paramref name="demo"/> is in <see cref="All"/> (0 for the first), or -1 if it is not in the catalog.</summary>
    public static int IndexOf(FeatureDemo demo)
    {
        var all = All;
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i] == demo)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The demos of <paramref name="group"/>, in order.</summary>
    public static IReadOnlyList<FeatureDemo> InGroup(string group)
    {
        var list = new List<FeatureDemo>();
        foreach (var d in All)
        {
            if (d.Group == group)
            {
                list.Add(d);
            }
        }

        return list;
    }

    /// <summary>The demo before (-1) or after (+1) <paramref name="demo"/> in <see cref="All"/>, or null at either end.</summary>
    public static FeatureDemo? Step(FeatureDemo demo, int by)
    {
        var i = IndexOf(demo);
        var j = i + by;
        return i >= 0 && j >= 0 && j < All.Count ? All[j] : null;
    }
}
