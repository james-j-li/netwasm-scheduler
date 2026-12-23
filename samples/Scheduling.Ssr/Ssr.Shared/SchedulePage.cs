using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling;
using Scheduling.Calendar;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Ssr;

/// <summary>
/// A team's schedule as a timeline and a week calendar over one model. The data comes through a keyed resource: on the
/// server from the store for this request, written into the page; in the browser read back from the page (no request), so
/// the first render is the server's markup and hydration keeps it. The timeline opens on today (Monday, at a weekend) at 08:00 in its first
/// render (TimelineViewport.Start), so the server's HTML shows the bars that matter before any script runs.
/// </summary>
public static class SchedulePage
{
    public static Node Build(string? team)
    {
        var source = Inject<ITeamSource>();
        var name = string.IsNullOrEmpty(team) ? "1" : team;
        var data = NetWasm.UI.Reactive.Resource.Create("team", ct => source.LoadAsync(name, ct), TeamSchedule.Write, TeamSchedule.Read);
        return Div(Class("ssr-page"),
            When(() => data.Value is not null,
                () => new TeamView(data.Value!).Render(),
                () => P(Id("loading"), "Loading the schedule...")));
    }
}

/// <summary>The page once the data is there: the models are made here, inside the render (ids count per render).</summary>
public sealed class TeamView(TeamSchedule data) : Component
{
    protected override Node Build()
    {
        var monday = data.Today.AddDays(-(((int)data.Today.DayOfWeek + 6) % 7));
        var schedule = new Schedule(WorkCalendar.Standard(), monday.AddDays(-21));
        foreach (var person in data.People)
        {
            schedule.AddResource(person);
        }

        foreach (var b in data.Bookings)
        {
            schedule.AddEvent(b.Name, b.Person, TimeSpan.FromHours(b.Hours), b.Start);
        }

        schedule.ScheduleAll();
        // Nobody is booked at the weekend: open on Monday then, or a phone would show an empty stretch.
        var open = data.Today.AddDays(data.Today.DayOfWeek switch { DayOfWeek.Saturday => 2, DayOfWeek.Sunday => 1, _ => 0 }).AddHours(8);
        var timeline = new TimelineModel(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            // The box below is 1280 x 420 on a desktop; a phone gets the same HTML (the stylesheet folds the grid).
            InitialViewport = new TimelineViewport(1280, 420) { Start = open },
        });
        // A week of a whole company is thousands of events on top of each other: the calendar shows the first ten people.
        const int CalendarPeople = 10;
        var everyone = data.People.Count <= CalendarPeople;
        var calendar = new CalendarModel(timeline, new CalendarOptions
        {
            View = CalendarViewKind.Week, Date = data.Today, ScrollToHour = 7,
            Resources = everyone ? null : [.. Enumerable.Range(0, CalendarPeople)],
        });
        // A host's own scroll on mount: already there (the first render opened on it), so nothing moves.
        OnMount(() =>
        {
            if (TimelineView.HasPage)
            {
                timeline.GoTo(open);
            }
        });
        return Div(Class("ssr-team"), Attr("data-team", data.Team),
            H1(Id("title"), (everyone ? "Team " + data.Team : "All teams") + ": " + data.People.Count + " people, " + data.Bookings.Count + " bookings"),
            Div(Id("timeline"), Class("ssr-timeline"), new TimelineView(timeline).Render()),
            H2(everyone ? "This week" : "This week, the first " + CalendarPeople + " people"),
            Div(Id("calendar"), Class("ssr-calendar"), new CalendarView(calendar).Render()));
    }
}
