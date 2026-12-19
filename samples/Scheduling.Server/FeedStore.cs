using Scheduling.Recurrence;

namespace Scheduling.Server;

/// <summary>0.7.0 part 2: one event as the feed gives it (GET /events): the source's own id, its resource's key, start and work.</summary>
public sealed record FeedEventDto(string Id, string Name, string Resource, DateTime Start, double WorkHours, double PercentDone = 0);

/// <summary>0.7.0 part 2: a resource (row) of the feed (GET /resources).</summary>
public sealed record FeedResourceDto(string Id, string Name);

/// <summary>0.7.0 part 2: the answer of GET /events: the events that overlap the range asked for.</summary>
public sealed record FeedResponse(IReadOnlyList<FeedEventDto> Events, int Total, IReadOnlyList<SeriesDto>? Series = null);

/// <summary>0.7.0 part 3: one changed occurrence of a series, by its date (as the rule gives it).</summary>
public sealed record OverrideDto(DateTime Date, DateTime? Start = null, double? WorkHours = null, string? Name = null);

/// <summary>
/// 0.7.0 part 3: a repeating series as the feed gives it (with GET /events, when it has an occurrence in the range) and saves it
/// (POST /series/save): the shape of Scheduling.Sources' SeriesJson. The rule is RRULE text; the times are wall-clock times.
/// </summary>
public sealed record SeriesDto(string Id, string Name, string Resource, DateTime Start, double WorkHours, string Rule,
    IReadOnlyList<DateTime>? Exdates = null, IReadOnlyList<DateTime>? Rdates = null, IReadOnlyList<OverrideDto>? Overrides = null, bool SkipNonWorking = false);

/// <summary>0.7.0 part 3: POST /series/save, the shape of <c>SeriesJson.ToJson(SeriesSet.Changes())</c>.</summary>
public sealed record SeriesSaveRequest(IReadOnlyList<SeriesDto>? Added, IReadOnlyList<SeriesDto>? Updated, IReadOnlyList<string>? Removed);

/// <summary>0.7.0 part 3: what a series save did.</summary>
public sealed record SeriesSaveResponse(int Added, int Updated, int Removed, IReadOnlyList<string> Unknown);

/// <summary>0.7.0 part 2: an event made in the timeline, to save: <see cref="ClientId"/> is the engine's id there.</summary>
public sealed record NewEventDto(int ClientId, string Name, string Resource, DateTime Start, double WorkHours, double PercentDone = 0);

/// <summary>
/// 0.7.0 part 2: POST /events/save, the shape of <c>SourceLoader.Changes().ToJson()</c>: what was made, changed and removed in
/// the timeline, by the feed's ids.
/// </summary>
public sealed record SaveRequest(IReadOnlyList<NewEventDto>? Added, IReadOnlyList<FeedEventDto>? Updated, IReadOnlyList<string>? Removed);

/// <summary>0.7.0 part 2: the ids the store gave the new events (by client id), and what it changed.</summary>
public sealed record SaveResponse(IReadOnlyDictionary<int, string> Ids, int Updated, int Removed, IReadOnlyList<string> Unknown);

/// <summary>
/// 0.7.0 part 2: an in-memory store of 100,000 generated events over 2027 on 500 resources (seeded, so every run is the same),
/// for the range endpoint a timeline's <c>JsonFeedSource</c> reads lazily, and the save endpoint. Sorted by start; a range
/// query is a binary search and a scan.
/// </summary>
public sealed class FeedStore
{
    public const int Resources = 500;
    public const int PerResource = 200;
    public static readonly DateTime Year = new(2027, 1, 4, 8, 0, 0);

    private readonly object _gate = new();
    private readonly List<FeedEventDto> _byStart = new();
    private readonly Dictionary<string, FeedEventDto> _byId = new(StringComparer.Ordinal);
    private double _longestHours;
    private int _next;
    private readonly List<SeriesDto> _series = new();

