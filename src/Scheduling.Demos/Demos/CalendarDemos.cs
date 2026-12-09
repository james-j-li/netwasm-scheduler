using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.6: richer calendars (working hours with breaks, a calendar per event, holidays and exceptions by date range).</summary>
internal static class CalendarDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("work-hours", DemoCatalog.Engine, "Working hours and breaks",
            "A calendar can have several working stretches a day, so the lunch hour is not working time, and an event can carry a calendar of its own that overrides its resource's.",
            WorkHours,
            new DemoStep("Make Weld frames longer: its end skips the lunch hour", (m, p) => p.Resized > 0) { Touch = "Tap Weld frames and drag its right handle: its end skips the lunch hour" },
            new DemoStep("Put Cure on nights with the button: it moves to its own hours", (m, p) => Is(m, "Cure", e => e.Calendar is not null)),
            new DemoStep("Hover Cure: the card names its own calendar", (m, p) => m.Hovered.Value is int id && m.Schedule.Events[id] is { Name: "Cure", Calendar: not null }) { Touch = "Tap Cure: the card names its own calendar" }),

        new("holidays", DemoCatalog.Engine, "Holidays and exceptions",
            "Dates can differ from the week: a holiday or a shutdown is drawn finely hatched and skipped, and a Saturday can be worked, with hours of its own.",
            Holidays,
            new DemoStep("Switch the shutdown off: Overhaul starts two days sooner", (m, p) => p.Count("shutdown") > 0),
            new DemoStep("Work the Saturday: Stocktake finishes before the weekend is out", (m, p) => p.Count("saturday") > 0),
            new DemoStep("Drag Pour back onto Tuesday's holiday: it starts on Wednesday", (m, p) => p.Moved > 0) { Touch = "Hold Pour and drag it back onto Tuesday's holiday: it starts on Wednesday" }),
    ];

    private static bool Is(TimelineModel m, string name, Func<ScheduledEvent, bool> test) =>
        Kit.IdOf(m.Schedule, name) is var id && id >= 0 && test(m.Schedule.Events[id]);

    private static DemoInstance WorkHours(DemoContext ctx)
    {
        // <snippet work-hours>
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var lunch = new WorkCalendar(new[]
        {
            new WorkInterval(TimeSpan.FromHours(8), TimeSpan.FromHours(12)),
            new WorkInterval(TimeSpan.FromHours(13), TimeSpan.FromHours(17)),   // 12-13 is not working time
        }, weekdays);
        var shifts = new WorkCalendar(new[]
        {
            new WorkInterval(TimeSpan.FromHours(6), TimeSpan.FromHours(10)),
            new WorkInterval(TimeSpan.FromHours(10.5), TimeSpan.FromHours(14)), // a half-hour break
        }, weekdays);
        var nights = new WorkCalendar(TimeSpan.FromHours(18), TimeSpan.FromHours(24), weekdays);
        var schedule = new Schedule(lunch, ctx.Now);
        var shop = schedule.AddResource("Workshop");                 // the schedule's calendar: 08-12, 13-17
        var pack = schedule.AddResource("Packing", shifts);
        var weld = schedule.AddEvent("Weld frames", shop.Id, TimeSpan.FromHours(11));
        var cure = schedule.AddEvent("Cure", shop.Id, TimeSpan.FromHours(10));
        var boxes = schedule.AddEvent("Pack orders", pack.Id, TimeSpan.FromHours(14));
        schedule.AddDependency(weld.Id, cure.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.Id + 2, DependencyMode = DependencyMode.All });
        // One event on its own hours, whatever its row works (one undo):
        // timeline.SetCalendar(cure.Id, nights);
        // </snippet>
        _ = boxes;
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    var cal = schedule.CalendarOf(e);
                    text.Append(e.Name.PadRight(12)).Append(Kit.Hours(e.Work)).Append(": ").Append(Kit.When(e.Start)).Append(" → ").Append(Kit.When(e.End))
                        .Append(e.Calendar is null ? "" : "  (its own calendar)").Append("  hours ");
                    for (var i = 0; i < cal.Hours.Count; i++)
                    {
                        text.Append(i == 0 ? "" : ", ").Append(TimeText.Clock(cal.Hours[i].Start)).Append('–').Append(TimeText.Clock(cal.Hours[i].End));
                    }

                    text.Append('\n');
                }

                return text.ToString();
            },
            Controls =
            [
                new DemoAction("Cure on nights", () =>
                {
                    timeline.SetCalendar(cure.Id, schedule.Events[cure.Id].Calendar is null ? nights : null);
                    p.Mark("nights");
                }) { Title = "timeline.SetCalendar(cure.Id, nights)" },
                Kit.Choice("Zoom", [("Days", "Days"), ("Hours", "Hours")], () => timeline.Preset.Value?.Name ?? "", v => timeline.ZoomToPreset(v)),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Holidays(DemoContext ctx)
    {
        // <snippet holidays>
        var calendar = WorkCalendar.Standard();
        calendar.AddHoliday(ctx.Now.AddDays(1));                                     // Tuesday: a holiday
        var plantHours = WorkCalendar.Standard();
        var shutdown = new CalendarException("Shutdown", ctx.Now.AddDays(2), ctx.Now.AddDays(3));
        plantHours.AddException(shutdown);                                            // Wednesday and Thursday
        var store = WorkCalendar.Standard();
        var saturday = new CalendarException("Stocktake Saturday", ctx.Now.AddDays(5), ctx.Now.AddDays(5), working: true,
            new[] { new WorkInterval(TimeSpan.FromHours(9), TimeSpan.FromHours(13)) });
        var schedule = new Schedule(calendar, ctx.Now);
        var site = schedule.AddResource("Site crew");
        var plant = schedule.AddResource("Plant", plantHours);
        var stores = schedule.AddResource("Stores", store);
        var pour = schedule.AddEvent("Pour", site.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(3));
        var overhaul = schedule.AddEvent("Overhaul", plant.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(2));
        var count = schedule.AddEvent("Stocktake", stores.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(4));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 5 });
        // Change exceptions later, then redraw and reschedule (not an undo step):
        // store.AddException(saturday); timeline.RefreshCalendars();
        // </snippet>
        _ = (pour, overhaul, count);
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var text = new StringBuilder();
                foreach (var e in schedule.Events)
                {
                    text.Append(e.Name.PadRight(10)).Append(Kit.When(e.Start)).Append(" → ").Append(TimeText.DateAndTime(e.End)).Append('\n');
                }

                return text.ToString();
            },
            Controls =
            [
                new DemoToggle("Shutdown", () => { _ = timeline.CalendarRevision.Value; return plantHours.Exceptions.Count > 0; }, on =>
                {
                    if (on) plantHours.AddException(shutdown); else plantHours.RemoveException(shutdown);
                    timeline.RefreshCalendars();
                    p.Mark("shutdown");
                }) { Title = "plantHours.RemoveException(shutdown); timeline.RefreshCalendars()" },
                new DemoToggle("Work Saturday", () => { _ = timeline.CalendarRevision.Value; return store.Exceptions.Count > 0; }, on =>
                {
                    if (on) store.AddException(saturday); else store.RemoveException(saturday);
                    timeline.RefreshCalendars();
                    p.Mark("saturday");
                }) { Title = "store.AddException(saturday); timeline.RefreshCalendars()" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
