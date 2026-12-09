using NetWasm.UI.Reactive;
using Scheduling.Recurrence;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 3: repeating events (Scheduling.Recurrence): rules, exclusions, edits of one or all, and calendar files.</summary>
internal static class RepeatDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("weekly-pattern", DemoCatalog.Repeating, "Weekly pattern",
            "RecurrenceRule.Weekly makes a series that never ends; a SeriesSet holds only the occurrences near the screen, each a normal event with a dotted foot.",
            Weekly,
            new DemoStep("Scroll a week or more ahead: the walks go on, and only those near the screen are held", (m, p) => p.Count("ahead") > 0) { Touch = "Swipe a week or more ahead: the walks go on, and only those near the screen are held" },
            new DemoStep("Set Days to Tue and Thu: every walk moves to the new days", (m, p) => p.Count("days") > 0),
            new DemoStep("Hover a walk: its card names the series it repeats", (m, p) => p.Count("hover repeat") > 0) { Touch = "Tap a walk: its card names the series it repeats" }),

        new("rules-and-exclusions", DemoCatalog.Repeating, "Rules and exclusions",
            "RecurrenceRule.Parse reads RRULE text (ordinals, month days, counts, ends) and never throws; exceptions skip a date and extra dates add one.",
            Rules,
            new DemoStep("Set Rule to Last Friday: the checks move to the last Friday of each month", (m, p) => p.Count("rule") > 0),
            new DemoStep("Type a rule with a mistake, such as FREQ=WEEKLY;BYDAY=XX: it still runs and the warning says what was left out", (m, p) => p.Count("warned") > 0),
            new DemoStep("Press Skip the next one, then Add an extra day", (m, p) => p.Count("exdate") > 0 && p.Count("rdate") > 0)),

        new("edit-one-or-all", DemoCatalog.Repeating, "Edit one or all",
            "An edit of an occurrence asks OnRecurringEdit: this one, this and following, or all; each answer is one undo step, and Cancel puts it back.",
            EditOneOrAll,
            new DemoStep("Drag a stand-up to another time, then pick This one", (m, p) => p.Count("ThisOne") > 0) { Touch = "Hold a stand-up and drag it to another time, then pick This one" },
            new DemoStep("Drag a later one and pick This and following: the rest of the series moves too", (m, p) => p.Count("ThisAndFollowing") > 0) { Touch = "Hold a later stand-up, drag it and pick This and following: the rest moves too" },
            new DemoStep("Press Undo: the whole choice goes back in one step", (m, p) => p.Count("undone") > 0)),

        new("ics-repeats", DemoCatalog.Repeating, "A calendar file with repeats",
            "Ics.AddTo with a SeriesSet turns RRULE, EXDATE and RDATE into a series and RECURRENCE-ID into a changed occurrence; Ics.Export writes them back.",
            IcsRepeats,
            new DemoStep("Press Import the sample: the stand-up repeats, one week skipped and one moved", (m, p) => p.Count("imported") > 0),
            new DemoStep("Drag a stand-up: the file below gets a RECURRENCE-ID for it", (m, p) => p.Count("override") > 0) { Touch = "Hold a stand-up and drag it: the file below gets a RECURRENCE-ID for it" },
            new DemoStep("Press Download .ics", (m, p) => p.Count("downloaded") > 0)),
    ];

    private static readonly string[] Crews = ["North crew", "South crew", "Fitters"];

    // Every day, 07:00 to 19:00, so that a stand-up of half an hour is a bar to see and drag.
    private static TimelineOptions Days(DemoProbe probe, DateTime now, Action<EventHoverArgs>? hover = null) => new()
    {
        VisibleHours = new HourRange(7, 19),
        OnEventHover = a =>
        {
            if (a.Entered && a.Event.SeriesId is not null) probe.Mark("hover repeat");
            hover?.Invoke(a);
        },
        OnVisibleRangeChanged = a =>
        {
            if (a.Start > now.AddDays(7)) probe.Mark("ahead");
        },
    };

    private static Schedule Crew(DemoContext ctx)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var c in Crews)
        {
            schedule.AddResource(c);
        }

        return schedule;
    }

    private static string Day(DateTime t) => TimeText.DateAndTime(t);

    private static DemoInstance Weekly(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx);
        schedule.AddEvent("Fit kitchen", 2, TimeSpan.FromHours(16), ctx.Now.AddDays(1));
        schedule.ScheduleAll();
        var days = new Signal<string>("Mon, Wed, Fri");
        var held = new Signal<int>(0);

        // <snippet weekly-pattern>
        var timeline = ctx.Model(schedule, Days(probe, ctx.Now));                                 // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        var series = new SeriesSet(schedule, timeline.History);
        SeriesTimeline.Attach(series, timeline);                                                  // holds what is near the screen
        var version = new Signal<int>(0);                                                         // snippet-hide
        series.SeriesChanged += (_, _) => version.Value = version.Peek() + 1;                     // snippet-hide
        series.AddSeries(new RecurringSeries("walk", "Site walk", 0, ctx.Now, TimeSpan.FromHours(4),
            RecurrenceRule.Weekly([DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday]))); // never ends
        series.AddSeries(new RecurringSeries("pump", "Pump check", 1, ctx.Now.AddHours(5), TimeSpan.FromHours(4),
            RecurrenceRule.EveryNDays(2)));
        void SetDays(DayOfWeek[] on)
        {
            var walk = series.Find("walk")!;
            series.UpdateSeries(walk.WithRule(RecurrenceRule.Weekly(on)).WithStart(NextOf(ctx.Now, on)));
        }
        // </snippet>
        series.RowsChanged += _ => held.Value = series.Held;                                      // snippet-hide
        timeline.SetScale(18);                                                                    // snippet-hide
        timeline.History.Clear();                                                                 // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "Held now: " + TimeText.Int(held.Value) + " occurrences, of series that never end.",
            Log = () =>
            {
                _ = version.Value;
                return string.Join("\n", series.Series.Select(s => s.Name + ": " + s.Rule));
            },
            Controls =
            [
                Kit.Choice("Days", [("Mon, Wed, Fri", "Mon, Wed, Fri"), ("Tue and Thu", "Tue and Thu"), ("Every day", "Every day")], () => days.Value, v =>
                {
                    days.Value = v;
                    SetDays(v switch
                    {
                        "Tue and Thu" => [DayOfWeek.Tuesday, DayOfWeek.Thursday],
                        "Every day" => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday],
                        _ => [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
                    });
                    if (v == "Tue and Thu") probe.Mark("days");                                   // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    // The first of those weekdays on or after t, at t's time.
    private static DateTime NextOf(DateTime t, DayOfWeek[] days)
    {
        for (var i = 0; i < 7; i++)
        {
            if (Array.IndexOf(days, t.AddDays(i).DayOfWeek) >= 0)
            {
                return t.AddDays(i);
            }
        }

        return t;
    }

    private static readonly (string Name, string Rule)[] Presets =
    [
        ("Every 3 days", "FREQ=DAILY;INTERVAL=3"),
        ("Second Tuesday", "FREQ=MONTHLY;BYDAY=2TU"),
        ("Last Friday", "FREQ=MONTHLY;BYDAY=-1FR"),
        ("Weekdays, 10 times", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR;COUNT=10"),
    ];

    private static DemoInstance Rules(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx);
        schedule.ScheduleAll();
        var text = new Signal<string>(Presets[0].Rule);
        var report = new Signal<string>("");

        // <snippet rules-and-exclusions>
        var timeline = ctx.Model(schedule, Days(probe, ctx.Now));                                 // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        var series = new SeriesSet(schedule, timeline.History);
        SeriesTimeline.Attach(series, timeline);
        var version = new Signal<int>(0);                                                         // snippet-hide
        series.SeriesChanged += (_, _) => version.Value = version.Peek() + 1;                     // snippet-hide
        var check = series.AddSeries(new RecurringSeries("check", "Gas check", 1, ctx.Now, TimeSpan.FromHours(8),
            RecurrenceRule.Parse(text.Value)));
        void Apply(string rrule)
        {
            var warnings = new List<string>();
            var rule = RecurrenceRule.Parse(rrule, warnings);                                     // never throws
            series.UpdateSeries(series.Find("check")!.WithRule(rule).WithStart(rule.FirstOnOrAfter(ctx.Now) ?? ctx.Now));
            report.Value = rule + (warnings.Count == 0 ? "" : "\n! " + string.Join("\n! ", warnings));
            if (warnings.Count > 0) probe.Mark("warned");                                         // snippet-hide
        }

        void SkipNext()
        {
            var next = series.Find("check")!.OccurrencesIn(ctx.Now, ctx.Now.AddYears(2)).FirstOrDefault(o => !o.Series.Exceptions.Contains(o.Date));
            if (next is not null) series.UpdateSeries(next.Series.WithException(next.Date));     // EXDATE
        }

        void AddExtra()
        {
            var s = series.Find("check")!;
            series.UpdateSeries(s.WithExtraDates([.. s.ExtraDates, ctx.Now.AddDays(3 + s.ExtraDates.Count).Date + s.Start.TimeOfDay])); // RDATE
        }
        // </snippet>
        _ = check;                                                                                // snippet-hide
        Apply(text.Value);                                                                        // snippet-hide
        timeline.SetScale(8);                                                                     // snippet-hide
        timeline.History.Clear();                                                                 // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = version.Value;
                var s = series.Find("check")!;
                var next = s.OccurrencesIn(ctx.Now.Date, ctx.Now.AddYears(2)).Take(6).Select(o => Day(o.Start));
                return report.Value + "\nNext: " + string.Join(", ", next)
                    + (s.Exceptions.Count > 0 ? "\nSkipped: " + string.Join(", ", s.Exceptions.OrderBy(d => d).Select(Day)) : "")
                    + (s.ExtraDates.Count > 0 ? "\nExtra: " + string.Join(", ", s.ExtraDates.Select(Day)) : "");
            },
            Controls =
            [
                Kit.Choice("Rule", [.. Presets.Select(p => (p.Name, p.Rule))], () => text.Value, v =>
                {
                    text.Value = v;
                    Apply(v);
                    if (v == Presets[2].Rule) probe.Mark("rule");                                // snippet-hide
                }),
                new DemoText("RRULE", () => text.Value, v => { text.Value = v; Apply(v); }) { Placeholder = "FREQ=WEEKLY;BYDAY=MO" },
                new DemoAction("Skip the next one", () => { SkipNext(); probe.Mark("exdate"); }),
                new DemoAction("Add an extra day", () => { AddExtra(); probe.Mark("rdate"); }),
            ],
        };
    }

    private static DemoInstance EditOneOrAll(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx);
        schedule.ScheduleAll();
        var asking = new Signal<RecurringEditArgs?>(null);
        var at = (X: 240.0, Y: 240.0);
        var answered = false;                                                                     // snippet-hide

        // <snippet edit-one-or-all>
        var timeline = ctx.Model(schedule, Days(probe, ctx.Now, a => at = (a.ClientX, a.ClientY)));   // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        var series = new SeriesSet(schedule, timeline.History, new SeriesSetOptions
        {
            // Asked after the drag: the bar stays where it was dropped until the answer (Apply or Cancel).
            OnRecurringEdit = args => asking.Value = args,
        });
        SeriesTimeline.Attach(series, timeline);
        var version = new Signal<int>(0);                                                         // snippet-hide
        series.SeriesChanged += (_, _) => version.Value = version.Peek() + 1;                     // snippet-hide
        series.AddSeries(new RecurringSeries("stand-up", "Stand-up", 0, ctx.Now.AddHours(1), TimeSpan.FromHours(3),
            RecurrenceRule.Weekly([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday])));
        series.AddSeries(new RecurringSeries("review", "Weekly review", 1, ctx.Now.AddDays(1).AddHours(4), TimeSpan.FromHours(4),
            RecurrenceRule.Weekly([DayOfWeek.Tuesday, DayOfWeek.Friday])));
        void Answer(RecurringEditChoice? choice)
        {
            var args = asking.Value;
            asking.Value = null;
            if (choice is { } c) args?.Apply(c); else args?.Cancel();
            if (choice is { } cc) { probe.Mark(cc.ToString()); answered = true; }               // snippet-hide
        }
        // </snippet>
        timeline.SetScale(12);                                                                    // snippet-hide
        timeline.History.Clear();                                                                 // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = version.Value;
                return string.Join("\n", series.Series.Select(s => s.Id + ": " + s.Name + ", " + s.Rule
                    + (s.Overrides.Count > 0 ? ", " + TimeText.Int(s.Overrides.Count) + " changed" : "")
                    + (s.Exceptions.Count > 0 ? ", " + TimeText.Int(s.Exceptions.Count) + " skipped" : "")));
            },
            Popup = () => asking.Value is { } a
                ? new DemoPopup(a.Kind + " “" + a.Series.Name + "”, " + Day(a.OccurrenceDate), at.X, at.Y,
                [
                    new DemoAction("This one", () => Answer(RecurringEditChoice.ThisOne)),
                    new DemoAction("This and following", () => Answer(RecurringEditChoice.ThisAndFollowing)),
                    new DemoAction("All", () => Answer(RecurringEditChoice.All)),
                    new DemoAction("Cancel", () => Answer(null)),
                ], () => Answer(null))
                : null,
            Controls =
            [
                new DemoAction("Undo", () =>
                {
                    timeline.Undo();
                    if (answered) probe.Mark("undone");
                }) { Enabled = () => { _ = version.Value; return timeline.History.CanUndo; }, Title = "Ctrl+Z" },
                new DemoAction("Redo", timeline.Redo) { Enabled = () => { _ = version.Value; return timeline.History.CanRedo; }, Title = "Ctrl+Shift+Z or Ctrl+Y" },
                new DemoAction("Detach the selected one", () =>
                {
                    if (timeline.Selected.Value is int id) series.Detach(id);
                }) { Enabled = () => timeline.Selected.Value is int id && schedule.Events[id].SeriesId is not null },
            ],
        };
    }

    // A calendar with a weekly stand-up (RRULE), a week skipped (EXDATE), an extra one (RDATE) and one moved (RECURRENCE-ID).
    internal static string SampleCalendar(DateTime monday)
    {
        static string Ymd(DateTime t) => TimeText.Int(t.Year) + TimeText.Two(t.Month) + TimeText.Two(t.Day);
        var tue = monday.AddDays(1);
        return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Example Works//Planner 4.2//EN\r\nX-WR-CALNAME:Crew repeats\r\n"
            + "BEGIN:VEVENT\r\nUID:standup@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART:" + Ymd(tue) + "T090000\r\nDTEND:" + Ymd(tue) + "T140000\r\n"
            + "RRULE:FREQ=WEEKLY;BYDAY=TU,TH\r\nEXDATE:" + Ymd(tue.AddDays(9)) + "T090000\r\nRDATE:" + Ymd(tue.AddDays(3)) + "T090000\r\n"
            + "SUMMARY:Crew stand-up\r\nLOCATION:North crew\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:standup@example.works\r\nDTSTAMP:20270101T000000Z\r\nRECURRENCE-ID:" + Ymd(tue.AddDays(7)) + "T090000\r\n"
            + "DTSTART:" + Ymd(tue.AddDays(7)) + "T130000\r\nDTEND:" + Ymd(tue.AddDays(7)) + "T180000\r\nSUMMARY:Crew stand-up (moved)\r\nLOCATION:North crew\r\nEND:VEVENT\r\n"
            + "BEGIN:VEVENT\r\nUID:audit@example.works\r\nDTSTAMP:20270101T000000Z\r\n"
            + "DTSTART:" + Ymd(monday.AddDays(2)) + "T090000\r\nDTEND:" + Ymd(monday.AddDays(2)) + "T160000\r\nSUMMARY:Safety audit\r\nLOCATION:South crew\r\nEND:VEVENT\r\n"
            + "END:VCALENDAR\r\n";
    }

    private static DemoInstance IcsRepeats(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx);
        schedule.ScheduleAll();
        schedule.AddEvent("Fit kitchen", 2, TimeSpan.FromHours(16), ctx.Now.AddDays(1));
        schedule.ScheduleAll();
        var report = new Signal<string>("Nothing imported yet.");
        var stamp = DateTime.UtcNow;

        // <snippet ics-repeats>
        var timeline = ctx.Model(schedule, Days(probe, ctx.Now));                                 // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        var series = new SeriesSet(schedule, timeline.History);                                   // no OnRecurringEdit: this one
        SeriesTimeline.Attach(series, timeline);
        var version = new Signal<int>(0);                                                         // snippet-hide
        series.SeriesChanged += (_, _) => version.Value = version.Peek() + 1;                     // snippet-hide
        void Import()
        {
            var read = Ics.Import(SampleCalendar(ctx.Now.Date), new IcsImportOptions { UtcOffset = TimelineModel.UtcOffsetAt });
            var placed = Ics.AddTo(schedule, read, e => Array.IndexOf(Crews, e.Location) is var row and >= 0 ? row : 2, series);
            timeline.Refresh();
            report.Value = "Imported " + TimeText.Int(series.Series.Count) + " series and " + TimeText.Int(placed.EventIds.Count) + " event.";
            probe.Mark("imported");                                                               // snippet-hide
        }

        string File()
        {
            _ = version.Value;                                                          // snippet-hide
            return Ics.Export(schedule, series, null, new IcsExportOptions { CalendarName = "Crew repeats", UtcOffset = TimelineModel.UtcOffsetAt, Stamp = stamp });
        }
        // </snippet>
        series.SeriesChanged += (before, after) =>                                                // snippet-hide
        {                                                                                         // snippet-hide
            if (before is not null && after is not null && after.Overrides.Count > before.Overrides.Count) probe.Mark("override"); // snippet-hide
        };                                                                                        // snippet-hide
        timeline.SetScale(10);                                                                    // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => report.Value,
            Log = () => { _ = version.Value; return series.Series.Count == 0 ? "" : File(); },
            Controls =
            [
                new DemoAction("Import the sample", Import) { Enabled = () => { _ = version.Value; return series.Series.Count == 0; } },
                new DemoDownload("Download .ics", () =>
                {
                    probe.Mark("downloaded");                                                     // snippet-hide
                    return new DemoFileContent("crew-repeats.ics", Ics.MediaType, File());
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
