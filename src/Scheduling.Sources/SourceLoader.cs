using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Sources;

/// <summary>0.7.0 part 2: how a <see cref="SourceLoader"/> asks, holds and lets go.</summary>
public sealed class SourceLoaderOptions
{
    /// <summary>How much beyond the screen to ask for, in screens each side (1 by default).</summary>
    public double Margin { get; init; } = 1;

    /// <summary>
    /// The most events held at once (50,000 by default): past it, the ranges farthest from the screen are dropped (their events
    /// unloaded), except events the user changed. Asked again when the user comes back.
    /// </summary>
    public int MaxEvents { get; init; } = 50_000;

    /// <summary>The first time any source is asked about (null: the schedule's start).</summary>
    public DateTime? Start { get; init; }

    /// <summary>The last time any source is asked about; the timeline's axis runs to it (null: no end, asked as far as the user scrolls).</summary>
    public DateTime? End { get; init; }

    /// <summary>How long the loader may spend placing results in one frame, in milliseconds (6 by default); the rest waits for the next frame.</summary>
    public double FrameBudget { get; init; } = 6;

    /// <summary>Whether time on screen that is not loaded yet shimmers in the header (<c>--tl-loading</c>). On by default.</summary>
    public bool Shimmer { get; init; } = true;

    /// <summary>True when the first request starts, false when the last one has been placed (or failed).</summary>
    public Action<bool>? OnLoading { get; init; }

    /// <summary>A source's answer was placed: which source, the range and how many events it gave.</summary>
    public Action<SourceLoadedArgs>? OnSourceLoaded { get; init; }

    /// <summary>A source's fetch failed: which source, the range, the error, and <see cref="SourceFailedArgs.Retry"/>.</summary>
    public Action<SourceFailedArgs>? OnSourceFailed { get; init; }

    /// <summary>The resource for a source's key that is neither mapped (<see cref="SourceLoader.MapResource"/>) nor given by a source; null leaves the event out.</summary>
    public Func<string, int?>? ResourceOf { get; init; }

    /// <summary>
    /// 0.7.0 part 3: where the series that sources give go (<see cref="SourceResult.Series"/>, by <see cref="SeriesSet.LoadSeries"/>);
    /// attach the set to the timeline with <see cref="SeriesTimeline.Attach"/>. Without it, series are left out.
    /// </summary>
    public Scheduling.Recurrence.SeriesSet? Series { get; init; }
}

/// <summary>0.7.0 part 2: <see cref="SourceLoaderOptions.OnSourceLoaded"/>.</summary>
public sealed class SourceLoadedArgs(string sourceId, SourceRange range, int count)
{
    public string SourceId { get; } = sourceId;

    public SourceRange Range { get; } = range;

    /// <summary>Events in the answer (some may have been held already).</summary>
    public int Count { get; } = count;
}

/// <summary>0.7.0 part 2: <see cref="SourceLoaderOptions.OnSourceFailed"/>.</summary>
public sealed class SourceFailedArgs(string sourceId, SourceRange range, Exception error, Action retry)
{
    public string SourceId { get; } = sourceId;

    public SourceRange Range { get; } = range;

    public Exception Error { get; } = error;

    /// <summary>Asks the source for the range again (nothing if the user has scrolled away from it since).</summary>
    public void Retry() => retry();
}

/// <summary>
/// 0.7.0 part 2: loads a timeline's events from one or more sources (<see cref="IEventSource"/>), only for the time on screen
/// and a margin. Asks each source for what it does not hold yet, merging adjacent gaps into one request; cancels requests for
/// time the user scrolled away from; keeps what it has; places results a few milliseconds a frame; and past
/// <see cref="SourceLoaderOptions.MaxEvents"/> drops the ranges farthest from the screen, so memory stays bounded.
/// </summary>
/// <remarks>
/// <para>The engine rule: fetched events are placed where the source says (its start, as "start no earlier than", and its work,
/// moved only if that start is time off on the row's calendar). Dependencies, levelling and constraints act only on what is
/// loaded. Edits to loaded events work as usual, with undo, and show in <see cref="ChangeSet"/>s; an event the user changed is
/// never dropped. Loading and dropping raise <see cref="ChangeSet"/>s with <see cref="ChangeSet.IsLoad"/>, which a save skips.</para>
/// <para>Ids: each source's own ids (strings or numbers) map to the engine's dense ids and back (<see cref="IdOf"/>,
/// <see cref="KeyOf"/>), also inside every <see cref="ChangeSet"/> (<see cref="ChangeSet.KeyOf"/>); <see cref="Changes"/> lists
/// what to save by the sources' ids.</para>
/// </remarks>
public sealed class SourceLoader : IEventKeys, IDisposable
{
    private readonly Schedule _schedule;
    private readonly SourceLoaderOptions _options;
    private readonly List<int> _placed = new();
    private readonly HashSet<int> _rowsChanged = new();
    private short[] _days = [];
    private int _waited;
    private double _refreshMs;
    private readonly List<SourceState> _sources = new();
    private readonly Dictionary<string, int> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _resources = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _resourceKeys = new();
    private readonly Queue<Job> _jobs = new();
    private readonly HashSet<int> _touched = new();
    private readonly HashSet<int> _created = new();
    private readonly Dictionary<int, (string Source, string Key)> _removed = new();
    private string?[] _keyOf = new string?[256];
    private SourceState?[] _sourceOf = new SourceState?[256];
    private SourceEvent?[] _origin = new SourceEvent?[256];
    private int _held;
    private int _nextRequest;
    private bool _frameAsked;
    private bool _wasLoading;
    private TimelineModel? _timeline;
    private readonly IEventKeys? _previousKeys;
    private Effect? _follow;
    private bool _disposed;

