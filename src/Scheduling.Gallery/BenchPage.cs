using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.Locales;
using Scheduling.Recurrence;
using Scheduling.Sources;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Gallery;

/// <summary>
/// 0.7.0: pages for bench/timeline.mjs only (<c>?bench=callbacks&amp;resources=1000&amp;events=20</c>): a big schedule with
/// every callback set, each call logged to <c>window.__hooks</c>; <c>?bench=timeline</c> sets none. <c>&amp;hidden=1</c> on
/// either hides the weekend and folds the hours to 07-19 (HiddenDays, VisibleHours) and limits the axis to its second to
/// ninth weeks (ValidRange). They live here, not in the performance demo, so that
/// the demo's download carries none of the callbacks' code (it sets none of them).
/// </summary>
internal static class BenchPage
{
    /// <summary>?bench=… : the page's name, or null.</summary>
    public static string? Param(string search) => Word(search, "bench") is { Length: > 0 } w ? w : null;

    public static Node Build(string name, string search)
    {
        if (name == "sources")
        {
            return Sources(search);
        }

        if (name == "drag")
        {
            return Drag(search);
        }

        if (name == "repeats")
        {
            return Repeats(search);
        }

        if (name == "calendar")
        {
            return CalendarBench(search);
        }

        if (name == "assistant")
        {
            return AssistantBench(search);
        }

        if (name == "my")
        {
            return MyBench(search);
        }

        if (name == "two")
        {
            return TwoTimelines();
        }

        var resources = Math.Clamp(Number(search, "resources", 1000), 1, 5000);
        var perResource = Math.Clamp(Number(search, "events", 20), 1, 200);
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddHours(8);
        // 0.7.0 part 3: &zone=<IANA id>: the schedule in UTC, shown in that zone, from the Monday before Europe's clocks go
        // forward (28 March 2027) so that a scroll crosses a 23-hour day; &locale=<name>: a shipped language (ar: right to left).
        var zone = Word(search, "zone") is { Length: > 0 } zoneId ? Scheduling.TimeZones.TimeZones.Find(zoneId) : null;
        if (zone is not null)
        {
            monday = new DateTime(2027, 3, 22, 8, 0, 0);
        }

        // (With a zone every crew keeps the standard week, in that zone: the shift calendars are shared, and stay as they are.)
        var schedule = DemoProject.Create(resources, perResource, shifts: zone is null, start: monday);
        if (zone is not null)
        {
            schedule.Calendar.TimeZone = zone;
            // The weekend of the change is worked round the clock, so a drop can aim at the hour the clocks skip.
            schedule.Calendar.AddException(new CalendarException("Change weekend", new DateTime(2027, 3, 27), new DateTime(2027, 3, 28), working: true,
                hours: [new WorkInterval(TimeSpan.Zero, TimeSpan.FromDays(1))]));
            schedule.TimeKind = TimeKind.Utc;
            schedule.DisplayTimeZone = zone;
            schedule.ScheduleAll();
        }

        var locale = Word(search, "locale") is { Length: > 0 } ln ? TimelineLocales.All.FirstOrDefault(l => l.Name == ln) : null;
        var hidden = Number(search, "hidden", 0) == 1;
        var options = name == "timeline" ? new TimelineOptions { ColourOf = e => e.Id % 4, Now = TimelineModel.LocalNow, Locale = locale } : Callbacks();
        var model = new TimelineModel(schedule, hidden ? Folded(options, monday) : options);
        if (locale is not null && name != "timeline")
        {
            model.SetLocale(locale);
        }

        GalleryJs.SetTitle("Bench: " + name);
        return Div(
            Class("gallery"),
            Div(Class("g-box"), Style("height:calc(100vh - 2rem);max-height:none"), new TimelineView(model).Render()),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => model.LastAction.Value)));
    }

    private static void Log(string line) => GalleryJs.HookLog(line);

    // 0.7.0 part 2: ?bench=sources: a FunctionSource over a year, 200 events a row on 500 rows (100,000 events), behind a
    // SourceLoader with its default cap (50,000). Logs each fetch ("fetch <start> <end>", "overlap" when the loader asked for
    // time it already held) and each load ("held <n>").
    private static Node Sources(string search)
    {
        var rows = Math.Clamp(Number(search, "resources", 500), 1, 5000);
        var perRow = Math.Clamp(Number(search, "events", 200), 1, 400);
        var cap = Math.Clamp(Number(search, "cap", 50_000), 100, 200_000);
        var today = TimelineModel.LocalNow().Date;
        var origin = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var schedule = new Schedule(WorkCalendar.Standard(), origin.AddHours(8));
        for (var r = 0; r < rows; r++)
        {
            schedule.AddResource("Row " + TimeText.Int(r + 1));
        }

        schedule.ScheduleAll();
        var year = TimeSpan.FromDays(364);
        var step = year.Ticks / perRow;
        SourceLoader? loader = null;
        loader = new SourceLoader(schedule, new SourceLoaderOptions
        {
            MaxEvents = cap,
            Start = origin,
            End = origin.Add(year),
            OnSourceLoaded = a => Log("held " + TimeText.Int(loader!.Held.Peek())),
        });
        loader.Add(new FunctionSource("year", range =>
        {
            var overlap = false;
            foreach (var h in loader.HeldRanges("year"))
            {
                overlap |= h.Start < range.End && range.Start < h.End;
            }

            Log("fetch " + Min(range.Start) + " " + Min(range.End) + (overlap ? " overlap" : ""));
            var list = new List<SourceEvent>();
            var k0 = Math.Max(0, (int)((range.Start - origin).Ticks / step) - 1);
            var k1 = Math.Min(perRow - 1, (int)((range.End - origin).Ticks / step) + 1);
            for (var r = 0; r < rows; r++)
            {
                for (var k = k0; k <= k1; k++)
                {
                    var start = origin.AddTicks(k * step).Date.AddHours(8 + (r + k) % 6);
                    var work = TimeSpan.FromHours(2 + (r * 7 + k) % 5);
                    if (range.Overlaps(start, start.Add(work)))
                    {
                        list.Add(new SourceEvent((long)r * 1000 + k, "Job " + TimeText.Int(k + 1), TimeText.Int(r), start, work));
                    }
                }
            }

            return list;
        }));
        var model = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.Id % 4, Now = TimelineModel.LocalNow });
        loader.Attach(model);
        GalleryJs.SetTitle("Bench: sources");
        return Div(
            Class("gallery"),
            Div(Class("g-box"), Style("height:calc(100vh - 2rem);max-height:none"), new TimelineView(model).Render()),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => TimeText.Int(loader.Held.Value) + " held · " + TimeText.Int(loader.Requests) + " requests")));
    }

    // 0.7.0 part 2: ?bench=drag: a list of 60 jobs beside a timeline of 1,000 rows of 20 events (20,000 events), with
    // ExternalDrag onto it. Logs each drop ("drop <key> <resource>") and each event made ("added <name>").
    private static Node Drag(string search)
    {
        var resources = Math.Clamp(Number(search, "resources", 1000), 1, 5000);
        var perResource = Math.Clamp(Number(search, "events", 20), 1, 200);
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddHours(8);
        var model = new TimelineModel(DemoProject.Create(resources, perResource, shifts: true, start: monday),
            new TimelineOptions { ColourOf = e => e.Id % 4, Now = TimelineModel.LocalNow });
        _drag?.Dispose();
        _drag = ExternalDrag.Make(".bench-items li", key => key, new ExternalDragOptions
        {
            Target = model,
            OnExternalDrop = a =>
            {
                a.Create = new ExternalCreate(a.Label, TimeSpan.FromHours(2));
                Log("drop " + a.ItemKey + " " + TimeText.Int(a.ResourceId));
            },
        });
        model.Schedule.Changed += set =>
        {
            foreach (var id in set.EventsAdded)
            {
                Log("added " + model.Schedule.Events[id].Name);
            }
        };
        var items = new Node[60];
        for (var i = 0; i < items.Length; i++)
        {
            var key = "job-" + TimeText.Int(i + 1);
            items[i] = El("li", Attr("data-drag-key", key), Attr("data-drag-label", "Job " + TimeText.Int(i + 1)), Class("g-item"), "Job " + TimeText.Int(i + 1));
        }

        GalleryJs.SetTitle("Bench: drag");
        return Div(
            Class("gallery"),
            El("ul", [Class("g-items bench-items"), Style("max-height:6rem"), .. items]),
            Div(Class("g-box"), Style("height:calc(100vh - 9rem);max-height:none"), new TimelineView(model).Render()),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => model.LastAction.Value)));
    }

    // 0.8.0: ?bench=calendar&view=month|week|day|list|year&events=N (0.8.0 part 2: the list, 20,000 in this month; the year,
    // 20,000 over five years from this one; &resources=N rows, &columns=resources a column each in the day view): a calendar over N events (a year of them for the month, one week
    // for the week), for bench/calendar.mjs and the screenshots. &locale=<name> a shipped language, &weeks=iso|locale week
    // numbers, &allday=N all-day events a day in the week (the strip's "+n more"). Its own arrows (#cal-prev, #cal-next).
    private static Node CalendarBench(string search)
    {
        var view = Word(search, "view") switch
        {
            "month" => CalendarViewKind.Month, "day" => CalendarViewKind.Day, "list" => CalendarViewKind.List, "year" => CalendarViewKind.Year,
            _ => CalendarViewKind.Week,
        };
        var list = view == CalendarViewKind.List;
        var year = view == CalendarViewKind.Year;
        var count = Math.Clamp(Number(search, "events", view == CalendarViewKind.Month || list || year ? 20000 : 2000), 1, 200000);
        var allDay = Math.Clamp(Number(search, "allday", 0), 0, 20);
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        // Working 07:00 to 21:00 every day, so the events stay where they are put.
        var hours = new WorkCalendar(TimeSpan.FromHours(7), TimeSpan.FromHours(21), Enum.GetValues<DayOfWeek>());
        // The list: all of them in this month (20,000 rows to scroll through).
        // The year: five years of them from this one's first day.
        var start = view == CalendarViewKind.Month ? new DateTime(monday.Year, monday.Month, 1).AddDays(-7) : list ? new DateTime(today.Year, today.Month, 1)
            : year ? new DateTime(today.Year, 1, 1) : monday;
        var schedule = new Schedule(hours, start);
        var rows = Math.Max(1, Math.Min(400, Number(search, "resources", count / 50)));
        // &columns=resources: a column per resource in the day view (bench/calendar.mjs: 40 of them over 2,000 events).
        var byResource = Word(search, "columns") == "resources";
        for (var r = 0; r < rows; r++)
        {
            schedule.AddResource("Room " + TimeText.Int(r + 1));
        }

        var rnd = new Random(1);
        var days = view == CalendarViewKind.Month ? 380 : list ? DateTime.DaysInMonth(today.Year, today.Month) : year ? (int)(start.AddYears(5) - start).TotalDays : 7;
        for (var i = 0; i < count; i++)
        {
            var day = start.AddDays(rnd.Next(days));
            var kind = rnd.Next(20);
            // Mostly timed (half an hour to three hours), some all day, a few over several days.
            var work = kind == 0 ? TimeSpan.FromHours(14 * rnd.Next(2, 5)) : kind == 1 ? TimeSpan.FromHours(14) : TimeSpan.FromMinutes(30 * rnd.Next(1, 7));
            var at = kind <= 1 ? day.AddHours(7) : day.AddHours(7).AddMinutes(15 * rnd.Next(0, 48));
            schedule.AddEvent("Event " + TimeText.Int(i + 1), i % rows, work, at);
        }

        for (var d = 0; d < 7 && allDay > 0; d++)
        {
            for (var k = 0; k < allDay; k++)
            {
                schedule.AddEvent("All day " + TimeText.Int(d * allDay + k + 1), (d + k) % rows, TimeSpan.FromHours(14), monday.AddDays(d).AddHours(7));
            }
        }

        schedule.ScheduleAll();
        var locale = Word(search, "locale") is { Length: > 0 } ln ? TimelineLocales.All.FirstOrDefault(l => l.Name == ln) : null;
        var model = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.Id % 8, Now = TimelineModel.LocalNow, Locale = locale });
        var weeks = Word(search, "weeks") switch { "iso" => WeekNumbering.Iso, "locale" => WeekNumbering.Locale, _ => WeekNumbering.None };
        var calendar = new CalendarModel(model, new CalendarOptions
        {
            View = view, Date = view == CalendarViewKind.Month || list || year ? today : monday.AddDays(2), WeekNumbers = weeks, ScrollToHour = 8, ListSpan = ListSpan.Month,
            YearScale = year ? YearScale.Hours() : null, ResourceColumns = byResource,
        });
        model.Schedule.Changed += set =>
        {
            foreach (var id in set.EventsAdded)
            {
                Log("added " + model.Schedule.Events[id].Name);
            }
        };
        GalleryJs.SetTitle("Bench: calendar");
        return Div(
            Class("gallery"),
            Div(
                Class("g-cal-bar"),
                Button(Type("button"), Id("cal-prev"), Class("btn"), OnClick(calendar.Previous), "‹"),
                Button(Type("button"), Id("cal-next"), Class("btn"), OnClick(calendar.Next), "›"),
                El("h2", Class("g-cal-title"), Id("cal-title"), Text(() => calendar.Title))),
            Div(Class("g-box g-cal-box"), Style("height:calc(100vh - 6rem);max-height:none"), new CalendarView(calendar).Render()),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => calendar.Status.Value)));
    }

    // 0.9.0: ?bench=assistant&resources=1000&events=20: the assistant over DemoProject's schedule (20,000 events), for
    // bench/assistant.mjs. A button per query (#q-find, #q-late, #q-free, #q-load, #q-conflicts, #q-critical, #q-changed,
    // #q-explain) runs it and writes "<name> <ms> ms <count>" into #bench-out, timed in WebAssembly; #propose-level proposes
    // levelling the first &level=140 rows over three weeks and previews it as ghosts (0.9.1: ProposeLevelAsync, a slice a frame;
    // #propose-level-sync the one-piece form, for comparison), #accept and #reject end it, #undo undoes.
    private static Node AssistantBench(string search)
    {
        var resources = Math.Clamp(Number(search, "resources", 1000), 1, 5000);
        var perResource = Math.Clamp(Number(search, "events", 20), 1, 200);
        var schedule = DemoProject.Create(resources, perResource);
        var start = schedule.ProjectStart;
        var model = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.Id % 8, Now = () => start.AddDays(10) });
        var assistant = new Scheduling.Assistant.ScheduleAssistant(model);
        var revision = schedule.Revision;
        var output = new Signal<string>("");
        var rows = Math.Clamp(Number(search, "level", 140), 1, resources);
        Scheduling.Assistant.Proposal? proposal = null;
        void Time(string name, Func<int> run)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var count = run();
            output.Value = name + " " + TimeText.Num(sw.Elapsed.TotalMilliseconds, 2) + " ms " + TimeText.Int(count);
        }

        Node Q(string id, string label, Func<int> run) => Button(Type("button"), Id(id), Class("btn"), OnClick(() => Time(id, run)), label);

        // 0.9.1: an asynchronous one (a slice a frame): the time from the click to the answer, frames included.
        async void TimeAsync(string name, Func<Task<int>> run)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var count = await run();
            output.Value = name + " " + TimeText.Num(sw.Elapsed.TotalMilliseconds, 2) + " ms " + TimeText.Int(count);
        }
        GalleryJs.SetTitle("Bench: assistant");
        return Div(
            Class("gallery"),
            Div(
                Class("g-controls"),
                Q("q-find", "Find “Paint”", () => assistant.FindEvents(new Scheduling.Assistant.EventQuery { Text = "paint 12", Limit = 50 }).Total),
                Q("q-late", "Late", () => assistant.FindEvents(new Scheduling.Assistant.EventQuery { Status = Scheduling.Assistant.EventStatus.Late | Scheduling.Assistant.EventStatus.AtRisk, Limit = 50 }).Total),
                Q("q-free", "Free 2 h for three", () => assistant.FindFreeTime(new Scheduling.Assistant.FreeTimeQuery
                {
                    ResourceIds = [0, 1, 2], Duration = TimeSpan.FromHours(2), From = start, To = start.AddDays(28), Limit = 20,
                }).Slots.Count),
                Q("q-load", "Load", () => assistant.LoadSummary(start, start.AddDays(28)).Resources.Count),
                Q("q-conflicts", "Conflicts", () => assistant.Conflicts(start, start.AddDays(28)).Conflicts.Count),
                Q("q-critical", "Critical path", () => assistant.CriticalPath().Chain.Count),
                Q("q-changed", "What changed", () => assistant.WhatChanged(revision).Changes.Count),
                Q("q-explain", "Explain", () => assistant.Explain(schedule.Events.Count / 2).Facts.Count),
                Button(Type("button"), Id("propose-level"), Class("btn"), OnClick(() => TimeAsync("propose-level", async () =>
                {
                    proposal = await assistant.ProposeLevelAsync(start, start.AddDays(21), Enumerable.Range(0, rows).ToArray());
                    Scheduling.Assistant.ProposalPreviews.Preview(model, proposal);
                    return proposal.Changes.Count;
                })), "Propose levelling"),
                Q("propose-level-sync", "Propose levelling (one piece)", () =>
                {
                    proposal = assistant.ProposeLevel(start, start.AddDays(21), Enumerable.Range(0, rows).ToArray());
                    Scheduling.Assistant.ProposalPreviews.Preview(model, proposal);
                    return proposal.Changes.Count;
                }),
                Q("accept", "Accept", () => Scheduling.Assistant.ProposalPreview.Current?.Accept() == true ? proposal?.Changes.Count ?? 0 : -1),
                Q("reject", "Reject", () => { Scheduling.Assistant.ProposalPreview.Current?.Reject(); return 0; }),
                Q("undo", "Undo", () => { model.Undo(); return 0; })),
            Div(Class("g-box"), Style("height:calc(100vh - 9rem);max-height:none"), new TimelineView(model).Render()),
            P(Id("bench-out"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => output.Value)),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => model.LastAction.Value)));
    }

    // 0.9.0: ?bench=my&events=5000: My schedule for one person with &events= events (25 a day from 100 days back, so today
    // and the weeks around it are full), for bench/assistant.mjs: the agenda scrolled, the week strip swiped, by touch.
    // 0.9.2: ?bench=two: two timelines on one page; "Remove the first" unmounts the first. The second must keep working (it was
    // the one attached, and an unmount used to let go of whichever timeline was attached).
    // 0.9.3: the first has a summary row; the buttons change the second from code (scroll to its end, zoom it, make its box
    // narrow) while the first stays the attached one: the second must render where it went and at its new size, and the
    // first's summary must stay (the second's summary is off, and clearing it used to clear the attached one's).
    private static Node TwoTimelines()
    {
        var monday = TimelineModel.LocalNow().Date;
        monday = monday.AddDays(-(((int)monday.DayOfWeek + 6) % 7)).AddHours(8);
        var first = new TimelineModel(DemoProject.Create(8, 4, start: monday), new TimelineOptions { Summary = SummaryMode.Events });
        var second = new TimelineModel(DemoProject.Create(8, 4, start: monday));
        var showFirst = new Signal<bool>(true);
        var narrow = new Signal<bool>(false);
        GalleryJs.SetTitle("Bench: two timelines");
        return Div(
            Class("gallery"),
            Div(
                Style("display:flex;flex-wrap:wrap;gap:0.5rem"),
                Button(Id("bench-drop-first"), OnClick(_ => showFirst.Value = false), "Remove the first"),
                Button(Id("bench-goto-second"), OnClick(_ => second.GoTo(second.Schedule.ProjectEnd.AddDays(-2))), "Second: to its end"),
                Button(Id("bench-zoom-second"), OnClick(_ => second.SetScale(second.Scale.Peek() * 1.5)), "Second: zoom in"),
                Button(Id("bench-narrow-second"), OnClick(_ => narrow.Value = !narrow.Value), "Second: narrow")),
            Html.When(() => showFirst.Value, () => Div(Class("g-box"), Attr("data-bench-first", ""), Style("height:320px"), new TimelineView(first).Render())),
            Div(Class("g-box"), Attr("data-bench-second", ""), Style(() => narrow.Value ? "height:320px;width:380px" : "height:320px"), new TimelineView(second).Render()),
            P(Id("bench-status"), Text(() => second.Selected.Value is int id ? "selected " + TimeText.Int(id) : "none")),
            P(Id("bench-second"), Text(() => second.Compact.Value ? "compact" : "wide")));
    }

    private static Node MyBench(string search)
    {
        var count = Math.Clamp(Number(search, "events", 5000), 1, 50000);
        var today = TimelineModel.LocalNow().Date;
        var every = new WorkCalendar(TimeSpan.FromHours(6), TimeSpan.FromHours(22), DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday,
            DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday);
        var perDay = 25;
        var first = today.AddDays(-Math.Min(100, count / perDay / 2));
        var schedule = new Schedule(every, first);
        schedule.AddResource("Maya Lindqvist");
        schedule.AddResource("Leo");
        string[] names = ["Home visit", "Wound care", "Medication round", "Team huddle", "Care plan review", "Patient notes", "Phone call", "Training"];
        for (var i = 0; i < count; i++)
        {
            var day = first.AddDays(i / perDay);
            var slot = i % perDay;
            var e = schedule.AddEvent(names[i % names.Length] + " " + TimeText.Int(i), 0, TimeSpan.FromMinutes(25 + (i * 7) % 20), day.AddHours(6).AddMinutes(slot * 38));
            if (i % 9 == 0)
            {
                schedule.AddAssignment(e.Id, 1);
            }
        }

        schedule.ScheduleAll();
        var timeline = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.Id % 6 });
        var my = new Scheduling.MySchedule.MyScheduleModel(timeline, new Scheduling.MySchedule.MyScheduleOptions
        {
            ResourceId = 0,
            StartView = search.Contains("tab=week", StringComparison.Ordinal) ? Scheduling.MySchedule.MyScheduleTab.Week : Scheduling.MySchedule.MyScheduleTab.Today,
        });
        GalleryJs.SetTitle("Bench: My schedule");
        return Div(
            Class("gallery"),
            Div(Class("g-box g-my-box"), Style("height:calc(100vh - 3rem);max-height:none"), new Scheduling.MySchedule.MyScheduleView(my).Render()),
            P(Id("bench-out"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"),
                Text(() => TimeText.Int(my.Count) + " events · " + TimeText.Iso(my.Day.Value) + " · " + TimeText.Int(my.EventsOn(my.Day.Value).Count) + " that day")));
    }

    private static ExternalDrag? _drag;

    // 0.7.0 part 3: ?bench=repeats: a series that never ends on each of 200 rows (every working day, at its own hour), in a SeriesSet on the
    // timeline, the axis five years long. Logs "held <n>" whenever the rows change, "ask <kind> <choices>" when an edit of an
    // occurrence asks, and "answer <choice>"; the chooser is a row of buttons (.bench-choice).
    private static Node Repeats(string search)
    {
        var rows = Math.Clamp(Number(search, "resources", 200), 1, 2000);
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var schedule = new Schedule(WorkCalendar.Standard(), monday.AddHours(8));
        for (var r = 0; r < rows; r++)
        {
            schedule.AddResource("Row " + TimeText.Int(r + 1));
        }

        schedule.ScheduleAll();
        var asking = new Signal<RecurringEditArgs?>(null);
        var model = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.ResourceId % 4, Now = TimelineModel.LocalNow });
        var set = new SeriesSet(schedule, model.History, new SeriesSetOptions
        {
            OnRecurringEdit = a =>
            {
                Log("ask " + a.Kind + " " + string.Join(",", a.Choices));
                asking.Value = a;
            },
        });
        model.Horizon.Value = monday.AddYears(5);
        SeriesTimeline.Attach(set, model);
        for (var r = 0; r < rows; r++)
        {
            set.AddSeries(new RecurringSeries("s" + TimeText.Int(r), "Daily " + TimeText.Int(r + 1), r, monday.AddHours(8 + r % 6), TimeSpan.FromHours(1 + r % 2),
                RecurrenceRule.EveryNDays(1)).WithSkipNonWorking(true));
        }

        model.History.Clear();
        var held = new Signal<int>(set.Held);
        set.RowsChanged += _ =>
        {
            held.Value = set.Held;
            Log("held " + TimeText.Int(set.Held));
        };
        void Answer(RecurringEditChoice? c)
        {
            var a = asking.Peek();
            asking.Value = null;
            Log("answer " + (c?.ToString() ?? "Cancel"));
            if (c is { } choice) a?.Apply(choice); else a?.Cancel();
        }

        GalleryJs.SetTitle("Bench: repeats");
        return Div(
            Class("gallery"),
            Div(Class("g-box"), Style("height:calc(100vh - 5rem);max-height:none"), new TimelineView(model).Render()),
            Div(Class("bench-chooser"), Style(() => asking.Value is null ? "display:none" : "display:flex;gap:0.5rem;height:2rem"),
                Button(Class("bench-choice"), Attr("data-choice", "ThisOne"), OnClick(_ => Answer(RecurringEditChoice.ThisOne)), "This one"),
                Button(Class("bench-choice"), Attr("data-choice", "ThisAndFollowing"), OnClick(_ => Answer(RecurringEditChoice.ThisAndFollowing)), "This and following"),
                Button(Class("bench-choice"), Attr("data-choice", "All"), OnClick(_ => Answer(RecurringEditChoice.All)), "All"),
                Button(Class("bench-choice"), Attr("data-choice", "Cancel"), OnClick(_ => Answer(null)), "Cancel")),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => TimeText.Int(held.Value) + " held")));
    }

    // The page's options with the weekend hidden, 07-19 shown and the axis kept to weeks 2 to 9.
    private static TimelineOptions Folded(TimelineOptions o, DateTime start) => new()
    {
        ColourOf = o.ColourOf,
        Now = o.Now,
        Locale = o.Locale,
        OnEventClick = o.OnEventClick,
        OnEventDoubleClick = o.OnEventDoubleClick,
        OnEventHover = o.OnEventHover,
        OnDateClick = o.OnDateClick,
        SelectMode = o.SelectMode,
        CanSelect = o.CanSelect,
        OnSelect = o.OnSelect,
        OnUnselect = o.OnUnselect,
        OnDragStart = o.OnDragStart,
        OnDragMove = o.OnDragMove,
        OnDragEnd = o.OnDragEnd,
        OnResizeStart = o.OnResizeStart,
        OnResizeMove = o.OnResizeMove,
        OnResizeEnd = o.OnResizeEnd,
        OnSelectionChanged = o.OnSelectionChanged,
        OnVisibleRangeChanged = o.OnVisibleRangeChanged,
        OnResourceAdded = o.OnResourceAdded,
        OnResourceChanged = o.OnResourceChanged,
        OnResourceRemoved = o.OnResourceRemoved,
        HiddenDays = new[] { DayOfWeek.Saturday, DayOfWeek.Sunday },
        VisibleHours = new HourRange(7, 19),
        ValidRange = new TimeWindow { Start = start.Date.AddDays(7), End = start.Date.AddDays(63) },
    };

    private static string When(DateTime t) => TimeText.Date(t) + " " + TimeText.Clock(t);

    // Minutes since 2000, for comparing times in the bench.
    private static string Min(DateTime t) => TimeText.Int((int)(t - new DateTime(2000, 1, 1)).TotalMinutes);

    private static string Drag(string what, DragArgs a) =>
        what + " " + TimeText.Int(a.EventId) + " " + a.Edge + (a.Touch ? " touch" : "") + (a.Keyboard ? " keys" : "")
        + " old " + When(a.OldStart) + " " + TimeText.Num(a.OldWork.TotalHours) + "h r" + TimeText.Int(a.OldResourceId)
        + " now " + When(a.Start) + " " + TimeText.Num(a.Work.TotalHours) + "h r" + TimeText.Int(a.ResourceId)
        + " m" + Min(a.Start)
        + (what.EndsWith("end", StringComparison.Ordinal) ? (a.Committed ? " committed" : " not committed") : "");

    // Every callback of 0.7.0, logged. OnDragEnd keeps the last committed drag for window.__revert (via the hook log's "revert" reply).
    private static TimelineOptions Callbacks() => new()
    {
        ColourOf = e => e.Id % 4,
        Now = TimelineModel.LocalNow,
        OnEventClick = a => Log("click " + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnEventDoubleClick = a => Log("dblclick " + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnEventHover = a => Log((a.Entered ? "hover " : "leave ") + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnDateClick = a => Log("date r" + TimeText.Int(a.ResourceId) + " " + When(a.SnappedTime) + (a.IsWorkingTime ? " working" : " off") + (a.Touch ? " touch" : "")),
        SelectMode = SelectMode.Report,
        CanSelect = a => true,
        OnSelect = a => Log("select r" + TimeText.Int(a.ResourceId) + " " + When(a.Start) + " " + When(a.End) + (a.Touch ? " touch" : "")),
        OnUnselect = a => Log("unselect"),
        OnDragStart = a => Log(Drag("start", a)),
        OnDragMove = a => Log(Drag("move", a)),
        OnDragEnd = a =>
        {
            Log(Drag("end", a));
            _last = a;
        },
        OnResizeStart = a => Log(Drag("rstart", a)),
        OnResizeMove = a => Log(Drag("rmove", a)),
        OnResizeEnd = a =>
        {
            Log(Drag("rend", a));
            _last = a;
        },
        OnSelectionChanged = a => Log("selection " + TimeText.Int(a.EventIds.Count) + (a.PrimaryId is int p ? " p" + TimeText.Int(p) : "") + (a.Touch ? " touch" : "")),
        OnVisibleRangeChanged = a => Log("range " + When(a.Start) + " " + When(a.End) + " " + (a.Preset ?? "custom") + (a.Touch ? " touch" : "")),
        OnResourceAdded = a => Log("resource+ " + a.Resource.Name),
        OnResourceChanged = a => Log("resource~ " + a.Resource.Name),
        OnResourceRemoved = a => Log("resource- " + a.Resource.Name),
    };

    private static DragArgs? _last;

    /// <summary>window.__revert(): the last drag's Revert(), answered into the log.</summary>
    public static void Revert() => Log("revert " + (_last?.Revert() == true ? "yes" : "no"));

    private static string? Word(string search, string name)
    {
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            if (kv.Length == 2 && kv[0] == name)
            {
                return kv[1];
            }
        }

        return null;
    }

    private static int Number(string search, string name, int fallback) => Word(search, name) is { } w && TimeText.TryInt(w, out var v) ? v : fallback;
}
