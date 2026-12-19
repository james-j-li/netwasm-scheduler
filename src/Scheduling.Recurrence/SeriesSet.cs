using System;
using System.Collections.Generic;

namespace Scheduling.Recurrence;

/// <summary>0.7.0 part 3: what an edit of one occurrence applies to.</summary>
public enum RecurringEditChoice
{
    /// <summary>Only this occurrence: it becomes an exception of the series.</summary>
    ThisOne,

    /// <summary>This occurrence and every later one: the series is split here, the edit applies to the new part.</summary>
    ThisAndFollowing,

    /// <summary>Every occurrence: the series itself changes.</summary>
    All,
}

/// <summary>0.7.0 part 3: what the user did to an occurrence.</summary>
public enum RecurringEditKind
{
    Move,
    Resize,
    Rename,
    Delete,
}

/// <summary>
/// 0.7.0 part 3: <see cref="SeriesSetOptions.OnRecurringEdit"/>: the user changed one occurrence of a series (the edit shows
/// already). Answer with <see cref="Apply"/> (now or later, from a dialog) or <see cref="Cancel"/>, which takes the edit back.
/// Each choice is one undo step with the edit.
/// </summary>
public sealed class RecurringEditArgs
{
    private readonly Action<RecurringEditChoice> _apply;
    private readonly Action _cancel;

    internal RecurringEditArgs(RecurringSeries series, DateTime date, int eventId, RecurringEditKind kind, Action<RecurringEditChoice> apply, Action cancel)
    {
        Series = series;
        OccurrenceDate = date;
        EventId = eventId;
        Kind = kind;
        _apply = apply;
        _cancel = cancel;
    }

    public RecurringSeries Series { get; }

    /// <summary>Which occurrence (the start the rule gives it).</summary>
    public DateTime OccurrenceDate { get; }

    public int EventId { get; }

    public RecurringEditKind Kind { get; }

    /// <summary>The choices that make sense here (all three, less "this and following" on the first occurrence).</summary>
    public IReadOnlyList<RecurringEditChoice> Choices { get; internal set; } = Array.Empty<RecurringEditChoice>();

    /// <summary>Whether <see cref="Apply"/> or <see cref="Cancel"/> was called.</summary>
    public bool Answered { get; private set; }

    public void Apply(RecurringEditChoice choice)
    {
        if (!Answered)
        {
            Answered = true;
            _apply(choice);
        }
    }

    public void Cancel()
    {
        if (!Answered)
        {
            Answered = true;
            _cancel();
        }
    }
}

/// <summary>0.7.0 part 3: how a <see cref="SeriesSet"/> holds occurrences and asks about edits.</summary>
public sealed class SeriesSetOptions
{
    /// <summary>How much beyond the range asked for (<see cref="SeriesSet.ShowRange"/>) to expand, in lengths of that range each side (1 by default).</summary>
    public double Margin { get; init; } = 1;

    /// <summary>
    /// The user changed an occurrence: ask which ones the edit is for. Without it, an edit applies to this occurrence only (it
    /// becomes an exception).
    /// </summary>
    public Action<RecurringEditArgs>? OnRecurringEdit { get; init; }
}

