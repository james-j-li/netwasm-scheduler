using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 2: iCalendar files in and out (Scheduling.Ics).</summary>
internal static class IcsDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("import-ics", DemoCatalog.ImportExport, "Import a calendar file",
            "Ics.Import reads a .ics file into events and warnings and never throws; Ics.AddTo puts the events on the rows their LOCATION names, each keeping its UID.",
            Import,
            new DemoStep("Press Import the sample: four events land on the bays, and the warnings say what was left out", (m, p) => p.Count("imported") > 0),
            new DemoStep("Drag the imported stand-up to another time", (m, p) => p.Count("moved import") > 0) { Touch = "Hold the imported stand-up and drag it to another time" },
            new DemoStep("Pick a .ics file of your own, or paste one, and import it", (m, p) => p.Count("own file") > 0)),

        new("export-ics", DemoCatalog.ImportExport, "Export to a calendar file",
            "Ics.Export writes the schedule as a .ics file any calendar app opens: stable UIDs, times in UTC and the crew as LOCATION. The preview below is the file.",
            Export,
            new DemoStep("Drag a job to another day: its DTSTART in the preview changes", (m, p) => p.Moved + p.Reassigned > 0) { Touch = "Hold a job and drag it to another day: its DTSTART in the preview changes" },
            new DemoStep("Set Resource as to X- property: LOCATION goes from each event", (m, p) => p.Count("as property") > 0),
            new DemoStep("Press Download .ics", (m, p) => p.Count("downloaded") > 0)),
    ];

    private static readonly string[] Bays = ["Bay 1", "Bay 2", "Other"];

    // Weekdays from 07:00 to 19:00, so that a few hours make a bar to see and drag.
    private static TimelineOptions Workweek() => new()
    {
        HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday],
        VisibleHours = new HourRange(7, 19),
    };

    // "20270315".
    private static string Ymd(DateTime t) => TimeText.Int(t.Year) + TimeText.Two(t.Month) + TimeText.Two(t.Day);

    private static string Hms(DateTime t) => "T" + TimeText.Two(t.Hour) + TimeText.Two(t.Minute) + "00";

    /// <summary>
    /// A calendar the way a calendar app writes one, in the demo's week: a timed event with an escaped, folded description, a
    /// weekly stand-up (RRULE and EXDATE), an all-day inspection, a handover in UTC, and an entry with no start.
    /// </summary>
    internal static string SampleCalendar(DateTime monday)
    {
        var local = monday.AddDays(2).AddHours(13);
        var handover = local - TimelineModel.UtcOffsetAt(local - TimelineModel.UtcOffsetAt(local));
        return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Example Works//Planner 4.2//EN\r\nX-WR-CALNAME:Workshop calendar\r\n"
            + "BEGIN:VEVENT\r\nUID:survey-1@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART:" + Ymd(monday) + "T090000\r\nDTEND:" + Ymd(monday) + "T113000\r\nSUMMARY:Frame survey\r\nLOCATION:Bay 2\r\n"
            + "DESCRIPTION:Bring the drawings\\, the level and the spare blades.\\nPark at the\r\n  back gate.\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:standup@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART:" + Ymd(monday.AddDays(1)) + "T080000\r\nDTEND:" + Ymd(monday.AddDays(1)) + "T093000\r\n"
            + "RRULE:FREQ=WEEKLY;BYDAY=TU;COUNT=8\r\nEXDATE:" + Ymd(monday.AddDays(8)) + "T080000\r\nSUMMARY:Weekly stand-up\r\nLOCATION:Bay 1\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:inspection@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART;VALUE=DATE:" + Ymd(monday.AddDays(3)) + "\r\nSUMMARY:Site inspection\r\nLOCATION:Bay 1\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:handover@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART:" + Ymd(handover) + Hms(handover) + "Z\r\nDURATION:PT2H\r\nSUMMARY:Handover\\; night shift\r\nLOCATION:Bay 2\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:bolts@example.works\r\nSUMMARY:Order bolts\r\nEND:VEVENT\r\n"
            + "END:VCALENDAR\r\n";
    }

    private static DemoInstance Import(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var report = new Signal<string>("Nothing imported yet.");
        var pasted = new Signal<string>("");
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var bay in Bays)
        {
            schedule.AddResource(bay);
        }

        schedule.AddEvent("Booked repair", 0, TimeSpan.FromHours(6), ctx.Now.AddDays(2));
        schedule.ScheduleAll();
        var imported = new HashSet<int>();
        schedule.Changed += set =>                                                                // snippet-hide
        {                                                                                         // snippet-hide
            foreach (var id in set.EventsUpdated)                                                 // snippet-hide
            {                                                                                     // snippet-hide
                if (imported.Contains(id) && schedule.Events[id].Name == "Weekly stand-up") probe.Mark("moved import"); // snippet-hide
            }                                                                                     // snippet-hide
        };                                                                                        // snippet-hide

        // <snippet import-ics>
        var timeline = ctx.Model(schedule, Workweek());                                          // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());        // rows Bay 1, Bay 2, Other
        timeline.SetScale(16);                                                                    // snippet-hide
        void Load(string text, string from)
        {
            var read = Ics.Import(text, new IcsImportOptions { UtcOffset = TimelineModel.UtcOffsetAt }); // never throws
            var placed = Ics.AddTo(schedule, read.Events, e =>
                Array.IndexOf(Bays, e.Location) is var row and >= 0 ? row : 2);                  // by LOCATION, else Other
            timeline.Refresh();
            var warnings = new List<IcsWarning>(read.Warnings);
            warnings.AddRange(placed.Warnings);
            report.Value = "Imported " + TimeText.Int(placed.EventIds.Count) + (placed.EventIds.Count == 1 ? " event from " : " events from ") + from
                + (warnings.Count == 0 ? "." : ", with " + TimeText.Int(warnings.Count) + (warnings.Count == 1 ? " warning:\n" : " warnings:\n") + string.Join("\n", warnings));
            foreach (var id in placed.EventIds) imported.Add(id);                                // snippet-hide
            if (placed.EventIds.Count > 0) probe.Mark(from == "the sample" ? "imported" : "own file"); // snippet-hide
        }
        // </snippet>

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () => report.Value,
            Controls =
            [
                new DemoAction("Import the sample", () => Load(SampleCalendar(ctx.Now.Date), "the sample")),
                new DemoFile("Pick a .ics file", ".ics,text/calendar", (name, text) => Load(text, "“" + name + "”")),
                new DemoText("Paste a calendar", () => pasted.Value, v => pasted.Value = v) { Lines = 3, Placeholder = "BEGIN:VCALENDAR …" },
                new DemoAction("Import pasted", () => Load(pasted.Value, "the pasted text")) { Enabled = () => pasted.Value.Length > 0 },
            ],
        };
    }

    private static DemoInstance Export(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var crew in new[] { "North crew", "South crew", "Fitters" })
        {
            schedule.AddResource(crew);
        }

        string[] jobs = ["Survey loft", "Strip wallpaper", "Fit doors, frames; trims", "Paint hall", "Tile bathroom", "Snag list"];
        for (var i = 0; i < jobs.Length; i++)
        {
            schedule.AddEvent(jobs[i], i % 3, TimeSpan.FromHours(4 + i % 3 * 2), ctx.Now.AddDays(i / 2).AddHours(i % 2 * 3));
        }

        schedule.ScheduleAll();
        var everything = new Signal<bool>(false);
        var field = new Signal<IcsResourceField>(IcsResourceField.Location);
        var stamp = DateTime.UtcNow;

        // <snippet export-ics>
        var timeline = ctx.Model(schedule, Workweek());                                          // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        timeline.SetScale(16);                                                                    // snippet-hide
        string File()
        {
            _ = timeline.Revision.Value;                                                          // snippet-hide
            var week = new IcsRange(ctx.Now.Date, ctx.Now.Date.AddDays(7));
            return Ics.Export(schedule, everything.Value ? null : week, new IcsExportOptions
            {
                CalendarName = "Crew plan",
                UtcOffset = TimelineModel.UtcOffsetAt,                                           // the page's zone
                Resource = field.Value,                                                           // LOCATION, X-NWS-RESOURCE or none
                Stamp = stamp,
            });
        }
        // </snippet>

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = File,
            Controls =
            [
                Kit.Choice("Range", [("This week", false), ("Everything", true)], () => everything.Value, v => everything.Value = v),
                Kit.Choice("Resource as", [("LOCATION", IcsResourceField.Location), ("X- property", IcsResourceField.Property), ("None", IcsResourceField.None)], () => field.Value, v =>
                {
                    field.Value = v;
                    if (v == IcsResourceField.Property) probe.Mark("as property");               // snippet-hide
                }),
                new DemoDownload("Download .ics", () =>
                {
                    probe.Mark("downloaded");                                                     // snippet-hide
                    return new DemoFileContent("crew-plan.ics", Ics.MediaType, File());
                }),
            ],
        };
    }
}
