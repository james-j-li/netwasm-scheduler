using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>0.9.1: what a stepped pass (<see cref="Schedule.CopySteps"/>, <see cref="Schedule.LevelSteps"/>) leaves behind when it ends.</summary>
internal sealed class Stepped<T>
    where T : class
{
    public T? Value;
}

// 0.9.1: the long passes over every event (a copy, a full reschedule, the critical path, levelling) as iterators that pause
// every few hundred events, so a caller in a single-threaded browser can spread one over several frames and stop between
// any two pieces. Each yields how much of its own work is done (0 to 1). They do exactly what the one-piece forms do, in the
// same order (tests compare them on random schedules); nothing else may touch the schedule while one is running. Only the
// assistant calls them, so a download without it (the performance demo) carries none of this code.
public sealed partial class Schedule
{
    private const int StepEvery = 256;

    /// <summary><see cref="Copy"/> in steps. The schedule copied must not change until it ends (a caller that cannot promise it compares <see cref="Revision"/> and starts again).</summary>
    internal IEnumerable<double> CopySteps(Stepped<Schedule> into)
    {
        var c = new Schedule(Calendar, ProjectStart)
        {
            TimeKind = TimeKind,
            DisplayTimeZone = DisplayTimeZone,
            EditableByDefault = EditableByDefault,
        };
        for (var r = 0; r < _resources.Count; r++)
        {
            var res = _resources[r];
            c.AddResource(res.Name, res.Calendar).Tag = res.Tag;
        }

        var n = _events.Count;
        for (var i = 0; i < n; i++)
        {
            var e = _events[i];
            var copy = c.AddEvent(e.Name, e.ResourceId, e.Work);
            c.SetInputsCore(copy, EventInputs.Of(e));
            copy.PercentDone = e.PercentDone;
            copy.Editable = e.Editable;
            copy.StartEditable = e.StartEditable;
            copy.DurationEditable = e.DurationEditable;
            copy.ResourceEditable = e.ResourceEditable;
            copy.AllowOverlap = e.AllowOverlap;
            copy.ConstrainTo = e.ConstrainTo;
            copy.SeriesId = e.SeriesId;
            copy.SeriesName = e.SeriesName;
            copy.OccurrenceDate = e.OccurrenceDate;
            if (i % StepEvery == StepEvery - 1)
            {
                yield return 0.4 * i / n;
            }
        }

        for (var i = 0; i < n; i++)
        {
            var e = _events[i];
            if (!e.IsRemoved)
            {
                foreach (var d in _successors[e.Id])
                {
                    c.AddDependency(d.From, d.To, d.Lag, d.Type);
                }
            }

            if (i % StepEvery == StepEvery - 1)
            {
                yield return 0.4 + 0.1 * i / n;
            }
        }

        if (Direction == ScheduleDirection.Backward)
        {
            c.Direction = Direction;
            c.ProjectDeadline = ProjectDeadline;
        }

        if (_rulesMark is not null)
        {
            c.RulesInUse();
        }

        foreach (var f in c.ScheduleAllSteps())
        {
            yield return 0.5 + 0.4 * f;
        }

        for (var i = 0; i < n; i++)
        {
            if (_events[i].IsRemoved)
            {
                c.RemoveEvent(i);
                if (i % 16 == 15)
                {
                    yield return 0.9;
                }
            }
        }

        for (var r = 0; r < _resources.Count; r++)
        {
            if (_resources[r].IsRemoved)
            {
                c.RemoveResource(r);
            }
        }

        if (TrackCriticalPath)
        {
            foreach (var f in c.CriticalPathSteps())
            {
                yield return 0.9 + 0.1 * f;
            }

            c._trackCritical = true;
        }

        into.Value = c;
        yield return 1;
    }

    /// <summary><see cref="ScheduleAll"/> in steps.</summary>
    internal IEnumerable<double> ScheduleAllSteps()
    {
        BeginChanges();
        try
        {
            var before = _tracker is null ? null : Results();
            foreach (var f in ScheduleAllCoreSteps())
            {
                yield return f;
            }

            TouchChangedResults(before);
        }
        finally
        {
            EndChanges();
        }
    }

