namespace Scheduling.Server;

/// <summary>A project to schedule. Times are wall-clock times of the place the work happens.</summary>
public sealed record ProjectRequest(
    DateTime Start,
    CalendarDto? Calendar,
    IReadOnlyList<ResourceDto> Resources,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<DependencyDto>? Dependencies,
    bool Level = false,
    ScheduleDirection Direction = ScheduleDirection.Forward,
    DateTime? Deadline = null,
    LevelOptionsDto? LevelOptions = null);

/// <summary>Levelling with options (with <c>level</c> true): see <see cref="Scheduling.LevelOptions"/>.</summary>
public sealed record LevelOptionsDto(
    DateTime? From = null,
    DateTime? To = null,
    IReadOnlyList<int>? Resources = null,
    IReadOnlyList<int>? Events = null,
    bool RespectPriority = true,
    bool AllowSplits = false,
    double? MaxDelayHours = null);

/// <summary>Another resource an event takes, and how much of it (1 is full time).</summary>
public sealed record AssignmentDto(int Resource, double Units = 1, int Lane = 0, bool Conflict = false);

/// <summary>A pause in an event: after <c>offsetHours</c> of its duration it stops for <c>gapHours</c> of working time.</summary>
public sealed record SplitDto(double OffsetHours, double GapHours);

/// <summary>One part of a split event.</summary>
public sealed record SegmentDto(DateTime Start, DateTime End);

/// <summary>An event levelling moved (or split).</summary>
public sealed record LevelMoveDto(int Id, DateTime From, DateTime To, double DelayHours, bool Split);

/// <summary>
/// Working hours ("08:00" to "17:00", or several stretches in <paramref name="Hours"/>, such as 08-12 and 13-17),
/// working days, holidays, and exceptions by date range (a shutdown week, a Saturday that is worked). Defaults: 08-17,
/// Monday to Friday.
/// </summary>
public sealed record CalendarDto(
    TimeSpan? DayStart,
    TimeSpan? DayEnd,
    IReadOnlyList<DayOfWeek>? Days,
    IReadOnlyList<DateTime>? Holidays,
    IReadOnlyList<HoursDto>? Hours = null,
    IReadOnlyList<ExceptionDto>? Exceptions = null);

/// <summary>A stretch of working time in a day ("08:00" to "12:00").</summary>
public sealed record HoursDto(TimeSpan Start, TimeSpan End);

/// <summary>Days from <paramref name="First"/> to <paramref name="Last"/> (inclusive) off work, or worked (with their own hours, or the calendar's).</summary>
public sealed record ExceptionDto(string Name, DateTime First, DateTime Last, bool Working = false, IReadOnlyList<HoursDto>? Hours = null);

public sealed record ResourceDto(string Name, CalendarDto? Calendar);

/// <summary>
/// An event on resource <paramref name="Resource"/> (its index), with hours of work (0 for a milestone) and how
/// much of it is done (0 to 1; shown, not scheduled). <paramref name="Constraint"/> with
/// <paramref name="ConstraintDate"/> is a date rule (<paramref name="NotBefore"/> is the same as "start no earlier
/// than" it); <paramref name="Deadline"/> is shown, not scheduled; <paramref name="PinnedStart"/> holds the event
/// there whatever its links say. <paramref name="Calendar"/> is its own calendar, in place of its resource's.
/// </summary>
public sealed record EventDto(
    string Name,
    int Resource,
    double WorkHours,
    DateTime? NotBefore,
    double PercentDone = 0,
    ConstraintType Constraint = ConstraintType.AsSoonAsPossible,
    DateTime? ConstraintDate = null,
    DateTime? Deadline = null,
    DateTime? PinnedStart = null,
    CalendarDto? Calendar = null,
    double Units = 1,
    IReadOnlyList<AssignmentDto>? Assignments = null,
    bool EffortDriven = false,
    IReadOnlyList<SplitDto>? Splits = null,
    double BufferBeforeHours = 0,
    double BufferAfterHours = 0,
    int Priority = 500,
    bool? Editable = null,
    bool? StartEditable = null,
    bool? DurationEditable = null,
    bool? ResourceEditable = null,
    bool? AllowOverlap = null,
    AreaDto? ConstrainTo = null);

/// <summary>
/// 0.7.0: where an event may be dropped or resized to on a timeline: not before <paramref name="From"/>, not after
/// <paramref name="To"/>, on <paramref name="Resources"/> only, inside <paramref name="Calendar"/>'s working time. All optional.
/// </summary>
public sealed record AreaDto(DateTime? From = null, DateTime? To = null, IReadOnlyList<int>? Resources = null, CalendarDto? Calendar = null);

/// <summary>
/// A link between two events (indexes into events): by <paramref name="Type"/>, <paramref name="From"/>'s finish
/// or start, plus working hours of lag (negative: a lead), to <paramref name="To"/>'s start or finish.
/// </summary>
public sealed record DependencyDto(int From, int To, double LagHours = 0, DependencyType Type = DependencyType.FinishToStart);

public sealed record ScheduleResponse(
    DateTime ProjectEnd,
    int Conflicts,
    IReadOnlyList<int> Delayed,
    IReadOnlyList<ScheduledEventDto> Events,
    DateTime? FirstStart = null,
    ScheduleDirection Direction = ScheduleDirection.Forward,
    IReadOnlyList<LinkDto>? Links = null,
    IReadOnlyList<LevelMoveDto>? Moves = null);

/// <summary>A dependency as scheduled: its type and lag, and the working hours by which it is broken (a pinned event).</summary>
public sealed record LinkDto(int From, int To, double LagHours, DependencyType Type, double SlipHours);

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
    bool Milestone = false,
    ConstraintType Constraint = ConstraintType.AsSoonAsPossible,
    DateTime? ConstraintDate = null,
    bool ConstraintViolated = false,
    DateTime? Deadline = null,
    bool MissesDeadline = false,
    bool Pinned = false,
    CalendarDto? Calendar = null,
    double Units = 1,
    IReadOnlyList<AssignmentDto>? Assignments = null,
    bool EffortDriven = false,
    double DurationHours = 0,
    IReadOnlyList<SplitDto>? Splits = null,
    IReadOnlyList<SegmentDto>? Segments = null,
    double BufferBeforeHours = 0,
    double BufferAfterHours = 0,
    DateTime? BufferStart = null,
    DateTime? BufferEnd = null,
    int Priority = 500,
    bool? Editable = null,
    bool? StartEditable = null,
    bool? DurationEditable = null,
    bool? ResourceEditable = null,
    bool? AllowOverlap = null,
    AreaDto? ConstrainTo = null);

public sealed record Problem(string Error, IReadOnlyList<int>? EventIds = null);
