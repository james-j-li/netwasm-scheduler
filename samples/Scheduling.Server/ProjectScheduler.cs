namespace Scheduling.Server;

/// <summary>
/// 0.9.3: what one request may hold. Every number of hours is finite and within <see cref="MaxHours"/> (a TimeSpan made from
/// 1e300 hours throws an OverflowException, which answered 500), every date within <see cref="Earliest"/> and
/// <see cref="Latest"/> (a day before 0001-01-01 threw too), and a request holds at most so many resources, events and
/// dependencies, so that one request cannot take the server's time or memory. A request outside them is answered 400.
/// </summary>
public static class RequestLimits
{
    public const int MaxResources = 2_000;
    public const int MaxEvents = 20_000;
    public const int MaxDependencies = 50_000;
    /// <summary>Splits on one event, assignments on one event, stretches in a day, holidays and exceptions in a calendar.</summary>
    public const int MaxParts = 1_000;
    /// <summary>Work, lags, splits, buffers and the levelling's longest delay: about 14 months round the clock.</summary>
    public const double MaxHours = 10_000;
    public const double MaxUnits = 100;
    public static readonly DateTime Earliest = new(1900, 1, 1);
    public static readonly DateTime Latest = new(2200, 1, 1);

    /// <summary>Throws an <see cref="ArgumentException"/> (400) naming what is wrong.</summary>
    public static void Hours(double hours, string what, bool negative = false)
    {
        if (!double.IsFinite(hours) || hours > MaxHours || hours < (negative ? -MaxHours : 0))
        {
            throw new ArgumentException($"{what} is {hours} hours; it must be {(negative ? -MaxHours : 0)} to {MaxHours}.");
        }
    }

    public static void Date(DateTime? date, string what)
    {
        if (date is { } d && (d < Earliest || d > Latest))
        {
            throw new ArgumentException($"{what} is {d:yyyy-MM-dd}; dates run from {Earliest:yyyy-MM-dd} to {Latest:yyyy-MM-dd}.");
        }
    }

    public static void Count(int count, int most, string what)
    {
        if (count > most)
        {
            throw new ArgumentException($"{count} {what} in one request; at most {most}.");
        }
    }
}