    private IEnumerable<double> ScheduleAllCoreSteps()
    {
        var order = EnsureTopology();
        var n = order.Length;
        if (Direction == ScheduleDirection.Backward)
        {
            for (var i = n - 1; i >= 0; i--)
            {
                if (!_events[order[i]].IsRemoved)
                {
                    Backward(_events[order[i]]);
                }

                if (i % StepEvery == 0)
                {
                    yield return 0.5 * (n - i) / n;
                }
            }

            RecomputeProjectEnd();
        }
        else
        {
            for (var i = 0; i < n; i++)
            {
                var id = order[i];
                if (!_events[id].IsRemoved)
                {
                    Forward(_events[id]);
                }

                if (i % StepEvery == StepEvery - 1)
                {
                    yield return 0.5 * i / n;
                }
            }

            RecomputeProjectEnd();
            if (_alapCount > 0)
            {
                for (var i = n - 1; i >= 0; i--)
                {
                    var e = _events[order[i]];
                    if (IsLate(e))
                    {
                        PlaceLate(e);
                    }

                    if (i % StepEvery == 0)
                    {
                        yield return 0.5;
                    }
                }
            }
        }

        ConflictCount = 0;
        yield return 0.5;
        foreach (var e in _events)
        {
            e.Conflict = false;
            e.PrimaryConflict = false;
            if (e.ExtraConflict is { } flags)
            {
                Array.Clear(flags, 0, flags.Length);
            }
        }

        var rows = _resources.Count;
        var done = 0;
        for (var r = 0; r < rows; r++)
        {
            SortResource(r);
            RecomputeConflicts(r, null);
            done += _byResource[r].Count;
            if (done >= StepEvery)
            {
                done = 0;
                yield return 0.5 + 0.3 * r / rows;
            }
        }

        if (_trackCritical)
        {
            foreach (var f in CriticalPathSteps())
            {
                yield return 0.8 + 0.2 * f;
            }
        }
    }

    /// <summary><see cref="ComputeCriticalPath"/> in steps.</summary>
    internal IEnumerable<double> CriticalPathSteps()
    {
        var order = EnsureTopology();
        var n = order.Length;
        if (Direction == ScheduleDirection.Backward)
        {
            for (var i = 0; i < n; i++)
            {
                var e = _events[order[i]];
                if (!e.IsRemoved)
                {
                    EarlyOf(e);
                    e.LateStart = e.Start;
                    SetSlack(e);
                }

                if (i % StepEvery == StepEvery - 1)
                {
                    yield return (double)i / n;
                }
            }

            _criticalEnd = FirstStart;
            yield break;
        }

        for (var i = n - 1; i >= 0; i--)
        {
            var e = _events[order[i]];
            if (!e.IsRemoved)
            {
                e.LateStart = LateStartOf(e);
                SetSlack(e);
            }

            if (i % StepEvery == 0)
            {
                yield return (double)(n - i) / n;
            }
        }

        _criticalEnd = ProjectEnd;
    }

    /// <summary><see cref="Level(LevelOptions)"/> in steps; <paramref name="into"/> holds what it did once it ends.</summary>
    internal IEnumerable<double> LevelSteps(LevelOptions? options, Stepped<LevelResult> into)
    {
        if (Direction == ScheduleDirection.Backward)
        {
            into.Value = new LevelResult(Array.Empty<int>(), Array.Empty<LevelMove>());
            yield break;
        }

        BeginChanges();
        try
        {
            var before = _tracker is null ? null : Results();
            foreach (var f in LevelCoreSteps(options, into))
            {
                yield return f;
            }

            foreach (var id in into.Value!.Delayed)
            {
                TouchEvent(id);
            }

            TouchChangedResults(before);
        }
        finally
        {
            EndChanges();
        }
    }

