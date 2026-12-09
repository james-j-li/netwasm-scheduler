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

    /// <summary>The second zone's row: the minor ticks' places, labelled with that zone's time at each (keys start with "z").</summary>
    private void AddSecondZone(List<Tick> ticks, TickUnit minor, DateTime from, DateTime to)
    {
        var second = _secondZone!;
        var at = ticks.Count;
        AddTicks(ticks, minor, false, from, to, _pph, default, DisplayZone ?? TimeZoneRules.Utc, false);
        var hourly = HoursOf(minor) < 24;
        for (var i = at; i < ticks.Count; i++)
        {
            var t = ticks[i];
            var lt = second.ToLocal(Origin.AddHours(t.X / _pph));
            var label = hourly
                ? (lt.Minute == 0 ? Locale.Hour(lt) : Locale.Clock(lt))
                : Locale.ShortDay(lt) + " " + Locale.Clock(lt);
            ticks[i] = new Tick("z" + TimeText.Int((long)t.X) + "|" + TimeText.Int(_scaleVersion) + "|" + second.Id, t.X, t.Width, label, false);
        }
    }

    /// <summary>The second zone's row alone (tests, a host's own header).</summary>
    public IReadOnlyList<Tick> SecondaryTicks()
    {
        var list = new List<Tick>();
        if (_secondZone is not null)
        {
            var w = Rendered.Peek();
            AddSecondZone(list, UnitsAt(_pph).Minor, TimeAt(w.X0), TimeAt(w.X1));
        }

        return list;
    }
}
