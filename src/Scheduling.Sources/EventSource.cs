namespace Scheduling.Sources;

/// <summary>0.7.0 part 2: the stretch of time a source is asked for: events that overlap [<see cref="Start"/>, <see cref="End"/>).</summary>
public readonly struct SourceRange
{
    public SourceRange(DateTime start, DateTime end)
    {
        Start = start;
        End = end < start ? start : end;
    }

    public DateTime Start { get; }

    public DateTime End { get; }

    /// <summary>Whether the two share any time.</summary>
    public bool Overlaps(DateTime start, DateTime end) => Start < end && start < End;

    public override string ToString() => Start.ToString("s", System.Globalization.CultureInfo.InvariantCulture) + " to " + End.ToString("s", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// 0.7.0 part 2: one event as a source gives it: its own id (a string, or a number through the long constructor), its name,
/// the key of its resource, where it starts and how much work it is. The loader places it there (see <see cref="SourceLoader"/>).
/// </summary>
public sealed class SourceEvent
{
    public SourceEvent(string id, string name, string resource, DateTime start, TimeSpan work)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? "";
        Resource = resource ?? "";
        Start = start;
        Work = work < TimeSpan.Zero ? TimeSpan.Zero : work;
    }

    /// <summary>A numeric id, kept as its digits (the mapping and <see cref="Scheduling.ChangeSet.KeyOf"/> give it back as text).</summary>
    public SourceEvent(long id, string name, string resource, DateTime start, TimeSpan work)
        : this(LongText(id), name, resource, start, work)
    {
    }

    /// <summary>The source's own id: unique within the source, the same each time it is fetched.</summary>
    public string Id { get; }

    public string Name { get; init; }

    /// <summary>The source's key for the resource (row): matched by the loader against <see cref="SourceLoader.MapResource"/> or the resources a source gives.</summary>
    public string Resource { get; init; }

    public DateTime Start { get; init; }

    public TimeSpan Work { get; init; }

    /// <summary>0 to 1.</summary>
    public double PercentDone { get; init; }

    /// <summary>A colour (0-7) for this event alone; null takes the source's.</summary>
    public int? Colour { get; init; }

    /// <summary>Edit flags for this event alone; null takes the source's (<see cref="IEventSource.EditFlags"/>).</summary>
    public EventEditFlags? EditFlags { get; init; }

    /// <summary>Anything the host wants to keep with it (the loader keeps it until the event is dropped).</summary>
    public object? Tag { get; init; }

    internal static string LongText(long id)
    {
        if (id == 0)
        {
            return "0";
        }

        var negative = id < 0;
        var u = negative ? (ulong)(-(id + 1)) + 1 : (ulong)id;
        var buffer = new char[20];
        var at = buffer.Length;
        while (u > 0)
        {
            buffer[--at] = (char)('0' + (int)(u % 10));
            u /= 10;
        }

        return (negative ? "-" : "") + new string(buffer, at, buffer.Length - at);
    }
}

/// <summary>0.7.0 part 2: a resource (row) as a source gives it, by its own key.</summary>
public sealed class SourceResource(string id, string name)
{
    public string Id { get; } = id ?? throw new ArgumentNullException(nameof(id));

    public string Name { get; } = name ?? "";

    public WorkCalendar? Calendar { get; init; }

    public object? Tag { get; init; }
}

/// <summary>0.7.0 part 2: what a fetch gave: the events that overlap the range asked for, and optionally resources.</summary>
public sealed class SourceResult(IReadOnlyList<SourceEvent> events, IReadOnlyList<SourceResource>? resources = null)
{
    public IReadOnlyList<SourceEvent> Events { get; } = events ?? Array.Empty<SourceEvent>();

    public IReadOnlyList<SourceResource>? Resources { get; } = resources;

    /// <summary>0.7.0 part 3: repeating series (for <see cref="SourceLoaderOptions.Series"/>): a source may give them with every range.</summary>
    public IReadOnlyList<SourceSeries>? Series { get; init; }

    public static SourceResult Empty { get; } = new(Array.Empty<SourceEvent>());
}

/// <summary>
/// 0.7.0 part 2: where events come from. The loader calls <see cref="Fetch"/> for the time on screen plus a margin, and cancels
/// the token when the user has scrolled away before the answer came. A fetch that throws is reported to
/// <see cref="SourceLoaderOptions.OnSourceFailed"/> with a way to try again.
/// </summary>
public interface IEventSource
{
    /// <summary>Unique among the loader's sources.</summary>
    string Id { get; }

    /// <summary>The bar colour (0-7) of its events (<see cref="SourceLoader.ColourOf"/>); null leaves it to the host.</summary>
    int? Colour { get; }

    /// <summary>The edit flags its events get (null: the timeline's defaults), such as read-only for a holiday feed.</summary>
    EventEditFlags? EditFlags { get; }

    /// <summary>Called for each fetched event before it is placed: change it, or return null to leave it out.</summary>
    Func<SourceEvent, SourceEvent?>? Transform { get; }

    /// <summary>The events that overlap <paramref name="range"/>.</summary>
    ValueTask<SourceResult> Fetch(SourceRange range, CancellationToken cancel);
}

/// <summary>0.7.0 part 2: a source that also gives the resources (rows), fetched once before its first events.</summary>
public interface IResourceSource
{
    ValueTask<IReadOnlyList<SourceResource>> FetchResources(CancellationToken cancel);
}

/// <summary>0.7.0 part 2: the parts every source shares; derive from it for a source of your own.</summary>
public abstract class EventSource(string id) : IEventSource
{
    public string Id { get; } = id ?? throw new ArgumentNullException(nameof(id));

    public int? Colour { get; init; }

    public EventEditFlags? EditFlags { get; init; }

    public Func<SourceEvent, SourceEvent?>? Transform { get; init; }

    public abstract ValueTask<SourceResult> Fetch(SourceRange range, CancellationToken cancel);
}

/// <summary>0.7.0 part 2: a source that is a function: in memory, a cache, your own client. It may answer at once or later.</summary>
public sealed class FunctionSource(string id, Func<SourceRange, CancellationToken, ValueTask<SourceResult>> fetch) : EventSource(id), IResourceSource
{
    /// <summary>A function that answers at once.</summary>
    public FunctionSource(string id, Func<SourceRange, IReadOnlyList<SourceEvent>> events)
        : this(id, (range, _) => new ValueTask<SourceResult>(new SourceResult(events(range))))
    {
    }

    /// <summary>The resources it gives (fetched once), or null for none.</summary>
    public Func<CancellationToken, ValueTask<IReadOnlyList<SourceResource>>>? Resources { get; init; }

    public override ValueTask<SourceResult> Fetch(SourceRange range, CancellationToken cancel) => fetch(range, cancel);

    ValueTask<IReadOnlyList<SourceResource>> IResourceSource.FetchResources(CancellationToken cancel) =>
        Resources?.Invoke(cancel) ?? new ValueTask<IReadOnlyList<SourceResource>>(Array.Empty<SourceResource>());
}