    // LevelCore, a piece at a time: the critical path (slack is the tie-break), the placing, the full reschedule.
    private IEnumerable<double> LevelCoreSteps(LevelOptions? options, Stepped<LevelResult> into)
    {
        EnsureTopology();
        foreach (var f in CriticalPathSteps())
        {
            yield return 0.25 * f;
        }

        var n = _events.Count;
        var waiting = new int[n];
        var earliest = new DateTime[n];
        var wasStart = new DateTime[n];
        var rows = new List<Use>[_resources.Count];
        for (var r = 0; r < rows.Length; r++)
        {
            rows[r] = new List<Use>();
        }

        HashSet<int>? onlyEvents = options?.Events is { } evs ? new HashSet<int>(evs) : null;
        HashSet<int>? onlyRows = options?.Resources is { } rs ? new HashSet<int>(rs) : null;
        var byPriority = options is { RespectPriority: true };
        var ready = new IntHeap((a, b) =>
        {
            int c;
            if (byPriority)
            {
                c = _events[b].Priority.CompareTo(_events[a].Priority);
                if (c != 0)
                {
                    return c;
                }
            }

            c = earliest[a].CompareTo(earliest[b]);
            if (c == 0)
            {
                c = _events[a].Slack.CompareTo(_events[b].Slack);
            }

            return c != 0 ? c : a.CompareTo(b);
        });
        var live = 0;
        foreach (var e in _events)
        {
            if (e.Id % StepEvery == StepEvery - 1)
            {
                yield return 0.25 + 0.02 * e.Id / n;
            }

            wasStart[e.Id] = e.Start;
            if (e.IsRemoved)
            {
                continue;
            }

            live++;
            waiting[e.Id] = _predecessors[e.Id].Count;
            earliest[e.Id] = e.PinnedStart ?? EarliestOf(e);
            if (waiting[e.Id] == 0)
            {
                ready.Push(e.Id);
            }
        }

        yield return 0.27;
        var delayed = new List<int>();
        var placed = new DateTime[n];
        var splitBy = new Dictionary<int, EventSplit[]>();
        var pieces = new List<DateTime>();
        var fixedNow = new bool[n];
        foreach (var e in _events)
        {
            if (e.Id % StepEvery == StepEvery - 1)
            {
                yield return 0.27 + 0.03 * e.Id / n;
            }

            if (!e.IsRemoved && !e.IsMilestone && e.End != default && (e.PinnedStart is not null || !Movable(e, options, onlyEvents, onlyRows)))
            {
                fixedNow[e.Id] = true;
                Book(e, CalendarOf(e), e.Start, e.Span, null, rows);
            }
        }

        yield return 0.3;
        var count = 0;
        while (ready.Count > 0)
        {
            var e = _events[ready.Pop()];
            var calendar = CalendarOf(e);
            var first = Place(calendar, e, earliest[e.Id]);
            var start = first;
            var span = e.Span;
            EventSplit[]? split = null;
            if (!e.IsMilestone && e.PinnedStart is null && !fixedNow[e.Id] && Movable(e, options, onlyEvents, onlyRows))
            {
                start = FirstFit(e, calendar, start, span, null, rows);
                if (options is { MaxDelay: { } most } && calendar.WorkBetween(first, start) > most)
                {
                    start = first;
                }
                else if (options is { AllowSplits: true } && start > first && e.SplitList is null
                    && e.BufferBefore == TimeSpan.Zero && e.BufferAfter == TimeSpan.Zero
                    && SplitFit(e, calendar, first, rows, pieces) is { } parts
                    && parts.End < calendar.AddWork(start, span))
                {
                    start = parts.Start;
                    split = parts.Splits;
                    span = e.Duration;
                    foreach (var g in split)
                    {
                        span += g.Gap;
                    }
                }
            }

            var end = e.IsMilestone ? start : calendar.AddWork(start, span);
            if (!e.IsMilestone && !fixedNow[e.Id])
            {
                Book(e, calendar, start, span, split, rows);
            }

            placed[e.Id] = start;
            if (split is not null)
            {
                splitBy[e.Id] = split;
            }

            if (!e.IsMilestone && e.PinnedStart is null && (start > calendar.NextWorkingInstant(earliest[e.Id]) || split is not null))
            {
                delayed.Add(e.Id);
            }

            foreach (var d in _successors[e.Id])
            {
                var successor = _events[d.To];
                var t = LinkStartBound(d, start, end, CalendarOf(successor), successor.Span);
                if (t > earliest[d.To] && successor.PinnedStart is null)
                {
                    earliest[d.To] = t;
                }

                if (--waiting[d.To] == 0)
                {
                    ready.Push(d.To);
                }
            }

            if (++count % StepEvery == 0)
            {
                yield return 0.3 + 0.4 * count / Math.Max(1, live);
            }
        }

        foreach (var id in delayed)
        {
            var e = _events[id];
            var inputs = EventInputs.Of(e).WithConstraint(ConstraintType.StartNoEarlierThan, placed[id]);
            if (splitBy.TryGetValue(id, out var split))
            {
                inputs = inputs.WithSplits(split);
            }

            SetInputsCore(e, inputs);
        }

        foreach (var f in ScheduleAllCoreSteps())
        {
            yield return 0.7 + 0.3 * f;
        }

        var moves = new List<LevelMove>();
        foreach (var e in _events)
        {
            if (e.Id % 2048 == 2047)
            {
                yield return 1;
            }

            if (!e.IsRemoved && (e.Start != wasStart[e.Id] || splitBy.ContainsKey(e.Id)))
            {
                moves.Add(new LevelMove(e.Id, wasStart[e.Id], e.Start, splitBy.ContainsKey(e.Id)));
            }
        }

        into.Value = new LevelResult(delayed, moves);
        yield return 1;
    }
}
