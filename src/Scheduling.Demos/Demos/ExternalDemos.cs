using NetWasm.UI.Reactive;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 2: dragging in from outside a timeline (ExternalDrag, in Scheduling.Sources).</summary>
internal static class ExternalDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("drag-from-list", DemoCatalog.ExternalDrag, "Drag in from a list",
            "ExternalDrag.Make turns a list's items into things to drop on the timeline: the row lights up, the bar shows where it lands, and the drop makes an event with one undo.",
            FromList,
            new DemoStep("Drag a job from the list onto a crew's row", (m, p) => p.Count("dropped") > 0) { Touch = "Hold a job in the list until it lifts, then drag it onto a crew's row" },
            new DemoStep("Drop another one on a different day", (m, p) => p.Count("dropped") >= 2) { Touch = "Hold another job and drop it on a different day" },
            new DemoStep("Press Undo: the last drop goes", (m, p) => p.Undos > 0)),

        new("accept-drop", DemoCatalog.ExternalDrag, "Accept or refuse a drop",
            "AcceptDrop is asked as the item moves: here only Fitters may take a fitting, and nothing lands on a weekend. A refused place turns red and a drop there does nothing.",
            Accept,
            new DemoStep("Drag Fit kitchen over the crews: only Fitters lights up", (m, p) => p.Count("refused crew") > 0) { Touch = "Hold Fit kitchen, then drag it over the crews: only Fitters lights up" },
            new DemoStep("Drop it on Fitters", (m, p) => p.Count("fitting placed") > 0),
            new DemoStep("Drag any job onto a Saturday: refused", (m, p) => p.Count("refused weekend") > 0) { Touch = "Hold any job and drag it onto a Saturday: refused" }),

        new("two-timelines", DemoCatalog.ExternalDrag, "Two timelines",
            "Two timelines that both set AllowEventTransfer, joined by ExternalDrag.Connect: drag a booking out of one into the other. Each side gets one undo step and its own callback.",
            Two,
            new DemoStep("Drag a booking from Requests down into Plan", (m, p) => p.Count("received") > 0) { Touch = "Hold a booking in Requests, then drag it down into Plan" },
            new DemoStep("Press Undo in Requests: it comes back there", (m, p) => p.Count("undo requests") > 0),
            new DemoStep("Drag a booking from Plan up into Requests", (m, p) => p.Count("sent back") > 0) { Touch = "Hold a booking in Plan, then drag it up into Requests" }),
    ];

    // One list is draggable at a time (the gallery shows one demo): a demo built again lets the last one go.
    private static ExternalDrag? _drag;

    private static readonly string[] Crews = ["North crew", "South crew", "Fitters"];

    private sealed record Job(string Name, double Hours, bool Fitting);

    private static readonly Job[] Jobs =
    [
        new("Survey loft", 10, false), new("Fit kitchen", 16, true), new("Strip wallpaper", 10, false),
        new("Fit wardrobe", 10, true), new("Paint hall", 12, false), new("Tile bathroom", 16, false),
    ];

    private static Schedule Crewed(DemoContext ctx)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var crew in Crews)
        {
            schedule.AddResource(crew);
        }

        schedule.AddEvent("Booked visit", 0, TimeSpan.FromHours(10), ctx.Now.Date.AddHours(9));
        schedule.AddEvent("Booked repair", 1, TimeSpan.FromHours(10), ctx.Now.Date.AddDays(1).AddHours(10));
        schedule.AddEvent("Booked fitting", 2, TimeSpan.FromHours(12), ctx.Now.Date.AddDays(2).AddHours(8));
        schedule.ScheduleAll();
        return schedule;
    }

    private static IReadOnlyList<DemoItem> Items() =>
        [.. Jobs.Select((j, i) => new DemoItem("job-" + (i + 1), j.Name, TimeText.Num(j.Hours) + " h" + (j.Fitting ? " · a fitter" : "")))];

    private static DemoInstance FromList(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        // <snippet drag-from-list>
        var schedule = Crewed(ctx);                                                               // snippet-hide
        // snippet-show: var schedule = new Schedule(WorkCalendar.Standard(), start);              // three crews
        var timeline = ctx.Model(schedule, new TimelineOptions());
        _drag?.Dispose();                                                                         // snippet-hide
        _drag = ExternalDrag.Make(".g-items [data-drag-key]", key => Jobs[int.Parse(key[4..]) - 1], new ExternalDragOptions
        {
            Target = timeline,
            OnExternalDrop = a =>
            {
                var job = (Job)a.Payload!;
                a.Create = new ExternalCreate(job.Name, TimeSpan.FromHours(job.Hours));      // one undo step
                probe.Mark("dropped");                                                            // snippet-hide
            },
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Items = Items,
            ItemsTitle = "Jobs to plan",
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoAction("Undo", () => timeline.Undo()) { Enabled = () => { _ = timeline.Revision.Value; return timeline.History.CanUndo; } },
            ],
        };
    }

    private static DemoInstance Accept(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var answer = new Signal<string>("");
        // <snippet accept-drop>
        var schedule = Crewed(ctx);                                                               // snippet-hide
        // snippet-show: var schedule = new Schedule(WorkCalendar.Standard(), start);              // North, South, Fitters
        var timeline = ctx.Model(schedule, new TimelineOptions());
        _drag?.Dispose();                                                                         // snippet-hide
        _drag = ExternalDrag.Make(".g-items [data-drag-key]", key => Jobs[int.Parse(key[4..]) - 1], new ExternalDragOptions
        {
            Target = timeline,
            AcceptDrop = a =>
            {
                var job = (Job)a.Payload!;
                var day = a.SnappedTime.DayOfWeek;
                var why = day is DayOfWeek.Saturday or DayOfWeek.Sunday ? "nothing on a weekend"
                    : job.Fitting && schedule.Resources[a.ResourceId].Name != "Fitters" ? "a fitting needs Fitters"
                    : null;
                answer.Value = why is null ? "Fits on " + schedule.Resources[a.ResourceId].Name : "Refused: " + why;
                if (why is not null) probe.Mark(why.StartsWith("nothing", StringComparison.Ordinal) ? "refused weekend" : "refused crew"); // snippet-hide
                return why is null;
            },
            OnExternalDrop = a =>
            {
                var job = (Job)a.Payload!;
                a.Create = new ExternalCreate(job.Name, TimeSpan.FromHours(job.Hours));
                if (job.Fitting) probe.Mark("fitting placed");                                    // snippet-hide
            },
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Items = Items,
            ItemsTitle = "Jobs to plan",
            Notes = () => answer.Value.Length > 0 ? answer.Value : timeline.LastAction.Value,
        };
    }

    private static DemoInstance Two(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var said = new Signal<string>("");
        // <snippet two-timelines>
        var requests = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var plan = new Schedule(WorkCalendar.Standard(), ctx.Now);
        Fill(requests, plan, ctx.Now);                                                            // snippet-hide
        // snippet-show: // ... one row of requests, three crews in the plan, a few bookings in each
        var top = ctx.Model(requests, new TimelineOptions
        {
            AllowEventTransfer = true,                                                            // both sides must allow it
            OnEventLeave = a => said.Value = "“" + a.Name + "” left Requests",
            OnEventReceive = a =>
            {
                said.Value = "“" + a.Name + "” came back to Requests";
                probe.Mark("sent back");                                                          // snippet-hide
            },
        });
        var bottom = new TimelineModel(plan, new TimelineOptions
        {
            AllowEventTransfer = true,
            OnEventReceive = a =>
            {
                said.Value = "“" + a.Name + "” planned on " + plan.Resources[a.ResourceId].Name + ", " + TimeText.DateAndTime(a.Start);
                probe.Mark("received");                                                           // snippet-hide
            },
        });
        ExternalDrag.Connect(top, bottom);
        // </snippet>
        return new DemoInstance(requests, top)
        {
            Second = bottom,
            Titles = ("Requests", "Plan"),
            Notes = () => said.Value.Length > 0 ? said.Value : top.LastAction.Value,
            Controls =
            [
                new DemoAction("Undo in Requests", () =>
                {
                    if (!top.History.CanUndo) return;
                    top.Undo();
                    probe.Mark("undo requests");
                }) { Enabled = () => { _ = top.Revision.Value; return top.History.CanUndo; } },
                new DemoAction("Undo in Plan", () => bottom.Undo()) { Enabled = () => { _ = bottom.Revision.Value; return bottom.History.CanUndo; } },
            ],
        };
    }

    private static void Fill(Schedule requests, Schedule plan, DateTime now)
    {
        var day = now.Date;
        var asked = requests.AddResource("Asked for");
        requests.AddEvent("Boiler service", asked.Id, TimeSpan.FromHours(10), day.AddHours(9));
        requests.AddEvent("Fence repair", asked.Id, TimeSpan.FromHours(10), day.AddDays(2).AddHours(9));
        requests.AddEvent("Gutter clean", asked.Id, TimeSpan.FromHours(10), day.AddDays(4).AddHours(9));
        requests.ScheduleAll();
        foreach (var crew in Crews)
        {
            plan.AddResource(crew);
        }

        plan.AddEvent("Booked visit", 0, TimeSpan.FromHours(10), day.AddHours(9));
        plan.AddEvent("Booked fitting", 2, TimeSpan.FromHours(12), day.AddDays(1).AddHours(8));
        plan.ScheduleAll();
    }
}
