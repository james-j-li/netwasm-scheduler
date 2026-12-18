using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// What one edit (or one batch of edits, <see cref="EditHistory.Batch(string)"/>) changed in a
/// <see cref="Schedule"/>, raised by <see cref="Schedule.Changed"/>. The net effect: an event added and
/// removed again inside one batch is in neither list. Undo and redo raise the set of what they changed.
/// </summary>
/// <remarks>
/// <para>To keep a copy of the schedule in step (a server, another view), apply each set in order: add
/// the events in <see cref="EventsAdded"/> (an id below the copy's count is one that an undo brought back),
/// remove <see cref="EventsRemoved"/>, copy the inputs (resource, work, constraint and its date, deadline, pin,
/// name, percent done) of <see cref="EventsUpdated"/>, and do the same for the dependencies (lag and type); scheduling the copy then gives the
/// same starts and ends.</para>
/// <para><see cref="EventsUpdated"/> also holds the events the engine rescheduled as a consequence: their
/// inputs are unchanged, but their start, end, lane, overlap or critical flag moved.</para>
/// </remarks>
public sealed class ChangeSet
{
    internal ChangeSet(
        long revision,
        IReadOnlyList<int> eventsAdded,
        IReadOnlyList<int> eventsRemoved,
        IReadOnlyList<int> eventsUpdated,
        IReadOnlyList<(int From, int To)> dependenciesAdded,
        IReadOnlyList<(int From, int To)> dependenciesRemoved,
        IReadOnlyList<(int From, int To)> dependenciesUpdated)
    {
        Revision = revision;
        EventsAdded = eventsAdded;
        EventsRemoved = eventsRemoved;
        EventsUpdated = eventsUpdated;
        DependenciesAdded = dependenciesAdded;
        DependenciesRemoved = dependenciesRemoved;
        DependenciesUpdated = dependenciesUpdated;
    }

    /// <summary>The schedule's <see cref="Schedule.Revision"/> after this change: goes up with every edit.</summary>
    public long Revision { get; }

    /// <summary>Events that are live now and were not before (new ones, and removed ones an undo brought back), by id.</summary>
    public IReadOnlyList<int> EventsAdded { get; }

    /// <summary>Events that were live before and are removed now, by id.</summary>
    public IReadOnlyList<int> EventsRemoved { get; }

    /// <summary>Live events whose inputs changed, or that the engine rescheduled because of the edit, by id.</summary>
    public IReadOnlyList<int> EventsUpdated { get; }

    public IReadOnlyList<(int From, int To)> DependenciesAdded { get; }

    public IReadOnlyList<(int From, int To)> DependenciesRemoved { get; }

    /// <summary>Dependencies whose lag or type changed.</summary>
    public IReadOnlyList<(int From, int To)> DependenciesUpdated { get; }

    /// <summary>0.7.0 part 2: raised while <see cref="Schedule.IsLoading"/>: data loaded or dropped by a loader, not an edit to save.</summary>
    public bool IsLoad { get; internal set; }

    /// <summary>0.7.0 part 2: the outside ids at the time of the change (<see cref="Schedule.EventKeys"/>), or null.</summary>
    public IEventKeys? Keys { get; internal set; }

    /// <summary>
    /// 0.7.0 part 2: an event's own id where it came from (an event source's id), or null for an event made here. Also for
    /// <see cref="EventsRemoved"/>: a loader keeps the ids of removed events until they are saved.
    /// </summary>
    public string? KeyOf(int eventId) => Keys?.KeyOf(eventId);

    /// <summary>0.7.0 part 2: which source an event came from (its id), or null.</summary>
    public string? SourceOf(int eventId) => Keys?.SourceOf(eventId);

    public bool IsEmpty =>
        EventsAdded.Count + EventsRemoved.Count + EventsUpdated.Count
        + DependenciesAdded.Count + DependenciesRemoved.Count + DependenciesUpdated.Count == 0;
}

/// <summary>
/// 0.7.0 part 2: the outside ids of events that came from elsewhere, such as an event source (see <see cref="Schedule.EventKeys"/>).
/// </summary>
public interface IEventKeys
{
    /// <summary>The event's id where it came from, or null for an event made here.</summary>
    string? KeyOf(int eventId);

    /// <summary>The id of the source it came from, or null.</summary>
    string? SourceOf(int eventId);
}

/// <summary>0.9.2: outside ids from more than one holder (a loader, a series set, an import), asked in order.</summary>
public static class EventKeys
{
    /// <summary>
    /// <paramref name="first"/>, then <paramref name="then"/> for the events it does not know; <paramref name="first"/> alone
    /// when there is nothing before it. Use it to set <see cref="Schedule.EventKeys"/> without losing the holder already there.
    /// </summary>
    public static IEventKeys Chain(IEventKeys first, IEventKeys? then) =>
        first is null ? throw new ArgumentNullException(nameof(first)) : then is null || ReferenceEquals(then, first) ? first : new Chained(first, then);

    private sealed class Chained(IEventKeys first, IEventKeys then) : IEventKeys
    {
        public string? KeyOf(int eventId) => first.KeyOf(eventId) ?? then.KeyOf(eventId);

        public string? SourceOf(int eventId) => first.SourceOf(eventId) ?? then.SourceOf(eventId);
    }
}

/// <summary>
/// Collects what an edit touches, with the state each thing had when it was first touched, and works out
/// the net change at the end. Exists only while someone listens to <see cref="Schedule.Changed"/>.
/// </summary>
internal sealed class ChangeTracker
{
    private readonly Dictionary<int, bool> _events = new();
    private readonly Dictionary<(int From, int To), Dependency?> _dependencies = new();

    /// <summary>The first time an event is touched: whether it was live then.</summary>
    public void Event(int id, bool wasLive)
    {
        if (!_events.ContainsKey(id))
        {
            _events.Add(id, wasLive);
        }
    }

    /// <summary>The first time a dependency is touched: it as it was then (its lag and type), or null if there was none.</summary>
    public void Dependency(int from, int to, Dependency? before)
    {
        if (!_dependencies.ContainsKey((from, to)))
        {
            _dependencies.Add((from, to), before);
        }
    }

    public ChangeSet Build(Schedule schedule, long revision)
    {
        var added = new List<int>();
        var removed = new List<int>();
        var updated = new List<int>();
        foreach (var pair in _events)
        {
            var live = !schedule.Events[pair.Key].IsRemoved;
            if (pair.Value && live)
            {
                updated.Add(pair.Key);
            }
            else if (live)
            {
                added.Add(pair.Key);
            }
            else if (pair.Value)
            {
                removed.Add(pair.Key);
            }
        }

        var depAdded = new List<(int, int)>();
        var depRemoved = new List<(int, int)>();
        var depUpdated = new List<(int, int)>();
        foreach (var pair in _dependencies)
        {
            var now = schedule.DependencyOf(pair.Key.From, pair.Key.To);
            if (pair.Value is null && now is not null)
            {
                depAdded.Add(pair.Key);
            }
            else if (pair.Value is { } was && now is { } d)
            {
                if (was.Lag != d.Lag || was.Type != d.Type)
                {
                    depUpdated.Add(pair.Key);
                }
            }
            else if (pair.Value is not null)
            {
                depRemoved.Add(pair.Key);
            }
        }

        Sorting.Ints(added);
        Sorting.Ints(removed);
        Sorting.Ints(updated);
        Sorting.Pairs(depAdded);
        Sorting.Pairs(depRemoved);
        Sorting.Pairs(depUpdated);
        return new ChangeSet(revision, added, removed, updated, depAdded, depRemoved, depUpdated);
    }
}