    public FeedStore()
    {
        var random = new Random(2027);
        string[] verbs = ["Survey", "Install", "Inspect", "Repair", "Deliver", "Paint", "Wire", "Test"];
        for (var r = 0; r < Resources; r++)
        {
            var t = Year.AddHours(random.Next(0, 48));
            for (var i = 0; i < PerResource; i++)
            {
                var work = 6 + random.Next(0, 25);
                Insert(new FeedEventDto("e" + _next++, verbs[random.Next(verbs.Length)] + " " + (r * PerResource + i), "r" + r, t, work, random.Next(0, 5) * 0.25));
                t = t.AddHours(work + random.Next(2, 16));
            }
        }

        // 0.7.0 part 3: repeating series that never end: a weekly check on the first 20 crews, a stand-up every working day
        // on the next 10.
        for (var r = 0; r < 20; r++)
        {
            _series.Add(new SeriesDto("weekly-check-" + r, "Weekly safety check", "r" + r, Year.Date.AddHours(7), 1, "FREQ=WEEKLY;BYDAY=" + (r % 2 == 0 ? "MO" : "TH")));
        }

        for (var r = 20; r < 30; r++)
        {
            _series.Add(new SeriesDto("stand-up-" + r, "Stand-up", "r" + r, Year.Date.AddHours(7.5), 0.5, "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR"));
        }
    }

    /// <summary>0.7.0 part 3: the series with an occurrence in [start, end), on the given resources only (null: all).</summary>
    public IReadOnlyList<SeriesDto> SeriesIn(DateTime start, DateTime end, IReadOnlySet<string>? resources)
    {
        lock (_gate)
        {
            var hits = new List<SeriesDto>();
            foreach (var s in _series)
            {
                if ((resources is null || resources.Contains(s.Resource)) && ToSeries(s).OccurrencesIn(start.AddDays(-1), end).Count > 0)
                {
                    hits.Add(s);
                }
            }

            return hits;
        }
    }

    /// <summary>0.7.0 part 3: a series by id, or null.</summary>
    public SeriesDto? FindSeries(string id)
    {
        lock (_gate)
        {
            return _series.Find(s => s.Id == id);
        }
    }

    /// <summary>0.7.0 part 3: adds, replaces (by id) and removes series.</summary>
    public SeriesSaveResponse SaveSeries(SeriesSaveRequest request)
    {
        lock (_gate)
        {
            var unknown = new List<string>();
            int added = 0, updated = 0, removed = 0;
            foreach (var id in request.Removed ?? [])
            {
                if (_series.RemoveAll(s => s.Id == id) > 0)
                {
                    removed++;
                }
                else
                {
                    unknown.Add(id);
                }
            }

            foreach (var s in request.Updated ?? [])
            {
                var at = _series.FindIndex(x => x.Id == s.Id);
                if (at < 0)
                {
                    unknown.Add(s.Id);
                    continue;
                }

                ToSeries(s);
                _series[at] = s;
                updated++;
            }

            foreach (var s in request.Added ?? [])
            {
                ToSeries(s);
                _series.RemoveAll(x => x.Id == s.Id);
                _series.Add(s);
                added++;
            }

            return new SeriesSaveResponse(added, updated, removed, unknown);
        }
    }

