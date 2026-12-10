using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0: the time grid's vertical axis: minutes from the top of the grid for each day column, and back. Times are the
/// display zone's wall clock; on a daylight saving day of the display zone the column draws its real length. A day of 23
/// hours hatches the hour that does not happen; a day of 25 hours has its repeated hour twice, and every column of the
/// view then has that extra hour (hatched where the day has no such hour), so the columns stay level with the gutter.
/// A schedule of local times (TimeKind.Local) has none of this: an axis of 24 plain hours.
/// </summary>
public sealed class CalendarAxis
{
    private readonly Schedule _schedule;
    private readonly DateTime[] _days;
    private readonly DateTime[] _startUtc, _endUtc, _change;
    private readonly int[] _kind; // +1 a short day (spring), -1 a long day (autumn), 0 a plain day
    private readonly int[] _skipAt, _skipLen;

    public CalendarAxis(Schedule schedule, IReadOnlyList<DateTime> days, int fromHour, int toHour)
    {
        _schedule = schedule;
        _days = new DateTime[days.Count];
        _startUtc = new DateTime[days.Count];
        _endUtc = new DateTime[days.Count];
        _change = new DateTime[days.Count];
        _kind = new int[days.Count];
        _skipAt = new int[days.Count];
        _skipLen = new int[days.Count];
        From = fromHour * 60;
        var to = toHour * 60;
        InsertAt = -1;
        var zone = schedule.TimeKind == TimeKind.Utc ? schedule.DisplayTimeZone ?? TimeZoneRules.Utc : null;
        for (var i = 0; i < days.Count; i++)
        {
            var d = days[i].Date;
            _days[i] = d;
            _startUtc[i] = schedule.FromDisplay(d);
            _endUtc[i] = schedule.FromDisplay(d.AddDays(1));
            if (zone is null)
            {
                continue;
            }

            var length = _endUtc[i] - _startUtc[i];
            if (length == TimeSpan.FromDays(1))
            {
                continue;
            }

            // The change: the first minute with the day's last offset (a binary search, to the minute).
            var before = zone.OffsetAt(_startUtc[i]);
            var after = zone.OffsetAt(_endUtc[i].AddTicks(-1));
            long lo = 0, hi = (long)length.TotalMinutes;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (zone.OffsetAt(_startUtc[i].AddMinutes(mid)) == after)
                {
                    hi = mid;
                }
                else
                {
                    lo = mid + 1;
                }
            }

            _change[i] = _startUtc[i].AddMinutes(lo);
            var shift = (int)(after - before).TotalMinutes;
            var wallAfter = (int)(zone.ToLocal(_change[i]) - d).TotalMinutes;
            if (shift > 0)
            {
                _kind[i] = 1;
                _skipAt[i] = wallAfter - shift;
                _skipLen[i] = shift;
            }
            else if (shift < 0)
            {
                _kind[i] = -1;
                _skipAt[i] = wallAfter;
                _skipLen[i] = -shift;
                if (InsertAt < 0 && wallAfter >= From && wallAfter < to)
                {
                    InsertAt = wallAfter;
                    InsertLength = -shift;
                }
            }
        }

        Minutes = to - From + (InsertAt >= 0 ? InsertLength : 0);
    }

    /// <summary>The first wall-clock minute shown (VisibleHours' start).</summary>
    public int From { get; }

    /// <summary>The axis length in minutes (the hours shown, and a repeated hour when the view has one).</summary>
    public int Minutes { get; }

    /// <summary>Where the repeated hour of a 25-hour day starts (wall minutes), or -1.</summary>
    public int InsertAt { get; }

    public int InsertLength { get; }

    /// <summary>+1 on a day of 23 hours, -1 on one of 25, 0 on the rest.</summary>
    public int Kind(int column) => _kind[column];

    /// <summary>A column's first and last instants (the schedule's time).</summary>
    public DateTime StartOf(int column) => _startUtc[column];

    public DateTime EndOf(int column) => _endUtc[column];

    /// <summary>A wall-clock minute of a column's day on the axis (minutes from the top).</summary>
    public int WallToAxis(int column, int wall) =>
        wall - From + (InsertAt >= 0 && wall >= InsertAt + InsertLength && Kind(column) != -1 ? InsertLength : 0)
        + (Long(column) && wall >= _skipAt[column] + _skipLen[column] ? _skipLen[column] : 0);

    // A day of 25 hours whose repeated hour is on the axis (else it maps like a plain day).
    private bool Long(int column) => Kind(column) == -1 && InsertAt >= 0;

    /// <summary>An instant on a column's axis, in minutes from the top (outside the day: before 0 or past <see cref="Minutes"/>).</summary>
    public double AxisOf(int column, DateTime t)
    {
        var wall = (_schedule.ToDisplay(t) - _days[column]).TotalMinutes;
        var axis = wall - From;
        if (InsertAt >= 0 && Kind(column) != -1 && wall >= InsertAt + InsertLength)
        {
            axis += InsertLength;
        }
        else if (Long(column) && t >= _change[column] && wall >= _skipAt[column])
        {
            // The second time round the repeated hour, and the rest of the day.
            axis += _skipLen[column];
        }

        if (t >= _endUtc[column])
        {
            axis = Math.Max(axis, Minutes);
        }

        return axis;
    }

    /// <summary>The instant at <paramref name="axis"/> minutes from the top of a column.</summary>
    public DateTime TimeAt(int column, double axis)
    {
        var a = axis + From;
        if (Long(column))
        {
            var at = _skipAt[column];
            var len = _skipLen[column];
            if (a >= at + len && a < at + 2 * len)
            {
                return _change[column].AddMinutes(a - at - len);
            }

            if (a >= at && a < at + len)
            {
                return _change[column].AddMinutes(a - at - len);
            }

            return _schedule.FromDisplay(_days[column].AddMinutes(a >= at + 2 * len ? a - len : a));
        }

        if (InsertAt >= 0 && a >= InsertAt + InsertLength)
        {
            // Past the repeated hour that only the long day has: that hour is empty here.
            a = Math.Max(InsertAt + InsertLength, a - InsertLength);
        }

        return _schedule.FromDisplay(_days[column].AddMinutes(a));
    }

    /// <summary>On a day of 23 hours, the hour that does not happen (axis minutes from the top and length), else null.</summary>
    public (int Top, int Length)? Skipped(int column) =>
        Kind(column) == 1 ? (WallToAxis(column, _skipAt[column]), _skipLen[column]) : null;

    /// <summary>On a plain day of a view that has a repeated hour, the hour this day does not have (axis minutes), else null.</summary>
    public (int Top, int Length)? Empty(int column) =>
        InsertAt >= 0 && Kind(column) != -1 ? (InsertAt + InsertLength - From, InsertLength) : null;
}
