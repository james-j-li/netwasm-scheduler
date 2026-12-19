namespace Scheduling.Assistant;

/// <summary>
/// 0.9.0: what happened to each event since a revision or a time: it listens to <see cref="Schedule.Changed"/> and keeps, per
/// change, the event's place before and after (bounded: the oldest half goes past <see cref="Capacity"/> entries).
/// </summary>
internal sealed class ChangeJournal : IDisposable
{
    internal const int Capacity = 100_000;

    private readonly Schedule _schedule;
    private readonly Func<DateTime> _now;
    private EventState?[] _known;
    private readonly List<Entry> _entries = new();
    private bool _disposed;

    private readonly struct Entry
    {
        public Entry(long revision, DateTime time, int id, EventState? before, EventState? after)
        {
            Revision = revision;
            Time = time;
            Id = id;
            Before = before;
            After = after;
        }

        public long Revision { get; }

        public DateTime Time { get; }

        public int Id { get; }

        public EventState? Before { get; }

        public EventState? After { get; }
    }

    public ChangeJournal(Schedule schedule, Func<DateTime> now)
    {
        _schedule = schedule;
        _now = now;
        _known = new EventState?[schedule.Events.Count];
        foreach (var e in schedule.Events)
        {
            if (!e.IsRemoved)
            {
                _known[e.Id] = EventState.Of(e);
            }
        }

        schedule.Changed += OnChanged;
    }

    /// <summary>0.9.2: stops listening to the schedule (what it has recorded is kept); calling it again does nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _schedule.Changed -= OnChanged;
    }

    public bool IsDisposed => _disposed;

    private void OnChanged(ChangeSet set)
    {
        var events = _schedule.Events;
        if (_known.Length < events.Count)
        {
            Array.Resize(ref _known, Math.Max(events.Count, _known.Length * 2));
        }

        // Loaded data is not a change a person made.
        if (set.IsLoad)
        {
            foreach (var id in set.EventsAdded.Concat(set.EventsUpdated).Concat(set.EventsRemoved))
            {
                _known[id] = events[id].IsRemoved ? null : EventState.Of(events[id]);
            }

            return;
        }

        var time = _now();
        void Note(int id)
        {
            var before = _known[id];
            EventState? after = events[id].IsRemoved ? null : EventState.Of(events[id]);
            if (before is null && after is null)
            {
                return;
            }

            if (before is { } b && after is { } a && b.Start == a.Start && b.End == a.End && b.ResourceId == a.ResourceId && ReferenceEquals(b.Name, a.Name))
            {
                return;
            }

            _entries.Add(new Entry(set.Revision, time, id, before, after));
            _known[id] = after;
        }

        foreach (var id in set.EventsAdded)
        {
            Note(id);
        }

        foreach (var id in set.EventsUpdated)
        {
            Note(id);
        }

        foreach (var id in set.EventsRemoved)
        {
            Note(id);
        }

        if (_entries.Count > Capacity)
        {
            _entries.RemoveRange(0, _entries.Count / 2);
        }
    }

    /// <summary>One change per event after <paramref name="revision"/> (or at or after <paramref name="time"/>), by start.</summary>
    public List<EventChange> Since(long revision, DateTime? time)
    {
        var first = new Dictionary<int, (EventState? Before, EventState? After)>();
        var order = new List<int>();
        foreach (var x in _entries)
        {
            if (x.Revision <= revision || (time is DateTime t && x.Time < t))
            {
                continue;
            }

            if (first.TryGetValue(x.Id, out var seen))
            {
                first[x.Id] = (seen.Before, x.After);
            }
            else
            {
                first[x.Id] = (x.Before, x.After);
                order.Add(x.Id);
            }
        }

        var list = new List<EventChange>();
        foreach (var id in order)
        {
            var (before, after) = first[id];
            var kinds = ChangeKinds.None;
            if (before is null && after is not null)
            {
                kinds = ChangeKinds.Created;
            }
            else if (before is not null && after is null)
            {
                kinds = ChangeKinds.Removed;
            }
            else if (before is { } b && after is { } a)
            {
                if (a.Start != b.Start)
                {
                    kinds |= ChangeKinds.Moved;
                }

                if (a.End - a.Start != b.End - b.Start)
                {
                    kinds |= ChangeKinds.Resized;
                }

                if (a.ResourceId != b.ResourceId)
                {
                    kinds |= ChangeKinds.Reassigned;
                }

                if (a.Name != b.Name)
                {
                    kinds |= ChangeKinds.Renamed;
                }
            }

            if (kinds != ChangeKinds.None)
            {
                list.Add(new EventChange(id, (after ?? before)!.Value.Name, kinds, before, after));
            }
        }

        list.Sort((x, y) =>
        {
            var c = (x.After ?? x.Before)!.Value.Start.CompareTo((y.After ?? y.Before)!.Value.Start);
            return c != 0 ? c : x.EventId.CompareTo(y.EventId);
        });
        return list;
    }
}
