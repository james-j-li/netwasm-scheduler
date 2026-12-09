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

            if (e.Units != 1)
            {
                schedule.SetUnits(added.Id, e.Resource, e.Units);
            }

            foreach (var a in e.Assignments ?? [])
            {
                if ((uint)a.Resource >= (uint)request.Resources.Count)
                {
                    throw new ArgumentException($"Event \"{e.Name}\" is assigned to resource {a.Resource}; there are {request.Resources.Count}.");
                }

                schedule.AddAssignment(added.Id, a.Resource, a.Units);
            }

            if (e.EffortDriven)
            {
                schedule.SetEffortDriven(added.Id, true);
            }

            if (e.Splits is { Count: > 0 } splits)
            {
                var list = new EventSplit[splits.Count];
                for (var i = 0; i < list.Length; i++)
                {
                    list[i] = new EventSplit(TimeSpan.FromHours(splits[i].OffsetHours), TimeSpan.FromHours(splits[i].GapHours));
                }

                schedule.SetSplits(added.Id, list);
            }

            if (e.BufferBeforeHours != 0 || e.BufferAfterHours != 0)
            {
                schedule.SetBuffers(added.Id, TimeSpan.FromHours(e.BufferBeforeHours), TimeSpan.FromHours(e.BufferAfterHours));
            }

            if (e.Priority != 500)
            {
                schedule.SetPriority(added.Id, e.Priority);
            }

            // 0.7.0: what a user may do to it on a timeline; carried through, not scheduled.
            if (e.Editable is not null || e.StartEditable is not null || e.DurationEditable is not null || e.ResourceEditable is not null || e.AllowOverlap is not null)
            {
                schedule.SetEditFlags(added.Id, new EventEditFlags
                {
                    Editable = e.Editable,
                    StartEditable = e.StartEditable,
                    DurationEditable = e.DurationEditable,
                    ResourceEditable = e.ResourceEditable,
                    AllowOverlap = e.AllowOverlap,
                });
            }

            if (e.ConstrainTo is { } area)
            {
                schedule.SetConstrainTo(added.Id, new EventArea
                {
                    From = area.From,
                    To = area.To,
                    ResourceIds = area.Resources,
                    Calendar = area.Calendar is null ? null : CalendarFrom(area.Calendar),
                });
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
        IReadOnlyList<int> delayed = [];
        List<LevelMoveDto>? moves = null;
        if (request.Level)
        {
            var result = schedule.Level(request.LevelOptions is { } o
                ? new LevelOptions
                {
                    From = o.From,
                    To = o.To,
                    Resources = o.Resources,
                    Events = o.Events,
                    RespectPriority = o.RespectPriority,
                    AllowSplits = o.AllowSplits,
                    MaxDelay = o.MaxDelayHours is { } most ? TimeSpan.FromHours(most) : null,
                }
                : null);
            delayed = result.Delayed;
            moves = new List<LevelMoveDto>(result.Moves.Count);
            foreach (var m in result.Moves)
            {
                moves.Add(new LevelMoveDto(m.EventId, m.From, m.To, m.Delay.TotalHours, m.Split));
            }
        }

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
            schedule.Events.Select(Result).ToList(),
            schedule.FirstStart,
            schedule.Direction,
            links,
            moves);
    }

    private static ScheduledEventDto Result(ScheduledEvent e)
    {
        List<AssignmentDto>? others = null;
        if (e.AssignmentCount > 1)
        {
            others = new List<AssignmentDto>();
            foreach (var a in e.Assignments)
            {
                if (a.ResourceId != e.ResourceId)
                {
                    others.Add(new AssignmentDto(a.ResourceId, a.Units, e.LaneOn(a.ResourceId), e.ConflictOn(a.ResourceId)));
                }
            }
        }

        List<SplitDto>? splits = null;
        List<SegmentDto>? segments = null;
        if (e.Splits.Count > 0)
        {
            splits = new List<SplitDto>();
            foreach (var s in e.Splits)
            {
                splits.Add(new SplitDto(s.Offset.TotalHours, s.Gap.TotalHours));
            }

            segments = new List<SegmentDto>();
            for (var k = 0; k < e.SegmentCount; k++)
            {
                segments.Add(new SegmentDto(e.SegmentStart(k), e.SegmentEnd(k)));
            }
        }

        var buffered = e.BufferBefore > TimeSpan.Zero || e.BufferAfter > TimeSpan.Zero;
        return new ScheduledEventDto(
            e.Id, e.Name, e.ResourceId, e.Start, e.End, e.Lane, e.Conflict, e.Critical, e.Slack.TotalHours, e.PercentDone, e.IsMilestone,
            e.Constraint, e.ConstraintDate, e.ConstraintViolated, e.Deadline, e.MissesDeadline, e.IsPinned,
            e.Calendar is null ? null : CalendarTo(e.Calendar),
            e.Units, others, e.EffortDriven, e.Duration.TotalHours, splits, segments,
            e.BufferBefore.TotalHours, e.BufferAfter.TotalHours, buffered ? e.BufferStart : null, buffered ? e.BufferEnd : null, e.Priority,
            e.Editable, e.StartEditable, e.DurationEditable, e.ResourceEditable, e.AllowOverlap,
            e.ConstrainTo is { } area ? new AreaDto(area.From, area.To, area.ResourceIds, area.Calendar is null ? null : CalendarTo(area.Calendar)) : null);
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