/// <summary>
/// 0.7.0 part 3: repeating events in a <see cref="Schedule"/>. Holds series (<see cref="AddSeries"/>) and puts their occurrences
/// into the schedule only for the time asked for (<see cref="ShowRange"/>, which a timeline calls as it scrolls) plus a margin;
/// occurrences far away are let go, so a rule that never ends costs only what is near the screen. Each occurrence is a normal
/// event (<see cref="ScheduledEvent.SeriesId"/>, <see cref="ScheduledEvent.OccurrenceDate"/>) placed at its own time ("start no
/// earlier than"), on its row, with conflicts, load and links like any other. An edit of an occurrence through the
/// <see cref="EditHistory"/> asks <see cref="SeriesSetOptions.OnRecurringEdit"/> for this one, this and following, or all.
/// </summary>
public sealed class SeriesSet : IEventKeys, IDisposable
{
    private readonly Schedule _schedule;
    private readonly EditHistory? _history;
    private readonly SeriesSetOptions _options;
    private readonly List<RecurringSeries> _series = new();
    private readonly Dictionary<string, RecurringSeries> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, DateTime), int> _loaded = new();
    private readonly Dictionary<int, Expected> _expected = new();
    private readonly HashSet<int> _kept = new();
    private readonly HashSet<int> _named = new();
    // What ShowRange holds of each series ([From, To): every occurrence there is held or accounted for), its pieces still to
    // expand, and each series' held dates in order (rebuilt after an edit).
    private readonly Dictionary<string, (DateTime From, DateTime To)> _cover = new(StringComparer.Ordinal);
    private readonly Queue<(string Series, DateTime From, DateTime To)> _jobs = new();
    private readonly List<(string, DateTime, DateTime)> _back = new();
    private readonly Dictionary<string, List<DateTime>> _dates = new(StringComparer.Ordinal);
    private bool _datesDirty = true;
    private bool _dropPending;
    private int _dropAt;
    private readonly List<string> _dropOrder = new();
    private bool _haveWindow;
    private DateTime _w1From, _w1To;
    private readonly Dictionary<string, RecurringSeries> _saved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _removedAt = new(StringComparer.Ordinal);
    // Occurrences the user deleted: an undo may bring the event back, so the date is not loaded again meanwhile.
    private readonly Dictionary<(string, DateTime), (int Id, Expected Was, bool ByUser, Dependency[]? Links)> _gone = new();
    private readonly HashSet<int> _rows = new();
    private readonly IEventKeys? _previousKeys;
    private DateTime _from, _to;
    private bool _haveRange;
    private bool _busy;
    private RecurringEditArgs? _pending;
    private Action<ChangeSet>? _onChanged;
    private bool _disposed;

    public SeriesSet(Schedule schedule, EditHistory? history = null, SeriesSetOptions? options = null)
    {
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _history = history;
        _options = options ?? new SeriesSetOptions();
        _previousKeys = schedule.EventKeys;
        schedule.EventKeys = this;
        if (history is not null)
        {
            history.StepRecorded += Scan;

            // An undo that brings back a deleted occurrence: held again at once.
            _onChanged = _ =>
            {
                if (!_busy)
                {
                    Reclaim();
                }
            };
            schedule.Changed += _onChanged;
        }
    }

    /// <summary>
    /// 0.9.2: lets go of the schedule and the history: no longer listens to <see cref="Schedule.Changed"/> or
    /// <see cref="EditHistory.StepRecorded"/>, drops the work still queued, and gives <see cref="Schedule.EventKeys"/> back to
    /// the holder before it (when this set is still the holder). The occurrences already held stay in the schedule as plain
    /// events. <see cref="ShowRange(DateTime, DateTime, double)"/> and <see cref="ContinueShowing"/> do nothing after it.
    /// Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_history is not null)
        {
            _history.StepRecorded -= Scan;
        }

        if (_onChanged is not null)
        {
            _schedule.Changed -= _onChanged;
            _onChanged = null;
        }

        _jobs.Clear();
        _dropPending = false;
        _pending = null;
        if (ReferenceEquals(_schedule.EventKeys, this))
        {
            _schedule.EventKeys = _previousKeys;
        }
    }

    /// <summary>Whether <see cref="Dispose"/> has been called.</summary>
    public bool IsDisposed => _disposed;

    /// <summary>Rows (resource ids) whose events this set added, moved or dropped: a timeline refreshes them (<c>TimelineModel.Refresh</c>).</summary>
    public event Action<IReadOnlyCollection<int>>? RowsChanged;

    /// <summary>The series, in the order they were added.</summary>
    public IReadOnlyList<RecurringSeries> Series => _series;

    /// <summary>Occurrences held in the schedule now.</summary>
    public int Held => _loaded.Count;

    /// <summary>The series with this id, or null.</summary>
    public RecurringSeries? Find(string id) => _byId.TryGetValue(id, out var s) ? s : null;

    /// <summary>The series an event is an occurrence of, or null.</summary>
    public RecurringSeries? SeriesOf(int eventId) =>
        (uint)eventId < (uint)_schedule.Events.Count && _schedule.Events[eventId].SeriesId is { } id ? Find(id) : null;

    /// <summary>The occurrence an event is, or null.</summary>
    public Occurrence? OccurrenceOf(int eventId) =>
        SeriesOf(eventId) is { } s && _schedule.Events[eventId].OccurrenceDate is DateTime d ? s.OccurrenceAt(d) : null;

    /// <summary>Every series' occurrences in the range (computed, whether or not they are held), by start.</summary>
    public List<Occurrence> OccurrencesIn(DateTime from, DateTime to)
    {
        var list = new List<Occurrence>();
        foreach (var s in _series)
        {
            list.AddRange(s.OccurrencesIn(from, to));
        }

        list.Sort((a, b) => a.Start.CompareTo(b.Start));
        return list;
    }

    /// <summary>The event that holds an occurrence now, or -1 when it is not held.</summary>
    public int EventOf(string seriesId, DateTime date) => _loaded.TryGetValue((seriesId, date), out var id) ? id : -1;

    // ---- the series -------------------------------------------------------------------------------------

    /// <summary>Adds a series (one undo step when the set has a history) and holds its occurrences in the range shown.</summary>
    public RecurringSeries AddSeries(RecurringSeries series)
    {
        if (series is null)
        {
            throw new ArgumentNullException(nameof(series));
        }

        if (_byId.ContainsKey(series.Id))
        {
            throw new ArgumentException("There is already a series “" + series.Id + "”.", nameof(series));
        }

        Change("Add “" + series.Name + "”", new[] { ((RecurringSeries?)null, (RecurringSeries?)series) }, null);
        return series;
    }

    /// <summary>Replaces the series with the same id (one undo step); its occurrences follow.</summary>
    public void UpdateSeries(RecurringSeries series)
    {
        if (series is null || !_byId.TryGetValue(series.Id, out var was))
        {
            throw new ArgumentException("No such series.", nameof(series));
        }

        Change("Change “" + series.Name + "”", new[] { ((RecurringSeries?)was, (RecurringSeries?)series) }, null);
    }

    /// <summary>Removes a series and its occurrences (one undo step).</summary>
    public bool RemoveSeries(string id)
    {
        if (!_byId.TryGetValue(id, out var was))
        {
            return false;
        }

        Change("Remove “" + was.Name + "”", new[] { ((RecurringSeries?)was, (RecurringSeries?)null) }, null);
        return true;
    }

    /// <summary>
    /// Turns an occurrence into a normal event: it leaves the series (an exception there) and stays where it is, as an event of
    /// its own (one undo step).
    /// </summary>
    public bool Detach(int eventId)
    {
        if (SeriesOf(eventId) is not { } s || _schedule.Events[eventId].OccurrenceDate is not DateTime date)
        {
            return false;
        }

        var after = s.WithException(date);
        var e = _schedule.Events[eventId];
        Change("Detach “" + e.Name + "”", new[] { ((RecurringSeries?)s, (RecurringSeries?)after) }, null, detach: (eventId, s.Id, date));
        return true;
    }

    // ---- from a store, and back -----------------------------------------------------------------------

    /// <summary>
    /// Raised for each series added (before null), changed or removed (after null): by the methods above, an answer to
    /// <see cref="SeriesSetOptions.OnRecurringEdit"/>, an undo or a redo, or <see cref="LoadSeries"/>.
    /// </summary>
    public event Action<RecurringSeries?, RecurringSeries?>? SeriesChanged;

    /// <summary>
    /// A series as a store has it (an event source, a file): added, or put in place of the set's copy when that has no change
    /// to save; no undo step, and nothing to save (<see cref="Changes"/>). False when the set's copy was changed or removed
    /// here and not saved yet: it is kept.
    /// </summary>
    public bool LoadSeries(RecurringSeries series)
    {
        if (series is null)
        {
            throw new ArgumentNullException(nameof(series));
        }

        _saved.TryGetValue(series.Id, out var saved);
        if (_byId.TryGetValue(series.Id, out var was))
        {
            if (!ReferenceEquals(saved, was))
            {
                return false;
            }

            if (!was.SameAs(series))
            {
                Change("", new[] { ((RecurringSeries?)was, (RecurringSeries?)series) }, null, record: false);
                _saved[series.Id] = series;
            }

            return true;
        }

        if (saved is not null)
        {
            return false;
        }

        Change("", new[] { ((RecurringSeries?)null, (RecurringSeries?)series) }, null, record: false);
        _saved[series.Id] = series;
        return true;
    }

    /// <summary>What changed since the series were loaded (<see cref="LoadSeries"/>) or last saved (<see cref="MarkSaved"/>).</summary>
    public SeriesChanges Changes()
    {
        var added = new List<RecurringSeries>();
        var updated = new List<RecurringSeries>();
        var removed = new List<string>();
        foreach (var s in _series)
        {
            if (!_saved.TryGetValue(s.Id, out var saved))
            {
                added.Add(s);
            }
            else if (!saved.SameAs(s))
            {
                updated.Add(s);
            }
        }

        foreach (var p in _saved)
        {
            if (!_byId.ContainsKey(p.Key))
            {
                removed.Add(p.Key);
            }
        }

        removed.Sort(StringComparer.Ordinal);
        return new SeriesChanges(added, updated, removed);
    }

    /// <summary>The changes were saved: the series as they are now are what the store has.</summary>
    public void MarkSaved()
    {
        _saved.Clear();
        foreach (var s in _series)
        {
            _saved[s.Id] = s;
        }
    }

    // ---- what is held -----------------------------------------------------------------------------------

    /// <summary>
    /// Holds the occurrences that start in [<paramref name="from"/>, <paramref name="to"/>) and a margin
    /// (<see cref="SeriesSetOptions.Margin"/>), and lets go of those farther than twice the margin (unless they were edited or
    /// are linked). A timeline calls it as it scrolls (Scheduling.Sources' <c>SeriesTimeline</c>).
    /// </summary>
    public void ShowRange(DateTime from, DateTime to) => ShowRange(from, to, 0);

    /// <summary>
    /// <see cref="ShowRange(DateTime, DateTime)"/> a piece at a time: at most about <paramref name="budgetMs"/> milliseconds of
    /// work now (0: all of it), the rest with <see cref="ContinueShowing"/>; true when it is all done. Only the time newly in
    /// the margin is expanded, and nothing at all while the screen stays well inside what is held.
    /// </summary>
    public bool ShowRange(DateTime from, DateTime to, double budgetMs)
    {
        if (_disposed)
        {
            return true;
        }

        if (to <= from)
        {
            return _jobs.Count == 0;
        }

        _from = from;
        _to = to;
        _haveRange = true;

        // Still well inside what is held (half a margin to spare each side), and that not more than twice what this range would
        // hold: nothing new to expand.
        var pad = TimeSpan.FromTicks((long)((to - from).Ticks * Math.Max(0, _options.Margin) / 2));
        if (_haveWindow && Sub(from, pad) >= _w1From && Add(to, pad) <= _w1To && (_w1To - _w1From).Ticks <= (to - from).Ticks * (1 + 2 * Math.Max(0, _options.Margin)) * 2)
        {
            return ContinueShowing(budgetMs);
        }

        var (lf, lt) = Window(1);
        _w1From = lf;
        _w1To = lt;
        _haveWindow = true;
        _jobs.Clear();
        var mid = from + TimeSpan.FromTicks((to - from).Ticks / 2);
        foreach (var x in _series)
        {
            if (!_cover.TryGetValue(x.Id, out var c) || c.To <= lf || c.From >= lt || c.From >= c.To)
            {
                // Nothing of it held here: from the middle of the screen out.
                _cover[x.Id] = (mid, mid);
                _jobs.Enqueue((x.Id, mid, lt));
                _back.Add((x.Id, lf, mid));
                continue;
            }

            if (c.To < lt)
            {
                _jobs.Enqueue((x.Id, c.To, lt));
            }

            if (c.From > lf)
            {
                _back.Add((x.Id, lf, c.From));
            }
        }

        // Forward pieces first (the way a scroll usually goes), then the ones behind.
        foreach (var b in _back)
        {
            _jobs.Enqueue(b);
        }

        _back.Clear();

        // A pass that has begun goes on (each series is measured against the window of the moment).
        if (!_dropPending)
        {
            _dropPending = true;
            _dropAt = 0;
        }
        return ContinueShowing(budgetMs);
    }

    /// <summary>Whether <see cref="ShowRange(DateTime, DateTime, double)"/> has work left for <see cref="ContinueShowing"/>.</summary>
    public bool IsShowing => _jobs.Count > 0 || _dropPending;

    /// <summary>Goes on with the work <see cref="ShowRange(DateTime, DateTime, double)"/> left: true when it is all done.</summary>
    public bool ContinueShowing(double budgetMs)
    {
        if (_disposed || (_jobs.Count == 0 && !_dropPending))
        {
            return true;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var budget = budgetMs <= 0 ? long.MaxValue : (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000);
        var changed = new HashSet<int>();
        var placed = new List<int>();
        var wasBusy = _busy;
        _busy = true;
        _schedule.BeginLoad();
        try
        {
            Reclaim();
            if (_dropPending)
            {
                // A series at a time, within half the budget (the other half expands), so that neither waits on the other.
                _dropPending = !DropFar(changed, started, budget == long.MaxValue ? budget : budget / 2);
            }

            while (_jobs.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - started < budget)
            {
                var (id, from, to) = _jobs.Dequeue();
                if (Find(id) is not { } x || !_cover.TryGetValue(id, out var c))
                {
                    continue;
                }

                foreach (var o in x.OccurrencesIn(from, to))
                {
                    Load(x, o, placed, changed);
                }

                // The piece joins what is held of the series (it was planned next to it).
                _cover[id] = (from < c.From ? from : c.From, to > c.To ? to : c.To);
            }

            if (placed.Count > 0)
            {
                changed.UnionWith(_schedule.Reschedule(placed));
            }
        }
        finally
        {
            _schedule.EndLoad();
            _busy = wasBusy;
        }

        if (_rows.Count > 0)
        {
            var rows = new List<int>(_rows);
            _rows.Clear();
            RowsChanged?.Invoke(rows);
        }

        return _jobs.Count == 0 && !_dropPending;
    }

    // Lets go of what is farther than twice the margin (never what is kept), from each series' ends; a series at a time
    // until the budget is spent (true when every series was seen).
    private const int DropPiece = 400;

    private bool DropFar(HashSet<int> changed, long started, long budget)
    {
        var (kf, kt) = Window(2);
        if (_datesDirty)
        {
            _dates.Clear();
            foreach (var k in _loaded.Keys)
            {
                AddDate(k.Item1, k.Item2);
            }

            _datesDirty = false;
            _dropAt = 0;
        }

        if (_dropAt == 0)
        {
            _dropOrder.Clear();
            _dropOrder.AddRange(_dates.Keys);
        }

        var unload = new List<int>();
        for (; _dropAt < _dropOrder.Count; _dropAt++)
        {
            // 0.9.1: the unload after the loop costs more than finding what to drop, so a piece is also kept to a few hundred.
            if (unload.Count > 0 && (unload.Count >= DropPiece || System.Diagnostics.Stopwatch.GetTimestamp() - started >= budget))
            {
                break;
            }

            if (!_dates.TryGetValue(_dropOrder[_dropAt], out var list))
            {
                continue;
            }

            var p = new KeyValuePair<string, List<DateTime>>(_dropOrder[_dropAt], list);
            var keep = 0;
            for (var i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if ((d < kf || d >= kt) && _loaded.TryGetValue((p.Key, d), out var id) && !Kept(id))
                {
                    var e = _schedule.Events[id];
                    _loaded.Remove((p.Key, d));
                    _expected.Remove(id);
                    if (!e.IsRemoved)
                    {
                        _rows.Add(e.ResourceId);
                        unload.Add(id);
                    }

                    continue;
                }

                list[keep++] = d;
            }

            list.RemoveRange(keep, list.Count - keep);
            if (_cover.TryGetValue(p.Key, out var c))
            {
                _cover[p.Key] = (c.From < kf ? kf : c.From, c.To > kt ? kt : c.To);
            }
        }

        if (unload.Count > 0)
        {
            changed.UnionWith(_schedule.Unload(unload));
        }

        if (_dropAt < _dropOrder.Count)
        {
            return false;
        }

        _dropAt = 0;
        return true;
    }

    private void AddDate(string series, DateTime date)
    {
        if (!_dates.TryGetValue(series, out var list))
        {
            _dates[series] = list = new List<DateTime>();
        }

        // Mostly at an end: a scroll adds after the last or before the first.
        if (list.Count == 0 || date > list[list.Count - 1])
        {
            list.Add(date);
            return;
        }

        var at = list.BinarySearch(date);
        if (at < 0)
        {
            list.Insert(~at, date);
        }
    }

    private (DateTime, DateTime) Window(double margins)
    {
        var pad = TimeSpan.FromTicks((long)((_to - _from).Ticks * Math.Max(0, _options.Margin) * margins));
        return (Sub(_from, pad), Add(_to, pad));
    }

    private static DateTime Sub(DateTime t, TimeSpan d) => t.Ticks - d.Ticks < DateTime.MinValue.Ticks ? DateTime.MinValue : t - d;

    private static DateTime Add(DateTime t, TimeSpan d) => t.Ticks + d.Ticks > DateTime.MaxValue.Ticks ? DateTime.MaxValue : t + d;

    /// <summary>
    /// Brings what is held in line with the series: occurrences of <paramref name="only"/> (all when null) that changed are
    /// updated in place (their events keep their ids, through <paramref name="map"/> when dates moved), those wanted and not held
    /// are added, those gone or far away dropped. Returns the events it changed.
    /// </summary>
    private HashSet<int> Sync(HashSet<string>? only, Func<string, DateTime, (string, DateTime)>? map)
    {
        var changed = new HashSet<int>();
        var wasBusy = _busy;
        _busy = true;
        _datesDirty = true;
        try
        {
            Reclaim();

            // Re-key held occurrences whose series or date moved (a split, a shift of all).
            if (map is not null)
            {
                var moves = new List<((string, DateTime) From, (string, DateTime) To, int Id)>();
                foreach (var p in _loaded)
                {
                    if (only is null || only.Contains(p.Key.Item1))
                    {
                        var to = map(p.Key.Item1, p.Key.Item2);
                        if (to != p.Key)
                        {
                            moves.Add((p.Key, to, p.Value));
                        }
                    }
                }

                foreach (var m in moves)
                {
                    _loaded.Remove(m.From);
                }

                // What was let go of moves with its series too.
                var goneMoves = new List<((string, DateTime) From, (string, DateTime) To)>();
                foreach (var g in _gone)
                {
                    if (only is null || only.Contains(g.Key.Item1))
                    {
                        var to = map(g.Key.Item1, g.Key.Item2);
                        if (to != g.Key)
                        {
                            goneMoves.Add((g.Key, to));
                        }
                    }
                }

                var goneValues = new List<(int, Expected, bool, Dependency[]?)>();
                foreach (var g in goneMoves)
                {
                    goneValues.Add(_gone[g.From]);
                    _gone.Remove(g.From);
                }

                for (var i = 0; i < goneMoves.Count; i++)
                {
                    var v = goneValues[i];
                    _gone[goneMoves[i].To] = (v.Item1, v.Item2 with { SeriesId = goneMoves[i].To.Item1, Date = goneMoves[i].To.Item2 }, v.Item3, v.Item4);
                }

                foreach (var m in moves)
                {
                    if (_loaded.ContainsKey(m.To))
                    {
                        Drop(m.Id, changed);
                        continue;
                    }

                    _loaded[m.To] = m.Id;
                    var x = _expected[m.Id];
                    _expected[m.Id] = x with { SeriesId = m.To.Item1, Date = m.To.Item2 };
                }
            }

            // Held ones: still there (updated in place), or gone.
            var held = new List<KeyValuePair<(string, DateTime), int>>(_loaded);
            var (keepFrom, keepTo) = _haveRange ? Window(2) : (DateTime.MinValue, DateTime.MaxValue);
            foreach (var p in held)
            {
                var id = p.Value;
                var e = _schedule.Events[id];
                if (e.IsRemoved)
                {
                    // Deleted by the user (an exception now) or by code: no longer held, but remembered for an undo.
                    _loaded.Remove(p.Key);
                    if (_expected.TryGetValue(id, out var was))
                    {
                        _gone[p.Key] = (id, was, true, null);
                    }

                    _expected.Remove(id);
                    continue;
                }

                if (only is not null && !only.Contains(p.Key.Item1))
                {
                    if (_haveRange && !Kept(id) && (e.Start >= keepTo || e.End < keepFrom))
                    {
                        Drop(id, changed);
                    }

                    continue;
                }

                var s = Find(p.Key.Item1);
                if (s is null || s.IsException(p.Key.Item2) || !s.Exists(p.Key.Item2))
                {
                    Drop(id, changed);
                    continue;
                }

                var o = s.OccurrenceAt(p.Key.Item2);
                if (_haveRange && !Kept(id) && !o.IsChanged && (o.Start >= keepTo || o.Start + o.Work < keepFrom))
                {
                    Drop(id, changed);
                    continue;
                }

                if (Place(id, o, changed))
                {
                    _rows.Add(e.ResourceId);
                }
            }

            // Wanted and not held.
            if (_haveRange)
            {
                var (from, to) = Window(1);
                var placed = new List<int>();
                _schedule.BeginLoad();
                try
                {
                    foreach (var s in _series)
                    {
                        if (only is not null && !only.Contains(s.Id))
                        {
                            continue;
                        }

                        foreach (var o in s.OccurrencesIn(from, to))
                        {
                            Load(s, o, placed, changed);
                        }

                        _cover[s.Id] = (from, to);
                    }

                    if (placed.Count > 0)
                    {
                        changed.UnionWith(_schedule.Reschedule(placed));
                    }
                }
                finally
                {
                    _schedule.EndLoad();
                }
            }
        }
        finally
        {
            _busy = wasBusy;
        }

        if (_rows.Count > 0)
        {
            var rows = new List<int>(_rows);
            _rows.Clear();
            RowsChanged?.Invoke(rows);
        }

        return changed;
    }

    private bool Off(Occurrence o)
    {
        var cal = _schedule.Resources[o.ResourceId].Calendar ?? _schedule.Calendar;
        return cal.NextWorkingInstant(o.Start) != o.Start;
    }

    // Holds one occurrence (inside BeginLoad): an event let go of while an undo step names it comes back; else a new one is
    // added (to `placed`, for one Reschedule). False when it was there already, or is not to be held.
    private bool Load(RecurringSeries s, Occurrence o, List<int> placed, HashSet<int> changed)
    {
        if (_gone.TryGetValue((s.Id, o.Date), out var gone) && !gone.ByUser && _schedule.Events[gone.Id].IsRemoved && !_expected.ContainsKey(gone.Id))
        {
            // Let go of by this set while an undo step names it: the same event comes back.
            _gone.Remove((s.Id, o.Date));
            changed.UnionWith(_schedule.RestoreEvent(gone.Id, gone.Links ?? Array.Empty<Dependency>()));
            _loaded[(s.Id, o.Date)] = gone.Id;
            _expected[gone.Id] = gone.Was;
            Place(gone.Id, o, changed);
            _rows.Add(o.ResourceId);
            _datesDirty = true;
            return true;
        }

        if (_loaded.ContainsKey((s.Id, o.Date)) || _gone.ContainsKey((s.Id, o.Date)) || (uint)o.ResourceId >= (uint)_schedule.Resources.Count || _schedule.Resources[o.ResourceId].IsRemoved)
        {
            return false;
        }

        if (s.SkipNonWorking && !o.IsChanged && Off(o))
        {
            return false;
        }

        var e = _schedule.AddLoaded(o.Name, o.ResourceId, o.Work, o.Start);
        e.SeriesId = s.Id;
        e.SeriesName = s.Name;
        e.OccurrenceDate = o.Date;
        _loaded[(s.Id, o.Date)] = e.Id;
        _expected[e.Id] = new Expected(s.Id, o.Date, o.Start, o.Work, o.Name, o.ResourceId, 0);
        placed.Add(e.Id);
        changed.Add(e.Id);
        _rows.Add(o.ResourceId);
        if (!_datesDirty)
        {
            AddDate(s.Id, o.Date);
        }

        return true;
    }

    // Edited by the user, linked, or held by an undo step: never let go of.
    private bool Kept(int id) => _kept.Contains(id) || _schedule.PredecessorsOf(id).Count > 0 || _schedule.SuccessorsOf(id).Count > 0;

    private void Drop(int id, HashSet<int> changed)
    {
        var e = _schedule.Events[id];
        if (_expected.TryGetValue(id, out var x))
        {
            _loaded.Remove((x.SeriesId, x.Date));
            _expected.Remove(id);
        }

        if (e.IsRemoved)
        {
            return;
        }

        _rows.Add(e.ResourceId);
        if (Kept(id))
        {
            // An undo step may name it: removed, its slot not given up, and brought back if its date is wanted again.
            var links = new List<Dependency>(_schedule.PredecessorsOf(id));
            links.AddRange(_schedule.SuccessorsOf(id));
            if (x.SeriesId is not null)
            {
                _gone[(x.SeriesId, x.Date)] = (id, x, false, links.ToArray());
            }

            changed.UnionWith(_schedule.RemoveEvent(id));
        }
        else
        {
            _schedule.BeginLoad();
            try
            {
                changed.UnionWith(_schedule.Unload(new[] { id }));
            }
            finally
            {
                _schedule.EndLoad();
            }
        }
    }

    // Puts a held event where its occurrence says; true when anything changed.
    private bool Place(int id, Occurrence o, HashSet<int> changed)
    {
        var e = _schedule.Events[id];
        var any = false;
        if (e.NotBefore != o.Start || e.ResourceId != o.ResourceId || e.Work != o.Work)
        {
            _rows.Add(e.ResourceId);
            changed.UnionWith(_schedule.Update(id, o.Start, o.ResourceId, o.Work));
            any = true;
        }

        if (e.Name != o.Name)
        {
            _schedule.Rename(id, o.Name);
            changed.Add(id);
            any = true;
        }

        e.SeriesId = o.Series.Id;
        e.SeriesName = o.Series.Name;
        e.OccurrenceDate = o.Date;
        _expected[id] = new Expected(o.Series.Id, o.Date, o.Start, o.Work, o.Name, o.ResourceId, e.PercentDone);
        return any;
    }

    // ---- changes as undo steps ----------------------------------------------------------------------------

    private void Set((RecurringSeries? Before, RecurringSeries? After)[] changes, bool undoing)
    {
        foreach (var (before, after) in changes)
        {
            var from = undoing ? after : before;
            var to = undoing ? before : after;
            if (from is not null)
            {
                _byId.Remove(from.Id);
                var at = _series.FindIndex(x => x.Id == from.Id);
                if (to is not null && to.Id == from.Id && at >= 0)
                {
                    _series[at] = to;
                    _byId[to.Id] = to;
                    SeriesChanged?.Invoke(from, to);
                    continue;
                }

                if (at >= 0)
                {
                    _series.RemoveAt(at);
                    _removedAt[from.Id] = at;
                }
            }

            if (to is not null)
            {
                // Brought back by an undo: where it was in the list.
                if (_removedAt.TryGetValue(to.Id, out var was) && was <= _series.Count)
                {
                    _series.Insert(was, to);
                }
                else
                {
                    _series.Add(to);
                }

                _byId[to.Id] = to;
            }

            SeriesChanged?.Invoke(from, to);
        }
    }

    private static HashSet<string> Ids((RecurringSeries? Before, RecurringSeries? After)[] changes)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (b, a) in changes)
        {
            if (b is not null)
            {
                ids.Add(b.Id);
            }

            if (a is not null)
            {
                ids.Add(a.Id);
            }
        }

        return ids;
    }

    /// <summary>
    /// Applies series changes, brings the held occurrences in line, and records one undo step (joined to the step before it when
    /// <paramref name="join"/> is set: the user's edit that asked for it).
    /// </summary>
    private HashSet<int> Change(string label, (RecurringSeries? Before, RecurringSeries? After)[] changes, Func<string, DateTime, (string, DateTime)>? map,
        (int Id, string Series, DateTime Date)? detach = null, Func<string, DateTime, (string, DateTime)>? unmap = null, bool join = false, bool record = true)
    {
        var ids = Ids(changes);
        HashSet<int> Run(bool undoing)
        {
            Set(changes, undoing);
            if (detach is { } d)
            {
                var e = _schedule.Events[d.Id];
                if (undoing)
                {
                    e.SeriesId = d.Series;
                    e.SeriesName = Find(d.Series)?.Name;
                    e.OccurrenceDate = d.Date;
                    _loaded[(d.Series, d.Date)] = d.Id;
                    _expected[d.Id] = new Expected(d.Series, d.Date, e.NotBefore ?? e.Start, e.Work, e.Name, e.ResourceId, e.PercentDone);
                    _kept.Add(d.Id);
                }
                else
                {
                    _loaded.Remove((d.Series, d.Date));
                    _expected.Remove(d.Id);
                    e.SeriesId = null;
                    e.SeriesName = null;
                    e.OccurrenceDate = null;
                    _rows.Add(e.ResourceId);
                }
            }

            var changed = Sync(ids, undoing ? unmap : map);
            if (detach is { } dd)
            {
                changed.Add(dd.Id);
            }

            return changed;
        }

        var result = Run(false);
        if (_history is not null && record)
        {
            var before = _history.Recorded;
            _busy = true;
            try
            {
                _history.Record(label, undoing =>
                {
                    var was = _busy;
                    _busy = true;
                    try
                    {
                        return Run(undoing);
                    }
                    finally
                    {
                        _busy = was;
                    }
                });
                if (join && _history.Recorded == before + 1)
                {
                    _history.JoinLast(2, label);
                }
            }
            finally
            {
                _busy = false;
            }
        }

        return result;
    }

    // ---- edits of occurrences -----------------------------------------------------------------------------

    // Deleted occurrences that an undo brought back: held again.
    private void Reclaim()
    {
        if (_gone.Count == 0)
        {
            return;
        }

        List<(string, DateTime)>? back = null;
        foreach (var p in _gone)
        {
            var e = _schedule.Events[p.Value.Id];
            if (!e.IsRemoved && e.SeriesId == p.Key.Item1 && !_loaded.ContainsKey(p.Key))
            {
                (back ??= new List<(string, DateTime)>()).Add(p.Key);
            }
        }

        if (back is null)
        {
            return;
        }

        foreach (var k in back)
        {
            var (id, was, _, _) = _gone[k];
            _gone.Remove(k);
            _loaded[k] = id;
            _expected[id] = was;
            _rows.Add(_schedule.Events[id].ResourceId);
        }
    }

    // After every recorded step: what the user did to held occurrences.
    private void Scan()
    {
        if (_busy)
        {
            return;
        }

        Reclaim();

        // Whatever the step names is held from now on, even when it changed nothing: its undo touches that id.
        if (_history is not null)
        {
            _named.Clear();
            _history.NamedByLast(_named);
            foreach (var id in _named)
            {
                if (_expected.ContainsKey(id))
                {
                    _kept.Add(id);
                }
            }
        }

        if (_pending is { Answered: false } stale)
        {
            // Another edit came before the answer: the earlier one stays as it is (this occurrence only).
            stale.Apply(RecurringEditChoice.ThisOne);
        }

        var edits = new List<(int Id, Expected Was, RecurringEditKind Kind)>();
        foreach (var p in _expected)
        {
            var e = _schedule.Events[p.Key];
            var x = p.Value;
            RecurringEditKind? kind = e.IsRemoved ? RecurringEditKind.Delete
                : e.NotBefore != x.Start || e.ResourceId != x.ResourceId ? RecurringEditKind.Move
                : e.Work != x.Work ? RecurringEditKind.Resize
                : e.Name != x.Name ? RecurringEditKind.Rename
                : null;
            if (kind is { } k)
            {
                edits.Add((p.Key, x, k));
            }
            else if (e.PercentDone != x.Progress)
            {
                // Progress stays on the event: held from now on, since an undo step names it.
                _kept.Add(p.Key);
                _expected[p.Key] = x with { Progress = e.PercentDone };
                break;
            }
        }

        if (edits.Count == 0)
        {
            return;
        }

        foreach (var (id, _, _) in edits)
        {
            _kept.Add(id);
        }

        if (edits.Count > 1 || _options.OnRecurringEdit is null)
        {
            ApplyChoice(edits, RecurringEditChoice.ThisOne, join: true);
            return;
        }

        var (eid, was, kind0) = edits[0];
        var series = Find(was.SeriesId);
        if (series is null)
        {
            return;
        }

        var recorded = _history!.Recorded;
        RecurringEditArgs? args = null;
        args = new RecurringEditArgs(series, was.Date, eid, kind0,
            choice =>
            {
                _pending = null;
                ApplyChoice(edits, choice, join: _history.Recorded == recorded);
            },
            () =>
            {
                _pending = null;
                if (_history.Recorded == recorded && _history.CanUndo)
                {
                    _busy = true;
                    try
                    {
                        var undone = _history.Undo();
                        _history.ForgetRedo();
                        foreach (var id in undone)
                        {
                            if ((uint)id < (uint)_schedule.Events.Count)
                            {
                                _rows.Add(_schedule.Events[id].ResourceId);
                            }
                        }
                    }
                    finally
                    {
                        _busy = false;
                    }

                    Sync(new HashSet<string>(StringComparer.Ordinal) { series.Id }, null);
                }
                else
                {
                    ApplyChoice(edits, RecurringEditChoice.ThisOne, join: false);
                }
            });
        var first = series.Rule.Expand(series.Start, DateTime.MinValue, was.Date.AddTicks(1), 2);
        args.Choices = first.Count > 0 && first[0] == was.Date
            ? new[] { RecurringEditChoice.ThisOne, RecurringEditChoice.All }
            : new[] { RecurringEditChoice.ThisOne, RecurringEditChoice.ThisAndFollowing, RecurringEditChoice.All };
        _pending = args;
        _options.OnRecurringEdit(args);
    }

    private void ApplyChoice(List<(int Id, Expected Was, RecurringEditKind Kind)> edits, RecurringEditChoice choice, bool join)
    {
        if (choice == RecurringEditChoice.ThisOne || edits.Count > 1)
        {
            var bySeries = new Dictionary<string, (RecurringSeries Before, RecurringSeries After)>(StringComparer.Ordinal);
            foreach (var (id, was, kind) in edits)
            {
                if (Find(was.SeriesId) is not { } s0)
                {
                    continue;
                }

                var before = bySeries.TryGetValue(s0.Id, out var pair) ? pair.Before : s0;
                var after = bySeries.TryGetValue(s0.Id, out pair) ? pair.After : s0;
                var e = _schedule.Events[id];
                if (kind == RecurringEditKind.Delete)
                {
                    after = after.WithException(was.Date);
                }
                else
                {
                    after = after.WithOverride(was.Date, new OccurrenceOverride
                    {
                        Start = e.NotBefore ?? e.Start,
                        Work = e.Work,
                        Name = e.Name,
                        ResourceId = e.ResourceId,
                    });
                }

                bySeries[s0.Id] = (before, after);
            }

            var list = new List<(RecurringSeries?, RecurringSeries?)>();
            foreach (var p in bySeries.Values)
            {
                list.Add((p.Before, p.After));
            }

            Change(edits.Count == 1 ? "Change one occurrence" : "Change occurrences", list.ToArray(), null, join: join);
            return;
        }

        var (eventId, x, k) = edits[0];
        var series = Find(x.SeriesId)!;
        var ev = _schedule.Events[eventId];
        var newStart = k == RecurringEditKind.Delete ? x.Start : ev.NotBefore ?? ev.Start;
        var shift = newStart - x.Start;
        RecurringSeries Edited(RecurringSeries s)
        {
            if (k == RecurringEditKind.Delete)
            {
                return s;
            }

            var r = s.WithStart(s.Start + shift).WithRule(Shifted(s.Rule, (newStart.Date - x.Start.Date).Days, shift));
            if (ev.Work != x.Work)
            {
                r = r.WithWork(ev.Work);
            }

            if (ev.Name != x.Name)
            {
                r = r.WithName(ev.Name);
            }

            if (ev.ResourceId != x.ResourceId)
            {
                r = r.WithResource(ev.ResourceId);
            }

            return r.WithOverrides(ShiftKeys(s.Overrides, shift, DateTime.MinValue)).WithExceptions(ShiftAll(s.Exceptions, shift)).WithExtraDates(ShiftAll(s.ExtraDates, shift));
        }

        if (choice == RecurringEditChoice.All)
        {
            if (k == RecurringEditKind.Delete)
            {
                Change("Delete every “" + series.Name + "”", new[] { ((RecurringSeries?)series, (RecurringSeries?)null) }, null, join: join);
                return;
            }

            var after = Edited(series).WithOverride(x.Date + shift, null);
            var id = series.Id;
            Change("Change every “" + series.Name + "”", new[] { ((RecurringSeries?)series, (RecurringSeries?)after) },
                (sid, d) => sid == id ? (sid, d + shift) : (sid, d),
                unmap: (sid, d) => sid == id ? (sid, d - shift) : (sid, d), join: join);
            return;
        }

        // This and following: the series ends before this occurrence; a new one starts here.
        var head = series.WithRule(HeadRule(series, x.Date));
        if (k == RecurringEditKind.Delete)
        {
            Change("Delete “" + series.Name + "” from here", new[] { ((RecurringSeries?)series, (RecurringSeries?)head) }, null, join: join);
            return;
        }

        var tailId = NewId(series.Id, x.Date);
        var tailBase = series.WithId(tailId).WithStart(x.Date).WithRule(TailRule(series, x.Date))
            .WithOverrides(Only(series.Overrides, x.Date, after: true)).WithExceptions(Filter(series.Exceptions, x.Date, after: true))
            .WithExtraDates(Filter(series.ExtraDates, x.Date, after: true));
        head = head.WithOverrides(Only(series.Overrides, x.Date, after: false)).WithExceptions(Filter(series.Exceptions, x.Date, after: false))
            .WithExtraDates(Filter(series.ExtraDates, x.Date, after: false));
        var tail = Edited(tailBase).WithOverride(x.Date + shift, null);
        var oldId = series.Id;
        var cut = x.Date;
        Change("Change “" + series.Name + "” from here", new[] { ((RecurringSeries?)series, (RecurringSeries?)head), (null, tail) },
            (sid, d) => sid == oldId && d >= cut ? (tailId, d + shift) : (sid, d),
            unmap: (sid, d) => sid == tailId ? (oldId, d - shift) : (sid, d), join: join);
    }

    private string NewId(string id, DateTime at)
    {
        var baseId = id + "-" + RecurrenceRule.StampText(at.Date);
        var n = baseId;
        for (var i = 2; _byId.ContainsKey(n); i++)
        {
            n = baseId + "-" + RecurrenceRule.I(i);
        }

        return n;
    }

    // The rule before `cut`: an until just before it, or the count of occurrences before it.
    private static RecurrenceRule HeadRule(RecurringSeries s, DateTime cut)
    {
        if (s.Rule.Count is int)
        {
            var before = s.Rule.Expand(s.Start, DateTime.MinValue, cut).Count;
            return s.Rule.WithEnd(Math.Max(1, before), null);
        }

        return s.Rule.EndingBefore(cut);
    }

    private static RecurrenceRule TailRule(RecurringSeries s, DateTime cut)
    {
        if (s.Rule.Count is int c)
        {
            var before = s.Rule.Expand(s.Start, DateTime.MinValue, cut).Count;
            return s.Rule.WithEnd(Math.Max(1, c - before), null);
        }

        return s.Rule;
    }

    // A weekly rule's weekdays (and a monthly rule's days) move with a move of whole days; its until moves with the times.
    private static RecurrenceRule Shifted(RecurrenceRule r, int days, TimeSpan shift)
    {
        var until = r.Until is { } u ? u + shift : (DateTime?)null;
        if (days == 0 || (r.ByDay.Count == 0 && r.ByMonthDay.Count == 0))
        {
            return shift == TimeSpan.Zero || until is null ? r : r.WithEnd(r.Count, until);
        }

        var byDay = new List<WeekdayRule>();
        foreach (var w in r.ByDay)
        {
            byDay.Add(w.Ordinal == 0 ? new WeekdayRule((DayOfWeek)((((int)w.Day + days) % 7 + 7) % 7)) : w);
        }

        var byMonthDay = new List<int>();
        foreach (var d in r.ByMonthDay)
        {
            byMonthDay.Add(d > 0 ? Math.Min(31, Math.Max(1, d + days)) : d);
        }

        return new RecurrenceRule(r.Frequency, r.Interval, byDay, byMonthDay, r.ByMonth, r.Count, until, r.WeekStart);
    }

    private static Dictionary<DateTime, OccurrenceOverride> ShiftKeys(IReadOnlyDictionary<DateTime, OccurrenceOverride> o, TimeSpan shift, DateTime from)
    {
        var d = new Dictionary<DateTime, OccurrenceOverride>();
        foreach (var p in o)
        {
            d[p.Key >= from ? p.Key + shift : p.Key] = p.Value;
        }

        return d;
    }

    private static List<DateTime> ShiftAll(IEnumerable<DateTime> dates, TimeSpan shift)
    {
        var list = new List<DateTime>();
        foreach (var d in dates)
        {
            list.Add(d + shift);
        }

        return list;
    }

    private static Dictionary<DateTime, OccurrenceOverride> Only(IReadOnlyDictionary<DateTime, OccurrenceOverride> o, DateTime cut, bool after)
    {
        var d = new Dictionary<DateTime, OccurrenceOverride>();
        foreach (var p in o)
        {
            if (p.Key >= cut == after)
            {
                d[p.Key] = p.Value;
            }
        }

        return d;
    }

    private static List<DateTime> Filter(IEnumerable<DateTime> dates, DateTime cut, bool after)
    {
        var list = new List<DateTime>();
        foreach (var d in dates)
        {
            if (d >= cut == after)
            {
                list.Add(d);
            }
        }

        return list;
    }

    // ---- ids for saving ----------------------------------------------------------------------------------

    /// <summary>An occurrence's key: "seriesId@YYYYMMDDTHHMMSS" (its RECURRENCE-ID); other events ask the keys set before.</summary>
    public string? KeyOf(int eventId) =>
        _expected.TryGetValue(eventId, out var x) ? x.SeriesId + "@" + RecurrenceRule.StampText(x.Date) : _previousKeys?.KeyOf(eventId);

    public string? SourceOf(int eventId) => _expected.ContainsKey(eventId) ? "series" : _previousKeys?.SourceOf(eventId);

    private readonly record struct Expected(string SeriesId, DateTime Date, DateTime Start, TimeSpan Work, string Name, int ResourceId, double Progress);
}

/// <summary>0.7.0 part 3: the series to save (<see cref="SeriesSet.Changes"/>): made, changed, and removed (by id).</summary>
public sealed class SeriesChanges(IReadOnlyList<RecurringSeries> added, IReadOnlyList<RecurringSeries> updated, IReadOnlyList<string> removed)
{
    public IReadOnlyList<RecurringSeries> Added { get; } = added;

    public IReadOnlyList<RecurringSeries> Updated { get; } = updated;

    public IReadOnlyList<string> Removed { get; } = removed;

    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Removed.Count == 0;
}
