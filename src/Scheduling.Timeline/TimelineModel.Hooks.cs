using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// 0.7.0: the host callbacks (TimelineOptions.OnEventClick, OnDateClick, OnSelect, OnDragStart...). Pay for play: the class
// that makes their arguments and calls them is built only from the options' setters (TimelineOptions.Hooks), so a host that
// sets none of them carries none of this code. The model calls it through IHostHooks, with plain numbers.
public sealed partial class TimelineModel
{
    /// <summary>What the model asks of the callbacks; built only when a host sets one (see <see cref="TimelineOptions.Hooks"/>).</summary>
    internal interface IHostHooks
    {
        /// <summary>Letters for timeline.mjs (data-hooks): which callbacks are set, so it sends only what is heard.</summary>
        string Flags { get; }

        /// <summary>"h:..." commands from timeline.mjs.</summary>
        void Command(string[] p);

        /// <summary>A double-click on a bar ("dblclick:id:...") or a tap on the selected one ("tapsel:id:..."): true when the host handled it.</summary>
        bool DoubleClick(string[] p);

        /// <summary>The hovered event changed (a finger: the tapped one).</summary>
        void Hover(int? id, string[] p);

        /// <summary>A click or tap on empty space, not on a line.</summary>
        void DateClick(double x, double y, double clientX, double clientY, bool touch, int keys);

        /// <summary>A drag on empty space was let go: true when the callbacks took it (refused, or only reported).</summary>
        bool Create(double x0, double x1, double y);

        /// <summary>Escape on the timeline: the drawn range goes.</summary>
        void Escape();

        /// <summary>The drawn range, while one is kept (Report mode).</summary>
        SelectArgs? Range { get; }

        /// <summary>Clears the drawn range (from code).</summary>
        void ClearRange();

        /// <summary>A drop was handled (Drop): the drag's end, with the bar's snapped offset.</summary>
        void Dropped(double dx, double dy);

        /// <summary>Before an arrow-key step (or + and -): false when the start callback cancelled it.</summary>
        bool KeyStart(int eventId, bool resize);

        /// <summary>After that step.</summary>
        void KeyEnd();

        /// <summary>After every edit, undo and redo (AfterEdit): resources compared with what they were.</summary>
        void Edited();

        /// <summary>The scale changed: the visible range is reported once it settles.</summary>
        void Zoomed();
    }

    /// <summary>Reached only from the callbacks' setters (see <see cref="TimelineOptions.Hooks"/>).</summary>
    internal static IHostHooks NewHooks(TimelineModel model) => new HostHooks(model);

    private readonly IHostHooks? _hooks;

    /// <summary>Which callbacks timeline.mjs should report to (data-hooks); "" without any.</summary>
    internal string HookFlags => _hooks?.Flags ?? "";

    /// <summary>0.7.0: the range drawn on empty space in <see cref="SelectMode.Report"/>, while it is kept; null without one.</summary>
    public SelectArgs? SelectionRange => _hooks?.Range;

    /// <summary>0.7.0: clears the range drawn in <see cref="SelectMode.Report"/> (and calls <see cref="TimelineOptions.OnUnselect"/>).</summary>
    public void ClearSelectionRange() => _hooks?.ClearRange();

    private sealed class HostHooks : IHostHooks
    {
        private readonly TimelineModel m;
        private int? _hovered;

        public HostHooks(TimelineModel model)
        {
            m = model;
            if (m.Options.OnSelectionChanged is { } changed)
            {
                WatchSelection(changed);
            }

            if ((m.Options.OnResourceAdded ?? m.Options.OnResourceChanged ?? m.Options.OnResourceRemoved) is not null)
            {
                Remember();
            }
        }

        private SelectArgs? _range;

        // The last pointer on the timeline was a finger or a pen ("h:in:1"), told by timeline.mjs only when it changes.
        private bool _touch;

        public string Flags
        {
            get
            {
                var o = m.Options;
                return (o.OnEventClick is null ? "" : "c") + (o.OnEventDoubleClick is null ? "" : "d") + (o.OnEventHover is null ? "" : "h")
                    + (o.OnDateClick is null ? "" : "t") + (o.SelectMode == SelectMode.Report ? "r" : "") + (o.CanSelect is null ? "" : "v")
                    + ((o.OnDragStart ?? o.OnDragMove ?? o.OnDragEnd ?? o.OnResizeStart ?? o.OnResizeMove ?? o.OnResizeEnd) is null ? "" : "g")
                    + ((o.OnDragMove ?? o.OnResizeMove) is null ? "" : "m") + (o.OnVisibleRangeChanged is null ? "" : "w")
                    + (o.OnSelectionChanged is null ? "" : "s") + (o.AllowEventTransfer ? "x" : "");
            }
        }

