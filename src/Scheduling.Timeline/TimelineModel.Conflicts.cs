using System.Diagnostics;

namespace Scheduling.Timeline;

// 0.6 part 2: conflict prompts. With TimelineOptions.OnConflict set, an edit made on the timeline that breaks a rule
// (a date rule no longer met, a pinned event's link broken, a loop, a new overlap) asks the host, with the ways out.
public sealed partial class TimelineModel
{
    /// <summary>What the model asks of the prompts; only built when OnConflict is set, so a host without it carries none of it.</summary>
    internal interface IConflictPrompts
    {
        void Watch();

        void Check(IReadOnlyCollection<int> changed, int focus);

        void Loop(Action<ConflictArgs> hook, int from, int to, TimeSpan lag, DependencyType type, int[] cycle);
    }

    /// <summary>Reached only from the OnConflict setter (see <see cref="TimelineOptions.OnConflict"/>).</summary>
    internal static IConflictPrompts NewPrompts(TimelineModel model) => new ConflictPrompts(model);

    private sealed class ConflictPrompts(TimelineModel m) : IConflictPrompts
    {
        // Before an edit, while OnConflict is set: which events broke their date rule or overlapped, and how far the links
        // of pinned events slipped.
        private bool[]? _wasViolated, _wasConflict;
        private Dictionary<long, TimeSpan>? _wasSlip;

        // The undo count a raised conflict's fixes belong to (-1: none open): a fix applies once, and not after other edits.
        private int _conflictStep = -1;

        // 0.7.0: inside History.Batch the check waits for the batch's end and runs once, on every event the batch changed
        // (the state before is the one before its first edit).
        private HashSet<int>? _batchChanged;
        private int _batchFocus = -1;
        private bool _listening;

        public void Watch()
        {
            if (_batchChanged is not null)
            {
                return;
            }

            _wasViolated = null;
            if (m.Options.OnConflict is null)
            {
                return;
            }

            var events = m.Schedule.Events;
            _wasViolated = new bool[events.Count];
            _wasConflict = new bool[events.Count];
            _wasSlip = new Dictionary<long, TimeSpan>();
            foreach (var e in events)
            {
                if (e.IsRemoved)
                {
                    continue;
                }

                _wasViolated[e.Id] = e.ConstraintViolated;
                _wasConflict[e.Id] = e.Conflict;
                if (e.IsPinned)
                {
                    SlipsOf(e, _wasSlip);
                }
            }
        }

        private void SlipsOf(ScheduledEvent e, Dictionary<long, TimeSpan> into)
        {
            foreach (var d in m.Schedule.PredecessorsOf(e.Id))
            {
                into[LinkKey(d.From, d.To)] = m.Schedule.LinkSlip(d.From, d.To);
            }

            foreach (var d in m.Schedule.SuccessorsOf(e.Id))
            {
                into[LinkKey(d.From, d.To)] = m.Schedule.LinkSlip(d.From, d.To);
            }
        }

        private static long LinkKey(int from, int to) => ((long)from << 32) | (uint)to;

        /// <summary>After an edit on the timeline: the first rule it broke, if any, goes to the host with its fixes.</summary>
        public void Check(IReadOnlyCollection<int> changed, int focus)
        {
            if (m.Options.OnConflict is null || _wasViolated is null)
            {
                return;
            }

            if (m.History.IsBatching)
            {
                if (_batchChanged is null)
                {
                    _batchChanged = new HashSet<int>();
                    _batchFocus = focus;
                    if (!_listening)
                    {
                        _listening = true;
                        m.History.BatchEnded += BatchEnded;
                    }
                }

                _batchChanged.UnionWith(changed);
                return;
            }

            CheckNow(changed, focus);
        }

        private void BatchEnded()
        {
            if (_batchChanged is not { } changed)
            {
                return;
            }

            _batchChanged = null;
            if (!m.History.IsQuiet)
            {
                // 0.7.0 part 2: History.Batch(label, quiet: true) - the caller answers for this batch itself.
                CheckNow(changed, _batchFocus);
            }
        }

