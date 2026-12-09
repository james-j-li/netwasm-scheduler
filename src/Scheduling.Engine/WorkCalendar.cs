using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>A stretch of working time within a day, from <see cref="Start"/> to <see cref="End"/> (time of day; End may be 24:00).</summary>
/// <remarks>A class, not a struct: lists of a struct bring their own copy of the generic collection code into a WebAssembly download.</remarks>
public sealed class WorkInterval
{
    public WorkInterval(TimeSpan start, TimeSpan end)
    {
        Start = start;
        End = end;
    }

    public TimeSpan Start { get; }

    public TimeSpan End { get; }

    public override string ToString() => Invariant.Clock(Start) + "-" + Invariant.Clock(End);
}

/// <summary>
/// Dates that differ from a calendar's week (<see cref="WorkCalendar.AddException"/>): a holiday or a shutdown (no work
/// from <see cref="First"/> to <see cref="Last"/>), or days worked that the week would not work (a Saturday), with
/// the calendar's hours or <see cref="Hours"/> of their own.
/// </summary>
public sealed class CalendarException
{
    public CalendarException(string name, DateTime first, DateTime last, bool working = false, IReadOnlyList<WorkInterval>? hours = null)
    {
        if (last.Date < first.Date)
        {
            throw new ArgumentException("An exception ends on or after the day it starts.", nameof(last));
        }

        Name = name ?? "";
        First = first.Date;
        Last = last.Date;
        IsWorking = working;
        Hours = hours is null ? null : WorkCalendar.Check(hours);
    }

    /// <summary>What it is called ("Christmas", "Shutdown", "Stocktake Saturday").</summary>
    public string Name { get; }

    /// <summary>The first day it covers (a date).</summary>
    public DateTime First { get; }

    /// <summary>The last day it covers (a date, inclusive).</summary>
    public DateTime Last { get; }

    /// <summary>Midnight after <see cref="Last"/>: where it ends, for drawing.</summary>
    public DateTime End => Last.AddDays(1);

    /// <summary>Days that are worked (with <see cref="Hours"/>, or the calendar's own); false: no work at all.</summary>
    public bool IsWorking { get; }

    /// <summary>The hours of a working exception; null for the calendar's own hours.</summary>
    public IReadOnlyList<WorkInterval>? Hours { get; }
}

/// <summary>
/// When work can happen: which weekdays, which hours of the day (one stretch, or several with breaks between, such as
/// 08:00-12:00 and 13:00-17:00), and which dates differ (holidays, shutdowns, a Saturday that is worked).
/// Durations in the engine are <em>working</em> time: 10 hours of work that starts at 15:00 on a
/// Friday, on an 08:00-17:00 Monday-to-Friday calendar, finishes at 16:00 on Monday.
/// </summary>
/// <remarks>
/// Times are wall-clock times of the place the work happens (<see cref="DateTimeKind"/> is ignored);
/// the engine does not convert time zones. A working stretch is [start, end): an instant at exactly its end
/// belongs to the end of that stretch when finishing work and to the next working stretch when starting it.
/// Exceptions added after scheduling take effect at the next <see cref="Schedule.ScheduleAll"/>.
/// </remarks>
public sealed class WorkCalendar
{
    private static readonly long[] None = new long[0];

    private readonly bool[] _workingDays = new bool[7];

    // The working stretches of an ordinary working day: start and end ticks of the day, in pairs, in order.
    private readonly long[] _hours;
    private readonly WorkInterval[] _intervals;
    private readonly List<CalendarException> _exceptions = new();

    // Each date an exception covers (ticks, ascending), with its stretches (none for a day off): the last exception
    // added wins. Sorted arrays and a binary search, rather than a dictionary: no new generic types in the download.
    private long[] _exceptionDays = new long[0];
    private long[][] _exceptionHours = new long[0][];

    public WorkCalendar(TimeSpan dayStart, TimeSpan dayEnd, params DayOfWeek[] workingDays)
        : this(new[] { Window(dayStart, dayEnd) }, workingDays)
    {
    }

    /// <summary>
    /// A calendar with several working stretches a day (in order, not overlapping): <c>new WorkCalendar(new[] {
    /// new WorkInterval(8h, 12h), new WorkInterval(13h, 17h) }, Monday, ..., Friday)</c> has a lunch break.
    /// </summary>
    public WorkCalendar(IReadOnlyList<WorkInterval> hours, params DayOfWeek[] workingDays)
    {
        if (workingDays.Length == 0)
        {
            throw new ArgumentException("A calendar needs at least one working day.", nameof(workingDays));
        }

        _intervals = Check(hours);
        _hours = Ticks(_intervals);
        foreach (var d in workingDays)
        {
            _workingDays[(int)d] = true;
        }
    }