    public SourceLoader(Schedule schedule, SourceLoaderOptions? options = null)
    {
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _options = options ?? new SourceLoaderOptions();
        // 0.9.2: the holder already there (a series set, an import) still answers for the events this loader does not hold.
        _previousKeys = _schedule.EventKeys;
        _schedule.EventKeys = this;
        _schedule.Changed += Watch;
    }

    /// <summary>Events held now (loaded and not dropped).</summary>
    public Signal<int> Held { get; } = new(0);

    /// <summary>Whether a request is out or results are still being placed.</summary>
    public Signal<bool> IsLoading { get; } = new(false);

    /// <summary>Requests made so far (each is one call of a source's Fetch).</summary>
    public int Requests { get; private set; }

    /// <summary>Events left out: their resource was not known (see <see cref="SourceLoaderOptions.ResourceOf"/>), or the screen alone held more than <see cref="SourceLoaderOptions.MaxEvents"/>.</summary>
    public int Skipped { get; private set; }

    /// <summary>The sources, in the order they were added.</summary>
    public IReadOnlyList<IEventSource> Sources
    {
        get
        {
            var list = new List<IEventSource>(_sources.Count);
            foreach (var s in _sources)
            {
                list.Add(s.Source);
            }

            return list;
        }
    }

    /// <summary>Starts loading what <paramref name="timeline"/> shows, now and whenever it scrolls or zooms.</summary>
    public void Attach(TimelineModel timeline)
    {
        _timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
        _horizon0 = timeline.Horizon.Peek();
        if (_options.End is { } end && end > timeline.Horizon.Peek())
        {
            timeline.Horizon.Value = end;
        }

        (_follow as IDisposable)?.Dispose();
        _follow = new Effect(() =>
        {
            _ = timeline.Rendered.Value;
            _ = timeline.Scale.Value;
            Want();
        });
    }

    /// <summary>
    /// 0.9.2: stops: no longer listens to <see cref="Schedule.Changed"/> or follows the timeline, cancels (aborts) the requests
    /// still out, drops the results not placed yet, and gives <see cref="Schedule.EventKeys"/> back to the holder before it
    /// (when this loader is still the holder). The events already loaded stay in the schedule. Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _schedule.Changed -= Watch;
        (_follow as IDisposable)?.Dispose();
        _follow = null;
        foreach (var s in _sources)
        {
            foreach (var r in s.Inflight)
            {
                r.Cancel();
            }

            s.Inflight.Clear();
        }

        _jobs.Clear();
        _timeline = null;
        if (ReferenceEquals(_schedule.EventKeys, this))
        {
            _schedule.EventKeys = _previousKeys;
        }

