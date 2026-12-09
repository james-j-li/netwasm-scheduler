namespace Scheduling.TimeZones;

/// <summary>
/// 0.7.0 part 3: IANA time zones for a schedule of UTC instants (<see cref="TimeKind.Utc"/>). <see cref="Find"/> takes the
/// runtime's <see cref="TimeZoneInfo"/> when it has the zone's data and otherwise asks the browser
/// (Intl.DateTimeFormat, one year of changes at a time); <see cref="Register"/> adds a host's own.
/// </summary>
public static class TimeZones
{
    private static readonly Dictionary<string, TimeZoneRules> Zones = new(StringComparer.OrdinalIgnoreCase);
    private static bool? _runtime;

    /// <summary>A short list of zones for a picker (the demos use it).</summary>
    public static IReadOnlyList<string> Common { get; } =
    [
        "UTC", "Europe/London", "Europe/Stockholm", "Europe/Berlin", "America/New_York", "America/Chicago", "America/Los_Angeles",
        "America/Sao_Paulo", "Asia/Kolkata", "Asia/Shanghai", "Asia/Tokyo", "Australia/Sydney", "Pacific/Auckland",
    ];

    /// <summary>
    /// Whether the runtime's <see cref="TimeZoneInfo"/> has IANA zone data (it is tried once, with Europe/Stockholm). Where it
    /// has none (a WebAssembly runtime built without it), <see cref="Find"/> asks the browser.
    /// </summary>
    public static bool RuntimeHasZoneData => _runtime ??= SystemZoneInfo("Europe/Stockholm") is not null;

    /// <summary>
    /// The zone named <paramref name="id"/> ("Europe/Stockholm", "UTC"), or null if neither the runtime nor the browser knows
    /// it. Found once and kept.
    /// </summary>
    public static TimeZoneRules? Find(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        if (Zones.TryGetValue(id, out var zone))
        {
            return zone;
        }

        if (id is "UTC" or "Etc/UTC")
        {
            zone = TimeZoneRules.Utc;
        }
        else if (RuntimeHasZoneData && SystemZoneInfo(id) is { } info)
        {
            zone = new SystemZone(id, info);
        }
        else if (OperatingSystem.IsBrowser() && Known(id))
        {
            zone = new BrowserZone(id);
        }

        if (zone is not null)
        {
            Zones[id] = zone;
        }

        return zone;
    }

    /// <summary>Where <see cref="Find"/> gets a zone's offsets from: "TimeZoneInfo", "Intl" (the browser) or "registered".</summary>
    public static string SourceOf(TimeZoneRules zone) => zone switch
    {
        SystemZone => "TimeZoneInfo",
        BrowserZone => "Intl",
        _ => "registered",
    };

    /// <summary>
    /// For an iCalendar file's TZID (Scheduling.Ics' IcsImportOptions.FindZone): the zone's offset at a wall-clock time in
    /// it, or null for a zone neither the runtime nor the browser knows.
    /// </summary>
    public static Func<DateTime, TimeSpan>? OffsetOfLocal(string id) =>
        Find(id) is { } zone ? local => zone.OffsetAt(zone.ToUtc(local)) : null;

    /// <summary>Adds (or replaces) a zone under its <see cref="TimeZoneRules.Id"/>, for a host with rules of its own.</summary>
    public static void Register(TimeZoneRules zone) => Zones[zone.Id] = zone;

    /// <summary>The browser's own zone (UTC outside a browser, or where it cannot tell).</summary>
    public static string LocalId()
    {
        if (OperatingSystem.IsBrowser())
        {
            try
            {
                return ZonesJs.Local();
            }
            catch (Exception)
            {
                // No zones module: UTC.
            }
        }

        return "UTC";
    }

    private static TimeZoneInfo? SystemZoneInfo(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool Known(string id)
    {
        try
        {
            return ZonesJs.Known(id);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed class SystemZone(string id, TimeZoneInfo info) : TimeZoneRules
    {
        public override string Id => id;

        public override TimeSpan OffsetAt(DateTime utc) => info.GetUtcOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }

    /// <summary>A zone from the browser: each year's changes asked for once (a few hundred Intl calls) and kept.</summary>
    private sealed class BrowserZone(string id) : TimeZoneRules
    {
        // Per year: the instants (ticks, UTC) at which the offset changes, with the offset from then on; [0] is the year's start.
        private readonly Dictionary<int, (long[] At, long[] Offset)> _years = new();
        private int _lastYear = int.MinValue;
        private (long[] At, long[] Offset) _last;

        public override string Id => id;

        public override TimeSpan OffsetAt(DateTime utc)
        {
            var y = utc.Year;
            if (y != _lastYear)
            {
                if (!_years.TryGetValue(y, out _last))
                {
                    _last = Load(y);
                    _years[y] = _last;
                }

                _lastYear = y;
            }

            var (at, offset) = _last;
            var i = at.Length - 1;
            while (i > 0 && at[i] > utc.Ticks)
            {
                i--;
            }

            return TimeSpan.FromTicks(offset[i]);
        }

        private (long[], long[]) Load(int year)
        {
            var parts = ZonesJs.Year(id, year).Split(';');
            var at = new long[parts.Length];
            var offset = new long[parts.Length];
            at[0] = new DateTime(year, 1, 1).Ticks;
            offset[0] = long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) * TimeSpan.TicksPerMinute;
            for (var i = 1; i < parts.Length; i++)
            {
                var colon = parts[i].IndexOf(':');
                var ms = long.Parse(parts[i].AsSpan(0, colon), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
                at[i] = DateTime.UnixEpoch.Ticks + ms * TimeSpan.TicksPerMillisecond;
                offset[i] = long.Parse(parts[i].AsSpan(colon + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture) * TimeSpan.TicksPerMinute;
            }

            return (at, offset);
        }
    }
}