    private static WorkInterval Window(TimeSpan dayStart, TimeSpan dayEnd)
    {
        if (dayStart < TimeSpan.Zero || dayEnd > TimeSpan.FromDays(1) || dayEnd <= dayStart)
        {
            throw new ArgumentException("The working day must start before it ends, within one day.");
        }

        return new WorkInterval(dayStart, dayEnd);
    }

    internal static WorkInterval[] Check(IReadOnlyList<WorkInterval> hours)
    {
        if (hours is null || hours.Count == 0)
        {
            throw new ArgumentException("A working day needs at least one stretch of hours.", nameof(hours));
        }

        var list = new WorkInterval[hours.Count];
        var previous = TimeSpan.Zero;
        for (var i = 0; i < hours.Count; i++)
        {
            var h = hours[i];
            if (h.Start < previous || h.End <= h.Start || h.End > TimeSpan.FromDays(1))
            {
                throw new ArgumentException("Working hours run forward within one day, in order, without overlapping.", nameof(hours));
            }

            list[i] = h;
            previous = h.End;
        }

        return list;
    }

    private static long[] Ticks(IReadOnlyList<WorkInterval> hours)
    {
        var ticks = new long[hours.Count * 2];
        for (var i = 0; i < hours.Count; i++)
        {
            ticks[2 * i] = hours[i].Start.Ticks;
            ticks[2 * i + 1] = hours[i].End.Ticks;
        }

        return ticks;
    }

    /// <summary>08:00-17:00, Monday to Friday.</summary>
    public static WorkCalendar Standard() => new(
        TimeSpan.FromHours(8), TimeSpan.FromHours(17),
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);

    /// <summary>When the first working stretch of a day starts.</summary>
    public TimeSpan DayStart => _intervals[0].Start;

    /// <summary>When the last working stretch of a day ends.</summary>
    public TimeSpan DayEnd => _intervals[_intervals.Length - 1].End;

    /// <summary>The working stretches of an ordinary working day, in order (one, or more with breaks between).</summary>
    public IReadOnlyList<WorkInterval> Hours => _intervals;

    /// <summary>The working time of an ordinary working day (breaks not counted).</summary>
    public TimeSpan WorkPerDay
    {
        get
        {
            var total = 0L;
            for (var i = 0; i < _hours.Length; i += 2)
            {
                total += _hours[i + 1] - _hours[i];
            }

            return TimeSpan.FromTicks(total);
        }
    }

    /// <summary>The dates that differ from the week, in the order they were added (later ones win where they overlap).</summary>
    public IReadOnlyList<CalendarException> Exceptions => _exceptions;

    /// <summary>Goes up with every exception added: a view that draws them compares it.</summary>
    public int Version { get; private set; }

    /// <summary>A date (its time of day is ignored) on which no work happens.</summary>
    public void AddHoliday(DateTime date) => AddException(new CalendarException("Holiday", date, date));

    /// <summary>
    /// Days that differ from the week: no work at all (a holiday, a shutdown week), or worked with the calendar's hours
    /// or the exception's own (a Saturday that is worked). Where exceptions overlap, the last one added wins.
    /// </summary>
    public void AddException(CalendarException exception)
    {
        if (exception is null)
        {
            throw new ArgumentNullException(nameof(exception));
        }

        _exceptions.Add(exception);
        Index();
        Version++;
    }

    /// <summary>Takes an exception away again (its dates follow the week, or the exceptions under it). Returns whether it was there.</summary>
    public bool RemoveException(CalendarException exception)
    {
        if (!_exceptions.Remove(exception))
        {
            return false;
        }

        Index();
        Version++;
        return true;
    }

    /// <summary>Every date the exceptions cover, in order, each with the hours of the last exception that covers it.</summary>
    private void Index()
    {
        var days = new long[8];
        var hours = new long[8][];
        var n = 0;
        foreach (var x in _exceptions)
        {
            var own = !x.IsWorking ? None : x.Hours is { } h ? Ticks(h) : _hours;
            for (var d = x.First; d <= x.Last; d = d.AddDays(1))
            {
                var at = Find(days, n, d.Ticks);
                if (at >= 0)
                {
                    hours[at] = own;
                    continue;
                }

                at = ~at;
                if (n == days.Length)
                {
                    Array.Resize(ref days, n * 2);
                    Array.Resize(ref hours, n * 2);
                }

                Array.Copy(days, at, days, at + 1, n - at);
                Array.Copy(hours, at, hours, at + 1, n - at);
                days[at] = d.Ticks;
                hours[at] = own;
                n++;
            }
        }

        Array.Resize(ref days, n);
        Array.Resize(ref hours, n);
        (_exceptionDays, _exceptionHours) = (days, hours);
    }

