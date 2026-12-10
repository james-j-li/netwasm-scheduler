using System.Runtime.CompilerServices;
using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.Export;
using Scheduling.Locales;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>
/// 0.8.0 part 1: the calendar (Scheduling.Calendar): week, day and month views on the same TimelineModel as the timeline,
/// so the selection, the undo history, the hooks and the rules are the timeline's.
/// </summary>
internal static class CalendarViewDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("calendar-week", DemoCatalog.Calendars, "Week view",
            "CalendarView shows the timeline's schedule as a week: days side by side, hours running down, the now line, nights and weekends shaded, and the title and arrows above it are the host's.",
            Week,
            new DemoStep("Go on to the next week with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the days to the left, or tap ›" },
            new DemoStep("Click an event: it is selected (the timeline's own selection)", (m, p) => m.Selected.Value is not null) { Touch = "Tap an event: it is selected (the timeline's own selection)" },
            new DemoStep("Drag an event to another day or time", (m, p) => p.Moved > 0) { Touch = "Hold an event until it lifts, then drag it to another day or time" })
        { Height = 560 },

        new("calendar-day", DemoCatalog.Calendars, "Day view",
            "SetView(CalendarViewKind.Day) shows one day on the same model; a click on a day's number in the week opens it, and the clock follows the locale.",
            Day,
            new DemoStep("Click a day's number in the header: that day opens", (m, p) => p.Count("day") > 0) { Touch = "Tap a day's number in the header: that day opens" },
            new DemoStep("Drag an event's bottom edge to make it longer", (m, p) => p.Resized > 0) { Touch = "Tap an event, then drag the round handle at its bottom" },
            new DemoStep("Set Clock to 12 hours", (m, p) => p.Count("12") > 0))
        { Height = 560 },

        new("calendar-all-day", DemoCatalog.Calendars, "All-day strip",
            "Milestones and events that fill their working days sit in the all-day strip as bars in lanes; drag one into the hours to give it a time, or a timed one up to make it all day.",
            AllDayStrip,
            new DemoStep("Drag “Site visit” up into the all-day strip", (m, p) => Cal(m) is { } c && Named(m, "Site visit") is { } e && c.IsAllDay(e)) { Touch = "Hold “Site visit” until it lifts, then drag it up into the all-day strip" },
            new DemoStep("Drag “Offsite” down into the hours: it gets a time", (m, p) => Cal(m) is { } c && Named(m, "Offsite") is { } e && !c.IsAllDay(e)) { Touch = "Hold “Offsite” until it lifts, then drag it down into the hours" },
            new DemoStep("Drag the end of “Conference” to another day", (m, p) => p.Resized > 0) { Touch = "Tap “Conference”, then drag the round handle at its end" })
        { Height = 560 },

        new("calendar-overlap", DemoCatalog.Calendars, "Overlapping events",
            "Events at the same time share their day's width, the earlier and longer one first; an event spreads over the free columns beside it, and a short one keeps a height you can read and grab.",
            Overlap,
            new DemoStep("Drag an event onto another's time: they share the width", (m, p) => p.Moved > 0) { Touch = "Hold an event until it lifts and drop it on another's time: they share the width" },
            new DemoStep("Select the 15-minute “Check-in”", (m, p) => m.Selected.Value is int id && m.Schedule.Events[id].Name == "Check-in") { Touch = "Tap the 15-minute “Check-in”" },
            new DemoStep("Set Rooms to Room A: the others' events go", (m, p) => p.Count("room") > 0))
        { Height = 560 },

        new("calendar-create-move", DemoCatalog.Calendars, "Create and move in the week",
            "Drag down on empty time to add an event, drag one to move it, drag either edge to resize it; Escape cancels a drag, the rules and hooks are the timeline's, and each edit is one undo.",
            CreateMove,
            new DemoStep("Drag down on empty time to draw an event", (m, p) => p.EventsAdded > 0) { Touch = "Hold empty time until it is marked, then drag down" },
            new DemoStep("Drag an event's top or bottom edge", (m, p) => p.Resized > 0 || p.Count("start") > 0) { Touch = "Tap an event, then drag one of its round handles" },
            new DemoStep("Undo it with Ctrl+Z", (m, p) => p.Undos > 0) { Touch = "Tap Undo" })
        { Height = 560 },

        new("calendar-month", DemoCatalog.Calendars, "Month view",
            "Six weeks of days: bars across the days an event covers, a dot and a time for a timed one, other months' days quiet and today marked; a drag to another day keeps the time of day.",
            Month,
            new DemoStep("Go on to the next month with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the month to the left, or tap ›" },
            new DemoStep("Drag an event to another day: it keeps its time", (m, p) => p.Moved > 0 || Cal(m)?.PhoneDay.Value is not null) { Touch = "Tap a day: its events are listed under the month" },
            new DemoStep("Drag across empty days to add an event over them", (m, p) => p.EventsAdded > 0) { Touch = "Hold an empty day until it is marked, then drag across days" })
        { Height = 600 },

        new("calendar-more", DemoCatalog.Calendars, "More events in a day",
            "A day with more events than fit says “+3 more”: a click lists that day's events (a panel at the bottom on a phone), or OnMoreClick hands the list to the host to show its own way.",
            More,
            new DemoStep("Click “+n more” on a busy day", (m, p) => p.Count("more") > 0) { Touch = "Tap a busy day: its events are listed in a panel" },
            new DemoStep("Pick an event in the list", (m, p) => p.Count("more") > 0 && m.Selected.Value is not null) { Touch = "Tap an event in the list" },
            new DemoStep("Set List to Host's and click “+n more” again", (m, p) => p.Count("host") > 0) { Touch = "Set List to Host's and tap a busy day again" })
        { Height = 600 },

        new("calendar-nav-links", DemoCatalog.Calendars, "Day links and week numbers",
            "WeekNumbers shows ISO weeks or the locale's; a day's number and a week's number are links that OnNavLink hears, and that by default open that day or week.",
            NavLinks,
            new DemoStep("Click a week number: that week opens", (m, p) => p.Count("nav-week") > 0) { Touch = "Tap a week number: that week opens" },
            new DemoStep("Click a day's number: that day opens", (m, p) => p.Count("nav-day") > 0) { Touch = "Tap a day's number: that day opens" },
            new DemoStep("Set Weeks to Locale", (m, p) => p.Count("locale") > 0))
        { Height = 600 },

        new("calendar-per-resource", DemoCatalog.Calendars, "One calendar per resource",
            "Resources on CalendarOptions shows one resource's events: three calendars on one model share the selection and the undo, and an event drawn in one goes to its DefaultResource.",
            PerResource,
            new DemoStep("Draw an event in Ben's calendar: it is Ben's", (m, p) => p.EventsAdded > 0 && m.Schedule.Events[^1].ResourceId == 1) { Touch = "Hold empty time in Ben's calendar until it is marked, then drag down" },
            new DemoStep("Select an event in one calendar: the others let theirs go", (m, p) => m.Selected.Value is not null) { Touch = "Tap an event in one calendar: the others let theirs go" },
            new DemoStep("Undo", (m, p) => p.Undos > 0))
        { Height = 520 },

        new("calendar-and-timeline", DemoCatalog.Calendars, "Calendar and timeline on one model",
            "A CalendarModel over the page's TimelineModel: select, move or undo in either and the other follows, with one history between them.",
            Together,
            new DemoStep("Select an event in the calendar: the timeline selects it too", (m, p) => m.Selected.Value is not null) { Touch = "Tap an event in the calendar: the timeline selects it too" },
            new DemoStep("Drag an event in the timeline: the calendar moves it too", (m, p) => p.Moved > 0) { Touch = "Hold a bar in the timeline until it lifts and drag it: the calendar moves it too" },
            new DemoStep("Undo", (m, p) => p.Undos > 0))
        { Height = 520 },

        // ---- 0.8.0 part 2 ----

        new("calendar-list", DemoCatalog.Calendars, "Agenda list",
            "CalendarViewKind.List lists a week's events under sticky day headings, the whole-day ones first; an event over several days is under each of them, and only the rows near the screen are drawn.",
            Agenda,
            new DemoStep("Click an event: it is selected", (m, p) => m.Selected.Value is not null) { Touch = "Tap an event: it is selected" },
            new DemoStep("Go on to the next week with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the list to the left, or tap ›" },
            new DemoStep("Set Span to Month", (m, p) => p.Count("month") > 0))
        { Height = 560 },

        new("calendar-year", DemoCatalog.Calendars, "Year overview",
            "CalendarViewKind.Year shows twelve small months, each day tinted in five steps by its hours (or its count, or a value of yours); a day opens on a click, a month on its name, and a drag across days picks them.",
            YearView,
            new DemoStep("Drag across a few days: they are picked", (m, p) => p.Count("picked") > 0) { Touch = "Hold a day until it is marked, then drag across more" },
            new DemoStep("Go on to next year with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the year to the left, or tap ›" },
            new DemoStep("Click a day: it opens", (m, p) => p.Count("day") > 0) { Touch = "Tap a day: it opens" })
        { Height = 600 },

        new("calendar-resources", DemoCatalog.Calendars, "Resource day view",
            "ResourceColumns splits the day into a column per person under a sticky row of names: a drag into another column moves the event to that person (one undo), and a range drawn in a column is theirs.",
            ResourceDay,
            new DemoStep("Drag an event into another person's column: it is theirs now", (m, p) => p.Reassigned > 0) { Touch = "Hold an event until it lifts, then drag it into the other person's column" },
            new DemoStep("Draw an event in a person's column: it is theirs", (m, p) => p.EventsAdded > 0) { Touch = "Hold empty time in a column until it is marked, then drag down" },
            new DemoStep("Undo", (m, p) => p.Undos > 0))
        { Height = 560 },

        new("calendar-days", DemoCatalog.Calendars, "Four-day view",
            "CalendarViewKind.Days shows DayCount days (2 to 14) side by side from the date: Next and Previous move by as many, and the title names the span.",
            FourDays,
            new DemoStep("Go on four days with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the days to the left, or tap ›" },
            new DemoStep("Drag an event to another day or time", (m, p) => p.Moved > 0) { Touch = "Hold an event until it lifts, then drag it" },
            new DemoStep("Undo", (m, p) => p.Undos > 0))
        { Height = 540 },

        new("calendar-weeks", DemoCatalog.Calendars, "Two-week grid",
            "CalendarViewKind.Weeks draws WeekCount weeks (2 to 8) of day cells as the month does, every day in the range: a sprint on one screen.",
            TwoWeeks,
            new DemoStep("Go on two weeks with ›", (m, p) => p.Count("next") > 0) { Touch = "Swipe the weeks to the left, or tap ›" },
            new DemoStep("Drag an event to another day: it keeps its time", (m, p) => p.Moved > 0 || Cal(m)?.PhoneDay.Value is not null) { Touch = "Tap a day: its events are listed under the weeks" },
            new DemoStep("Drag across empty days to add an event over them", (m, p) => p.EventsAdded > 0) { Touch = "Hold an empty day until it is marked, then drag across days" })
        { Height = 520 },

        new("calendar-sync", DemoCatalog.Calendars, "Calendar follows the timeline",
            "CalendarModel.Sync keeps a calendar and a timeline on the same dates: scroll the timeline past the calendar's days and the calendar goes with it; go to other days in the calendar and the timeline scrolls there.",
            Synced,
            new DemoStep("Scroll the timeline on past these days: the calendar follows", (m, p) => p.Count("next") > 0) { Touch = "Swipe the timeline to the left past these days: the calendar follows" },
            new DemoStep("Go back to last week with ‹ in the calendar: the timeline follows", (m, p) => p.Count("back") > 0) { Touch = "Tap ‹ in the calendar until last week shows: the timeline follows" })
        { Height = 560 },

        new("calendar-print", DemoCatalog.Calendars, "Print a calendar",
            "CalendarPrint.Print draws the month, a week, a day or the list onto pages (paper, orientation, a title, the date and a key to the colours) and opens the print dialog, which prints or saves a PDF. The pages are previewed below.",
            PrintCalendar,
            new DemoStep("Set Print to Week: a page of the week's hours", (m, p) => p.Count("week") > 0),
            new DemoStep("Set Orientation to Portrait", (m, p) => p.Count("portrait") > 0),
            new DemoStep("Press Print or save as PDF", (m, p) => p.Count("printed") > 0))
        { Height = 420 },

        new("calendar-timeline-drag", DemoCatalog.Calendars, "Drag between calendar and timeline",
            "DragWithTimeline carries an event between a calendar and a timeline of the same model: a bar onto a time in the calendar, a block onto a row and a time in the timeline, each one move and one undo. A place the rules refuse is drawn refused, and the line under them says why.",
            DragAcross,
            new DemoStep("Drag a bar out of the timeline onto a time in the calendar", (m, p) => p.Count("to-cal") > 0) { Touch = "Hold a bar in the timeline until it lifts, then drag it onto a time in the calendar" },
            new DemoStep("Drag a block out of the calendar onto a row of the timeline", (m, p) => p.Count("to-tl") > 0) { Touch = "Hold a block in the calendar until it lifts, then drag it onto a row of the timeline" },
            new DemoStep("Undo: the event goes back in both", (m, p) => p.Count("across") > 0 && p.Undos > 0) { Touch = "Tap Undo: the event goes back in both" })
        { Height = 520 },
    ];

    // The calendar of a demo's timeline, for the steps (a step reads the timeline).
    private static readonly ConditionalWeakTable<TimelineModel, CalendarModel> s_calendars = new();

    private static CalendarModel? Cal(TimelineModel m) => s_calendars.TryGetValue(m, out var c) ? c : null;

    private static CalendarModel Keep(CalendarModel c)
    {
        s_calendars.AddOrUpdate(c.Timeline, c);
        return c;
    }

    private static ScheduledEvent? Named(TimelineModel m, string name)
    {
        foreach (var e in m.Schedule.Events)
        {
            if (!e.IsRemoved && e.Name == name)
            {
                return e;
            }
        }

        return null;
    }

    // The Monday of the week holding today (the calendars open on today, so the now line shows).
    private static DateTime ThisMonday(DemoContext ctx) => ctx.Today.AddDays(-(((int)ctx.Today.DayOfWeek + 6) % 7));

    // An office's working week: 08:00 to 18:00, Monday to Friday.
    private static WorkCalendar Office() => new(TimeSpan.FromHours(8), TimeSpan.FromHours(18),
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);

    private static readonly (int Day, double Hour, int Minutes, string Name, int Who)[] Meetings =
    [
        (0, 9, 15, "Standup", 0), (0, 10, 90, "Design review", 1), (0, 13, 60, "Lunch with Ana", 2), (0, 15, 120, "Client call", 0),
        (1, 9, 15, "Standup", 0), (1, 9.5, 180, "Workshop", 1), (1, 11, 60, "Interview", 2), (1, 14, 45, "1:1 Maya", 0), (1, 16, 60, "Budget", 2),
        (2, 9, 15, "Standup", 0), (2, 10, 60, "Sprint planning", 0), (2, 10.5, 60, "Supplier", 1), (2, 13.5, 120, "Prototype", 2), (2, 16.5, 60, "Retro", 1),
        (3, 9, 15, "Standup", 0), (3, 11, 120, "Roadmap", 1), (3, 14, 60, "Hiring sync", 2), (3, 15.5, 90, "Demo prep", 0),
        (4, 9, 15, "Standup", 0), (4, 10, 60, "Demo", 0), (4, 12, 60, "Team lunch", 1), (4, 14, 150, "Focus time", 2),
    ];

    // A week of meetings for three people, every week from the one before this to a few after (a few skipped, so the weeks differ).
    private static Schedule Office(DemoContext ctx, string[] people, int weeks = 2, int firstWeek = -1)
    {
        var monday = ThisMonday(ctx);
        var schedule = new Schedule(Office(), monday.AddDays(7 * firstWeek));
        foreach (var p in people)
        {
            schedule.AddResource(p);
        }

        for (var w = firstWeek; w < weeks; w++)
        {
            for (var i = 0; i < Meetings.Length; i++)
            {
                var (day, hour, minutes, name, who) = Meetings[i];
                if (w != 0 && name != "Standup" && (i + w) % 3 == 0)
                {
                    continue;
                }

                schedule.AddEvent(name, who % people.Length, TimeSpan.FromMinutes(minutes), monday.AddDays(7 * w + day).AddHours(hour));
            }
        }

        return schedule;
    }

    private static CalendarOptions Watch(DemoContext ctx, CalendarOptions options)
    {
        // The steps hear navigation through the range reports: on to a later range, or into another view.
        // A phone narrows the week to fewer days once the width is known (a later start, a shorter range): that is not a
        // step, so the first start is taken again whenever the range's length changes.
        DateTime? first = null;
        var span = TimeSpan.Zero;
        var probe = ctx.Probe;
        return new CalendarOptions
        {
            View = options.View, Date = options.Date, Resources = options.Resources, DefaultResource = options.DefaultResource, EventFilter = options.EventFilter,
            SlotMinutes = options.SlotMinutes, SnapMinutes = options.SnapMinutes, HourHeight = options.HourHeight, ScrollToHour = options.ScrollToHour,
            WeekNumbers = options.WeekNumbers, MaxEventsPerDay = options.MaxEventsPerDay, OnMoreClick = options.OnMoreClick, OnNavLink = options.OnNavLink,
            DaysOnPhone = options.DaysOnPhone, NarrowBelow = options.NarrowBelow, MilestonesAllDay = options.MilestonesAllDay,
            ListSpan = options.ListSpan, ShowEmptyDays = options.ShowEmptyDays, NoEventsText = options.NoEventsText, DayCount = options.DayCount,
            WeekCount = options.WeekCount, YearScale = options.YearScale, ResourceColumns = options.ResourceColumns, ResourceColumnWidth = options.ResourceColumnWidth,
            DragWithTimeline = options.DragWithTimeline, OnDragAcross = options.OnDragAcross,
            OnVisibleRangeChanged = r =>
            {
                if (r.End - r.Start != span)
                {
                    span = r.End - r.Start;
                    first = r.Start;
                }

                first ??= r.Start;
                if (r.Start > first && r.View == options.View)
                {
                    probe.Mark("next");
                }

                if (r.View == CalendarViewKind.Day && options.View != CalendarViewKind.Day)
                {
                    probe.Mark("day");
                }

                options.OnVisibleRangeChanged?.Invoke(r);
            },
        };
    }

    // ---- the week -----------------------------------------------------------------------------------------------------

    private static DemoInstance Week(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"]);
        schedule.AddEvent("Late deploy", 1, TimeSpan.FromHours(3), ThisMonday(ctx).AddDays(3).AddHours(16.5));
        schedule.ScheduleAll();

        // <snippet calendar-week>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Week, Date = ctx.Today, ScrollToHour = 8,                     // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Week, ScrollToHour = 8 });
        // The host draws the title and the arrows: calendar.Title, Previous(), Today(), Next(), SetView(...)
        // snippet-show: Div(H2(Text(() => calendar.Title)), new CalendarView(calendar).Render());
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Days", [("Seven", false), ("Working week", true)], () => { _ = timeline.AxisRevision.Value; return timeline.HiddenDays is { Count: > 0 }; },
                    v => timeline.SetHiddenDays(v ? [DayOfWeek.Saturday, DayOfWeek.Sunday] : null)),
                Kit.Choice("Hours", [("All day", false), ("7 to 20", true)], () => { _ = timeline.AxisRevision.Value; return timeline.VisibleHours is not null; },
                    v => timeline.SetVisibleHours(v ? new HourRange(7, 20) : null)),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // ---- a day ---------------------------------------------------------------------------------------------------------

    private static DemoInstance Day(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"]);
        schedule.ScheduleAll();
        var probe = ctx.Probe;

        // <snippet calendar-day>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Week, Date = ctx.Today, ScrollToHour = 8,                     // snippet-hide
        }));                                                                           // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Week });
        // A day's number is a link: by default it opens that day (OnNavLink to do something else); in code:
        // calendar.GoTo(day); calendar.SetView(CalendarViewKind.Day);
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Clock", [("24 hours", true), ("12 hours", false)], () => { _ = timeline.LocaleRevision.Value; return timeline.Locale.Clock24; }, v =>
                {
                    timeline.SetLocale(timeline.Locale.Copy(clock24: v));
                    if (!v) probe.Mark("12");
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // ---- the all-day strip ----------------------------------------------------------------------------------------------

    private static DemoInstance AllDayStrip(DemoContext ctx)
    {
        var monday = ThisMonday(ctx);
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"]);
        // A whole working day, two of them, a milestone, and a timed visit to lift into the strip (the team's own row).
        var team = schedule.AddResource("Team").Id;
        schedule.AddEvent("Offsite", team, TimeSpan.FromHours(10), monday.AddDays(1).AddHours(8));
        schedule.AddEvent("Conference", team, TimeSpan.FromHours(20), monday.AddDays(2).AddHours(8));
        schedule.AddEvent("Release", team, TimeSpan.Zero, monday.AddDays(4).AddHours(17));
        schedule.AddEvent("Site visit", team, TimeSpan.FromHours(3), monday.AddDays(4).AddHours(13));
        schedule.ScheduleAll();

        // <snippet calendar-all-day>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            Date = ctx.Today,                                                                     // snippet-hide
            // Events that fill their working days, and milestones, go to the strip.
            MilestonesAllDay = true,
        });
        // From code: calendar.MakeAllDay(id, day), calendar.MoveTo(id, start), calendar.ResizeTo(id, end).
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- overlapping events ------------------------------------------------------------------------------------------------

    private static DemoInstance Overlap(DemoContext ctx)
    {
        var monday = ThisMonday(ctx);
        var schedule = new Schedule(Office(), monday);
        string[] rooms = ["Room A", "Room B", "Room C", "Room D"];
        foreach (var r in rooms)
        {
            schedule.AddResource(r);
        }

        for (var d = 0; d < 5; d++)
        {
            var day = monday.AddDays(d);
            schedule.AddEvent("Planning", 0, TimeSpan.FromHours(2), day.AddHours(9));
            schedule.AddEvent("Review", 1, TimeSpan.FromHours(1), day.AddHours(9.5));
            schedule.AddEvent("Pairing", 2, TimeSpan.FromHours(1.5), day.AddHours(10 + d % 2));
            schedule.AddEvent("Check-in", 3, TimeSpan.FromMinutes(15), day.AddHours(10.25));
            schedule.AddEvent("Long session", 1, TimeSpan.FromHours(4), day.AddHours(13));
            schedule.AddEvent("Call", 2, TimeSpan.FromHours(1), day.AddHours(14));
            schedule.AddEvent("Call", 3, TimeSpan.FromHours(1), day.AddHours(15.5));
        }

        schedule.ScheduleAll();
        var probe = ctx.Probe;

        // <snippet calendar-overlap>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, new CalendarOptions { Date = ctx.Today, ScrollToHour = 8 }); // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { ScrollToHour = 8 });
        // Which resources' events show (null: all of them), while it runs:
        void Rooms(IReadOnlyList<int>? ids) => calendar.SetResources(ids);                         // live
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Rooms", [("All", 0), ("Room A", 1)], () => calendar.Resources is { Count: 1 } ? 1 : 0, v =>
                {
                    Rooms(v == 1 ? [0] : null);
                    if (v == 1) probe.Mark("room");
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // ---- create and move ---------------------------------------------------------------------------------------------

    private static DemoInstance CreateMove(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"]);
        schedule.ScheduleAll();
        var probe = ctx.Probe;

        // <snippet calendar-create-move>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            // The timeline's rules hold in the calendar too: a change can be refused here.
            CanEdit = r => r.Kind != EditKind.Delete,
            OnResizeEnd = a => { if (a.Edge == DragEdge.Start) probe.Mark("start"); },        // snippet-hide
        });
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            Date = ctx.Today,                                                                     // snippet-hide
            SnapMinutes = 15,                                                                    // a drag snaps to a quarter hour
            DefaultResource = 0,                                                                 // whose a drawn event is
        });
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- the month ----------------------------------------------------------------------------------------------------

    private static Schedule Busy(DemoContext ctx, int extra)
    {
        var monday = ThisMonday(ctx);
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 4);
        var team = schedule.AddResource("Team").Id;
        schedule.AddEvent("Offsite", team, TimeSpan.FromHours(20), monday.AddDays(8).AddHours(8));
        schedule.AddEvent("Conference", team, TimeSpan.FromHours(30), monday.AddDays(15).AddHours(8));
        schedule.AddEvent("Release", team, TimeSpan.Zero, monday.AddDays(18).AddHours(17));
        for (var i = 0; i < extra; i++)
        {
            schedule.AddEvent("Visit " + (i + 1), team, TimeSpan.FromMinutes(30), monday.AddDays(2).AddHours(8 + i * 0.75));
        }

        return schedule;
    }

    private static DemoInstance Month(DemoContext ctx)
    {
        var schedule = Busy(ctx, 0);
        schedule.ScheduleAll();

        // <snippet calendar-month>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Month, Date = ctx.Today,                                      // snippet-hide
        }));                                                                           // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Month });
        // A drop on another day keeps the time of day; a drag across empty days adds an event over them.
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- "+n more" ----------------------------------------------------------------------------------------------------

    private static DemoInstance More(DemoContext ctx)
    {
        var schedule = Busy(ctx, 7);
        schedule.ScheduleAll();
        var probe = ctx.Probe;
        var host = new Signal<bool>(false);
        var shown = new Signal<MoreClickArgs?>(null);
        CalendarModel? self = null;

        // <snippet calendar-more>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            View = CalendarViewKind.Month,
            Date = ctx.Today,                                                                     // snippet-hide
            MaxEventsPerDay = 3,
            // Without OnMoreClick the calendar shows its own list; with it, the host shows the day's events its own way.
            OnMoreClick = a =>
            {
                probe.Mark("more");                                                               // snippet-hide
                if (!host.Peek()) { self!.MoreDay.Value = a.Date; return; }                       // snippet-hide
                probe.Mark("host");                                                               // snippet-hide
                shown.Value = a;                                                                  // a.Date, a.Events, a.Left, a.Top
            },
        });
        // </snippet>
        self = Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Popup = () => shown.Value is { } a
                ? new DemoPopup(timeline.Locale.LongDay(a.Date), a.Left, a.Top + a.Height,
                    a.Events.Select(e => (DemoControl)new DemoAction(calendar.TimeOf(e) + "  " + e.Name, () => { timeline.Select(e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)); shown.Value = null; })).ToArray(),
                    () => shown.Value = null)
                : null,
            Controls =
            [
                Kit.Choice("List", [("Calendar's", false), ("Host's", true)], () => host.Value, v => { host.Value = v; calendar.MoreDay.Value = null; }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // ---- links and week numbers -------------------------------------------------------------------------------------------

    private static DemoInstance NavLinks(DemoContext ctx)
    {
        var schedule = Busy(ctx, 0);
        schedule.ScheduleAll();
        var probe = ctx.Probe;
        CalendarModel? self = null;

        // <snippet calendar-nav-links>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            View = CalendarViewKind.Month,
            Date = ctx.Today,                                                                     // snippet-hide
            WeekNumbers = WeekNumbering.Iso,
            // A day's or a week's number: by default the calendar opens it; a host may do something else.
            OnNavLink = a =>
            {
                probe.Mark(a.View == CalendarViewKind.Week ? "nav-week" : "nav-day");            // snippet-hide
                self!.GoTo(a.Date);
                self.SetView(a.View);
            },
        });
        // calendar.WeekNumbers.Value = WeekNumbering.Locale;   (while it runs)
        // </snippet>
        self = Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Weeks", [("ISO", WeekNumbering.Iso), ("Locale", WeekNumbering.Locale), ("None", WeekNumbering.None)], () => calendar.WeekNumbers.Value, v =>
                {
                    calendar.WeekNumbers.Value = v;
                    if (v == WeekNumbering.Locale) probe.Mark("locale");
                }),
                Kit.Choice("Language", [("English", "en"), ("Deutsch", "de"), ("日本語", "ja"), ("العربية", "ar")], () => { _ = timeline.LocaleRevision.Value; return timeline.Locale.Name; },
                    v => timeline.SetLocale(v switch { "de" => TimelineLocales.German, "ja" => TimelineLocales.Japanese, "ar" => TimelineLocales.Arabic, _ => TimelineLocale.English })),
            ],
        };
    }

    // ---- one per resource ---------------------------------------------------------------------------------------------

    private static DemoInstance PerResource(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"]);
        schedule.ScheduleAll();

        // <snippet calendar-per-resource>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendars = new List<CalendarModel>();
        foreach (var r in schedule.Resources)
        {
            calendars.Add(new CalendarModel(timeline, new CalendarOptions
            {
                View = CalendarViewKind.Day,
                Date = ctx.Today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? ThisMonday(ctx).AddDays(7) : ctx.Today, // snippet-hide
                ScrollToHour = 8,                                                                 // snippet-hide
                Resources = [r.Id],                                                               // only this resource's events
                DefaultResource = r.Id,                                                           // and a drawn one is theirs
            }));
        }
        // </snippet>
        Keep(calendars[0]);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = calendars,
            CalendarTitles = [.. schedule.Resources.Select(r => r.Name)],
            // The calendars' line (the timeline's edits, said in each), not the timeline's opening hint about its bars.
            Notes = () => calendars[0].Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- with the timeline ---------------------------------------------------------------------------------------------

    private static DemoInstance Together(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], firstWeek: 0);
        schedule.ScheduleAll();

        // <snippet calendar-and-timeline>
        var day = ctx.Today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? ThisMonday(ctx).AddDays(7) : ctx.Today; // snippet-hide
        var placed = false;                                                                       // snippet-hide
        TimelineModel? self = null;                                                               // snippet-hide
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            // Once the timeline has its size, it shows the calendar's day.                      // snippet-hide
            OnVisibleRangeChanged = _ => { if (!placed && self is not null) { placed = true; self.GoTo(day.AddHours(9)); } }, // snippet-hide
        });
        self = timeline;                                                                          // snippet-hide
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            View = CalendarViewKind.Day,
            Date = day,                                                                           // snippet-hide
            ScrollToHour = 8,
        });
        // Both on the page: new TimelineView(timeline).Render() and new CalendarView(calendar).Render().
        // </snippet>
        timeline.SetScale(24);
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarWithTimeline = true,
            Notes = () => timeline.LastAction.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- in step with the timeline ------------------------------------------------------------------------------------

    private static DemoInstance Synced(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 3, firstWeek: -3);
        schedule.ScheduleAll();
        var monday = ThisMonday(ctx);
        var probe = ctx.Probe;

        // <snippet calendar-sync>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            // The second step: the timeline's middle is back before this week.                // snippet-hide
            OnVisibleRangeChanged = r => { if (r.Start + (r.End - r.Start) / 2 < monday) probe.Mark("back"); }, // snippet-hide
        });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Week, Date = ctx.Today, ScrollToHour = 8,                     // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Week });
        var sync = calendar.Sync(timeline);  // both ways; new CalendarSync { TimelineFollows = false } for one
        // Dispose sync to let them go their own ways again.
        // </snippet>
        timeline.SetScale(6);
        Keep(calendar);
        _ = sync;

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarWithTimeline = true,
            Notes = () => calendar.Title,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- dragged across ----------------------------------------------------------------------------------------------

    private static DemoInstance DragAcross(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 2, firstWeek: 0);
        // The standups are locked (no drop takes them anywhere).
        foreach (var e in schedule.Events)
        {
            if (e.Name == "Standup")
            {
                schedule.SetEditFlags(e.Id, new EventEditFlags { Editable = false });
            }
        }

        schedule.ScheduleAll();
        var probe = ctx.Probe;

        // <snippet calendar-timeline-drag>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday],
            VisibleHours = new HourRange(7, 20),
            AllowEventTransfer = true,                      // a bar may be carried out of the timeline
            // Chen is away: nothing is moved onto Chen's row.
            CanEdit = r => r.Kind != EditKind.Move || r.ResourceId != 2 || r.EventId is not int id || schedule.Events[id].ResourceId == 2,
        });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Day, Date = WorkingDay(ctx), ScrollToHour = 8,                // snippet-hide
            DragWithTimeline = true,                                                              // snippet-hide
            OnDragAcross = a =>                                                                   // snippet-hide
            {                                                                                     // snippet-hide
                if (a.Moved) { probe.Mark(a.ToTimeline ? "to-tl" : "to-cal"); probe.Mark("across"); } // snippet-hide
            },                                                                                    // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions
        // snippet-show: {
        // snippet-show:     View = CalendarViewKind.Day,
        // snippet-show:     DragWithTimeline = true,                          // blocks out to the timeline, bars in from it
        // snippet-show:     OnDragAcross = a => Log(a.Name, a.ToTimeline, a.Start, a.ResourceId, a.Moved, a.Refused),
        // snippet-show: });
        ExternalDrag.Connect(timeline);                     // Scheduling.Sources carries the drag (mouse, pen, a long press)
        var sync = calendar.Sync(timeline);                 // and both show the same day
        // </snippet>
        timeline.SetScale(36);
        Keep(calendar);
        _ = sync;

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarWithTimeline = true,
            CalendarViews = [CalendarViewKind.Day, CalendarViewKind.Week, CalendarViewKind.Month],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    // ---- on paper -----------------------------------------------------------------------------------------------------

    private static DemoInstance PrintCalendar(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 5, firstWeek: -2);
        schedule.ScheduleAll();
        var portrait = new Signal<bool>(false);
        // <snippet calendar-print>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            OnExport = a => probe.Mark("printed"),   // ExportKind.Print, before the dialog
        });
        var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Month, Date = ctx.Today }); // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Month });
        CalendarPrintOptions Options(string? preview) => new()
        {
            View = null,                             // the calendar's view: Month, Week, Day, List ...
            Paper = PaperSize.A4,                    // or A3, Letter, Legal
            Orientation = portrait.Value ? PageOrientation.Portrait : PageOrientation.Landscape,
            Title = "Team calendar",
            Legend = true,                           // a key to the colours: the resources' names
            PreviewInto = preview,                   // null: print
        };
        // CalendarPrint.Print(calendar, Options(null)) prints; CalendarPrint.Pages(...) counts the pages.
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            Notes = () => calendar.Title,
            Preview = selector =>
            {
                _ = timeline.Revision.Value;
                _ = calendar.View.Value;
                _ = calendar.Date.Value;
                CalendarPrint.Print(calendar, Options(selector));
            },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                _ = calendar.View.Value;
                _ = calendar.Date.Value;
                var layout = CalendarPrint.Pages(calendar, Options(null));
                var p = layout.Pages[0];
                return TimeText.Int(layout.Pages.Count) + (layout.Pages.Count == 1 ? " page, " : " pages, ") + layout.PageCss + ": “" + p.Title + "”, "
                    + TimeText.Int(p.Events) + " events, with the date, the page number and the key";
            },
            Controls =
            [
                Kit.Choice("Print", [("Month", CalendarViewKind.Month), ("Week", CalendarViewKind.Week), ("Day", CalendarViewKind.Day), ("List", CalendarViewKind.List)], () => calendar.View.Value, v =>
                {
                    calendar.SetView(v);
                    if (v == CalendarViewKind.Week) probe.Mark("week");
                }),
                Kit.Choice("Orientation", [("Landscape", false), ("Portrait", true)], () => portrait.Value, v =>
                {
                    portrait.Value = v;
                    if (v) probe.Mark("portrait");
                }),
                new DemoAction("Print or save as PDF", () => CalendarPrint.Print(calendar, Options(null))),
            ],
        };
    }

    // ---- the list ---------------------------------------------------------------------------------------------------------

    private static DemoInstance Agenda(DemoContext ctx)
    {
        var monday = ThisMonday(ctx);
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 5);
        var team = schedule.AddResource("Team").Id;
        // Three working days at a conference (whole days), and a deploy that runs on into the next morning, every week.
        for (var w = -1; w < 5; w++)
        {
            schedule.AddEvent("Conference", team, TimeSpan.FromHours(30), monday.AddDays(7 * w + 2).AddHours(8));
            schedule.AddEvent("Late deploy", 1, TimeSpan.FromHours(3), monday.AddDays(7 * w).AddHours(16.5));
        }

        schedule.ScheduleAll();
        var probe = ctx.Probe;

        // <snippet calendar-list>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.List, Date = ctx.Today, ListSpan = ListSpan.Week,             // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.List, ListSpan = ListSpan.Week });
        // While it runs: calendar.ListSpan.Value = ListSpan.Month; calendar.ShowEmptyDays.Value = true;
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarViews = [CalendarViewKind.List, CalendarViewKind.Week, CalendarViewKind.Month],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Span", [("Day", 0), ("Week", 1), ("Month", 2)], () => calendar.ListSpan.Value == ListSpan.Day ? 0 : calendar.ListSpan.Value == ListSpan.Month ? 2 : 1, v =>
                {
                    calendar.ListSpan.Value = v switch { 0 => ListSpan.Day, 2 => ListSpan.Month, _ => ListSpan.Week };
                    if (v == 2) probe.Mark("month");
                }),
                Kit.Choice("Empty days", [("Left out", false), ("Shown", true)], () => calendar.ShowEmptyDays.Value, v => calendar.ShowEmptyDays.Value = v),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // ---- the year ---------------------------------------------------------------------------------------------------------

    // A year of work in fewer than 200 events: busy before the spring and autumn launches (long workshops, trips over several
    // days), quiet in August and over the new year; next year only begun.
    private static Schedule YearOfWork(DemoContext ctx)
    {
        var jan = new DateTime(ctx.Today.Year, 1, 1);
        var monday = jan.AddDays(-(((int)jan.DayOfWeek + 6) % 7));
        var schedule = new Schedule(Office(), monday);
        foreach (var p in new[] { "Ana", "Ben", "Chen" })
        {
            schedule.AddResource(p);
        }

        (string Name, int Day, double Hour, double Hours)[] kinds =
        [
            ("Review", 1, 9, 2), ("Workshop", 2, 9, 7), ("Client visit", 3, 10, 5), ("Planning", 0, 13, 3), ("Trip", 3, 8, 18),
        ];
        for (var w = 0; w < 80; w++)
        {
            var week = monday.AddDays(7 * w);
            var m = week.AddDays(3).Month;
            // How much the week holds: 0 (a holiday) to 4 (a launch); next year, a little.
            var busy = w >= 53 ? w % 3 == 0 ? 1 : 0 : m is 3 or 10 ? 4 : m is 2 or 9 or 11 ? 3 : m == 8 || m == 12 && week.AddDays(3).Day > 18 ? 0 : 1 + w % 2;
            for (var k = 0; k < busy && k < kinds.Length; k++)
            {
                var (name, day, hour, hours) = kinds[(k + w) % kinds.Length];
                schedule.AddEvent(name, (k + w) % 3, TimeSpan.FromHours(hours), week.AddDays(day).AddHours(hour));
            }
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance YearView(DemoContext ctx)
    {
        var schedule = YearOfWork(ctx);
        var probe = ctx.Probe;

        // <snippet calendar-year>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            OnSelect = range => probe.Mark("picked"), // snippet-hide
        });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Year, Date = ctx.Today, YearScale = YearScale.Hours(),        // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Year, YearScale = YearScale.Hours() });
        // By count, or by a value of yours: calendar.SetYearScale(YearScale.Count()); YearScale.Custom(day => Revenue(day), full: 5000)
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarViews = [CalendarViewKind.Year, CalendarViewKind.Month, CalendarViewKind.Day],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Tint by", [("Hours", 0), ("Count", 1)], () => calendar.YearScaleShown is { } y && ReferenceEquals(y, s_count) ? 1 : 0,
                    v => calendar.SetYearScale(v == 1 ? s_count : YearScale.Hours())),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static readonly YearScale s_count = YearScale.Count();

    // ---- resource columns, days and weeks -----------------------------------------------------------------------------

    // Today, or the Monday after a weekend (the office's events are on working days).
    private static DateTime WorkingDay(DemoContext ctx) =>
        ctx.Today.DayOfWeek == DayOfWeek.Saturday ? ctx.Today.AddDays(2) : ctx.Today.DayOfWeek == DayOfWeek.Sunday ? ctx.Today.AddDays(1) : ctx.Today;

    private static DemoInstance ResourceDay(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen", "Dana"]);
        // Dana's own mornings.
        for (var d = -7; d < 14; d++)
        {
            var day = ThisMonday(ctx).AddDays(d);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                schedule.AddEvent(d % 2 == 0 ? "Site visit" : "Calls", 3, TimeSpan.FromMinutes(d % 2 == 0 ? 150 : 60), day.AddHours(d % 2 == 0 ? 8.5 : 11));
            }
        }

        schedule.ScheduleAll();

        // <snippet calendar-resources>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Day, Date = WorkingDay(ctx), ScrollToHour = 8, ResourceColumns = true, DayCount = 2, // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Day, ResourceColumns = true });
        // A drop in another column is the timeline's own reassign (flags, CanEdit, OnConflict, one undo).
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarViews = [CalendarViewKind.Day, CalendarViewKind.Days],
            Notes = () => calendar.Status.Value,
            Controls =
            [
                Kit.Choice("Columns", [("People", true), ("Days", false)], () => calendar.ResourceColumns.Value, v => calendar.ResourceColumns.Value = v),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance FourDays(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 3);
        schedule.ScheduleAll();

        // <snippet calendar-days>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Days, DayCount = 4, Date = ctx.Today, ScrollToHour = 8,       // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Days, DayCount = 4 });
        // Next() and Previous() move by four days (skipping HiddenDays); Title names the span: "15 to 18 March 2027".
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarViews = [CalendarViewKind.Days, CalendarViewKind.Week, CalendarViewKind.Day],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }

    private static DemoInstance TwoWeeks(DemoContext ctx)
    {
        var schedule = Office(ctx, ["Ana", "Ben", "Chen"], weeks: 4);
        var monday = ThisMonday(ctx);
        var team = schedule.AddResource("Team").Id;
        for (var w = -1; w < 4; w++)
        {
            schedule.AddEvent("Sprint review", team, TimeSpan.FromHours(10), monday.AddDays(7 * w + 4).AddHours(8));
        }

        schedule.ScheduleAll();

        // <snippet calendar-weeks>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        var calendar = new CalendarModel(timeline, Watch(ctx, new CalendarOptions                 // snippet-hide
        {                                                                                         // snippet-hide
            View = CalendarViewKind.Weeks, WeekCount = 2, Date = ctx.Today,                       // snippet-hide
        }));                                                                                      // snippet-hide
        // snippet-show: var calendar = new CalendarModel(timeline, new CalendarOptions { View = CalendarViewKind.Weeks, WeekCount = 2 });
        // From the first day of the week holding the date (the locale's first day); Next() and Previous() move by two weeks.
        // </snippet>
        Keep(calendar);

        return new DemoInstance(schedule, timeline)
        {
            Calendars = [calendar],
            CalendarViews = [CalendarViewKind.Weeks, CalendarViewKind.Month],
            Notes = () => calendar.Status.Value,
            Controls = [.. Kit.UndoRedo(timeline)],
        };
    }
}
