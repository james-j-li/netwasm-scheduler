namespace Scheduling.Server;

/// <summary>0.7.0 part 2: one event as the feed gives it (GET /events): the source's own id, its resource's key, start and work.</summary>
public sealed record FeedEventDto(string Id, string Name, string Resource, DateTime Start, double WorkHours, double PercentDone = 0);

/// <summary>0.7.0 part 2: a resource (row) of the feed (GET /resources).</summary>
public sealed record FeedResourceDto(string Id, string Name);

/// <summary>0.7.0 part 2: the answer of GET /events: the events that overlap the range asked for.</summary>
public sealed record FeedResponse(IReadOnlyList<FeedEventDto> Events, int Total);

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
