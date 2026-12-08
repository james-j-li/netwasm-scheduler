namespace Scheduling.Server;

/// <summary>A project to schedule. Times are wall-clock times of the place the work happens.</summary>
public sealed record ProjectRequest(
    DateTime Start,
    CalendarDto? Calendar,
    IReadOnlyList<ResourceDto> Resources,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<DependencyDto>? Dependencies,
    bool Level = false);

/// <summary>Working hours ("08:00" to "17:00"), working days, holidays. Defaults: 08-17, Monday to Friday.</summary>
public sealed record CalendarDto(TimeSpan? DayStart, TimeSpan? DayEnd, IReadOnlyList<DayOfWeek>? Days, IReadOnlyList<DateTime>? Holidays);

public sealed record ResourceDto(string Name, CalendarDto? Calendar);

/// <summary>
/// An event on resource <paramref name="Resource"/> (its index), with hours of work (0 for a milestone) and how
/// much of it is done (0 to 1; shown, not scheduled).
/// </summary>
public sealed record EventDto(string Name, int Resource, double WorkHours, DateTime? NotBefore, double PercentDone = 0);

/// <summary><paramref name="To"/> starts after <paramref name="From"/> ends (indexes into events), plus working hours of lag.</summary>
public sealed record DependencyDto(int From, int To, double LagHours = 0);

public sealed record ScheduleResponse(
    DateTime ProjectEnd,
    int Conflicts,
    IReadOnlyList<int> Delayed,
    IReadOnlyList<ScheduledEventDto> Events);

public sealed record ScheduledEventDto(
    int Id,
    string Name,
    int Resource,
    DateTime Start,
    DateTime End,
    int Lane,
    bool Conflict,
    bool Critical,
    double SlackHours,
    double PercentDone = 0,
    bool Milestone = false);

public sealed record Problem(string Error, IReadOnlyList<int>? EventIds = null);