        Busy();
    }

    /// <summary>A source's key for a resource that is already in the schedule.</summary>
    public void MapResource(string key, int resourceId)
    {
        _resources[key] = resourceId;
        _resourceKeys[resourceId] = key;
    }

    /// <summary>Adds a source and asks it for the time on screen.</summary>
    public void Add(IEventSource source)
    {
        if (source is null)
        {
            throw new ArgumentNullException(nameof(source));
        }

        if (Find(source.Id) is not null)
        {
            throw new ArgumentException("There is already a source called “" + source.Id + "”.", nameof(source));
        }

        _sources.Add(new SourceState(source));
        Want();
    }

    /// <summary>Removes a source: its requests are cancelled and its events unloaded (except those the user changed).</summary>
    public bool Remove(string sourceId)
    {
        if (Find(sourceId) is not { } s)
        {
            return false;
        }

        Drop(s);
        _sources.Remove(s);
        Want();
        return true;
    }

    /// <summary>Whether a source is fetched and shown (true unless <see cref="SetEnabled"/> turned it off).</summary>
    public bool IsEnabled(string sourceId) => Find(sourceId)?.Enabled ?? false;

    /// <summary>Turns a source off (its events are unloaded, its requests cancelled) or on again (fetched for the screen).</summary>
    public void SetEnabled(string sourceId, bool enabled)
    {
        if (Find(sourceId) is not { } s || s.Enabled == enabled)
        {
            return;
        }

        s.Enabled = enabled;
        if (!enabled)
        {
            Drop(s);
        }

        Want();
    }

    /// <summary>Forgets what every source gave (except events the user changed) and asks again for the screen.</summary>
    public void Refetch()
    {
        foreach (var s in _sources)
        {
            Drop(s);
        }

        Want();
    }

    /// <summary>The same for one source.</summary>
    public void Refetch(string sourceId)
    {
        if (Find(sourceId) is { } s)
        {
            Drop(s);
            Want();
        }
    }

    /// <summary>The ranges a source holds now (merged, in order): for a status line, or a test.</summary>
    public IReadOnlyList<SourceRange> HeldRanges(string sourceId)
    {
        var list = new List<SourceRange>();
        if (Find(sourceId) is { } s)
        {
            foreach (var h in s.Held)
            {
                list.Add(new SourceRange(h.Start, h.End));
            }
        }

        return list;
    }

    /// <summary>Whether a source holds all of [start, end).</summary>
    public bool Holds(string sourceId, DateTime start, DateTime end) => Find(sourceId) is { } s && Covered(s.Held, start, end);

    // ---- ids ---------------------------------------------------------------------------------------

    /// <summary>The source's own id of an event (also of one removed and not saved yet), or null for an event made in the timeline.</summary>
    public string? KeyOf(int eventId) =>
        (uint)eventId < (uint)_keyOf.Length && _keyOf[eventId] is { } key ? key : _removed.TryGetValue(eventId, out var r) ? r.Key : _previousKeys?.KeyOf(eventId);

    /// <summary>The id of the source an event came from, or null.</summary>
    public string? SourceOf(int eventId) =>
        (uint)eventId < (uint)_sourceOf.Length && _sourceOf[eventId] is { } s ? s.Source.Id : _removed.TryGetValue(eventId, out var r) ? r.Source : _previousKeys?.SourceOf(eventId);

    /// <summary>The engine's id of a source's event while it is held, or null.</summary>
    public int? IdOf(string sourceId, string key) => _byKey.TryGetValue(Key(sourceId, key), out var id) ? id : null;

    /// <summary>The source's key of a resource (as mapped or given), or null.</summary>
    public string? ResourceKeyOf(int resourceId) => _resourceKeys.TryGetValue(resourceId, out var key) ? key : null;

    /// <summary>
    /// The bar colour of an event: its own, or its source's (null for one made in the timeline). Set
    /// <c>ColourOf = e => loader.ColourOf(e) ?? 0</c> in the timeline's options.
    /// </summary>
    public int? ColourOf(ScheduledEvent e)
    {
        if ((uint)e.Id >= (uint)_sourceOf.Length || _sourceOf[e.Id] is not { } s)
        {
            return null;
        }

        return _origin[e.Id]?.Colour ?? s.Source.Colour;
    }

    // ---- what to save ------------------------------------------------------------------------------

    /// <summary>
    /// What the user changed since the load or the last <see cref="MarkSaved"/>, by the sources' ids: events made in the
    /// timeline (no key yet), events whose name, resource, start, work or progress changed, and events removed.
    /// </summary>
    public SourceChanges Changes()
    {
        var added = new List<SourceChange>();
        var updated = new List<SourceChange>();
        var removed = new List<SourceChange>();
        foreach (var id in _created)
        {
            if (Live(id) && _schedule.Events[id].SeriesId is null)
            {
                added.Add(Describe(id, null, null));
            }
        }

        foreach (var id in _touched)
        {
            if (Live(id) && _sourceOf[id] is { } s && Differs(id))
            {
                updated.Add(Describe(id, s.Source.Id, _keyOf[id]));
            }
        }

        foreach (var pair in _removed)
        {
            removed.Add(new SourceChange(pair.Key, pair.Value.Source, pair.Value.Key, "", "", default, TimeSpan.Zero, 0));
        }

        Sort(added);
        Sort(updated);
        Sort(removed);
        return new SourceChanges(added, updated, removed);
    }

    /// <summary>
    /// The changes were saved: what was made in the timeline takes the key the store gave it (<paramref name="newKeyOf"/>, for
    /// <paramref name="sourceId"/>), changed events are now as loaded, removed ones are forgotten.
    /// </summary>
    public void MarkSaved(string? sourceId = null, Func<int, string?>? newKeyOf = null)
    {
        var target = sourceId is null ? null : Find(sourceId);
        foreach (var id in _created)
        {
            if (Live(id) && target is not null && newKeyOf?.Invoke(id) is { } key)
            {
                Grow(id);
                _keyOf[id] = key;
                _sourceOf[id] = target;
                _byKey[Key(target.Source.Id, key)] = id;
                _origin[id] = Snapshot(id, key);
            }
        }

        _created.Clear();
        foreach (var id in _touched)
        {
            if (Live(id) && _keyOf[id] is { } key)
            {
                _origin[id] = Snapshot(id, key);
            }
        }

        _removed.Clear();
    }

    private SourceEvent Snapshot(int id, string key)
    {
        var e = _schedule.Events[id];
        return new SourceEvent(key, e.Name, ResourceKey(e.ResourceId), e.NotBefore ?? e.Start, e.Work) { PercentDone = e.PercentDone, Colour = _origin[id]?.Colour };
    }

    private SourceChange Describe(int id, string? source, string? key)
    {
        var e = _schedule.Events[id];
        return new SourceChange(id, source, key, e.Name, ResourceKey(e.ResourceId), e.Start, e.Work, e.PercentDone);
    }

    private string ResourceKey(int resourceId) =>
        _resourceKeys.TryGetValue(resourceId, out var key) ? key : SourceEvent.LongText(resourceId);

    private bool Differs(int id)
    {
        var e = _schedule.Events[id];
        var o = _origin[id];
        return o is null || e.Name != o.Name || e.Work != o.Work || e.ResourceId != ResourceFor(o.Resource) || (e.NotBefore ?? e.Start) != o.Start
            || Math.Abs(e.PercentDone - o.PercentDone) > 1e-9;
    }

    private static void Sort(List<SourceChange> list)
    {
        // Insertion sort by id: short lists, no comparer delegate.
        for (var i = 1; i < list.Count; i++)
        {
            var x = list[i];
            var j = i - 1;
            while (j >= 0 && list[j].EventId > x.EventId)
            {
                list[j + 1] = list[j];
                j--;
            }

            list[j + 1] = x;
        }
    }

    // The engine's change sets: user edits mark events as touched (never dropped), made, or removed.
    private void Watch(ChangeSet set)
    {
        if (set.IsLoad)
        {
            return;
        }

        foreach (var id in set.EventsAdded)
        {
            if (_removed.Remove(id))
            {
                _touched.Add(id);
            }
            else if (KeyOf(id) is null)
            {
                _created.Add(id);
            }
        }

        foreach (var id in set.EventsRemoved)
        {
            if (_created.Remove(id))
            {
                continue;
            }

            if ((uint)id < (uint)_keyOf.Length && _keyOf[id] is { } key && _sourceOf[id] is { } s)
            {
                _touched.Add(id);
                _removed[id] = (s.Source.Id, key);
            }
        }

        foreach (var id in set.EventsUpdated)
        {
            if ((uint)id < (uint)_keyOf.Length && _keyOf[id] is not null && Differs(id))
            {
                _touched.Add(id);
            }
        }
    }

    // ---- asking ------------------------------------------------------------------------------------

    /// <summary>What the screen needs now: cancels what is no longer wanted, asks for each source's gaps.</summary>
    private void Want()
    {
        if (_disposed || _timeline is not { } t || t.Rendered.Peek().X1 <= 0)
        {
            return;
        }

        var (from, to) = Wanted(t, _options.Margin);
        var (keepFrom, keepTo) = Wanted(t, _options.Margin + 1);
        WantRange(from, to, keepFrom, keepTo);
    }

    /// <summary>
    /// 0.9.0: loads the time from <paramref name="from"/> to <paramref name="to"/> without a timeline on screen (a person's
    /// own schedule, a calendar of a few days): what is held or asked for already is not asked again, and requests for time
    /// well away from it (more than the span again each side) are cancelled. Call it whenever the days shown change.
    /// </summary>
    public void Show(DateTime from, DateTime to)
    {
        if (to <= from)
        {
            return;
        }

        var span = to - from;
        var min = _options.Start ?? DateTime.MinValue;
        from = from < min ? min : from;
        if (_options.End is { } max && to > max)
        {
            to = max;
        }

        WantRange(Floor(from), Ceiling(to), Floor(from - span), Ceiling(to + span));
    }

    private void WantRange(DateTime from, DateTime to, DateTime keepFrom, DateTime keepTo)
    {
        foreach (var s in _sources)
        {
            // Requests for time the user has scrolled well away from: cancelled.
            for (var i = s.Inflight.Count - 1; i >= 0; i--)
            {
                var r = s.Inflight[i];
                if (!s.Enabled || r.Range.End <= keepFrom || r.Range.Start >= keepTo)
                {
                    r.Cancel();
                    s.Inflight.RemoveAt(i);
                }
            }

            if (!s.Enabled || from >= to)
            {
                continue;
            }

            if (s.Source is IResourceSource rs && !s.ResourcesAsked)
            {
                s.ResourcesAsked = true;
                AskResources(s, rs);
            }

            // The gaps: wanted, not held and not asked for. Adjacent gaps are one request.
            var at = from;
            while (at < to)
            {
                var next = NextCovered(s, at, to);
                if (next.Start > at)
                {
                    Ask(s, new SourceRange(at, next.Start));
                }

                at = next.End;
            }
        }

        Busy();
        Bands();
    }

    private (DateTime From, DateTime To) Wanted(TimelineModel t, double margin)
    {
        // The screen and a margin of screens each side, and at least what the timeline has rendered.
        var (start, end) = t.VisibleTime;
        var (rStart, rEnd) = t.RenderedTime;
        var pad = TimeSpan.FromTicks((long)((end - start).Ticks * Math.Max(0, margin)));
        var from = start - pad;
        var to = end + pad;
        from = rStart < from ? rStart : from;
        to = rEnd > to ? rEnd : to;
        var min = _options.Start ?? _schedule.ProjectStart.Date;
        if (from < min)
        {
            from = min;
        }

        if (_options.End is { } max && to > max)
        {
            to = max;
        }

        // Whole hours: a scroll of a few pixels asks for nothing new.
        return (Floor(from), Ceiling(to));
    }

    private static DateTime Floor(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerHour);

    private static DateTime Ceiling(DateTime t) => t.Ticks % TimeSpan.TicksPerHour == 0 ? t : new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerHour + TimeSpan.TicksPerHour);

    // The first stretch at or after `at` that is held or asked for (or [to, to) when there is none before `to`).
    private static (DateTime Start, DateTime End) NextCovered(SourceState s, DateTime at, DateTime to)
    {
        var best = (Start: to, End: to);
        foreach (var h in s.Held)
        {
            if (h.End > at && h.Start < best.Start)
            {
                best = (h.Start < at ? at : h.Start, h.End);
            }
        }

        foreach (var r in s.Inflight)
        {
            if (r.Range.End > at && (r.Range.Start < best.Start || r.Range.Start <= best.Start && r.Range.End > best.End))
            {
                best = (r.Range.Start < at ? at : r.Range.Start, r.Range.End);
            }
        }

        // Stretches that touch or overlap the one found extend it.
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var h in s.Held)
            {
                if (h.Start <= best.End && h.End > best.End)
                {
                    best.End = h.End;
                    grew = true;
                }
            }

            foreach (var r in s.Inflight)
            {
                if (r.Range.Start <= best.End && r.Range.End > best.End)
                {
                    best.End = r.Range.End;
                    grew = true;
                }
            }
        }

        return best;
    }

    private static bool Covered(List<Span> held, DateTime start, DateTime end)
    {
        var at = start;
        var moved = true;
        while (at < end && moved)
        {
            moved = false;
            foreach (var h in held)
            {
                if (h.Start <= at && h.End > at)
                {
                    at = h.End;
                    moved = true;
                }
            }
        }

        return at >= end;
    }

    private async void Ask(SourceState s, SourceRange range)
    {
        var request = new Request(range, ++_nextRequest);
        s.Inflight.Add(request);
        Requests++;
        SourceResult result;
        try
        {
            result = await s.Source.Fetch(range, request.Token);
        }
        catch (Exception ex)
        {
            s.Inflight.Remove(request);
            if (!request.Cancelled)
            {
                Failed(s, range, ex);
            }

            Busy();
            return;
        }

        if (request.Cancelled || !s.Inflight.Contains(request))
        {
            Busy();
            return;
        }

        // Placed in a frame of its own (never inside the render that asked); held from now on, so it is not asked again.
        _jobs.Enqueue(new Job(s, request, result));
        AskFrame();
    }

    private async void AskResources(SourceState s, IResourceSource rs)
    {
        try
        {
            var list = await rs.FetchResources(CancellationToken.None);
            if (_disposed)
            {
                return;
            }

            _jobs.Enqueue(new Job(s, null, null) { Resources = list });
            AskFrame();
        }
        catch (Exception ex)
        {
            // 0.9.2: a retry asks for the resources again (not for events over an empty range).
            if (_disposed)
        {
            return;
        }

        _options.OnSourceFailed?.Invoke(new SourceFailedArgs(s.Source.Id, default, ex, () =>
            {
                if (_sources.Contains(s) && s.Enabled)
                {
                    AskResources(s, rs);
                }
            }));
        }
    }

    private void Failed(SourceState s, SourceRange range, Exception ex)
    {
        _options.OnSourceFailed?.Invoke(new SourceFailedArgs(s.Source.Id, range, ex, () =>
        {
            if (_sources.Contains(s) && s.Enabled)
            {
                Ask(s, range);
                Busy();
                Bands();
            }
        }));
    }

    private void AskFrame()
    {
        if (_frameAsked)
        {
            return;
        }

        _frameAsked = true;
        SourcesJs.NextFrame(Frame);
    }

    // ---- placing -----------------------------------------------------------------------------------

    // The events placed since the last flush are scheduled at once: each resource sorted and checked once.
    private void Flush()
    {
        if (_placed.Count > 0)
        {
            _schedule.Reschedule(_placed);
            _placed.Clear();
        }
    }

    /// <summary>Places queued results until the frame's budget is spent; the rest waits for the next frame.</summary>
    internal void Frame(double spent)
    {
        _frameAsked = false;
        if (_disposed)
        {
            return;
        }

        if (spent > _options.FrameBudget / 2 && _jobs.Count > 0 && ++_waited < 4)
        {
            // A busy frame (a scroll that rendered a new chunk): the results wait a frame or two, never longer.
            AskFrame();
            return;
        }

        _waited = 0;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        // 0.7.0 part 3: the budget covers the timeline's refresh that the placing causes too (the last one's time stands for it).
        var budget = (long)(Math.Max(1, _options.FrameBudget - spent - _refreshMs) * System.Diagnostics.Stopwatch.Frequency / 1000);
        var changed = false;
        var evicted = false;
        _schedule.BeginLoad();
        try
        {
            while (_jobs.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - started < budget)
            {
                var job = _jobs.Peek();
                if (job.Resources is { } resources)
                {
                    _jobs.Dequeue();
                    AddResources(resources);
                    changed = true;
                    continue;
                }

                if (job.Unload is { } unload)
                {
                    // Unload a slice at a time.
                    var n = Math.Min(unload.Count - job.At, 64);
                    var slice = unload.GetRange(job.At, n);
                    job.At += n;
                    foreach (var id in slice)
                    {
                        _rowsChanged.Add(_schedule.Events[id].ResourceId);
                    }

                    _schedule.Unload(slice);
                    changed = true;
                    _letGo = true;
                    if (job.At >= unload.Count)
                    {
                        _jobs.Dequeue();
                    }

                    continue;
                }

                if (job.Request is { } request && (request.Cancelled || !job.State.Inflight.Contains(request)))
                {
                    _jobs.Dequeue();
                    continue;
                }

                if (job.At == 0 && job.Result!.Resources is { } given)
                {
                    AddResources(given);
                }

                if (job.At == 0 && job.Result!.Series is { Count: > 0 } series && _options.Series is { } set)
                {
                    foreach (var x in series)
                    {
                        var resource = ResourceFor(x.Resource);
                        if (resource >= 0)
                        {
                            set.LoadSeries(x.Series.WithResource(resource));
                        }
                        else
                        {
                            Skipped++;
                        }
                    }
                }

                var events = job.Result!.Events;
                var end = Math.Min(events.Count, job.At + 64);
                for (; job.At < end; job.At++)
                {
                    if (_held >= _options.MaxEvents)
                    {
                        // At the cap: let go of the farthest time first (once a frame), so the count never passes the cap.
                        Flush();
                        if (!evicted)
                        {
                            evicted = true;
                            Evict();
                        }

                        if (_held >= _options.MaxEvents)
                        {
                            // The screen alone holds more than the cap: the rest of this load is left out.
                            Skipped += events.Count - job.At;
                            job.At = events.Count;
                            break;
                        }
                    }

                    Place(job.State, events[job.At]);
                }

                Flush();

                changed = true;
                if (job.At >= events.Count)
                {
                    _jobs.Dequeue();
                    Landed(job);
                }
            }
        }
        finally
        {
            _schedule.EndLoad();
        }

        if (changed)
        {
            Held.Value = _held;
            var refreshStart = System.Diagnostics.Stopwatch.GetTimestamp();
            _timeline?.Refresh(_rowsChanged);
            _refreshMs = Math.Min(_options.FrameBudget / 2, (System.Diagnostics.Stopwatch.GetTimestamp() - refreshStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            _rowsChanged.Clear();
            if (_letGo)
            {
                _letGo = false;
                Extent();
            }

            if (_held > _options.MaxEvents)
            {
                Evict();
            }
        }

        if (_jobs.Count > 0)
        {
            AskFrame();
        }

        Busy();
        Bands();
    }

    private DateTime _horizon0;
    private bool _letGo;

    // 0.9.1: after events far away were let go, the axis ends again where what is held ends (the schedule's end flag has
    // followed in EndLoad), never before the time rendered now, the options' End or where it ended before the loader came.
    private void Extent()
    {
        if (_timeline is not { } t)
        {
            return;
        }

        var end = AxisEnd(_schedule.ProjectEnd);
        var shown = AxisEnd(t.RenderedTime.End);
        end = shown > end ? shown : end;
        end = _options.End is { } max && max > end ? max : end;
        end = _horizon0 > end ? _horizon0 : end;
        if (end < t.Horizon.Peek())
        {
            t.Horizon.Value = end;
        }
    }

    // The timeline's own rule: a week after the end, on to a Monday.
    private static DateTime AxisEnd(DateTime end)
    {
        var d = end.Date.AddDays(7);
        return d.AddDays((8 - (int)d.DayOfWeek) % 7);
    }

    private void Landed(Job job)
    {
        var s = job.State;
        var request = job.Request!;
        s.Inflight.Remove(request);
        Hold(s.Held, request.Range.Start, request.Range.End);
        _options.OnSourceLoaded?.Invoke(new SourceLoadedArgs(s.Source.Id, request.Range, job.Result!.Events.Count));
    }

    private void Place(SourceState s, SourceEvent given)
    {
        var e = s.Source.Transform is { } transform ? transform(given) : given;
        if (e is null)
        {
            return;
        }

        var key = Key(s.Source.Id, e.Id);
        if (_byKey.ContainsKey(key))
        {
            return;
        }

        var resource = ResourceFor(e.Resource);
        if (resource < 0)
        {
            Skipped++;
            return;
        }

        var placed = _schedule.AddLoaded(e.Name, resource, e.Work, e.Start);
        _placed.Add(placed.Id);
        _rowsChanged.Add(resource);
        if (e.PercentDone > 0)
        {
            _schedule.SetPercentDone(placed.Id, Math.Min(1, e.PercentDone));
        }

        if ((e.EditFlags ?? s.Source.EditFlags) is { } flags)
        {
            _schedule.SetEditFlags(placed.Id, flags);
        }

        var id = placed.Id;
        Grow(id);
        _keyOf[id] = e.Id;
        _sourceOf[id] = s;
        _origin[id] = e;
        _byKey[key] = id;
        s.Count++;
        _held++;
    }

    private int ResourceFor(string key)
    {
        if (_resources.TryGetValue(key, out var id))
        {
            return id;
        }

        if (_options.ResourceOf?.Invoke(key) is int mapped)
        {
            return mapped;
        }

        // A plain number names the resource of that id.
        var n = 0;
        if (key.Length is > 0 and < 10)
        {
            foreach (var c in key)
            {
                if (c is < '0' or > '9')
                {
                    return -1;
                }

                n = n * 10 + (c - '0');
            }

            return n < _schedule.Resources.Count && !_schedule.Resources[n].IsRemoved ? n : -1;
        }

        return -1;
    }

    private void AddResources(IReadOnlyList<SourceResource> resources)
    {
        foreach (var r in resources)
        {
            if (_resources.ContainsKey(r.Id))
            {
                continue;
            }

            var added = _schedule.AddResource(r.Name, r.Calendar);
            added.Tag = r.Tag;
            MapResource(r.Id, added.Id);
        }
    }

    private void Grow(int id)
    {
        if (id < _keyOf.Length)
        {
            return;
        }

        var size = Math.Max(id + 1, _keyOf.Length * 2);
        Array.Resize(ref _keyOf, size);
        Array.Resize(ref _sourceOf, size);
        Array.Resize(ref _origin, size);
    }

    private bool Live(int id) => (uint)id < (uint)_schedule.Events.Count && !_schedule.Events[id].IsRemoved;

    private static string Key(string source, string id) => source + "\u001f" + id;

    private static void Hold(List<Span> held, DateTime start, DateTime end)
    {
        // Merged with what touches it, kept in order.
        var i = 0;
        while (i < held.Count && held[i].End < start)
        {
            i++;
        }

        while (i < held.Count && held[i].Start <= end)
        {
            if (held[i].Start < start)
            {
                start = held[i].Start;
            }

            if (held[i].End > end)
            {
                end = held[i].End;
            }

            held.RemoveAt(i);
        }

        held.Insert(i, new Span(start, end));
    }

    // ---- letting go --------------------------------------------------------------------------------

    /// <summary>Past the cap: drops the time farthest from the screen (both sides alike) down to 80% of the cap.</summary>
    private void Evict()
    {
        if (_held < _options.MaxEvents || _timeline is not { } t)
        {
            return;
        }

        // Keep the screen and two screens each side; when they alone hold too much, the screen only.
        if (!Evict(t, _options.Margin + 1))
        {
            Evict(t, 0);
        }
    }

    private bool Evict(TimelineModel t, double margin)
    {
        var (keepFrom, keepTo) = Wanted(t, margin);
        var need = _held - (int)(_options.MaxEvents * 0.8);
        // How far (in days) each held event is from the kept time, counted by day; then the nearest distance that frees enough.
        var counts = new int[400];
        var events = _schedule.Events;
        var n = Math.Min(_keyOf.Length, events.Count);
        var days = _days.Length >= n ? _days : _days = new short[Math.Max(n, _days.Length * 2)];
        for (var id = 0; id < n; id++)
        {
            // Touched events are counted too (they are few) and kept below.
            var d = _keyOf[id] is null || events[id].IsRemoved ? (short)-1 : (short)Math.Min(counts.Length - 1, DaysAway(events[id], keepFrom, keepTo));
            days[id] = d;
            if (d >= 0)
            {
                counts[d]++;
            }
        }

        var freed = 0;
        var threshold = counts.Length;
        for (var d = counts.Length - 1; d >= 1 && freed < need; d--)
        {
            freed += counts[d];
            threshold = d;
        }

        if (threshold >= counts.Length || freed == 0)
        {
            return false;
        }

        var unload = new List<int>(freed);
        for (var id = 0; id < n; id++)
        {
            if (days[id] >= threshold && _keyOf[id] is { } key && !_touched.Contains(id))
            {
                var s = _sourceOf[id]!;
                _byKey.Remove(Key(s.Source.Id, key));
                _keyOf[id] = null;
                _sourceOf[id] = null;
                _origin[id] = null;
                s.Count--;
                _held--;
                unload.Add(id);
            }
        }

        // What is held now: the kept time and as many days beside it as were not dropped (less one, for events across the edge).
        var from = keepFrom.AddDays(-(threshold - 1));
        var to = keepTo.AddDays(threshold - 1);
        foreach (var s in _sources)
        {
            Clip(s.Held, from, to);
        }

        _jobs.Enqueue(new Job(null!, null, null) { Unload = unload });
        AskFrame();
        Held.Value = _held;
        return true;
    }

    private static int DaysAway(ScheduledEvent e, DateTime from, DateTime to)
    {
        if (e.End <= from)
        {
            return 1 + (int)((from - e.End).Ticks / TimeSpan.TicksPerDay);
        }

        if (e.Start >= to)
        {
            return 1 + (int)((e.Start - to).Ticks / TimeSpan.TicksPerDay);
        }

        return 0;
    }

    private static void Clip(List<Span> held, DateTime from, DateTime to)
    {
        for (var i = held.Count - 1; i >= 0; i--)
        {
            var h = held[i];
            var start = h.Start < from ? from : h.Start;
            var end = h.End > to ? to : h.End;
            if (end <= start)
            {
                held.RemoveAt(i);
            }
            else
            {
                held[i] = new Span(start, end);
            }
        }
    }

    /// <summary>Cancels a source's requests and unloads its events (except those the user changed).</summary>
    private void Drop(SourceState s)
    {
        foreach (var r in s.Inflight)
        {
            r.Cancel();
        }

        s.Inflight.Clear();
        s.Held.Clear();
        var unload = new List<int>();
        for (var id = 0; id < _sourceOf.Length; id++)
        {
            if (_sourceOf[id] == s && !_touched.Contains(id) && _keyOf[id] is { } key)
            {
                _byKey.Remove(Key(s.Source.Id, key));
                _keyOf[id] = null;
                _sourceOf[id] = null;
                _origin[id] = null;
                _held--;
                s.Count--;
                unload.Add(id);
            }
        }

        if (unload.Count > 0)
        {
            _schedule.BeginLoad();
            try
            {
                _schedule.Unload(unload);
            }
            finally
            {
                _schedule.EndLoad();
            }

            Held.Value = _held;
            _timeline?.Refresh();
        }
    }

    // ---- showing -----------------------------------------------------------------------------------

    private void Busy()
    {
        var busy = _jobs.Count > 0;
        foreach (var s in _sources)
        {
            busy |= s.Inflight.Count > 0;
        }

        if (busy != IsLoading.Peek())
        {
            IsLoading.Value = busy;
        }

        if (busy != _wasLoading)
        {
            _wasLoading = busy;
            _options.OnLoading?.Invoke(busy);
        }
    }

    /// <summary>The header's shimmer: the time in the rendered window that an enabled source does not hold yet.</summary>
    private void Bands()
    {
        if (!_options.Shimmer || _timeline is not { } t || t.Rendered.Peek().X1 <= 0)
        {
            return;
        }

        var (from, to) = t.RenderedTime;
        var text = "";
        var at = from;
        while (at < to)
        {
            // The next time some enabled source does not hold, and how long that lasts.
            var gapStart = to;
            foreach (var s in _sources)
            {
                if (!s.Enabled)
                {
                    continue;
                }

                var g = FirstGap(s.Held, at, to);
                if (g < gapStart)
                {
                    gapStart = g;
                }
            }

            if (gapStart >= to)
            {
                break;
            }

            // A band runs to where every enabled source holds the time again.
            var gapEnd = AllHeldFrom(gapStart, to);
            text += (text.Length == 0 ? "" : ";") + TimeText.Int((int)t.X(gapStart)) + "," + TimeText.Int((int)t.X(gapEnd));
            at = gapEnd > gapStart ? gapEnd : to;
        }

        SourcesJs.Shimmer(t.InstanceKey, text);
    }

    // Where, from `at`, every enabled source holds the time again.
    private DateTime AllHeldFrom(DateTime at, DateTime to)
    {
        var end = at;
        foreach (var s in _sources)
        {
            if (!s.Enabled)
            {
                continue;
            }

            var e = HeldFrom(s.Held, at, to);
            if (e > end)
            {
                end = e;
            }
        }

        return end > at ? end : to;
    }

    private static DateTime FirstGap(List<Span> held, DateTime at, DateTime to)
    {
        var moved = true;
        while (moved && at < to)
        {
            moved = false;
            foreach (var h in held)
            {
                if (h.Start <= at && h.End > at)
                {
                    at = h.End;
                    moved = true;
                }
            }
        }

        return at < to ? at : to;
    }

    // From a time that is not held: where the next held stretch begins (or `to`).
    private static DateTime HeldFrom(List<Span> held, DateTime at, DateTime to)
    {
        var next = to;
        foreach (var h in held)
        {
            if (h.Start > at && h.Start < next)
            {
                next = h.Start;
            }
            else if (h.Start <= at && h.End > at)
            {
                return at;
            }
        }

        return next;
    }

    private SourceState? Find(string id)
    {
        foreach (var s in _sources)
        {
            if (s.Source.Id == id)
            {
                return s;
            }
        }

        return null;
    }

    private readonly struct Span(DateTime start, DateTime end)
    {
        public DateTime Start { get; } = start;

        public DateTime End { get; } = end;
    }

    private sealed class SourceState(IEventSource source)
    {
        public IEventSource Source { get; } = source;

        public List<Span> Held { get; } = new();

        public List<Request> Inflight { get; } = new();

        public bool Enabled { get; set; } = true;

        public bool ResourcesAsked { get; set; }

        public int Count { get; set; }
    }

    private sealed class Request(SourceRange range, int number)
    {
        private readonly CancellationTokenSource _cts = new();

        public SourceRange Range { get; } = range;

        public int Number { get; } = number;

        public CancellationToken Token => _cts.Token;

        public bool Cancelled => _cts.IsCancellationRequested;

        public void Cancel() => _cts.Cancel();
    }

    private sealed class Job(SourceState state, Request? request, SourceResult? result)
    {
        public SourceState State { get; } = state;

        public Request? Request { get; } = request;

        public SourceResult? Result { get; } = result;

        public IReadOnlyList<SourceResource>? Resources { get; init; }

        public List<int>? Unload { get; init; }

        public int At { get; set; }
    }
}

/// <summary>0.7.0 part 2: one event to save (<see cref="SourceLoader.Changes"/>), by its source's id where it has one.</summary>
public sealed class SourceChange(int eventId, string? sourceId, string? key, string name, string resource, DateTime start, TimeSpan work, double percentDone)
{
    /// <summary>The engine's id.</summary>
    public int EventId { get; } = eventId;

    /// <summary>The source it came from; null for one made in the timeline.</summary>
    public string? SourceId { get; } = sourceId;

    /// <summary>The source's own id; null for one made in the timeline.</summary>
    public string? Key { get; } = key;

    public string Name { get; } = name;

    /// <summary>The resource's key in the source (or the resource's id as text).</summary>
    public string Resource { get; } = resource;

    public DateTime Start { get; } = start;

    public TimeSpan Work { get; } = work;

    public double PercentDone { get; } = percentDone;
}

/// <summary>0.7.0 part 2: what to save, by the sources' ids (<see cref="SourceLoader.Changes"/>).</summary>
public sealed class SourceChanges(IReadOnlyList<SourceChange> added, IReadOnlyList<SourceChange> updated, IReadOnlyList<SourceChange> removed)
{
    public IReadOnlyList<SourceChange> Added { get; } = added;

    public IReadOnlyList<SourceChange> Updated { get; } = updated;

    public IReadOnlyList<SourceChange> Removed { get; } = removed;

    public bool IsEmpty => Added.Count + Updated.Count + Removed.Count == 0;

    /// <summary>
    /// The save request the server sample takes (<c>POST /events/save</c>): <c>added</c> (with the engine's id as
    /// <c>clientId</c>), <c>updated</c> and <c>removed</c> (the sources' ids).
    /// </summary>
    public string ToJson()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("{\"added\":[");
        Events(sb, Added, client: true);
        sb.Append("],\"updated\":[");
        Events(sb, Updated, client: false);
        sb.Append("],\"removed\":[");
        for (var i = 0; i < Removed.Count; i++)
        {
            sb.Append(i == 0 ? "" : ",");
            Json.String(sb, Removed[i].Key ?? "");
        }

        sb.Append("]}");
        return sb.ToString();
    }

    private static void Events(System.Text.StringBuilder sb, IReadOnlyList<SourceChange> list, bool client)
    {
        for (var i = 0; i < list.Count; i++)
        {
            var c = list[i];
            sb.Append(i == 0 ? "{" : ",{");
            if (client)
            {
                sb.Append("\"clientId\":").Append(TimeText.Int(c.EventId));
            }
            else
            {
                sb.Append("\"id\":");
                Json.String(sb, c.Key ?? "");
            }

            sb.Append(",\"name\":");
            Json.String(sb, c.Name);
            sb.Append(",\"resource\":");
            Json.String(sb, c.Resource);
            sb.Append(",\"start\":\"").Append(Json.Iso(c.Start)).Append("\",\"workHours\":").Append(TimeText.Num(c.Work.TotalHours, 2));
            if (c.PercentDone > 0)
            {
                sb.Append(",\"percentDone\":").Append(TimeText.Num(c.PercentDone, 2));
            }

            sb.Append('}');
        }
    }
}
