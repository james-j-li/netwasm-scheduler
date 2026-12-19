using System;

namespace Scheduling;

/// <summary>0.7.0 part 3: what a schedule's times are.</summary>
public enum TimeKind
{
    /// <summary>Wall-clock times with no zone (the default, and the fast path: nothing is converted).</summary>
    Local,

    /// <summary>
    /// Instants in UTC: the timeline draws real elapsed time (a daylight saving day is 23 or 25 hours wide) and
    /// shows them in <see cref="Schedule.DisplayTimeZone"/>; a <see cref="WorkCalendar"/> with a
    /// <see cref="WorkCalendar.TimeZone"/> counts its hours in that zone.
    /// </summary>
    Utc,
}

/// <summary>
/// 0.7.0 part 3: one time zone's offsets from UTC (an IANA zone, or a fixed offset). The engine only asks for the offset
/// at an instant; Scheduling.TimeZones gives zones from the runtime's TimeZoneInfo, or from the browser (Intl) where the
/// runtime has no zone data.
/// </summary>
public abstract class TimeZoneRules
{
    /// <summary>The zone's name: "Europe/Stockholm", or "UTC+05:30" for a fixed offset.</summary>
    public abstract string Id { get; }

    /// <summary>Local time minus UTC at the instant <paramref name="utc"/>.</summary>
    public abstract TimeSpan OffsetAt(DateTime utc);

    /// <summary>The wall-clock time in this zone at the instant <paramref name="utc"/>.</summary>
    public DateTime ToLocal(DateTime utc) => new(utc.Ticks + OffsetAt(utc).Ticks, DateTimeKind.Unspecified);

    /// <summary>
    /// The instant at which this zone's clocks show <paramref name="local"/>. A time the clocks skip (02:30 on the spring
    /// day) is read with the offset before the change, so it lands after it (03:30): nothing is ever placed in the missing
    /// hour. A time the clocks show twice (the autumn day) is its first, earlier, instant.
    /// </summary>
    public DateTime ToUtc(DateTime local)
    {
        // Changes are months apart: the offsets a day either side are the only two candidates.
        var before = OffsetAt(new DateTime(Math.Max(0, local.Ticks - TimeSpan.TicksPerDay)));
        var after = OffsetAt(new DateTime(Math.Min(DateTime.MaxValue.Ticks, local.Ticks + TimeSpan.TicksPerDay)));
        var early = new DateTime(local.Ticks - before.Ticks);
        if (OffsetAt(early) == before)
        {
            return early;
        }

        var late = new DateTime(local.Ticks - after.Ticks);
        return OffsetAt(late) == after ? late : early;
    }

    /// <summary>Whether this zone's clocks never show <paramref name="local"/> (the skipped hour of a spring day).</summary>
    public bool IsSkipped(DateTime local) => ToLocal(ToUtc(local)) != local;

    // 0.9.4: a calendar's arithmetic in this zone (WorkCalendar.Zoned), reached through virtuals: a call on a type that is
    // never made has no target, so an app that makes no zone carries none of that code.
    internal virtual DateTime Work(WorkCalendar calendar, DateTime t, TimeSpan work, int op) => calendar.Zoned(this, t, work, op);

    internal virtual TimeSpan Between(WorkCalendar calendar, DateTime from, DateTime to) => calendar.ZonedWorkBetween(this, from, to);

    /// <summary>How long a calendar day (<paramref name="date"/>, its time of day ignored) lasts here: 24 hours, or 23 or 25 on a daylight saving day.</summary>
    public TimeSpan DayLength(DateTime date) => ToUtc(date.Date.AddDays(1)) - ToUtc(date.Date);

    /// <summary>A zone that is always <paramref name="offset"/> from UTC (UTC itself with zero).</summary>
    public static TimeZoneRules Fixed(TimeSpan offset, string? id = null) => new FixedZone(offset, id);

    /// <summary>UTC.</summary>
    public static TimeZoneRules Utc { get; } = new FixedZone(TimeSpan.Zero, "UTC");

    public override string ToString() => Id;

    private sealed class FixedZone(TimeSpan offset, string? id) : TimeZoneRules
    {
        public override string Id { get; } = id ?? "UTC" + (offset < TimeSpan.Zero ? "-" : "+") + Invariant.Clock(offset.Duration());

        public override TimeSpan OffsetAt(DateTime utc) => offset;
    }
}