    /// <summary>The index of <paramref name="day"/> in the first <paramref name="n"/> of <paramref name="days"/>, or the complement of where it would go.</summary>
    private static int Find(long[] days, int n, long day)
    {
        int lo = 0, hi = n - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >> 1;
            if (days[mid] == day)
            {
                return mid;
            }

            if (days[mid] < day)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return ~lo;
    }

    /// <summary>Whether this weekday is a working day (exceptions aside).</summary>
    public bool IsWorkingDayOfWeek(DayOfWeek day) => _workingDays[(int)day];

    /// <summary>Whether any work can happen on this date (its weekday and its exceptions).</summary>
    public bool IsWorkingDay(DateTime date) => HoursOn(date.Date).Length > 0;

    /// <summary>Whether an exception that stops work covers this date (a holiday, a shutdown).</summary>
    public bool IsHoliday(DateTime date) => Find(_exceptionDays, _exceptionDays.Length, date.Date.Ticks) is var at && at >= 0 && _exceptionHours[at].Length == 0;

    /// <summary>The working stretches of a date (none on a day off), its exceptions applied.</summary>
    public IReadOnlyList<WorkInterval> HoursOf(DateTime date)
    {
        var ticks = HoursOn(date.Date);
        var list = new WorkInterval[ticks.Length / 2];
        for (var i = 0; i < list.Length; i++)
        {
            list[i] = new WorkInterval(TimeSpan.FromTicks(ticks[2 * i]), TimeSpan.FromTicks(ticks[2 * i + 1]));
        }

        return list;
    }

    private long[] HoursOn(DateTime day)
    {
        if (_exceptionDays.Length > 0 && Find(_exceptionDays, _exceptionDays.Length, day.Ticks) is var at && at >= 0)
        {
            return _exceptionHours[at];
        }

        return _workingDays[(int)day.DayOfWeek] ? _hours : None;
    }

    /// <summary>
    /// 0.7.0 part 3: the zone this calendar's hours and dates are in, for a schedule of UTC instants
    /// (<see cref="TimeKind.Utc"/>): NextWorkingInstant, PreviousWorkingInstant, AddWork, SubtractWork and WorkBetween
    /// then take and give UTC and count in this zone's wall clock (08:00 in Stockholm all year round). Null (the default):
    /// no conversion, times are the calendar's own.
    /// </summary>
    public TimeZoneRules? TimeZone
    {
        get => _zone;
        set
        {
            _zone = value;
            Version++;
        }
    }

    private TimeZoneRules? _zone;

    // A calendar in a zone: the wall-clock work done with the zone set aside for the call (the code below is the same
    // as without one, so nothing changes where no zone is set).
    private DateTime Zoned(DateTime t, TimeSpan work, int op)
    {
        var z = _zone!;
        _zone = null;
        try
        {
            var local = z.ToLocal(t);
            return z.ToUtc(op switch
            {
                0 => NextWorkingInstant(local),
                1 => PreviousWorkingInstant(local),
                2 => AddWork(local, work),
                _ => SubtractWork(local, work),
            });
        }
        finally
        {
            _zone = z;
        }
    }

    /// <summary>The first instant at or after <paramref name="t"/> when work can start.</summary>
    public DateTime NextWorkingInstant(DateTime t)
    {
        if (_zone is not null)
        {
            return Zoned(t, default, 0);
        }

        var day = t.Date;
        var tod = (t - day).Ticks;
        var hours = HoursOn(day);
        for (var i = 0; i < hours.Length; i += 2)
        {
            if (tod < hours[i + 1])
            {
                return tod < hours[i] ? day.AddTicks(hours[i]) : t;
            }
        }

        day = NextWorkingDay(day, out hours);
        return day.AddTicks(hours[0]);
    }

    /// <summary>The last instant at or before <paramref name="t"/> when work can finish.</summary>
    public DateTime PreviousWorkingInstant(DateTime t)
    {
        if (_zone is not null)
        {
            return Zoned(t, default, 1);
        }

        var day = t.Date;
        var tod = (t - day).Ticks;
        var hours = HoursOn(day);
        for (var i = hours.Length - 2; i >= 0; i -= 2)
        {
            if (tod > hours[i])
            {
                return tod > hours[i + 1] ? day.AddTicks(hours[i + 1]) : t;
            }
        }

        day = PreviousWorkingDay(day, out hours);
        return day.AddTicks(hours[hours.Length - 1]);
    }