        private void CheckNow(IReadOnlyCollection<int> changed, int focus)
        {
            if (m.Options.OnConflict is not { } hook || _wasViolated is not { } wasViolated)
            {
                return;
            }

            _wasViolated = null;
            var step = m.History.UndoCount;

            // A date rule that no longer holds: the edited event's first, then any other that moved.
            var broken = focus >= 0 && focus < wasViolated.Length && m.Live(focus) && m.Schedule.Events[focus].ConstraintViolated && !wasViolated[focus] ? focus : -1;
            foreach (var id in changed)
            {
                if (broken < 0 && id < wasViolated.Length && m.Live(id) && m.Schedule.Events[id].ConstraintViolated && !wasViolated[id])
                {
                    broken = id;
                }
            }

            if (broken >= 0)
            {
                var e = m.Schedule.Events[broken];
                var date = e.ConstraintDate ?? e.Start;
                var at = e.Constraint is ConstraintType.FinishNoEarlierThan or ConstraintType.FinishNoLaterThan or ConstraintType.MustFinishOn
                    ? m.Schedule.CalendarOf(e).SubtractWork(date, e.Duration)
                    : date;
                Raise(hook, ConflictKind.Constraint, broken, focus != broken && focus >= 0 ? focus : null,
                    m.F(TimelineText.ConflictRule, e.Name, ConstraintName(e.Constraint, m.Locale).ToLowerInvariant() + " " + m.When(date)),
                    Fix(step, ConflictFixKind.RemoveConstraint, m.T(TimelineText.RemoveConstraint), m.F(TimelineText.RemoveConstraintDetail, e.Name), broken, -1, default),
                    Fix(step, ConflictFixKind.Pin, m.T(TimelineText.PinOnDate), m.F(TimelineText.PinOnDateDetail, e.Name, m.When(at)), broken, -1, at));
                return;
            }

            // A pinned event's link broken, or broken by more: one end changed, so the link is on a changed event.
            foreach (var id in changed)
            {
                if (!m.Live(id))
                {
                    continue;
                }

                for (var pass = 0; pass < 2; pass++)
                {
                    foreach (var d in pass == 0 ? m.Schedule.PredecessorsOf(id) : m.Schedule.SuccessorsOf(id))
                    {
                        var (a, b) = (m.Schedule.Events[d.From], m.Schedule.Events[d.To]);
                        if (!a.IsPinned && !b.IsPinned)
                        {
                            continue;
                        }

                        var slip = m.Schedule.LinkSlip(d.From, d.To);
                        if (slip > TimeSpan.Zero && slip > (_wasSlip!.TryGetValue(LinkKey(d.From, d.To), out var was) ? was : TimeSpan.Zero))
                        {
                            var pinned = a.IsPinned ? a : b;
                            Raise(hook, ConflictKind.PinnedLink, pinned.Id, pinned == a ? b.Id : a.Id,
                                m.F(TimelineText.ConflictPinned, pinned.Name, b.Name, a.Name, TimeText.Num(slip.TotalHours)),
                                Fix(step, ConflictFixKind.DropLink, m.T(TimelineText.DropLink), m.F(TimelineText.DropLinkDetail, b.Name, a.Name), d.From, d.To, default));
                            return;
                        }
                    }
                }
            }

            // The edited event now overlaps another.
            if (focus >= 0 && focus < _wasConflict!.Length && m.Live(focus) && m.Schedule.Events[focus].Conflict && !_wasConflict[focus])
            {
                var e = m.Schedule.Events[focus];
                var (row, other) = OverlapOf(e);
                var name = m.Schedule.Resources[row].Name;
                Raise(hook, ConflictKind.Overlap, focus, other < 0 ? null : other,
                    m.F(TimelineText.ConflictOverlap, e.Name, other < 0 ? m.T(TimelineText.AnotherEvent) : m.F(TimelineText.Quoted, m.Schedule.Events[other].Name), name),
                    Fix(step, ConflictFixKind.LevelResource, m.F(TimelineText.LevelResource, name), m.F(TimelineText.LevelResourceDetail, name), row, -1, default));
            }
        }

        /// <summary>A row the event overlaps on, and an event it overlaps there (-1 if none is found).</summary>
        private (int Row, int Other) OverlapOf(ScheduledEvent e)
        {
            foreach (var a in e.Assignments)
            {
                if (!e.ConflictOn(a.ResourceId))
                {
                    continue;
                }

                foreach (var x in m.Schedule.EventsOn(a.ResourceId))
                {
                    if (x != e && !x.IsMilestone && x.BufferStart < e.BufferEnd && e.BufferStart < x.BufferEnd)
                    {
                        return (a.ResourceId, x.Id);
                    }
                }

                return (a.ResourceId, -1);
            }

            return (e.ResourceId, -1);
        }

