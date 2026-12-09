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

    private sealed class HostHooks(TimelineModel m) : IHostHooks
    {
        private int? _hovered;
        private SelectArgs? _range;

        public string Flags
        {
            get
            {
                var o = m.Options;
                return (o.OnEventClick is null ? "" : "c") + (o.OnEventDoubleClick is null ? "" : "d") + (o.OnEventHover is null ? "" : "h")
                    + (o.OnDateClick is null ? "" : "t") + (o.SelectMode == SelectMode.Report ? "r" : "") + (o.CanSelect is null ? "" : "v");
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
                    TimelineJs.HookSay(Ask(p) is { } ask && (m.Options.CanSelect?.Invoke(ask) ?? true) ? "ok" : "no");
                    break;
                case "sel" when p.Length >= 10:
                    Report(p);
                    break;
                case "unsel":
                    Clear(false);
                    break;
            }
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
            return m.ResourceAt(y) is int resource
                ? new SelectArgs(m.SnapTime(Math.Min(x0, x1)), m.SnapTime(Math.Max(x0, x1)), resource, p.Length > 9 && p[9] == "1")
                : null;
        }

        public bool Create(double x0, double x1, double y)
        {
            if (m.Options.SelectMode == SelectMode.Report)
            {
                return true;
            }

            return m.Options.CanSelect is { } can && m.ResourceAt(y) is int resource
                && !can(new SelectArgs(m.SnapTime(Math.Min(x0, x1)), m.SnapTime(Math.Max(x0, x1)), resource, false));
        }

        // "h:sel:x0:x1:y:left:top:width:height:t": a range let go in Report mode; it stays drawn until cleared.
        private void Report(string[] p)
        {
            if (Ask(p) is not { } args || m.Options.CanSelect?.Invoke(args) == false)
            {
                TimelineJs.HookSay("clear");
                return;
            }

            Clear(false);
            args.Left = Num(p[5]);
            args.Top = Num(p[6]);
            args.Width = Num(p[7]);
            args.Height = Num(p[8]);
            _range = args;
            m.LastAction.Value = "Selected " + TimeText.DateAndTime(args.Start) + " – " + TimeText.DateAndTime(args.End) + " on " + m.Schedule.Resources[args.ResourceId].Name + ".";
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
                TimelineJs.HookSay("clear");
            }

            m.Options.OnUnselect?.Invoke(was);
        }
    }
}
