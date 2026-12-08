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

            if (e.WorkHours < 0 || double.IsNaN(e.WorkHours))
            {
                throw new ArgumentException($"Event \"{e.Name}\" has {e.WorkHours} hours of work; it needs 0 (a milestone) or more.");
            }

            if (e.PercentDone is < 0 or > 1 || double.IsNaN(e.PercentDone))
            {
                throw new ArgumentException($"Event \"{e.Name}\" is {e.PercentDone} done; percentDone runs from 0 to 1.");
            }

            var added = schedule.AddEvent(e.Name, e.Resource, TimeSpan.FromHours(e.WorkHours), e.NotBefore);
            schedule.SetPercentDone(added.Id, e.PercentDone);
            if (e.Constraint != ConstraintType.AsSoonAsPossible || e.ConstraintDate is not null)
            {
                schedule.SetConstraint(added.Id, e.Constraint, e.ConstraintDate);
            }

            schedule.SetDeadline(added.Id, e.Deadline);
            if (e.PinnedStart is { } pin)
            {
                schedule.Pin(added.Id, pin);
            }
        }

        foreach (var d in request.Dependencies ?? [])
        {
            schedule.AddDependency(d.From, d.To, TimeSpan.FromHours(d.LagHours), d.Type);
        }

        if (request.Direction == ScheduleDirection.Backward)
        {
            schedule.SetDirection(ScheduleDirection.Backward, request.Deadline
                ?? throw new ArgumentException("A backward project needs a deadline to schedule back from."));
        }

        schedule.ScheduleAll();
        IReadOnlyList<int> delayed = request.Level ? schedule.Level() : [];
        schedule.ComputeCriticalPath();

        var links = new List<LinkDto>();
        foreach (var e in schedule.Events)
        {
            foreach (var d in schedule.SuccessorsOf(e.Id))
            {
                links.Add(new LinkDto(d.From, d.To, d.Lag.TotalHours, d.Type, schedule.LinkSlip(d.From, d.To).TotalHours));
            }
        }

        return new ScheduleResponse(
            schedule.ProjectEnd,
            schedule.ConflictCount,
            delayed,
            schedule.Events.Select(e => new ScheduledEventDto(
                e.Id, e.Name, e.ResourceId, e.Start, e.End, e.Lane, e.Conflict, e.Critical, e.Slack.TotalHours, e.PercentDone, e.IsMilestone,
                e.Constraint, e.ConstraintDate, e.ConstraintViolated, e.Deadline, e.MissesDeadline, e.IsPinned)).ToList(),
            schedule.FirstStart,
            schedule.Direction,
            links);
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
