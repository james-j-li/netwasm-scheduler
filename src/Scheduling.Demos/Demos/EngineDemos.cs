using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Server;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Engine: calendars, levelling, the change log, the server.</summary>
internal static class EngineDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("calendars", DemoCatalog.Engine, "Working calendars",
            "Each resource can have its own hours, days and holidays: the same 16 hours of work lands differently on each, and their rows shade their own time off.",
            Calendars,
            new DemoStep("Hover each bar: the card shows 16 h of work and a different end", (m, p) => m.Hovered.Value is not null) { Touch = "Tap each bar: the card shows 16 h of work and a different end" },
            new DemoStep("Drag one bar onto another crew's row: it takes that crew's hours", (m, p) => p.Reassigned > 0) { Touch = "Hold one bar and drag it onto another crew's row: it takes that crew's hours" }),

        .. CalendarDemos.All(),

        new("levelling", DemoCatalog.Engine, "Levelling",
            "Level delays events until nothing overlaps on any resource, keeping every dependency and calendar; it is one undo, and the list below says what moved.",
            Levelling,
            new DemoStep("Press Level: the overlaps are delayed apart", (m, p) => m.LastAction.Value.StartsWith("Levelled", StringComparison.Ordinal)),
            new DemoStep("Undo it in one step", (m, p) => p.Undos > 0 && m.Schedule.ConflictCount > 0)),

        .. LevelDemos.All(),

        new("change-log", DemoCatalog.Engine, "The change log",
            "Schedule.Changed raises one ChangeSet per edit, undo, redo or batch: what was added, removed and rescheduled, ready to sync to a store or a server.",
            ChangeLog,
            new DemoStep("Drag a bar: one change set lists it and everything rescheduled after it", (m, p) => p.ChangeSets > 0 && p.Moved > 0) { Touch = "Hold a bar and drag it: one change set lists it and everything rescheduled after it" },
            new DemoStep("Link two bars: the link is in the set", (m, p) => p.LinksAdded > 0) { Touch = "Tap a bar and drag the dot at its end onto another: the link is in the set" },
            new DemoStep("Undo: an undo is a change set too", (m, p) => p.Undos > 0)),

        new("server", DemoCatalog.Engine, "The same engine on a server",
            "samples/Scheduling.Server schedules a project posted as JSON with this same engine; below, the project on screen as that request, and the answer.",
            ServerDemo,
            new DemoStep("Drag a bar: its notBefore appears in the request", (m, p) => p.Moved > 0) { Touch = "Hold a bar and drag it: its notBefore appears in the request" },
            new DemoStep("Ask the server to level, and compare the answer", (m, p) => p.Count("level") > 0)),

        new("initial-viewport", DemoCatalog.Engine, "The first render, before the page measures",
            "InitialViewport gives a timeline a size before the page has measured it, so a prerendered or server-rendered page already shows rows, the header and bars, not only the frame.",
            InitialViewportDemo,
            new DemoStep("Pick the phone size: the first render folds the grid to its first column", (m, p) => p.Count("phone") > 0),
            new DemoStep("Pick Weeks: rows and header come first, the bars with the page's scripts (they are drawn on a canvas)", (m, p) => p.Count("weeks") > 0),
            new DemoStep("Pick the axis start: without Start the first render shows the project's first days, three weeks ago", (m, p) => p.Count("axis") > 0)),
    ];

    private static DemoInstance Calendars(DemoContext ctx)
    {
        // <snippet calendars>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);            // 08-17, Monday to Friday
        var early = new WorkCalendar(TimeSpan.FromHours(6), TimeSpan.FromHours(14),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        var parttime = new WorkCalendar(TimeSpan.FromHours(9), TimeSpan.FromHours(15),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Friday);
        parttime.AddHoliday(ctx.Now.AddDays(1));                                   // Tuesday off too
        var day = schedule.AddResource("Day crew");
        var dawn = schedule.AddResource("Early crew", early);
        var part = schedule.AddResource("Part-time crew", parttime);
        foreach (var crew in new[] { day, dawn, part })
        {
            schedule.AddEvent("Service pump", crew.Id, TimeSpan.FromHours(16));    // the same work on each
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 1 });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    text.Append(schedule.Resources[e.ResourceId].Name.PadRight(16)).Append(Kit.Hours(e.Work)).Append(" of work: ")
                        .Append(TimeText.DateAndTime(e.Start)).Append(" → ").Append(TimeText.DateAndTime(e.End)).Append('\n');
                }

                return text.ToString();
            },
            Controls = Kit.UndoRedo(timeline),
        };
    }

    private static DemoInstance Levelling(DemoContext ctx)
    {
        // <snippet levelling>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var mri = schedule.AddResource("MRI");
        var ct = schedule.AddResource("CT");
        var lab = schedule.AddResource("Lab");
        // Booked over each other on purpose: they overlap, and get lanes.
        schedule.AddEvent("Brain scans", mri.Id, TimeSpan.FromHours(16));
        schedule.AddEvent("Knee scans", mri.Id, TimeSpan.FromHours(12), ctx.Now.AddHours(3));
        schedule.AddEvent("Spine scans", mri.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        var chest = schedule.AddEvent("Chest CTs", ct.Id, TimeSpan.FromHours(18));
        schedule.AddEvent("Abdomen CTs", ct.Id, TimeSpan.FromHours(14), ctx.Now.AddHours(4));
        var report = schedule.AddEvent("Report", lab.Id, TimeSpan.FromHours(12));
        schedule.AddDependency(chest.Id, report.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 2, DependencyMode = DependencyMode.All });
        // A toolbar button: timeline.Level() (one undo step). The engine alone: schedule.Level() returns what it delayed.
        // </snippet>
        var before = new DateTime[schedule.Events.Count];
        foreach (var e in schedule.Events)
        {
            before[e.Id] = e.Start;
        }

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Revision.Value; return TimeText.Int(schedule.ConflictCount) + " overlapping. " + timeline.LastAction.Value; },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    if (!e.IsRemoved && e.Start != before[e.Id])
                    {
                        text.Append(e.Name.PadRight(14)).Append(Kit.When(before[e.Id])).Append(" → ").Append(Kit.When(e.Start)).Append('\n');
                    }
                }

                return text.Length == 0 ? "Nothing has moved yet." : "Moved:\n" + text;
            },
            Controls =
            [
                new DemoAction("Level", timeline.Level) { Title = "timeline.Level()" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance ChangeLog(DemoContext ctx)
    {
        // <snippet change-log>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Crew A");
        var b = schedule.AddResource("Crew B");
        var dig = schedule.AddEvent("Dig", a.Id, TimeSpan.FromHours(10));
        var pour = schedule.AddEvent("Pour", a.Id, TimeSpan.FromHours(12));
        schedule.AddDependency(dig.Id, pour.Id);
        schedule.AddEvent("Fence", b.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(1));
        schedule.AddEvent("Gates", b.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        var log = new Signal<IReadOnlyList<string>>([]);
        schedule.Changed += set =>                       // one per edit, undo, redo or batch
        {
            var line = "r" + set.Revision + ": updated " + string.Join(", ", set.EventsUpdated)
                + (set.EventsAdded.Count > 0 ? "; added " + string.Join(", ", set.EventsAdded) : "")
                + (set.EventsRemoved.Count > 0 ? "; removed " + string.Join(", ", set.EventsRemoved) : "")
                + (set.DependenciesAdded.Count > 0 ? "; linked " + set.DependenciesAdded[0].From + "→" + set.DependenciesAdded[0].To : "")
                + (set.DependenciesRemoved.Count > 0 ? "; unlinked " + set.DependenciesRemoved.Count : "");
            log.Value = [line, .. log.Peek()];
        };
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 5, DependencyMode = DependencyMode.All });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                var lines = log.Value;
                return lines.Count == 0 ? "Each edit's ChangeSet shows here, newest first (ids are event ids)." : string.Join("\n", lines);
            },
            Controls = Kit.UndoRedo(timeline),
        };
    }

    private static DemoInstance ServerDemo(DemoContext ctx)
    {
        // <snippet server>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var crew = schedule.AddResource("Crew");
        var paint = schedule.AddResource("Paint", new WorkCalendar(TimeSpan.FromHours(6), TimeSpan.FromHours(14),
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday));
        var cut = schedule.AddEvent("Cut", crew.Id, TimeSpan.FromHours(12));
        var coat = schedule.AddEvent("Paint", paint.Id, TimeSpan.FromHours(10));
        schedule.AddEvent("Sand", paint.Id, TimeSpan.FromHours(10));
        schedule.AddDependency(cut.Id, coat.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 6 });
        // On the server (samples/Scheduling.Server), the same engine behind POST /schedule:
        //   ScheduleResponse answer = ProjectScheduler.Schedule(request);   // request: a ProjectRequest from JSON
        // </snippet>
        var p = ctx.Probe;
        var level = new Signal<bool>(false);
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "No server here: the request is run through the server sample's own ProjectScheduler, in this page. "
                + "dotnet run --project samples/Scheduling.Server answers the same JSON.",
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var request = RequestOf(schedule, level.Value);
                string answer;
                try
                {
                    answer = Json.Response(ProjectScheduler.Schedule(request));
                }
                catch (DependencyCycleException e)
                {
                    answer = "422 " + e.Message;
                }
                catch (ArgumentException e)
                {
                    answer = "400 " + e.Message;
                }

                return "POST /schedule\n" + Json.Request(request) + "\n\n200 OK\n" + answer;
            },
            Controls =
            [
                new DemoToggle("\"level\": true", () => level.Value, v =>
                {
                    level.Value = v;
                    p.Mark("level");
                }),
            ],
        };
    }

    private static DemoInstance InitialViewportDemo(DemoContext ctx)
    {
        // <snippet initial-viewport>
        // The project started three weeks ago; the week that matters is this one.
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now.AddDays(-21));
        string[] crews = ["Framing crew", "Electricians", "Plumbers", "Painters", "Inspectors"];
        for (var r = 0; r < crews.Length; r++)
        {
            schedule.AddResource(crews[r]);
            for (var i = 0; i < 12; i++)
            {
                schedule.AddEvent(crews[r] + " " + (i + 1), r, TimeSpan.FromHours(10 + 4 * ((r + i) % 3)), ctx.Now.AddDays(-21 + 3 * i + r % 2));
            }
        }

        schedule.ScheduleAll();
        // The size the first render assumes (a desktop's) and the time it opens on: a prerender or a server render of this page
        // has the rows, the header ticks and the bars around Monday 08:00, drawn a third of the way across whatever the screen's
        // width; timeline.mjs turns that into the scroll position when it attaches, and the page's first report replaces it.
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            InitialViewport = new TimelineViewport(1280, 800) { Start = ctx.Now },
            ColourOf = e => e.ResourceId,
        });
        // A host's own scroll on mount (here to the same time) then has nothing left to do.
        // snippet-show: Timers.After(1, () => timeline.GoTo(start));
        // </snippet>
        var p = ctx.Probe;
        var size = new Signal<string>("Desktop 1280 x 800");
        var zoom = new Signal<string>("Days");
        var opens = new Signal<string>("Monday 08:00");
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "The page here measured the timeline at once and scrolled to where the first render had opened (Monday 08:00, a "
                + "third of the way across); the lines below are what a model with that InitialViewport renders before any measure, as a "
                + "prerender writes it into the page's first HTML.",
            Log = () =>
            {
                var phone = size.Value.StartsWith("Phone", StringComparison.Ordinal);
                var view = phone ? new TimelineViewport(360, 740) : new TimelineViewport(1280, 800);
                if (opens.Value != "The axis start")
                {
                    view = view with { Start = ctx.Now };
                }

                // On copies, so that these models (made again on each choice) do not stay attached to the demo's schedule.
                var first = new TimelineModel(schedule.Copy(), new TimelineOptions { InitialViewport = view });
                if (zoom.Value == "Weeks")
                {
                    first.ZoomToPreset("Weeks");
                }

                var without = new TimelineModel(schedule.Copy());
                return FirstRender("With InitialViewport (" + size.Value + ", " + zoom.Value + ")", first) + "\n" + FirstRender("Without it", without);
            },
            Controls =
            [
                new DemoChoice("Initial size", ["Desktop 1280 x 800", "Phone 360 x 740"], () => size.Value, v =>
                {
                    size.Value = v;
                    p.Mark(v.StartsWith("Phone", StringComparison.Ordinal) ? "phone" : "desktop");
                }),
                new DemoChoice("Zoom", ["Days", "Weeks"], () => zoom.Value, v =>
                {
                    zoom.Value = v;
                    p.Mark(v == "Weeks" ? "weeks" : "days");
                }),
                new DemoChoice("Opens on", ["Monday 08:00", "The axis start"], () => opens.Value, v =>
                {
                    opens.Value = v;
                    p.Mark(v == "The axis start" ? "axis" : "monday");
                }),
            ],
        };
    }

    // What a model's first render holds before timeline.mjs reports anything: its rows, header ticks, bars and grid.
    private static string FirstRender(string title, TimelineModel m)
    {
        var rows = m.VisibleRows();
        var bars = 0;
        foreach (var row in rows)
        {
            bars += m.BarsIn(row).Count;
        }

        var drawn = m.OverviewMode ? " (Weeks: " + (m.OverviewRects().Length / 6) + " bars wait for the canvas)" : "";
        var w = m.Rendered.Peek();
        var window = w.X1 > w.X0 ? ", from " + m.Locale.DayMonth(m.TimeAt(w.X0)) + " to " + m.Locale.DayMonth(m.TimeAt(w.X1)) : "";
        return title + ": " + rows.Count + " rows, " + m.VisibleTicks().Count + " header ticks, " + bars + " bars" + drawn
            + (m.Compact.Peek() ? ", the compact grid" : ", the full grid") + window
            + (m.Options.InitialViewport?.Start is { } start ? ", opens at x " + TimeText.Int((int)Math.Round(m.X(start))) : "");
    }

    /// <summary>The project on screen as the server sample's request: resources, events (with what the user set), links.</summary>
    internal static ProjectRequest RequestOf(Schedule s, bool level)
    {
        var resources = new List<ResourceDto>();
        foreach (var r in s.Resources)
        {
            resources.Add(new ResourceDto(r.Name, r.Calendar is { } c ? new CalendarDto(c.DayStart, c.DayEnd, null, null) : null));
        }

        // Events by index in the request: live ones only, in id order.
        var index = new int[s.Events.Count];
        var events = new List<EventDto>();
        foreach (var e in s.Events)
        {
            index[e.Id] = e.IsRemoved ? -1 : events.Count;
            if (!e.IsRemoved)
            {
                events.Add(new EventDto(e.Name, e.ResourceId, e.Work.TotalHours, e.NotBefore, e.PercentDone));
            }
        }

        var links = new List<DependencyDto>();
        foreach (var e in s.Events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            foreach (var d in s.SuccessorsOf(e.Id))
            {
                links.Add(new DependencyDto(index[d.From], index[d.To], d.Lag.TotalHours));
            }
        }

        return new ProjectRequest(s.ProjectStart, null, resources, events, links, level);
    }

    /// <summary>The server's JSON (camelCase, as ASP.NET writes it), by hand: a serializer would cost the download more than this.</summary>
    private static class Json
    {
        public static string Request(ProjectRequest r)
        {
            var j = new StringBuilder("{\n  \"start\": ").Append(Time(r.Start)).Append(",\n  \"resources\": [");
            for (var i = 0; i < r.Resources.Count; i++)
            {
                var x = r.Resources[i];
                j.Append(i == 0 ? "\n    " : ",\n    ").Append("{ \"name\": ").Append(Str(x.Name));
                if (x.Calendar is { } c)
                {
                    j.Append(", \"calendar\": { \"dayStart\": \"").Append(Span(c.DayStart)).Append("\", \"dayEnd\": \"").Append(Span(c.DayEnd)).Append("\" }");
                }

                j.Append(" }");
            }

            j.Append("\n  ],\n  \"events\": [");
            for (var i = 0; i < r.Events.Count; i++)
            {
                var e = r.Events[i];
                j.Append(i == 0 ? "\n    " : ",\n    ").Append("{ \"name\": ").Append(Str(e.Name)).Append(", \"resource\": ").Append(TimeText.Int(e.Resource))
                    .Append(", \"workHours\": ").Append(TimeText.Num(e.WorkHours));
                if (e.NotBefore is { } nb)
                {
                    j.Append(", \"notBefore\": ").Append(Time(nb));
                }

                if (e.PercentDone > 0)
                {
                    j.Append(", \"percentDone\": ").Append(TimeText.Num(e.PercentDone));
                }

                j.Append(" }");
            }

            j.Append("\n  ],\n  \"dependencies\": [");
            var deps = r.Dependencies ?? [];
            for (var i = 0; i < deps.Count; i++)
            {
                var d = deps[i];
                j.Append(i == 0 ? "\n    " : ",\n    ").Append("{ \"from\": ").Append(TimeText.Int(d.From)).Append(", \"to\": ").Append(TimeText.Int(d.To));
                if (d.LagHours != 0)
                {
                    j.Append(", \"lagHours\": ").Append(TimeText.Num(d.LagHours));
                }

                j.Append(" }");
            }

            return j.Append("\n  ],\n  \"level\": ").Append(r.Level ? "true" : "false").Append("\n}").ToString();
        }

        public static string Response(ScheduleResponse r)
        {
            var j = new StringBuilder("{\n  \"projectEnd\": ").Append(Time(r.ProjectEnd)).Append(",\n  \"conflicts\": ").Append(TimeText.Int(r.Conflicts))
                .Append(",\n  \"delayed\": [");
            for (var i = 0; i < r.Delayed.Count; i++)
            {
                j.Append(i == 0 ? "" : ", ").Append(TimeText.Int(r.Delayed[i]));
            }

            j.Append("],\n  \"events\": [");
            for (var i = 0; i < r.Events.Count; i++)
            {
                var e = r.Events[i];
                j.Append(i == 0 ? "\n    " : ",\n    ").Append("{ \"id\": ").Append(TimeText.Int(e.Id)).Append(", \"name\": ").Append(Str(e.Name))
                    .Append(", \"start\": ").Append(Time(e.Start)).Append(", \"end\": ").Append(Time(e.End))
                    .Append(", \"lane\": ").Append(TimeText.Int(e.Lane)).Append(", \"conflict\": ").Append(e.Conflict ? "true" : "false")
                    .Append(", \"critical\": ").Append(e.Critical ? "true" : "false").Append(", \"slackHours\": ").Append(TimeText.Num(e.SlackHours)).Append(" }");
            }

            return j.Append("\n  ]\n}").ToString();
        }

        private static string Time(DateTime t) => "\"" + TimeText.Iso(t) + "T" + TimeText.Two(t.Hour) + ":" + TimeText.Two(t.Minute) + ":" + TimeText.Two(t.Second) + "\"";

        private static string Span(TimeSpan? t) => t is { } v ? TimeText.Two(v.Hours) + ":" + TimeText.Two(v.Minutes) + ":00" : "";

        private static string Str(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
