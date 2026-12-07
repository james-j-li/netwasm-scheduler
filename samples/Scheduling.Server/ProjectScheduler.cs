namespace Scheduling.Server;

/// <summary>Builds a <see cref="Scheduling.Schedule"/> from a request, schedules it, and reads it back.</summary>
public static class ProjectScheduler
{
    public static ScheduleResponse Schedule(ProjectRequest request)
    {
        var schedule = new Schedule(CalendarFrom(request.Calendar), request.Start);
        foreach (var r in request.Resources)
        {
            schedule.AddResource(r.Name, r.Calendar is null ? null : CalendarFrom(r.Calendar));
        }

        foreach (var e in request.Events)
        {
            if ((uint)e.Resource >= (uint)request.Resources.Count)
            {
                throw new ArgumentException($"Event \"{e.Name}\" names resource {e.Resource}; there are {request.Resources.Count}.");
            }

            schedule.AddEvent(e.Name, e.Resource, TimeSpan.FromHours(e.WorkHours), e.NotBefore);
        }

        foreach (var d in request.Dependencies ?? [])
        {
            schedule.AddDependency(d.From, d.To, TimeSpan.FromHours(d.LagHours));
        }

        schedule.ScheduleAll();
        IReadOnlyList<int> delayed = request.Level ? schedule.Level() : [];
        schedule.ComputeCriticalPath();

        return new ScheduleResponse(
            schedule.ProjectEnd,
            schedule.ConflictCount,
            delayed,
            schedule.Events.Select(e => new ScheduledEventDto(
                e.Id, e.Name, e.ResourceId, e.Start, e.End, e.Lane, e.Conflict, e.Critical, e.Slack.TotalHours)).ToList());
    }

    private static WorkCalendar CalendarFrom(CalendarDto? dto)
    {
        if (dto is null)
        {
            return WorkCalendar.Standard();
        }

        var days = dto.Days is { Count: > 0 } d
            ? d.ToArray()
            : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        var calendar = new WorkCalendar(dto.DayStart ?? TimeSpan.FromHours(8), dto.DayEnd ?? TimeSpan.FromHours(17), days);
        foreach (var h in dto.Holidays ?? [])
        {
            calendar.AddHoliday(h);
        }

        return calendar;
    }
}