        public SelectArgs? Range => _range;

        public void Command(string[] p)
        {
            switch (p[1])
            {
                case "click" when p.Length >= 9:
                    // A bar clicked or tapped (after it was selected): "h:click:id[@row]:x:y:clientX:clientY:keys:t".
                    if (m.Options.OnEventClick is { } click && Bar(p[2], out var e, out var row))
                    {
                        click(new EventClickArgs(e, row, m.TimeAt(Num(p[3])), m.ClampX(Num(p[5])), m.ClampY(Num(p[6])), p[8] == "1", (int)Num(p[7])));
                    }

                    break;
                case "sq" when p.Length >= 5:
                    // While a range is drawn: may it be? timeline.mjs styles it at once.
                    TimelineJs.HookSay(m.JsKey, Ask(p) is { } ask && (m.Options.CanSelect?.Invoke(ask) ?? true) ? "ok" : "no");
                    break;
                case "sel" when p.Length >= 10:
                    Report(p);
                    break;
                case "unsel":
                    Clear(false);
                    break;
                case "ds" when p.Length >= 5:
                    // A bar's first movement ("h:ds:id[@row]:move|seg..|start|resize:t"): the answer, at once, says go or stop.
                    TimelineJs.HookSay(m.JsKey, DragStart(p[2], p[3], p[4] == "1") ? "ok" : "no");
                    break;
                case "dm" when p.Length >= 4 && _drag is { } d && !d.Keyboard:
                    // Once a frame while it moves (sent only when a move callback is set): "h:dm:dx:dy".
                    Measure(d, Num(p[2]), Num(p[3]));
                    (d.Edge == DragEdge.None ? m.Options.OnDragMove : m.Options.OnResizeMove)?.Invoke(d);
                    break;
                case "de":
                    // Escape (or the browser took the pointer away): the bar went back.
                    End(false);
                    break;
                case "vr":
                    Visible();
                    break;
                case "in" when p.Length >= 3:
                    _touch = p[2] == "1";
                    break;
            }
        }

        // ---- drags ----------------------------------------------------------------------------------

        private DragArgs? _drag;
        private long _dragRecorded;

        private bool DragStart(string key, string mode, bool touch)
        {
            _drag = null;
            if (!Bar(key, out var e, out var row))
            {
                return false;
            }

            var edge = mode == "start" ? DragEdge.Start : mode == "resize" ? DragEdge.End : DragEdge.None;
            return Begin(new DragArgs(m, e, row, edge, touch, keyboard: false));
        }

        public bool KeyStart(int eventId, bool resize)
        {
            _drag = null;
            var e = m.Schedule.Events[eventId];
            return Begin(new DragArgs(m, e, e.ResourceId, resize ? DragEdge.End : DragEdge.None, touch: false, keyboard: true));
        }

        private bool Begin(DragArgs args)
        {
            (args.Edge == DragEdge.None ? m.Options.OnDragStart : m.Options.OnResizeStart)?.Invoke(args);
            if (args.Cancel)
            {
                m.LastAction.Value = m.T(args.Edge == DragEdge.None ? TimelineText.HostStoppedMove : TimelineText.HostStoppedResize);
                return false;
            }

            _drag = args;
            _dragRecorded = m.History.Recorded;
            return true;
        }

        // Where the bar would land with this offset: the drop's own arithmetic, without the edit.
        private void Measure(DragArgs d, double dx, double dy)
        {
            var e = d.Event;
            var shift = m._fold is null ? TimeSpan.FromMinutes(Math.Round(dx / m._pph * 60 / m.Snap) * m.Snap) : m._fold.Shift(d.Edge == DragEdge.End ? e.End : e.Start, dx, m.Snap);
            switch (d.Edge)
            {
                case DragEdge.End:
                    d.Work = m.SnapWork(m.WorkFor(e, m.Schedule.CalendarOf(e).WorkBetween(e.Start, e.End + shift)));
                    break;
                case DragEdge.Start:
                    var calendar = m.Schedule.CalendarOf(e);
                    d.Start = e.Start + shift;
                    d.Work = m.SnapWork(m.WorkFor(e, calendar.WorkBetween(calendar.NextWorkingInstant(d.Start), e.End)));
                    break;
                default:
                    d.Start = e.Start + shift;
                    d.ResourceId = m.MiddleY(e, d.OldResourceId) is var middle and >= 0 ? m.ResourceAt(middle + dy) ?? d.OldResourceId : d.OldResourceId;
                    break;
            }
        }