        private void Raise(Action<ConflictArgs> hook, ConflictKind kind, int eventId, int? other, string message, params ConflictFix[] fixes)
        {
            var step = m.History.UndoCount;
            _conflictStep = step;
            var all = new ConflictFix[fixes.Length + 1];
            Array.Copy(fixes, all, fixes.Length);
            all[fixes.Length] = Fix(step, ConflictFixKind.Cancel, m.T(TimelineText.Cancel), m.T(TimelineText.CancelDetail), -1, -1, default);
            hook(Placed(new ConflictArgs(kind, eventId, other, message, all)));
        }

        /// <summary>The args with the client point below the event's bar.</summary>
        private ConflictArgs Placed(ConflictArgs args)
        {
            var p = TimelineJs.BarRect(m.JsKey, args.EventId).Split(',');
            if (p.Length == 4)
            {
                args.ClientX = m.ClampX(Num(p[0]));
                args.ClientY = m.ClampY(Num(p[1]) + Num(p[3]) + 6);
            }

            return args;
        }

        private ConflictFix Fix(int step, ConflictFixKind kind, string label, string consequence, int a, int b, DateTime at) =>
            new(kind, label, consequence, () => ApplyFix(step, kind, label, a, b, at));

        /// <summary>A fix the host chose: applied with the edit as one undo step (Cancel undoes the edit).</summary>
        private void ApplyFix(int step, ConflictFixKind kind, string label, int a, int b, DateTime at)
        {
            if (_conflictStep != step || m.History.UndoCount != step || m.History.IsBatching || m.ReadOnly.Peek())
            {
                return;
            }

            _conflictStep = -1;
            var edit = m.History.NextUndo ?? "";
            m.BeginEdit();
            var sw = Stopwatch.StartNew();
            if (kind == ConflictFixKind.Cancel)
            {
                var back = m.History.Undo();
                m.History.ForgetRedo();
                m.AfterEdit(back, m.F(TimelineText.Cancelled, edit), sw, "undo");
                return;
            }

            var recorded = m.History.Recorded;
            IReadOnlyCollection<int> changed = kind switch
            {
                ConflictFixKind.RemoveConstraint => m.History.SetConstraint(a, ConstraintType.AsSoonAsPossible),
                ConflictFixKind.Pin => m.History.Pin(a, at),
                ConflictFixKind.DropLink => m.History.RemoveDependency(a, b),
                _ => m.History.Level(new LevelOptions { Resources = new[] { a } }).Delayed,
            };
            if (m.History.Recorded > recorded)
            {
                m.History.JoinLast(2, edit + " (" + label.ToLowerInvariant() + ")");
            }

            m.AfterEdit(changed, label + ": " + edit, sw, "fix");
        }

        /// <summary>
        /// A link asked for would close a loop: the host is asked whether to drop the link that closes it and make this one
        /// (one undo step), or not to link.
        /// </summary>
        public void Loop(Action<ConflictArgs> hook, int from, int to, TimeSpan lag, DependencyType type, int[] cycle)
        {
            var a = m.Schedule.Events[from];
            var b = m.Schedule.Events[to];
            var last = cycle[cycle.Length - 1];
            var path = "";
            foreach (var id in cycle)
            {
                path += m.Schedule.Events[id].Name + " → ";
            }

            var step = m.History.UndoCount;
            _conflictStep = step;
            var closes = m.Schedule.Events[last].Name;
            Action drop = () =>
            {
                if (_conflictStep != step || m.History.UndoCount != step || m.History.IsBatching || m.Schedule.LagOf(last, from) is null)
                {
                    return;
                }

                _conflictStep = -1;
                m.BeginEdit();
                var sw = Stopwatch.StartNew();
                var changed = new HashSet<int>();
                using (m.History.Batch("Link " + b.Name))
                {
                    changed.UnionWith(m.History.RemoveDependency(last, from));
                    changed.UnionWith(m.History.AddDependency(from, to, lag, type));
                }

                m.AfterEdit(changed, m.F(TimelineText.DroppedAndLinked, closes, a.Name, b.Name), sw, "fix", to);
            };
            hook(Placed(new ConflictArgs(ConflictKind.Loop, to, from,
                m.F(TimelineText.ConflictLoop, b.Name, a.Name, path + a.Name),
                new[]
                {
                    new ConflictFix(ConflictFixKind.DropLink, m.F(TimelineText.DropLoopLink, closes, a.Name), m.F(TimelineText.DropLoopLinkDetail, closes, a.Name, b.Name), drop),
                    new ConflictFix(ConflictFixKind.Cancel, m.T(TimelineText.Cancel), m.T(TimelineText.NoLinkMade), () =>
                    {
                        _conflictStep = -1;
                        m.LastAction.Value = m.T(TimelineText.NotLinkedLoop);
                    }),
                })));
        }
    }
}
