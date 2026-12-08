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

            if (e.Calendar is { } own)
            {
                schedule.SetCalendar(added.Id, CalendarFrom(own));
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
                e.Constraint, e.ConstraintDate, e.ConstraintViolated, e.Deadline, e.MissesDeadline, e.IsPinned,
                e.Calendar is null ? null : CalendarTo(e.Calendar))).ToList(),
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
        var calendar = dto.Hours is { Count: > 0 } hours
            ? new WorkCalendar(Intervals(hours), days)
            : new WorkCalendar(dto.DayStart ?? TimeSpan.FromHours(8), dto.DayEnd ?? TimeSpan.FromHours(17), days);
        foreach (var h in dto.Holidays ?? [])
        {
            calendar.AddHoliday(h);
        }

        foreach (var x in dto.Exceptions ?? [])
        {
            calendar.AddException(new CalendarException(x.Name, x.First, x.Last, x.Working, x.Hours is null ? null : Intervals(x.Hours)));
        }

        return calendar;
    }

    // Loops rather than LINQ: this file is also compiled into the feature demo gallery, where each LINQ operator
    // over a new type is code in the WebAssembly download.
    private static WorkInterval[] Intervals(IReadOnlyList<HoursDto> hours)
    {
        var list = new WorkInterval[hours.Count];
        for (var i = 0; i < list.Length; i++)
        {
            list[i] = new WorkInterval(hours[i].Start, hours[i].End);
        }

        return list;
    }

    private static List<HoursDto> HoursOf(IReadOnlyList<WorkInterval> hours)
    {
        var list = new List<HoursDto>(hours.Count);
        foreach (var h in hours)
        {
            list.Add(new HoursDto(h.Start, h.End));
        }

        return list;
    }

    /// <summary>A calendar as the contract writes it: its stretches, days and exceptions (holidays among them).</summary>
    private static CalendarDto CalendarTo(WorkCalendar calendar)
    {
        var days = new List<DayOfWeek>();
        for (var d = DayOfWeek.Sunday; d <= DayOfWeek.Saturday; d++)
        {
            if (calendar.IsWorkingDayOfWeek(d))
            {
                days.Add(d);
            }
        }

        var exceptions = new List<ExceptionDto>();
        foreach (var x in calendar.Exceptions)
        {
            exceptions.Add(new ExceptionDto(x.Name, x.First, x.Last, x.IsWorking, x.Hours is null ? null : HoursOf(x.Hours)));
        }

        return new CalendarDto(calendar.DayStart, calendar.DayEnd, days, null, HoursOf(calendar.Hours), exceptions);
    }
}
