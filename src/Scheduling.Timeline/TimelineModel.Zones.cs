using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// 0.7.0 part 3: time zones. A schedule of UTC instants (Schedule.TimeKind = Utc) is drawn as real elapsed time (x stays
// linear in UTC: a daylight saving day is 23 or 25 hours wide), and everything a person reads (the header, the hover
// card, the messages, the exports) is in Schedule.DisplayTimeZone. A second zone can have a header row of its own.
// A Local schedule (the default) takes none of these paths.
public sealed partial class TimelineModel
{
    private TimeZoneRules? _secondZone;
    private readonly Signal<int> _zoneVersion = new(0);

    /// <summary>The zone the header and the texts are in: null for a <see cref="TimeKind.Local"/> schedule (nothing is converted).</summary>
    public TimeZoneRules? DisplayZone => Schedule.TimeKind == TimeKind.Utc ? Schedule.DisplayTimeZone ?? TimeZoneRules.Utc : null;

    /// <summary>The second zone's header row (null: none).</summary>
    public TimeZoneRules? SecondaryTimeZone => _zoneVersion.Value >= 0 ? _secondZone : null;

    /// <summary>Goes up when the display zone or the second zone changes.</summary>
    public Signal<int> ZoneRevision => _zoneVersion;

    /// <summary>A time of the schedule as the display zone shows it.</summary>
    public DateTime Shown(DateTime t) => Schedule.ToDisplay(t);

    /// <summary>A time of the schedule as "Mon 14 Dec 09:00" in the display zone.</summary>
    public string When(DateTime t) => Locale.DateAndTime(Schedule.ToDisplay(t));

    /// <summary>
    /// Shows a <see cref="TimeKind.Utc"/> schedule in another zone (null: UTC) while the timeline runs. Nothing moves: the
    /// time in the middle of the screen stays there, and only the header, the shading of the working hours and the texts
    /// change.
    /// </summary>
    public void SetDisplayTimeZone(TimeZoneRules? zone)
    {
        Schedule.DisplayTimeZone = zone;
        ZoneChanged();
        LastAction.Value = "Times are shown in " + (zone?.Id ?? "UTC") + ".";
    }

    /// <summary>A second header row with the times in <paramref name="zone"/> (null takes it away).</summary>
    public void SetSecondaryTimeZone(TimeZoneRules? zone)
    {
        _secondZone = zone;
        ZoneChanged();
    }

    // In every bar's key after a zone change: the bars are built again, with their cards in the new zone.
    private string _zoneKey = "";

    private void ZoneChanged()
    {
        _zoneKey = "|z" + TimeText.Int(_zoneVersion.Peek() + 1);
        foreach (var row in _rows.Values)
        {
            row.Bars.Clear();
        }

        _scaleVersion++;
        _zoneVersion.Value = _zoneVersion.Peek() + 1;
        _axisVersion.Value = _axisVersion.Peek() + 1;
        Revision.Value = Revision.Peek() + 1;
    }

    // The day (from the origin) in the middle of the screen: the shading of a zone's working hours follows its offset there.
    private readonly Signal<long> _centreDay = new(0);

    private void TrackCentre(double x)
    {
        var day = (long)Math.Floor(x / _pph / 24);
        if (day != _centreDay.Peek())
        {
            _centreDay.Value = day;
        }
    }

    /// <summary>
    /// For the shading of <paramref name="calendar"/>'s hours: the first local midnight at or before the origin in its zone
    /// (or the display zone, for the schedule's own calendar without one), and how many hours before the origin it is
    /// (as the offset in the middle of the screen has it). The origin and nothing for a Local schedule.
    /// </summary>
    internal (DateTime FirstDay, double ShiftHours) ZonePhase(WorkCalendar calendar)
    {
        var zone = Schedule.TimeKind == TimeKind.Utc ? calendar.TimeZone : null;
        if (zone is null)
        {
            return (Origin, 0);
        }

        _ = _zoneVersion.Value;
        var offset = zone.OffsetAt(Origin.AddHours(_centreDay.Value * 24 + 12));
        var first = (Origin + offset).Date;
        return (first, (first - offset - Origin).TotalHours);
    }

    /// <summary>The header's height: 52 px, 74 with a second zone's row.</summary>
    public int HeadHeight => SecondaryTimeZone is null ? HeaderHeight : HeaderHeight + 22;

    /// <summary>The names over the zones' header rows, for the corner ("" without a second zone).</summary>
    public string ZoneNames => SecondaryTimeZone is { } second ? Short(DisplayZone?.Id ?? "Local") + " · " + Short(second.Id) : "";

    private static string Short(string id) => id.Substring(id.LastIndexOf('/') + 1).Replace('_', ' ');

    /// <summary>Ticks in the display zone: a local unit at a time, each placed at its UTC instant (a skipped hour has none).</summary>
    private void AddZoneTicks(List<Tick> ticks, TimeZoneRules zone, TickUnit unit, bool major, DateTime from, DateTime to, double pph, DateTime today, bool keep)
    {
        var width = HoursOf(unit) * pph;
        for (var lt = Floor(zone.ToLocal(from), unit); ; lt = Next(lt, unit))
        {
            var u = zone.ToUtc(lt);
            if (u >= to)
            {
                break;
            }

            var next = zone.ToUtc(Next(lt, unit));
            var x = (u - Origin).TotalHours * pph;
            var tw = (next - u).TotalHours * pph;
            if (tw < 0.5)
            {
                continue;
            }

            var isToday = unit == TickUnit.Day && lt == today;
            var key = keep ? string.Concat(major ? "M" : "m", TimeText.Int(u.Ticks), "|", TimeText.Int(_scaleVersion), isToday ? "|today" : "") : "";
            if (!keep || !_ticks.TryGetValue(key, out var tick))
            {
                var hours = (next - u).Ticks / TimeSpan.TicksPerHour;
                tick = new Tick(key, x, tw, TickLabel(lt, unit, major, width), major, isToday, unit == TickUnit.Day && !Schedule.Calendar.IsWorkingDayOfWeek(lt.DayOfWeek))
                {
                    // A daylight saving day: its true length, marked.
                    Mark = unit == TickUnit.Day && hours != 24 ? TimelineLocale.Fill(Locale.Hours, TimeText.Int(hours)) : null,
                };
            }

            if (keep)
            {
                _nextTicks[key] = tick;
            }

            ticks.Add(tick);
        }
    }

    /// <summary>The second zone's row: the minor ticks' places, labelled with that zone's time at each.</summary>
    public IReadOnlyList<Tick> SecondaryTicks()
    {
        var w = Rendered.Value;
        _ = _axisVersion.Value;
        var second = SecondaryTimeZone;
        var list = new List<Tick>();
        if (second is null)
        {
            return list;
        }

        var minor = UnitsAt(_pph).Minor;
        var main = new List<Tick>();
        AddZoneTicks(main, DisplayZone ?? TimeZoneRules.Utc, minor, false, TimeAt(w.X0), TimeAt(w.X1), _pph, default, false);
        var hourly = HoursOf(minor) < 24;
        foreach (var t in main)
        {
            var lt = second.ToLocal(Origin.AddHours(t.X / _pph));
            var label = hourly
                ? (lt.Minute == 0 ? Locale.Hour(lt) : Locale.Clock(lt))
                : Locale.ShortDay(lt) + " " + Locale.Clock(lt);
            list.Add(new Tick("z" + TimeText.Int((long)t.X) + "|" + TimeText.Int(_scaleVersion), t.X, t.Width, label, false));
        }

        return list;
    }
}
