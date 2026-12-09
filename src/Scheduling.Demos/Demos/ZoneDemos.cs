using NetWasm.UI.Reactive;
using Scheduling.Timeline;
using Scheduling.TimeZones;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 3: a schedule kept in UTC (Schedule.TimeKind = Utc) shown in a time zone (Scheduling.TimeZones).</summary>
internal static class ZoneDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("display-time-zone", DemoCatalog.TimeAndLanguage, "Display time zone",
            "With TimeKind.Utc the schedule keeps UTC instants and DisplayTimeZone shows them in an IANA zone; SetDisplayTimeZone changes it live and nothing moves.",
            Display,
            new DemoStep("Set Show in to New York: the header and the cards change, the bars stay put", (m, p) => p.Count("zone") > 0),
            new DemoStep("Hover a bar: its card gives its times in the zone shown", (m, p) => p.Count("hover") > 0) { Touch = "Tap a bar: its card gives its times in the zone shown" },
            new DemoStep("Drag a bar: the pill by the pointer gives the new time in that zone", (m, p) => p.Moved > 0) { Touch = "Hold a bar until it lifts and drag it: the pill gives the new time in that zone" }),

        new("two-zones", DemoCatalog.TimeAndLanguage, "Two zones in the header",
            "SetSecondaryTimeZone adds a header row with a second zone's times under the first, for a team that works across both.",
            TwoZones,
            new DemoStep("Set Second zone to Tokyo: the row under the hours follows", (m, p) => p.Count("tokyo") > 0),
            new DemoStep("Drag a bar to a time that suits both", (m, p) => p.Moved > 0) { Touch = "Hold a bar until it lifts and drag it to a time that suits both" },
            new DemoStep("Set Second zone to None: the header is two rows again", (m, p) => p.Count("none") > 0)),

        new("dst-day", DemoCatalog.TimeAndLanguage, "Daylight saving day",
            "In a schedule kept in UTC a daylight saving day is drawn 23 or 25 hours long and marked in the header; nothing is placed in the hour the clocks skip.",
            DstDay,
            new DemoStep("Scroll on to the day marked 23 h in the header: Boiler watch's 24 hours of work end at 01:00 the day after", (m, p) => p.Count("seen") > 0) { Touch = "Swipe on to the day marked 23 h in the header: Boiler watch's 24 hours of work end at 01:00 the day after" },
            new DemoStep("Drag Night check into the night of the change: it never starts between 02:00 and 03:00", (m, p) => p.Moved > 0) { Touch = "Hold Night check and drag it into the night of the change: it never starts between 02:00 and 03:00" },
            new DemoStep("Set Zone to Sydney: its change is in April, a day of 25 hours, and the header shows that one", (m, p) => p.Count("sydney") > 0)),
    ];

    /// <summary>A zone from the runtime or the browser; a fixed offset if neither has it.</summary>
    internal static TimeZoneRules Zone(string id, int hours) => TimeZones.TimeZones.Find(id) ?? TimeZoneRules.Fixed(TimeSpan.FromHours(hours), id);

    private static string Source(TimeZoneRules z) => TimeZones.TimeZones.SourceOf(z) switch
    {
        "TimeZoneInfo" => "the runtime's TimeZoneInfo",
        "Intl" => "the browser (Intl.DateTimeFormat: this runtime has no zone data)",
        _ => "a fixed offset (no zone data here)",
    };

    private static readonly (string Name, string Id, int Hours)[] Places =
    [
        ("Stockholm", "Europe/Stockholm", 1), ("New York", "America/New_York", -5), ("Tokyo", "Asia/Tokyo", 9), ("UTC", "UTC", 0),
    ];

    // A crew in Stockholm and one in New York, each working 08:00-17:00 by its own clock.
    private static Schedule Crews(DemoContext ctx, TimeZoneRules home, TimeZoneRules away)
    {
        var cal = WorkCalendar.Standard();
        cal.TimeZone = home;
        var awayCal = WorkCalendar.Standard();
        awayCal.TimeZone = away;
        var schedule = new Schedule(cal, home.ToUtc(ctx.Now)) { TimeKind = TimeKind.Utc, DisplayTimeZone = home };
        var sto = schedule.AddResource("Stockholm desk");
        var ny = schedule.AddResource("New York desk", awayCal);
        var both = schedule.AddResource("Shared review");
        schedule.AddEvent("Release notes", sto.Id, TimeSpan.FromHours(6));
        schedule.AddEvent("Translate", sto.Id, TimeSpan.FromHours(5), home.ToUtc(ctx.Now.AddDays(1)));
        schedule.AddEvent("Customer call", ny.Id, TimeSpan.FromHours(4));
        schedule.AddEvent("Fix report", ny.Id, TimeSpan.FromHours(7), home.ToUtc(ctx.Now.AddDays(1)));
        schedule.AddEvent("Sign-off", both.Id, TimeSpan.FromHours(3), home.ToUtc(ctx.Now.AddHours(6)));
        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance Display(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var shown = new Signal<string>("Stockholm");

        // <snippet display-time-zone>
        var stockholm = Zone("Europe/Stockholm", 1);                                              // TimeZones.Find
        var newYork = Zone("America/New_York", -5);
        var schedule = Crews(ctx, stockholm, newYork);                                            // TimeKind.Utc, DisplayTimeZone = stockholm
        var timeline = ctx.Model(schedule, new TimelineOptions                                    // snippet-hide
        {                                                                                          // snippet-hide
            Now = () => DateTime.UtcNow,                                                          // snippet-hide
            OnEventHover = a => { if (a.Entered) probe.Mark("hover"); },                          // snippet-hide
        });                                                                                        // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Now = () => DateTime.UtcNow });
        void ShowIn(string id, int hours) => timeline.SetDisplayTimeZone(Zone(id, hours));       // live: nothing moves
        // </snippet>
        timeline.SetScale(24);                                                                    // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "Zone data from " + Source(stockholm) + ".",
            Log = () =>
            {
                _ = timeline.Revision.Value;
                return string.Join("\n", schedule.Events.Where(e => !e.IsRemoved).Take(5).Select(e =>
                    e.Name + ": " + string.Join(" = ", Places.Select(p => TimeText.Clock(Zone(p.Id, p.Hours).ToLocal(e.Start)) + " " + p.Name))));
            },
            Controls =
            [
                Kit.Choice("Show in", Places.Select(p => (p.Name, p.Name)).ToArray(), () => shown.Value, v =>
                {
                    shown.Value = v;
                    var p = Places.First(p => p.Name == v);
                    ShowIn(p.Id, p.Hours);
                    if (v != "Stockholm") probe.Mark("zone");                                     // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance TwoZones(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var second = new Signal<string>("New York");

        // <snippet two-zones>
        var stockholm = Zone("Europe/Stockholm", 1);
        var schedule = Crews(ctx, stockholm, Zone("America/New_York", -5));                      // TimeKind.Utc, shown in Stockholm
        var timeline = ctx.Model(schedule, new TimelineOptions { Now = () => DateTime.UtcNow }); // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Now = () => DateTime.UtcNow });
        timeline.SetSecondaryTimeZone(Zone("America/New_York", -5));                              // a third header row
        // </snippet>
        timeline.SetScale(24);                                                                    // snippet-hide

        (string Name, string Id, int Hours)[] options = [("New York", "America/New_York", -5), ("Tokyo", "Asia/Tokyo", 9), ("Sydney", "Australia/Sydney", 10), ("None", "", 0)];
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => timeline.ZoneNames.Length > 0 ? "Header: " + timeline.ZoneNames + "." : "Header: Stockholm only.",
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var z = timeline.SecondaryTimeZone;
                return string.Join("\n", schedule.Events.Where(e => !e.IsRemoved).Take(5).Select(e =>
                    e.Name + ": " + TimeText.Clock(stockholm.ToLocal(e.Start)) + " Stockholm" + (z is null ? "" : ", " + TimeText.Clock(z.ToLocal(e.Start)) + " " + z.Id)));
            },
            Controls =
            [
                Kit.Choice("Second zone", options.Select(p => (p.Name, p.Name)).ToArray(), () => second.Value, v =>
                {
                    second.Value = v;
                    var p = options.First(p => p.Name == v);
                    timeline.SetSecondaryTimeZone(p.Id.Length == 0 ? null : Zone(p.Id, p.Hours));
                    if (v == "Tokyo") probe.Mark("tokyo");                                        // snippet-hide
                    if (v == "None") probe.Mark("none");                                          // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    /// <summary>The next daylight saving day of <paramref name="zone"/> (23 or 25 hours) on or after <paramref name="from"/> (its local date), within two years.</summary>
    internal static DateTime NextChange(TimeZoneRules zone, DateTime from)
    {
        for (var d = from.Date; d < from.Date.AddYears(2); d = d.AddDays(1))
        {
            if (zone.DayLength(d) != TimeSpan.FromHours(24))
            {
                return d;
            }
        }

        return from.Date;
    }

    private static DemoInstance DstDay(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var place = new Signal<string>("Stockholm");

        // <snippet dst-day>
        var zone = Zone("Europe/Stockholm", 1);
        var day = NextChange(zone, ctx.Now);                                                    // DayLength(d) is 23 h
        var nights = new WorkCalendar(TimeSpan.Zero, TimeSpan.FromDays(1), (DayOfWeek[])Enum.GetValues(typeof(DayOfWeek))) { TimeZone = zone };
        var days = WorkCalendar.Standard();
        days.TimeZone = zone;
        var schedule = new Schedule(days, zone.ToUtc(day.AddDays(-3))) { TimeKind = TimeKind.Utc, DisplayTimeZone = zone };
        var night = schedule.AddResource("Night shift", nights);                                 // works round the clock
        var crew = schedule.AddResource("Day crew");
        schedule.AddEvent("Night check", night.Id, TimeSpan.FromHours(6), zone.ToUtc(day.AddDays(-1).AddHours(17)));
        schedule.AddEvent("Boiler watch", night.Id, TimeSpan.FromHours(24), zone.ToUtc(day));   // 24 h of work: to 01:00 the next day
        schedule.AddEvent("Inspection", crew.Id, TimeSpan.FromHours(6), zone.ToUtc(day.AddDays(-2)));
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Now = () => DateTime.UtcNow });
        // </snippet>
        schedule.AddEvent("Plan the change", crew.Id, TimeSpan.FromHours(8), zone.ToUtc(day.AddDays(-3).AddHours(8)));
        schedule.AddEvent("Handover", crew.Id, TimeSpan.FromHours(4), zone.ToUtc(day.AddDays(3)));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            Now = () => DateTime.UtcNow,
            OnVisibleRangeChanged = a =>
            {
                var d = ShortDayUtc();
                if (a.Start < d.AddHours(20) && a.End > d.AddHours(4)) probe.Mark("seen");
            },
        });
        DateTime ShortDayUtc() => schedule.DisplayTimeZone!.ToUtc(NextChange(schedule.DisplayTimeZone!, ctx.Now));
        timeline.SetScale(16);

        (string Name, string Id, int Hours)[] options = [("Stockholm", "Europe/Stockholm", 1), ("New York", "America/New_York", -5), ("Sydney", "Australia/Sydney", 10)];
        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                _ = timeline.Revision.Value;
                var z = schedule.DisplayTimeZone!;
                var d = NextChange(z, ctx.Now);
                return z.Id + ": " + TimeText.LongDay(d) + " " + TimeText.Int(d.Year) + " has " + TimeText.Num(z.DayLength(d).TotalHours, 0) + " hours.";
            },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var z = schedule.DisplayTimeZone!;
                return string.Join("\n", schedule.Events.Where(e => !e.IsRemoved).Select(e =>
                    e.Name + ": " + TimeText.DateAndTime(z.ToLocal(e.Start)) + " – " + TimeText.DateAndTime(z.ToLocal(e.End)) + " (" + TimeText.Num((e.End - e.Start).TotalHours, 0) + " h)"));
            },
            Controls =
            [
                Kit.Choice("Zone", options.Select(p => (p.Name, p.Name)).ToArray(), () => place.Value, v =>
                {
                    place.Value = v;
                    var p = options.First(p => p.Name == v);
                    var z = Zone(p.Id, p.Hours);
                    timeline.SetDisplayTimeZone(z);
                    timeline.GoTo(z.ToUtc(NextChange(z, ctx.Now).AddHours(12)));
                    if (v == "Sydney") probe.Mark("sydney");                                      // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