    /// <summary>When <paramref name="work"/> of working time, started at <paramref name="start"/>, is done.</summary>
    public DateTime AddWork(DateTime start, TimeSpan work)
    {
        if (_zone is not null)
        {
            return Zoned(start, work, 2);
        }

        if (work < TimeSpan.Zero)
        {
            return SubtractWork(start, -work);
        }

        var t = NextWorkingInstant(start);
        var remaining = work.Ticks;
        var day = t.Date;
        var tod = (t - day).Ticks;
        var hours = HoursOn(day);
        var i = 0;
        while (hours[i + 1] <= tod)
        {
            i += 2;
        }

        while (true)
        {
            var from = tod > hours[i] ? tod : hours[i];
            var available = hours[i + 1] - from;
            if (remaining <= available)
            {
                return day.AddTicks(from + remaining);
            }

            remaining -= available;
            i += 2;
            if (i >= hours.Length)
            {
                day = NextWorkingDay(day, out hours);
                i = 0;
            }

            tod = 0;
        }
    }

    /// <summary>When work of <paramref name="work"/> must start to be done by <paramref name="end"/>.</summary>
    public DateTime SubtractWork(DateTime end, TimeSpan work)
    {
        if (_zone is not null)
        {
            return Zoned(end, work, 3);
        }

        if (work < TimeSpan.Zero)
        {
            return AddWork(end, -work);
        }

        var t = PreviousWorkingInstant(end);
        var remaining = work.Ticks;
        var day = t.Date;
        var tod = (t - day).Ticks;
        var hours = HoursOn(day);
        if (hours.Length == 0 || tod == 0)
        {
            // 24:00 of the day before, written as midnight.
            day = day.AddDays(-1);
            hours = HoursOn(day);
            tod = TimeSpan.TicksPerDay;
        }

        var i = hours.Length - 2;
        while (hours[i] >= tod)
        {
            i -= 2;
        }

        while (true)
        {
            var to = tod < hours[i + 1] ? tod : hours[i + 1];
            var available = to - hours[i];
            if (remaining <= available)
            {
                return day.AddTicks(to - remaining);
            }

            remaining -= available;
            i -= 2;
            if (i < 0)
            {
                day = PreviousWorkingDay(day, out hours);
                i = hours.Length - 2;
            }

            tod = TimeSpan.TicksPerDay;
        }
    }

    /// <summary>The working time between two instants; negative when <paramref name="to"/> is earlier.</summary>
    public TimeSpan WorkBetween(DateTime from, DateTime to)
    {
        if (_zone is { } z)
        {
            _zone = null;
            try
            {
                return WorkBetween(z.ToLocal(from), z.ToLocal(to));
            }
            finally
            {
                _zone = z;
            }
        }

        if (to < from)
        {
            return -WorkBetween(to, from);
        }

        var total = 0L;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            var hours = HoursOn(day);
            if (hours.Length == 0)
            {
                continue;
            }

            var a = day == from.Date ? (from - day).Ticks : 0;
            var b = day == to.Date ? (to - day).Ticks : TimeSpan.TicksPerDay;
            for (var i = 0; i < hours.Length; i += 2)
            {
                var s = hours[i] > a ? hours[i] : a;
                var e = hours[i + 1] < b ? hours[i + 1] : b;
                if (e > s)
                {
                    total += e - s;
                }
            }
        }

        return TimeSpan.FromTicks(total);
    }

    private DateTime NextWorkingDay(DateTime day, out long[] hours)
    {
        // An exception list can be long, but not two years of nothing but days off.
        for (var i = 0; i < 732; i++)
        {
            day = day.AddDays(1);
            hours = HoursOn(day);
            if (hours.Length > 0)
            {
                return day;
            }
        }

        throw new InvalidOperationException("No working day within two years of " + Invariant.Date(day));
    }

    private DateTime PreviousWorkingDay(DateTime day, out long[] hours)
    {
        for (var i = 0; i < 732; i++)
        {
            day = day.AddDays(-1);
            hours = HoursOn(day);
            if (hours.Length > 0)
            {
                return day;
            }
        }

        throw new InvalidOperationException("No working day within two years of " + Invariant.Date(day));
    }
}