        public void Dropped(double dx, double dy)
        {
            if (_drag is { } d)
            {
                Measure(d, dx, dy);
            }

            End(true);
        }

        public void KeyEnd() => End(true);

        private void End(bool dropped)
        {
            if (_drag is not { } d)
            {
                return;
            }

            _drag = null;
            var e = d.Event;
            if (dropped && !e.IsRemoved)
            {
                // Where it is now: on the row it was aimed at if it got there, else on the one it was on.
                d.ResourceId = e.IsAssignedTo(d.ResourceId) ? d.ResourceId : e.IsAssignedTo(d.OldResourceId) ? d.OldResourceId : e.ResourceId;
                d.Start = e.Start;
                d.Work = e.Work;
                d.Committed = m.History.Recorded > _dragRecorded && (d.Start != d.OldStart || d.Work != d.OldWork || d.ResourceId != d.OldResourceId);
            }
            else
            {
                d.Start = d.OldStart;
                d.Work = d.OldWork;
                d.ResourceId = d.OldResourceId;
            }

            d.Settled();
            (d.Edge == DragEdge.None ? m.Options.OnDragEnd : m.Options.OnResizeEnd)?.Invoke(d);
        }

        // ---- the visible range ----------------------------------------------------------------------

        private DateTime _shownFrom, _shownTo;

        public void Zoomed()
        {
            if (m.Options.OnVisibleRangeChanged is not null)
            {
                TimelineJs.HookSay(m.JsKey, "vr");
            }
        }

        private void Visible()
        {
            if (m.Options.OnVisibleRangeChanged is not { } hook)
            {
                return;
            }

            var (left, _, width, _) = m._viewport;
            var from = m.TimeAt(left);
            var to = m.TimeAt(left + Math.Max(0, width - m.GridWidth.Peek()));
            if (from == _shownFrom && to == _shownTo)
            {
                return;
            }

            (_shownFrom, _shownTo) = (from, to);
            hook(new VisibleRangeArgs(from, to, m._pph, m.Preset.Peek()?.Name, _touch));
        }

        // ---- resources ------------------------------------------------------------------------------

        private int _resourceVersion = -1;
        private string?[] _names = [];

        public void Edited()
        {
            var o = m.Options;
            if ((o.OnResourceAdded ?? o.OnResourceChanged ?? o.OnResourceRemoved) is null || m.Schedule.ResourceVersion == _resourceVersion)
            {
                return;
            }

            // Compared with the last look: a slot that was not there or was removed and is there is added, and so on.
            _resourceVersion = m.Schedule.ResourceVersion;
            var resources = m.Schedule.Resources;
            var was = _names;
            _names = new string?[resources.Count];
            for (var i = 0; i < resources.Count; i++)
            {
                var r = resources[i];
                var now = r.IsRemoved ? null : r.Name;
                _names[i] = now;
                var before = i < was.Length ? was[i] : null;
                if (now is not null && before is null)
                {
                    o.OnResourceAdded?.Invoke(new ResourceArgs(r, null));
                }
                else if (now is null && before is not null)
                {
                    o.OnResourceRemoved?.Invoke(new ResourceArgs(r, null));
                }
                else if (now is not null && !string.Equals(now, before, StringComparison.Ordinal))
                {
                    o.OnResourceChanged?.Invoke(new ResourceArgs(r, before));
                }
            }
        }

        private void Remember()
        {
            var resources = m.Schedule.Resources;
            _resourceVersion = m.Schedule.ResourceVersion;
            _names = new string?[resources.Count];
            for (var i = 0; i < resources.Count; i++)
            {
                _names[i] = resources[i].IsRemoved ? null : resources[i].Name;
            }
        }

        // ---- the selection --------------------------------------------------------------------------

        private void WatchSelection(Action<SelectionChangedArgs> hook)
        {
            var first = true;
            int[] lastIds = [];
            int? lastPrimary = null;
            (int, int)? lastLink = null;
            var lastMode = false;
            _ = new Effect(() =>
            {
                var ids = m.Selection.Value;
                var primary = m.Selected.Value;
                var link = m.SelectedDependency.Value;
                var mode = m.SelectionMode.Value;
                var list = new int[ids.Count];
                var n = 0;
                foreach (var id in ids)
                {
                    list[n++] = id;
                }

                Sorting.Ints(list);
                if (!first && primary == lastPrimary && link == lastLink && mode == lastMode && list.AsSpan().SequenceEqual(lastIds))
                {
                    return;
                }

                // Remembered before the call: signals the host reads (or writes) in it may run this again at once.
                var report = !first;
                first = false;
                (lastIds, lastPrimary, lastLink, lastMode) = (list, primary, link, mode);
                if (report)
                {
                    hook(new SelectionChangedArgs(list, primary, link, mode, _touch));
                }
            });
        }

