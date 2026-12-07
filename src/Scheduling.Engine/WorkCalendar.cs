using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// When work can happen: which weekdays, which hours of the day, and which dates are holidays.
/// Durations in the engine are <em>working</em> time: 10 hours of work that starts at 15:00 on a
/// Friday, on an 08:00-17:00 Monday-to-Friday calendar, finishes at 16:00 on Monday.
/// </summary>
/// <remarks>
/// Times are wall-clock times of the place the work happens (<see cref="DateTimeKind"/> is ignored);
/// the engine does not convert time zones. A working window is [<see cref="DayStart"/>,
/// <see cref="DayEnd"/>): an instant at exactly <see cref="DayEnd"/> belongs to the end of that day
/// when finishing work and to the next working morning when starting it.
/// </remarks>
public sealed class WorkCalendar
{
    private readonly bool[] _workingDays = new bool[7];
    private readonly HashSet<DateTime> _holidays = new();

    public WorkCalendar(TimeSpan dayStart, TimeSpan dayEnd, params DayOfWeek[] workingDays)
    {
        if (dayStart < TimeSpan.Zero || dayEnd > TimeSpan.FromDays(1) || dayEnd <= dayStart)
        {
            throw new ArgumentException("The working day must start before it ends, within one day.");
        }

        if (workingDays.Length == 0)
        {
            throw new ArgumentException("A calendar needs at least one working day.", nameof(workingDays));
        }

        DayStart = dayStart;
        DayEnd = dayEnd;
        foreach (var d in workingDays)
        {
            _workingDays[(int)d] = true;
        }
    }

    /// <summary>08:00-17:00, Monday to Friday.</summary>
    public static WorkCalendar Standard() => new(
        TimeSpan.FromHours(8), TimeSpan.FromHours(17),
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);

    public TimeSpan DayStart { get; }

    public TimeSpan DayEnd { get; }

    public TimeSpan WorkPerDay => DayEnd - DayStart;

    /// <summary>A date (its time of day is ignored) on which no work happens.</summary>
    public void AddHoliday(DateTime date) => _holidays.Add(date.Date);

    /// <summary>Whether this weekday is a working day (holidays aside).</summary>
    public bool IsWorkingDayOfWeek(DayOfWeek day) => _workingDays[(int)day];

    public bool IsWorkingDay(DateTime date) => _workingDays[(int)date.DayOfWeek] && !_holidays.Contains(date.Date);

    /// <summary>The first instant at or after <paramref name="t"/> when work can start.</summary>
    public DateTime NextWorkingInstant(DateTime t)
    {
        var day = t.Date;
        if (IsWorkingDay(day))
        {
            var tod = t - day;
            if (tod < DayStart)
            {
                return day + DayStart;
            }

            if (tod < DayEnd)
            {
                return t;
            }
        }

        return NextWorkingDay(day) + DayStart;
    }

    /// <summary>The last instant at or before <paramref name="t"/> when work can finish.</summary>
    public DateTime PreviousWorkingInstant(DateTime t)
    {
        var day = t.Date;
        if (IsWorkingDay(day))
        {
            var tod = t - day;
            if (tod > DayEnd)
            {
                return day + DayEnd;
            }

            if (tod > DayStart)
            {
                return t;
            }
        }

        return PreviousWorkingDay(day) + DayEnd;
    }

    /// <summary>When <paramref name="work"/> of working time, started at <paramref name="start"/>, is done.</summary>
    public DateTime AddWork(DateTime start, TimeSpan work)
    {
        if (work < TimeSpan.Zero)
        {
            return SubtractWork(start, -work);
        }

        var t = NextWorkingInstant(start);
        var remaining = work;
        while (true)
        {
            var available = t.Date + DayEnd - t;
            if (remaining <= available)
            {
                return t + remaining;
            }

            remaining -= available;
            t = NextWorkingDay(t.Date) + DayStart;
        }
    }

    /// <summary>When work of <paramref name="work"/> must start to be done by <paramref name="end"/>.</summary>
    public DateTime SubtractWork(DateTime end, TimeSpan work)
    {
        if (work < TimeSpan.Zero)
        {
            return AddWork(end, -work);
        }

        var t = PreviousWorkingInstant(end);
        var remaining = work;
        while (true)
        {
            var available = t - (t.Date + DayStart);
            if (remaining <= available)
            {
                return t - remaining;
            }

            remaining -= available;
            t = PreviousWorkingDay(t.Date) + DayEnd;
        }
    }

    /// <summary>The working time between two instants; negative when <paramref name="to"/> is earlier.</summary>
    public TimeSpan WorkBetween(DateTime from, DateTime to)
    {
        if (to < from)
        {
            return -WorkBetween(to, from);
        }

        var total = TimeSpan.Zero;
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
        {
            if (!IsWorkingDay(day))
            {
                continue;
            }

            var a = Max(from, day + DayStart);
            var b = Min(to, day + DayEnd);
            if (b > a)
            {
                total += b - a;
            }
        }

        return total;
    }

    private DateTime NextWorkingDay(DateTime day)
    {
        // A holiday list can be long, but not a year of nothing but holidays.
        for (var i = 0; i < 366; i++)
        {
            day = day.AddDays(1);
            if (IsWorkingDay(day))
            {
                return day;
            }
        }

        throw new InvalidOperationException("No working day within a year of " + day.ToString("yyyy-MM-dd"));
    }

    private DateTime PreviousWorkingDay(DateTime day)
    {
        for (var i = 0; i < 366; i++)
        {
            day = day.AddDays(-1);
            if (IsWorkingDay(day))
            {
                return day;
            }
        }

        throw new InvalidOperationException("No working day within a year of " + day.ToString("yyyy-MM-dd"));
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
