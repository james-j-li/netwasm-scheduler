using NetWasm.UI.Reactive;
using Scheduling.Locales;
using Scheduling.MySchedule;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.9.0: My schedule: one person's own schedule on a phone, and what they may do about it through the host's hooks.</summary>
internal static class MyScheduleDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("my-day", DemoCatalog.MySchedule, "My day",
            "One person's day on a phone: the next thing up with a countdown, today's agenda with the free time between and a now marker, and tomorrow's start; a tap opens what they can do about an event.",
            DayDemo,
            new DemoStep("Click the next thing up (or any event) to open it", (m, p) => p.Count("open") > 0) { Touch = "Tap the next thing up (or any event) to open it" },
            new DemoStep("Mark an event started", (m, p) => p.Count("progress") > 0) { Touch = "Tap Start on an event" },
            new DemoStep("Open the Week tab", (m, p) => p.Count("week") > 0) { Touch = "Tap the Week tab" })
        { Height = 600 },
        new("my-week", DemoCatalog.MySchedule, "Week strip",
            "Seven days with load dots; swipe the strip (or use the arrows) for another week, tap a day for its agenda, or see it in the calendar's day and three-day grids. Days load from an event source as they come into view.",
            WeekDemo,
            new DemoStep("Click another day", (m, p) => p.Count("day") > 0) { Touch = "Tap another day" },
            new DemoStep("Go to the next week", (m, p) => p.Count("next-week") > 0) { Touch = "Swipe the strip to the next week" },
            new DemoStep("Show the day as a grid", (m, p) => p.Count("grid") > 0) { Touch = "Tap Day or 3 days" })
        { Height = 600 },
        new("my-progress", DemoCatalog.MySchedule, "Mark progress",
            "Start, a percent and Done go through the timeline's own edit path: read-only, the event's flags and the host's CanEdit refuse what they must, and each is one undo step in the planner's history.",
            ProgressDemo,
            new DemoStep("Open an event and press Start", (m, p) => p.Count("progress") > 0) { Touch = "Open an event and tap Start" },
            new DemoStep("Press Done", (m, p) => p.Count("done") > 0) { Touch = "Tap Done" },
            new DemoStep("Undo it", (m, p) => p.Count("done") > 0 && p.Undos > 0) { Touch = "Tap Undo" })
        { Height = 600 },
        new("my-swap", DemoCatalog.MySchedule, "Ask to swap",
            "Asking to swap or hand over an event is the host's to answer: OnSwapRequest hears it, and the panel and the agenda show what the host's state says: waiting, approved or declined.",
            SwapDemo,
            new DemoStep("Open an event and ask to swap it", (m, p) => p.Count("swap") > 0) { Touch = "Open an event and tap Ask to swap" },
            new DemoStep("Answer as the planner: approve or decline", (m, p) => p.Count("answer") > 0) { Touch = "Tap Approve or Decline (the planner's answer)" },
            new DemoStep("Ask to swap another event", (m, p) => p.Count("swap") > 1) { Touch = "Ask to swap another event" })
        { Height = 600 },
        new("my-time-off", DemoCatalog.MySchedule, "Time off request",
            "A request for days off goes to OnTimeOffRequest; it shows as a dashed band while it waits, and once the host approves it the days are drawn as time the person does not work.",
            TimeOffDemo,
            new DemoStep("Press Ask for time off", (m, p) => p.Count("form") > 0) { Touch = "Tap Ask for time off" },
            new DemoStep("Send the request", (m, p) => p.Count("asked") > 0) { Touch = "Tap Send" },
            new DemoStep("Approve it as the planner: the days turn into days off", (m, p) => p.Count("approved") > 0) { Touch = "Tap Approve (the planner's answer)" })
        { Height = 600 },
        new("my-changes", DemoCatalog.MySchedule, "What changed since I looked",
            "What the person last saw is kept in local storage (IMyScheduleCache): events new or moved since then are marked, with the old time; Got it clears one, Mark all seen clears them all.",
            ChangesDemo,
            new DemoStep("Open a moved event and press Got it", (m, p) => p.Count("ack") > 0) { Touch = "Open a moved event and tap Got it" },
            new DemoStep("Let the planner move something", (m, p) => p.Count("planner") > 0) { Touch = "Tap Planner moves an event" },
            new DemoStep("Mark all seen", (m, p) => p.Count("seen") > 0) { Touch = "Tap Mark all seen" })
        { Height = 600 },
    ];

    // ---- Maya's rota: a community nurse who works any day of the week, with a day off every seventh day --------------------

    // Now in the demos: today at 10:10, moving on with the real clock from when the demo opened (the countdowns tick).
    internal static Func<DateTime> Clock(DemoContext ctx)
    {
        var opened = TimelineModel.LocalNow();
        var start = ctx.Today.AddHours(10).AddMinutes(10);
        return () => start + (TimelineModel.LocalNow() - opened);
    }

    internal static WorkCalendar EveryDay() =>
        new(TimeSpan.FromHours(7), TimeSpan.FromHours(19), DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday);

    // The kind of event by its name, for a colour.
    internal static int ColourOf(ScheduledEvent e) =>
        e.Name.StartsWith("Team", StringComparison.Ordinal) ? 0 : e.Name.StartsWith("Home", StringComparison.Ordinal) ? 1 : e.Name.StartsWith("Wound", StringComparison.Ordinal) || e.Name.StartsWith("Medication", StringComparison.Ordinal) ? 2
        : e.Name.StartsWith("Care", StringComparison.Ordinal) ? 3 : e.Name.StartsWith("Training", StringComparison.Ordinal) ? 5 : 4;

    private static readonly string[] Visits = ["Home visit · Ortiz", "Home visit · Brandt", "Home visit · Ikeda", "Home visit · Nkemelu"];

    // One day of Maya's: what she does and when (hour, minutes, name, minutes long, with Leo and Sam).
    internal static IEnumerable<(double Hour, string Name, int Minutes, bool Team)> DayOf(int offset)
    {
        var k = ((offset % 3) + 3) % 3;
        if (((offset % 7) + 7) % 7 == 4)
        {
            yield break;   // her day off: four days from today, every week
        }

        yield return (7.5, "Team huddle", 30, true);
        yield return (8.5, Visits[((offset % 4) + 4) % 4], 90, false);
        yield return (10.5, k == 2 ? "Medication round" : "Wound care clinic", k == 2 ? 90 : 120, false);
        if (k != 1)
        {
            yield return (13.5, "Care plan review", 60, false);
        }

        if (((offset % 5) + 5) % 5 == 2)
        {
            yield return (14.75, "Training · lifting", 120, false);
        }
        else
        {
            yield return (15, "Patient notes", 60, false);
        }
    }

    // Maya, Leo and Sam over four weeks around today.
    internal static Schedule Rota(DateTime today, int from = -7, int to = 21)
    {
        var schedule = new Schedule(EveryDay(), today.AddDays(from));
        var maya = schedule.AddResource("Maya Lindqvist");
        var leo = schedule.AddResource("Leo");
        var sam = schedule.AddResource("Sam");
        for (var d = from; d < to; d++)
        {
            foreach (var (hour, name, minutes, team) in DayOf(d))
            {
                var e = schedule.AddEvent(name, maya.Id, TimeSpan.FromMinutes(minutes), today.AddDays(d).AddHours(hour));
                if (team)
                {
                    schedule.AddAssignment(e.Id, leo.Id);
                    schedule.AddAssignment(e.Id, sam.Id);
                }
            }

            if ((d & 1) == 0)
            {
                schedule.AddEvent("Home visit · Okafor", leo.Id, TimeSpan.FromHours(2), today.AddDays(d).AddHours(9));
                schedule.AddEvent("Clinic", sam.Id, TimeSpan.FromHours(3), today.AddDays(d).AddHours(11));
            }
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static void Watch(MyScheduleModel my, DemoProbe p)
    {
        _ = new Effect(() =>
        {
            if (my.Open.Value >= 0)
            {
                p.Mark("open");
            }
        });
        _ = new Effect(() =>
        {
            if (my.Tab.Value == MyScheduleTab.Week)
            {
                p.Mark("week");
            }
        });
    }

    // ---- My day ---------------------------------------------------------------------------------------------------------------

    private static DemoInstance DayDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        var language = new Signal<string>("English");
        // <snippet my-day>
        var schedule = Rota(today);                                        // Maya's rota, Leo's and Sam's
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = ColourOf, Now = Clock(ctx) });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,                                                    // Maya
            StartView = MyScheduleTab.Today,
            DetailOf = e => e.Name.StartsWith("Home", StringComparison.Ordinal) ? "Car 3 · north route" : null,
            OnUpcoming = (e, minutes) => p.Mark("upcoming"),                   // a notification, say
            OnProgress = a => p.Mark("progress"),
        });
        // new MyScheduleView(my).Render() in a box with a height (a phone's screen)
        // </snippet>
        Watch(my, p);
        void Use(string name, TimelineLocale locale)
        {
            language.Value = name;
            timeline.SetLocale(locale);
        }

        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => my.NextUp() is { } n ? n.Name + ": " + n.Countdown : my.Word(MyText.NothingMore),
            Controls =
            [
                new DemoChoice("Language", ["English", "العربية", "日本語"], () => language.Value, v =>
                    Use(v, v == "العربية" ? TimelineLocales.Arabic : v == "日本語" ? TimelineLocales.Japanese : TimelineLocale.English)),
            ],
        };
    }

    // ---- the week strip, loaded from a source -----------------------------------------------------------------------------------

    private static DemoInstance WeekDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        // <snippet my-week>
        var schedule = new Schedule(EveryDay(), today.AddDays(-35));
        schedule.AddResource("Maya Lindqvist");
        schedule.ScheduleAll();
        var loader = new SourceLoader(schedule);
        loader.MapResource("maya", 0);
        loader.Add(new FunctionSource("rota", range => ShiftsIn(range, today)));   // your data for [Start, End)
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = ColourOf, Now = Clock(ctx) });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            StartView = MyScheduleTab.Week,
            OnRangeNeeded = loader.Show,                                       // the days shown, and a span each side
            EventKey = e => loader.KeyOf(e.Id),                                 // lasting keys for "what changed"
        });
        // A file for the person's own calendar app: Ics.ExportPerson(schedule, 0, new IcsRange(from, to))
        // </snippet>
        Watch(my, p);
        var start = my.Day.Peek();
        _ = new Effect(() =>
        {
            var d = my.Day.Value;
            if (d != start)
            {
                p.Mark("day");
            }

            if (my.WeekStart(d) > my.WeekStart(start))
            {
                p.Mark("next-week");
            }
        });
        _ = new Effect(() =>
        {
            if (my.DayView.Value != MyDayView.Agenda)
            {
                p.Mark("grid");
            }
        });
        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => { _ = timeline.Revision.Value; return TimeText.Int(my.Count) + " events loaded for " + my.WeekTitle(my.Day.Value) + " and around it"; },
            Controls =
            [
                new DemoDownload("Download the week (.ics)", () =>
                {
                    var from = my.WeekStart(my.Day.Peek());
                    return new DemoFileContent("maya-week.ics", "text/calendar", Ics.ExportPerson(schedule, 0, new IcsRange(from, from.AddDays(7))));
                }) { Title = "Ics.ExportPerson(schedule, 0, new IcsRange(weekStart, weekStart.AddDays(7)))" },
            ],
        };
    }

    // The source's answer: Maya's shifts that start in [Start, End), with keys that last.
    private static IReadOnlyList<SourceEvent> ShiftsIn(SourceRange range, DateTime today)
    {
        var list = new List<SourceEvent>();
        for (var day = range.Start.Date; day < range.End; day = day.AddDays(1))
        {
            var offset = (int)(day - today).TotalDays;
            var i = 0;
            foreach (var (hour, name, minutes, _) in DayOf(offset))
            {
                var start = day.AddHours(hour);
                if (start >= range.Start && start < range.End)
                {
                    list.Add(new SourceEvent(TimeText.Iso(day) + "-" + TimeText.Int(i), name, "maya", start, TimeSpan.FromMinutes(minutes)));
                }

                i++;
            }
        }

        return list;
    }

    // ---- progress ----------------------------------------------------------------------------------------------------------------

    private static DemoInstance ProgressDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        var readOnly = new Signal<bool>(false);
        // <snippet my-progress>
        var schedule = Rota(today);
        var audit = schedule.AddEvent("Records audit (locked)", 0, TimeSpan.FromHours(1), today.AddHours(16.5));
        schedule.SetEditFlags(audit.Id, new EventEditFlags { Editable = false });   // its flags: nobody changes it
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = ColourOf,
            Now = Clock(ctx),
            CanEdit = r => r.Kind != EditKind.Progress || !r.Name.StartsWith("Training", StringComparison.Ordinal),   // the host's rule
        });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            OnProgress = a => { if (a.PercentDone >= 1) { p.Mark("done"); } p.Mark("progress"); },
        });
        // my.Start(id), my.SetProgress(id, 0.5), my.Finish(id): each one undo step in timeline.History
        // </snippet>
        Watch(my, p);
        schedule.ScheduleAll();
        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => my.Status.Value.Length > 0 ? my.Status.Value : "Training and the locked audit refuse progress; the rest take it.",
            Controls =
            [
                .. Kit.UndoRedo(timeline),
                new DemoToggle("Read-only", () => readOnly.Value, v => { readOnly.Value = v; timeline.ReadOnly.Value = v; }),
            ],
        };
    }

    // ---- ask to swap -----------------------------------------------------------------------------------------------------------

    private static DemoInstance SwapDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        var swaps = new Dictionary<int, MyRequestState>();
        var last = new Signal<int>(-1);
        // <snippet my-swap>
        var schedule = Rota(today);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = ColourOf, Now = Clock(ctx) });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            OnSwapRequest = a =>
            {
                swaps[a.EventId] = MyRequestState.Pending;                     // send it to the planner
                last.Value = a.EventId;
                p.Mark("swap");                                                // snippet-hide
            },
            SwapStateOf = id => swaps.TryGetValue(id, out var s) ? s : MyRequestState.None,
        });
        void Answer(MyRequestState state)
        {
            swaps[last.Peek()] = state;                                        // the planner's answer comes back...
            my.Refresh();                                                      // ...and the screen reads it again
        }
        // </snippet>
        Watch(my, p);
        bool Waiting() => last.Value >= 0 && swaps.TryGetValue(last.Value, out var s) && s == MyRequestState.Pending;
        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => last.Value < 0 ? "Open an event and ask to swap it: the planner answers here." : "“" + schedule.Events[last.Value].Name + "”: " + my.Word(my.SwapState(last.Value) switch
            {
                MyRequestState.Approved => MyText.Approved, MyRequestState.Declined => MyText.Declined, _ => MyText.Pending,
            }),
            Controls =
            [
                new DemoAction("Approve", () => { Answer(MyRequestState.Approved); p.Mark("answer"); }) { Enabled = Waiting, Title = "The planner approves the last request" },
                new DemoAction("Decline", () => { Answer(MyRequestState.Declined); p.Mark("answer"); }) { Enabled = Waiting, Title = "The planner declines it" },
            ],
        };
    }

    // ---- time off ---------------------------------------------------------------------------------------------------------------

    private static DemoInstance TimeOffDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        var requests = new Signal<IReadOnlyList<MyTimeOff>>(new[]
        {
            new MyTimeOff(today.AddDays(12), today.AddDays(13), MyRequestState.Approved, "Dentist"),
        });
        // <snippet my-time-off>
        var schedule = Rota(today);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = ColourOf, Now = Clock(ctx) });
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            StartView = MyScheduleTab.Week,
            OnTimeOffRequest = a =>                                            // to the planner, waiting for an answer
            {
                requests.Value = [.. requests.Peek(), new MyTimeOff(a.Start, a.End, MyRequestState.Pending, a.Reason)];
                p.Mark("asked");                                               // snippet-hide
            },
            TimeOff = () => requests.Value,                                     // approved: drawn as days off
        });
        void Answer(MyRequestState state)
        {
            requests.Value = requests.Peek().Select(t => t.State == MyRequestState.Pending ? new MyTimeOff(t.Start, t.End, state, t.Reason) : t).ToList();
        }
        // </snippet>
        Watch(my, p);
        _ = new Effect(() =>
        {
            if (my.TimeOffOpen.Value)
            {
                p.Mark("form");
            }
        });
        bool Waiting() => requests.Value.Any(t => t.State == MyRequestState.Pending);
        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => TimeText.Int(requests.Value.Count(t => t.State == MyRequestState.Pending)) + " waiting · " + TimeText.Int(requests.Value.Count(t => t.State == MyRequestState.Approved)) + " approved",
            Controls =
            [
                new DemoAction("Approve", () =>
                {
                    Answer(MyRequestState.Approved);
                    p.Mark("approved");
                }) { Enabled = Waiting, Title = "The planner approves what is waiting" },
                new DemoAction("Decline", () => Answer(MyRequestState.Declined)) { Enabled = Waiting, Title = "The planner declines it" },
            ],
        };
    }

    // ---- what changed since I looked -----------------------------------------------------------------------------------------------

    private static DemoInstance ChangesDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var today = ctx.Today;
        var moves = 0;
        // <snippet my-changes>
        var schedule = Rota(today);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = ColourOf, Now = Clock(ctx) });
        var cache = MyScheduleCache.LocalStorage("demo:");                     // or your own IMyScheduleCache
        cache.Set("my-schedule:0", "");                                         // snippet-hide
        var my = new MyScheduleModel(timeline, new MyScheduleOptions
        {
            ResourceId = 0,
            Cache = cache,                                                      // what Maya last saw, kept between visits
            OnAcknowledge = a => p.Mark("ack"),                                 // "Got it": tell the planner she saw it
        });
        // Since she looked, the planner moved her afternoon review, added a visit tomorrow and dropped one of today's notes.
        // </snippet>
        Watch(my, p);
        var review = FirstOn(schedule, today, "Care plan review") ?? FirstOn(schedule, today.AddDays(1), "Care plan review");
        if (review is { } r)
        {
            timeline.Edit(r, notBefore: schedule.Events[r].Start.AddHours(1.5));
        }

        timeline.History.AddEvent("Home visit · Haddad", 0, TimeSpan.FromHours(1), today.AddDays(1).AddHours(12.5));
        if (FirstOn(schedule, today.AddDays(3), "Patient notes") is { } notes)
        {
            timeline.History.RemoveEvent(notes);
        }

        timeline.Refresh();

        timeline.History.Clear();
        _ = new Effect(() =>
        {
            if (my.Changes().Count == 0 && my.Status.Value == my.Word(MyText.AllSeen))
            {
                p.Mark("seen");
            }
        });
        return new DemoInstance(schedule, timeline)
        {
            MySchedule = my,
            Notes = () => my.ChangesText(),
            Controls =
            [
                new DemoAction("Planner moves an event", () =>
                {
                    // The planner's own edit, on the same model: tomorrow's first visit an hour later.
                    for (var tries = 0; tries < 7; tries++)
                    {
                        if (FirstOn(schedule, today.AddDays(1 + (moves++ % 14)), "Home visit") is { } id)
                        {
                            timeline.Edit(id, notBefore: schedule.Events[id].Start.AddHours(1));
                            p.Mark("planner");
                            break;
                        }
                    }
                }) { Title = "timeline.Edit(id, notBefore: ...): as the planner would" },
            ],
        };
    }

    private static int? FirstOn(Schedule schedule, DateTime day, string prefix)
    {
        foreach (var e in schedule.Events)
        {
            if (!e.IsRemoved && e.ResourceId == 0 && e.Start.Date == day.Date && e.Name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return e.Id;
            }
        }

        return null;
    }
}