        // The event (and the row) of "id" or "id@row".
        private bool Bar(string key, out ScheduledEvent e, out int row)
        {
            var at = key.IndexOf('@');
            var id = TimeText.ParseInt(at < 0 ? key : key.Substring(0, at));
            e = null!;
            row = -1;
            if (!m.Live(id))
            {
                return false;
            }

            e = m.Schedule.Events[id];
            row = at < 0 ? e.ResourceId : TimeText.ParseInt(key.Substring(at + 1));
            return true;
        }

        public bool DoubleClick(string[] p)
        {
            if (m.Options.OnEventDoubleClick is not { } hook || p.Length < 6 || !Bar(p[1], out var e, out var row))
            {
                return false;
            }

            var touch = p[0] == "tapsel";
            var args = new EventClickArgs(e, row, m.TimeAt(Num(p[2])), m.ClampX(Num(p[4])), m.ClampY(Num(p[5])), touch, p.Length > 6 ? (int)Num(p[6]) : 0);
            hook(args);
            return args.Handled;
        }

        public void Hover(int? id, string[] p)
        {
            if (m.Options.OnEventHover is not { } hook || id == _hovered)
            {
                return;
            }

            var touch = p.Length > 4 && p[4] == "t";
            var (x, y) = p.Length > 3 ? (m.ClampX(Num(p[2])), m.ClampY(Num(p[3]))) : (0d, 0d);
            if (_hovered is int was && m.Live(was))
            {
                hook(new EventHoverArgs(m.Schedule.Events[was], false, x, y, touch));
            }

            _hovered = id;
            if (id is int now)
            {
                hook(new EventHoverArgs(m.Schedule.Events[now], true, x, y, touch));
            }
        }

        public void DateClick(double x, double y, double clientX, double clientY, bool touch, int keys)
        {
            if (m.Options.OnDateClick is not { } hook || m.ResourceAt(y) is not int resource)
            {
                return;
            }

            var t = m.TimeAt(x);
            var calendar = m.Schedule.Resources[resource].Calendar ?? m.Schedule.Calendar;
            hook(new DateClickArgs(t, m.SnapTime(x), resource, calendar.NextWorkingInstant(t) == t, m.ClampX(clientX), m.ClampY(clientY), touch, keys));
        }

        // "sq|sel:x0:x1:y...": the range as it would be, or null off the rows.
        private SelectArgs? Ask(string[] p)
        {
            var (x0, x1, y) = (Num(p[2]), Num(p[3]), Num(p[4]));
            return m.ResourceAt(y) is int resource ? NewRange(x0, x1, resource, p.Length > 9 && p[9] == "1") : null;
        }

        private SelectArgs NewRange(double x0, double x1, int resource, bool touch)
        {
            var start = m.SnapTime(Math.Min(x0, x1));
            var calendar = m.Schedule.Resources[resource].Calendar ?? m.Schedule.Calendar;
            return new SelectArgs(start, m.SnapTime(Math.Max(x0, x1)), resource, touch, calendar.NextWorkingInstant(start));
        }

        public bool Create(double x0, double x1, double y)
        {
            if (m.Options.SelectMode == SelectMode.Report)
            {
                return true;
            }

            return m.Options.CanSelect is { } can && m.ResourceAt(y) is int resource
                && !can(NewRange(x0, x1, resource, false));
        }

        // "h:sel:x0:x1:y:left:top:width:height:t": a range let go in Report mode; it stays drawn until cleared.
        private void Report(string[] p)
        {
            if (Ask(p) is not { } args || m.Options.CanSelect?.Invoke(args) == false)
            {
                TimelineJs.HookSay(m.JsKey, "clear");
                return;
            }

            Clear(false);
            args.Left = Num(p[5]);
            args.Top = Num(p[6]);
            args.Width = Num(p[7]);
            args.Height = Num(p[8]);
            _range = args;
            m.LastAction.Value = m.F(TimelineText.SelectedRange, m.When(args.Start), m.When(args.End), m.Schedule.Resources[args.ResourceId].Name);
            m.Options.OnSelect?.Invoke(args);
        }

        public void Escape() => Clear(true);

        public void ClearRange() => Clear(true);

        private void Clear(bool tellJs)
        {
            if (_range is not { } was)
            {
                return;
            }

            _range = null;
            if (tellJs)
            {
                TimelineJs.HookSay(m.JsKey, "clear");
            }

            m.Options.OnUnselect?.Invoke(was);
        }
    }
}