/// <summary>Builds a <see cref="Scheduling.Schedule"/> from a request, schedules it, and reads it back.</summary>
public static class ProjectScheduler
{
    public static ScheduleResponse Schedule(ProjectRequest request)
    {
        Check(request);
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

    // 0.9.3: the request read before anything is built (RequestLimits): a missing list, a null entry, a number of hours that
    // is not finite or too large, a date out of range or too many of anything is a 400 with its reason, not a 500 later.
    private static void Check(ProjectRequest request)
    {
        if (request.Resources is null || request.Events is null)
        {
            throw new ArgumentException("A project needs \"resources\" and \"events\" (lists; events may be empty).");
        }

        RequestLimits.Count(request.Resources.Count, RequestLimits.MaxResources, "resources");
        RequestLimits.Count(request.Events.Count, RequestLimits.MaxEvents, "events");
        RequestLimits.Count(request.Dependencies?.Count ?? 0, RequestLimits.MaxDependencies, "dependencies");
        RequestLimits.Date(request.Start, "The start");
        RequestLimits.Date(request.Deadline, "The deadline");
        CheckCalendar(request.Calendar, "The project's calendar");
        for (var r = 0; r < request.Resources.Count; r++)
        {
            var resource = request.Resources[r] ?? throw new ArgumentException($"Resource {r} is null.");
            if (resource.Name is null)
            {
                throw new ArgumentException($"Resource {r} has no name.");
            }

            CheckCalendar(resource.Calendar, $"Resource \"{resource.Name}\"'s calendar");
        }

        for (var i = 0; i < request.Events.Count; i++)
        {
            var e = request.Events[i] ?? throw new ArgumentException($"Event {i} is null.");
            var name = e.Name ?? throw new ArgumentException($"Event {i} has no name.");
            RequestLimits.Hours(e.WorkHours, $"Event \"{name}\"'s work");
            RequestLimits.Hours(e.BufferBeforeHours, $"Event \"{name}\"'s buffer before");
            RequestLimits.Hours(e.BufferAfterHours, $"Event \"{name}\"'s buffer after");
            RequestLimits.Date(e.NotBefore, $"Event \"{name}\"'s notBefore");
            RequestLimits.Date(e.ConstraintDate, $"Event \"{name}\"'s constraintDate");
            RequestLimits.Date(e.Deadline, $"Event \"{name}\"'s deadline");
            RequestLimits.Date(e.PinnedStart, $"Event \"{name}\"'s pinnedStart");
            if (!double.IsFinite(e.Units) || e.Units <= 0 || e.Units > RequestLimits.MaxUnits)
            {
                throw new ArgumentException($"Event \"{name}\" takes {e.Units} units; units run above 0 to {RequestLimits.MaxUnits}.");
            }

            if (e.Priority is < 0 or > 1000)
            {
                throw new ArgumentException($"Event \"{name}\" has priority {e.Priority}; priorities run from 0 to 1000.");
            }

            CheckCalendar(e.Calendar, $"Event \"{name}\"'s calendar");
            RequestLimits.Count(e.Assignments?.Count ?? 0, RequestLimits.MaxParts, $"assignments on event \"{name}\"");
            foreach (var a in e.Assignments ?? [])
            {
                if (a is null || !double.IsFinite(a.Units) || a.Units <= 0 || a.Units > RequestLimits.MaxUnits)
                {
                    throw new ArgumentException($"Event \"{name}\" has an assignment without units above 0 to {RequestLimits.MaxUnits}.");
                }
            }

            RequestLimits.Count(e.Splits?.Count ?? 0, RequestLimits.MaxParts, $"splits on event \"{name}\"");
            foreach (var split in e.Splits ?? [])
            {
                if (split is null)
                {
                    throw new ArgumentException($"Event \"{name}\" has a null split.");
                }

                RequestLimits.Hours(split.OffsetHours, $"A split's offset on event \"{name}\"");
                RequestLimits.Hours(split.GapHours, $"A split's gap on event \"{name}\"");
            }

            if (e.ConstrainTo is { } area)
            {
                RequestLimits.Date(area.From, $"Event \"{name}\"'s constrainTo.from");
                RequestLimits.Date(area.To, $"Event \"{name}\"'s constrainTo.to");
                CheckCalendar(area.Calendar, $"Event \"{name}\"'s constrainTo.calendar");
            }
        }

        foreach (var d in request.Dependencies ?? [])
        {
            if (d is null)
            {
                throw new ArgumentException("A dependency is null.");
            }

            RequestLimits.Hours(d.LagHours, $"The lag from {d.From} to {d.To}", negative: true);
        }

        if (request.LevelOptions is { } o)
        {
            RequestLimits.Date(o.From, "levelOptions.from");
            RequestLimits.Date(o.To, "levelOptions.to");
            if (o.MaxDelayHours is { } most)
            {
                RequestLimits.Hours(most, "levelOptions.maxDelayHours");
            }
        }
    }

    private static void CheckCalendar(CalendarDto? calendar, string what)
    {
        if (calendar is null)
        {
            return;
        }

        CheckTime(calendar.DayStart, what);
        CheckTime(calendar.DayEnd, what);
        RequestLimits.Count(calendar.Hours?.Count ?? 0, RequestLimits.MaxParts, $"stretches in {what}");
        foreach (var h in calendar.Hours ?? [])
        {
            if (h is null)
            {
                throw new ArgumentException($"{what} has a null stretch.");
            }

            CheckTime(h.Start, what);
            CheckTime(h.End, what);
        }

        RequestLimits.Count(calendar.Holidays?.Count ?? 0, RequestLimits.MaxParts, $"holidays in {what}");
        foreach (var day in calendar.Holidays ?? [])
        {
            RequestLimits.Date(day, $"A holiday in {what}");
        }

        RequestLimits.Count(calendar.Exceptions?.Count ?? 0, RequestLimits.MaxParts, $"exceptions in {what}");
        foreach (var x in calendar.Exceptions ?? [])
        {
            if (x is null)
            {
                throw new ArgumentException($"{what} has a null exception.");
            }

            RequestLimits.Date(x.First, $"An exception's first day in {what}");
            RequestLimits.Date(x.Last, $"An exception's last day in {what}");
            foreach (var h in x.Hours ?? [])
            {
                if (h is null)
                {
                    throw new ArgumentException($"{what} has an exception with a null stretch.");
                }

                CheckTime(h.Start, what);
                CheckTime(h.End, what);
            }
        }
    }

    private static void CheckTime(TimeSpan? time, string what)
    {
        if (time is { } t && (t < TimeSpan.Zero || t > TimeSpan.FromDays(1)))
        {
            throw new ArgumentException($"{what} has a time of day {t}; times of day run from 00:00 to 24:00.");
        }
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