    // The rule checked (a bad one is refused) and expanded with Scheduling.Recurrence.
    private static RecurringSeries ToSeries(SeriesDto s)
    {
        var warnings = new List<string>();
        if (string.IsNullOrEmpty(s.Id) || s.WorkHours < 0 || !RecurrenceRule.TryParse(s.Rule ?? "", out var rule, out _))
        {
            throw new ArgumentException("A series needs an id, work of 0 hours or more and a rule with a FREQ.");
        }

        // 0.9.3: within RequestLimits (a TimeSpan of 1e300 hours throws an OverflowException, which answered 500).
        RequestLimits.Hours(s.WorkHours, $"Series \"{s.Id}\"'s work");
        RequestLimits.Date(s.Start, $"Series \"{s.Id}\"'s start");
        foreach (var o in s.Overrides ?? [])
        {
            RequestLimits.Hours(o?.WorkHours ?? 0, $"An override's work in series \"{s.Id}\"");
        }

        var series = new RecurringSeries(s.Id, s.Name ?? "", 0, s.Start, TimeSpan.FromHours(s.WorkHours), rule!)
            .WithExceptions(s.Exdates ?? [])
            .WithExtraDates(s.Rdates ?? []);
        foreach (var o in s.Overrides ?? [])
        {
            series = series.WithOverride(o.Date, new OccurrenceOverride { Start = o.Start, Work = o.WorkHours is double h ? TimeSpan.FromHours(h) : null, Name = o.Name });
        }

        return series;
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _byStart.Count;
            }
        }
    }

    public IReadOnlyList<FeedResourceDto> AllResources()
    {
        var list = new List<FeedResourceDto>(Resources);
        for (var r = 0; r < Resources; r++)
        {
            list.Add(new FeedResourceDto("r" + r, "Crew " + (r + 1)));
        }

        return list;
    }

    /// <summary>The events that overlap [start, end), on the given resources only (null: all).</summary>
    public IReadOnlyList<FeedEventDto> Range(DateTime start, DateTime end, IReadOnlySet<string>? resources)
    {
        lock (_gate)
        {
            var hits = new List<FeedEventDto>();
            var i = FirstAtOrAfter(start.AddHours(-_longestHours));
            for (; i < _byStart.Count && _byStart[i].Start < end; i++)
            {
                var e = _byStart[i];
                if (e.Start.AddHours(e.WorkHours) > start && (resources is null || resources.Contains(e.Resource)))
                {
                    hits.Add(e);
                }
            }

            return hits;
        }
    }

    public FeedEventDto? Find(string id)
    {
        lock (_gate)
        {
            return _byId.TryGetValue(id, out var e) ? e : null;
        }
    }

    public SaveResponse Save(SaveRequest request)
    {
        lock (_gate)
        {
            var ids = new Dictionary<int, string>();
            var unknown = new List<string>();
            var updated = 0;
            var removed = 0;
            foreach (var id in request.Removed ?? [])
            {
                if (Delete(id))
                {
                    removed++;
                }
                else
                {
                    unknown.Add(id);
                }
            }

            foreach (var e in request.Updated ?? [])
            {
                if (!Delete(e.Id))
                {
                    unknown.Add(e.Id);
                    continue;
                }

                Insert(e);
                updated++;
            }

            foreach (var e in request.Added ?? [])
            {
                var id = "e" + _next++;
                Insert(new FeedEventDto(id, e.Name, e.Resource, e.Start, e.WorkHours, e.PercentDone));
                ids[e.ClientId] = id;
            }

            return new SaveResponse(ids, updated, removed, unknown);
        }
    }

    private void Insert(FeedEventDto e)
    {
        if (e.WorkHours < 0 || string.IsNullOrEmpty(e.Id))
        {
            throw new ArgumentException("An event needs an id and work of 0 hours or more.");
        }

        // 0.9.3: within RequestLimits, so that a later GET of its range does not overflow.
        RequestLimits.Hours(e.WorkHours, $"Event \"{e.Id}\"'s work");
        RequestLimits.Date(e.Start, $"Event \"{e.Id}\"'s start");

        _byStart.Insert(FirstAtOrAfter(e.Start), e);
        _byId[e.Id] = e;
        _longestHours = Math.Max(_longestHours, e.WorkHours);
    }

    private bool Delete(string id)
    {
        if (!_byId.Remove(id, out var e))
        {
            return false;
        }

        var i = FirstAtOrAfter(e.Start);
        while (i < _byStart.Count && !ReferenceEquals(_byStart[i], e))
        {
            i++;
        }

        _byStart.RemoveAt(i);
        return true;
    }

    private int FirstAtOrAfter(DateTime t)
    {
        int lo = 0, hi = _byStart.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_byStart[mid].Start < t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
