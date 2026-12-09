using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

/// <summary>
/// 0.7.0: where the time axis may go (<see cref="TimelineOptions.ValidRange"/>), an empty <see cref="Start"/> or
/// <see cref="End"/> leaving that side open.
/// </summary>
public sealed class TimeWindow
{
    public DateTime? Start { get; init; }

    public DateTime? End { get; init; }
}

/// <summary>0.7.0: the hours of each day the axis shows (<see cref="TimelineOptions.VisibleHours"/>): from <see cref="From"/> to <see cref="To"/>, 0 to 24.</summary>
public readonly struct HourRange
{
    public HourRange(int from, int to)
    {
        if (from < 0 || to > 24 || to <= from)
        {
            throw new ArgumentOutOfRangeException(nameof(to), "Visible hours run from 0 to 24, the end after the start.");
        }

        From = from;
        To = to;
    }

    public int From { get; }

    public int To { get; }
}

// 0.7.0: range limits. ValidRange stops the scroll, the zoom, GoTo, Today and ZoomToFit at its ends, with a hatch outside;
// HiddenDays gives days no width; VisibleHours folds the night away at Hours and Days zoom, the hours that show stretched over
// the day's width (a day stays 24 hours' worth of pixels, so as many bars are on screen as without it, and nothing jumps at the
// scale where the hours start to fold). The axis is then piecewise linear:
// X and TimeAt work it out in O(1) with no allocation (whole weeks, then a table for the days of the week). With none of
// them set _limits is null and every mapping is the plain one it always was. Pay for play: RangeLimits is built only by an
// option or a setter here, and is reached through virtual calls, so a download that sets none carries none of it.
public sealed partial class TimelineModel
{
    // Null: no limits. _fold is _limits when it folds the axis (hidden days or hours), else null.
    private AxisLimits? _limits;
    private AxisLimits? _fold;

    /// <summary>0.7.0: bumped when the limits change: the widths, the ticks and the shading read it.</summary>
    private readonly Signal<int> _axisVersion = new(0);

    /// <summary>
    /// 0.7.0 part 2: a signal bumped whenever <see cref="ValidRange"/>, <see cref="HiddenDays"/> or <see cref="VisibleHours"/>
    /// change. Those three read it too, so a host's computed value or view that reads them runs again when they change.
    /// </summary>
    public Signal<int> AxisRevision => _axisVersion;

    internal static AxisLimits NewLimits(TimelineModel model) => new RangeLimits(model);

    /// <summary>0.7.0: where the axis may go (null: anywhere). Set it with <see cref="SetValidRange"/>. A reactive read (see <see cref="AxisRevision"/>).</summary>
    public TimeWindow? ValidRange => _axisVersion.Value >= 0 ? _limits?.Valid : null;

    /// <summary>0.7.0: the days of the week with no width (null: none). Set them with <see cref="SetHiddenDays"/>.</summary>
    public IReadOnlyList<DayOfWeek>? HiddenDays => _axisVersion.Value >= 0 ? _limits?.HiddenDays : null;

    /// <summary>0.7.0: the hours shown at Hours and Days zoom (null: all 24). Set them with <see cref="SetVisibleHours"/>.</summary>
    public HourRange? VisibleHours => _axisVersion.Value >= 0 ? _limits?.Hours : null;

    /// <summary>0.7.0: limits the axis to <paramref name="range"/> (null: none), keeping the time in the middle of the screen where it is if it may.</summary>
    public void SetValidRange(TimeWindow? range) => ChangeLimits(l => l.Valid = range);

    /// <summary>0.7.0: gives these days of the week no width (null or empty: none; not all seven), keeping the time in the middle of the screen.</summary>
    public void SetHiddenDays(IReadOnlyList<DayOfWeek>? days) => ChangeLimits(l => l.SetHidden(days));

    /// <summary>0.7.0: shows only these hours of each day at Hours and Days zoom (null: all 24), keeping the time in the middle of the screen.</summary>
    public void SetVisibleHours(HourRange? hours) => ChangeLimits(l => l.Hours = hours);

    private void ChangeLimits(Action<AxisLimits> change)
    {
        var body = Math.Max(0, _viewport.Width - GridWidth.Peek());
        var centre = TimeAt(_viewport.Left + body / 2);
        _limits ??= new RangeLimits(this);
        change(_limits);
        _limits.Changed();
        _fold = _limits.Folds ? _limits : null;
        _scaleVersion++;
        _axisVersion.Value = _axisVersion.Peek() + 1;
        Revision.Value = Revision.Peek() + 1;
        var left = ClampLeft(X(centre) - body / 2);
        ApplyScale(ClampScale(_pph), left);
        TimelineJs.ScrollToLeft(_viewport.Left);
    }

    /// <summary>A time's x at <paramref name="scale"/> (not the current one).</summary>
    private double XAt(DateTime t, double scale) => _fold is null ? (t - Origin).TotalHours * scale : _fold.X(t, scale);

    /// <summary>The time at x at <paramref name="scale"/>.</summary>
    private DateTime TimeAtScale(double x, double scale) =>
        _fold is null ? Origin + TimeSpan.FromTicks((long)(x / scale * TimeSpan.TicksPerHour)) : _fold.TimeAt(x, scale);

    /// <summary>A scrollLeft kept inside the valid range (a little of the hatch beyond each end may show).</summary>
    private double ClampLeft(double left) => _limits is null ? Math.Max(0, left) : _limits.ClampLeft(Math.Max(0, left));

    /// <summary>A scale no further out than shows the whole valid range.</summary>
    private double ClampScale(double scale) => _limits is null ? scale : _limits.ClampScale(scale);

    /// <summary>"dow,mask,from,to" for timeline.mjs to work times out on a folded axis, or null.</summary>
    public string? FoldAttr
    {
        get
        {
            _ = _axisVersion.Value;
            return _fold?.Attr();
        }
    }

    /// <summary>"x0,x1": the valid range in body pixels at the current scale for timeline.mjs to keep the scroll in, or null.</summary>
    public string? ValidAttr
    {
        get
        {
            _ = _axisVersion.Value;
            _ = Scale.Value;
            return _limits?.ValidAttr();
        }
    }

    /// <summary>The hatch outside the valid range: its two ends as custom properties, or hidden.</summary>
    public string OutOfRangeStyle
    {
        get
        {
            _ = _axisVersion.Value;
            _ = Scale.Value;
            return _limits?.OutStyle() ?? "display:none";
        }
    }

    /// <summary>The calendar's shading on a folded axis, or null on the plain one.</summary>
    internal string? FoldedBackground(WorkCalendar calendar)
    {
        // Read first, so that limits set later redraw it.
        _ = _axisVersion.Value;
        return _fold?.Background(calendar, PxPerHour);
    }

    /// <summary>What the minimap's axis depends on beyond the schedule: on a folded axis, the limits and the scale.</summary>
    internal int MinimapAxisKey
    {
        get
        {
            var version = _axisVersion.Value;
            if (_limits is null)
            {
                return 0;
            }

            _ = Scale.Value;
            return version;
        }
    }

    /// <summary>The ways a limit changes how the axis is drawn and kept; <see cref="RangeLimits"/> does the work.</summary>
    internal abstract class AxisLimits
    {
        public TimeWindow? Valid;
        public HourRange? Hours;

        public abstract IReadOnlyList<DayOfWeek>? HiddenDays { get; }

        public abstract bool Folds { get; }

        public abstract void SetHidden(IReadOnlyList<DayOfWeek>? days);

        public abstract void Changed();

        public abstract double X(DateTime t, double pph);

        public abstract DateTime TimeAt(double x, double pph);

        public abstract string Attr();

        public abstract string? ValidAttr();

        public abstract string? OutStyle();

        public abstract double ClampLeft(double left);

        public abstract double ClampScale(double scale);

        public abstract bool Outside(DateTime t);

        public abstract (DateTime From, DateTime To) Within(DateTime from, DateTime to);

        public abstract string? Background(WorkCalendar calendar, double pph);

        public abstract TimeSpan Shift(DateTime t, double dx, int snap);

        public abstract DateTime Snapped(DateTime t, int snap);

        public abstract bool RefusesToday(DateTime now);

        public abstract bool ZoomToRange(DateTime from, DateTime to, double body);

        public abstract double LeftAt(DateTime t, double onScreen, double scale);

        public abstract void MinimapRanges(List<double> ranges);
    }

    private sealed class RangeLimits(TimelineModel m) : AxisLimits
    {
        private const double Pad = 24;
        private int _hidden;
        private readonly bool[] _visibleAt = new bool[7];
        private readonly int[] _before = new int[8];
        private readonly int[] _nth = new int[7];
        private int _perWeek = 7;

        public override IReadOnlyList<DayOfWeek>? HiddenDays
        {
            get
            {
                if (_hidden == 0)
                {
                    return null;
                }

                // An array, not a list: a list of an enum is its own code in a WebAssembly download.
                var days = new DayOfWeek[System.Numerics.BitOperations.PopCount((uint)_hidden)];
                var n = 0;
                for (var d = 0; d < 7; d++)
                {
                    if ((_hidden & (1 << d)) != 0)
                    {
                        days[n++] = (DayOfWeek)d;
                    }
                }

                return days;
            }
        }

        public override bool Folds => _hidden != 0 || Hours is not null;

        public override void SetHidden(IReadOnlyList<DayOfWeek>? days)
        {
            var mask = 0;
            foreach (var d in days ?? Array.Empty<DayOfWeek>())
            {
                mask |= 1 << (int)d;
            }

            if (mask == 0x7f)
            {
                throw new ArgumentException("At least one day of the week must show.", nameof(days));
            }

            _hidden = mask;
        }

        // The tables for the week from the origin's day: whether each day shows, how many show before it, the n-th that does.
        public override void Changed()
        {
            var dow0 = (int)m.Origin.DayOfWeek;
            _perWeek = 0;
            for (var r = 0; r < 7; r++)
            {
                _before[r] = _perWeek;
                _visibleAt[r] = (_hidden & (1 << ((dow0 + r) % 7))) == 0;
                if (_visibleAt[r])
                {
                    _nth[_perWeek++] = r;
                }
            }

            _before[7] = _perWeek;
        }

        // At Hours and Days zoom (bars, not the canvas) the hours fold; further out only the days do.
        private (double H0, double Span) Day(double pph) =>
            Hours is { } h && pph >= CanvasBelow ? (h.From, h.To - h.From) : (0, 24);

        // Every day that shows is 24 hours wide; its visible hours are stretched over it.
        

        private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        public override double X(DateTime t, double pph)
        {
            var (h0, span) = Day(pph);
            var ticks = (t - m.Origin).Ticks;
            var day = FloorDiv(ticks, TimeSpan.TicksPerDay);
            var hour = (ticks - day * TimeSpan.TicksPerDay) / (double)TimeSpan.TicksPerHour;
            var week = FloorDiv(day, 7);
            var r = (int)(day - week * 7);
            var within = _visibleAt[r] ? Math.Min(Math.Max(hour - h0, 0), span) * 24 / span : 0;
            return ((week * _perWeek + _before[r]) * 24 + within) * pph;
        }

        public override DateTime TimeAt(double x, double pph)
        {
            var (h0, span) = Day(pph);
            var hours = x / pph;
            var k = (long)Math.Floor(hours / 24);
            var within = (hours - k * 24) * span / 24;
            var week = FloorDiv(k, _perWeek);
            var day = week * 7 + _nth[(int)(k - week * _perWeek)];
            return m.Origin + TimeSpan.FromTicks(day * TimeSpan.TicksPerDay + (long)((h0 + within) * TimeSpan.TicksPerHour));
        }

        public override string Attr() =>
            TimeText.Int((int)m.Origin.DayOfWeek) + "," + TimeText.Int(_hidden) + "," + TimeText.Int(Hours?.From ?? 0) + "," + TimeText.Int(Hours?.To ?? 24);

        // The valid range in body pixels now (0 and the width for an open end).
        private (double X0, double X1) Ends()
        {
            var x0 = Valid?.Start is { } s ? Math.Max(0, m.X(s)) : 0;
            var x1 = Valid?.End is { } e ? Math.Min(m.X(m.Horizon.Peek()), m.X(e)) : m.X(m.Horizon.Peek());
            return (x0, Math.Max(x0, x1));
        }

        public override string? ValidAttr()
        {
            if (Valid is null)
            {
                return null;
            }

            var (x0, x1) = Ends();
            return TimeText.Int(F(x0 - Pad)) + "," + TimeText.Int(F(x1 + Pad));
        }

        public override string? OutStyle()
        {
            if (Valid is null)
            {
                return null;
            }

            var (x0, x1) = Ends();
            return "--tl-x0:" + TimeText.Int(F(x0)) + "px;--tl-x1:" + TimeText.Int(F(x1)) + "px";
        }

        public override double ClampLeft(double left)
        {
            if (Valid is null)
            {
                return left;
            }

            var (x0, x1) = Ends();
            var body = Math.Max(0, m._viewport.Width - m.GridWidth.Peek());
            return Math.Max(0, Math.Max(x0 - Pad, Math.Min(left, x1 + Pad - body)));
        }

        public override double ClampScale(double scale)
        {
            if (Valid is not { Start: { } s, End: { } e } || e <= s)
            {
                return scale;
            }

            var body = Math.Max(0, m._viewport.Width - m.GridWidth.Peek());
            if (body < 40)
            {
                return scale;
            }

            // The scale at which the range is as wide as the screen: worked out at 1 px an hour (no hours folded), then again
            // if that is a scale at which they fold (a range that starts or ends inside a day is stretched with it).
            var min = body / Math.Max(1e-6, X(e, 1) - X(s, 1));
            if (min >= CanvasBelow && Hours is not null)
            {
                min = body / Math.Max(1e-6, (X(e, min) - X(s, min)) / min);
            }

            return Math.Max(scale, Math.Min(min, MaxScale));
        }

        public override bool Outside(DateTime t) => Valid is { } v && (v.Start is { } s && t < s || v.End is { } e && t > e);

        public override (DateTime From, DateTime To) Within(DateTime from, DateTime to)
        {
            if (Valid?.Start is { } s && from < s)
            {
                from = s;
            }

            if (Valid?.End is { } e && to > e)
            {
                to = e;
            }

            return (from, to < from ? from : to);
        }

        // On a folded axis, how far a drag of dx pixels moves the time t (snapped), as the plain axis does with dx alone.
        public override TimeSpan Shift(DateTime t, double dx, int snap) => Snapped(m.TimeAt(m.X(t) + dx), snap) - t;

        public override DateTime Snapped(DateTime t, int snap)
        {
            var step = TimeSpan.TicksPerMinute * snap;
            return new DateTime((long)Math.Round(t.Ticks / (double)step) * step);
        }

        public override bool RefusesToday(DateTime now)
        {
            if (!Outside(now))
            {
                return false;
            }

            m.LastAction.Value = "Today (" + TimeText.Date(now) + ") is outside the valid range.";
            return true;
        }

        // ZoomToRange with limits: the span kept inside the valid range, measured on the (folded) axis.
        public override bool ZoomToRange(DateTime from, DateTime to, double body)
        {
            (from, to) = Within(from, to);
            var span = Math.Max(1.0 / 60, m.XAt(to, 1) - m.XAt(from, 1));
            var scale = Math.Min(Math.Max(body / (span * 1.04), MinScale), MaxScale);
            if (scale >= CanvasBelow && Folds)
            {
                scale = Math.Min(Math.Max(body / (Math.Max(1.0 / 60, (m.XAt(to, scale) - m.XAt(from, scale)) / scale) * 1.04), MinScale), MaxScale);
            }

            scale = ClampScale(scale);
            var mid = (m.XAt(from, scale) + m.XAt(to, scale)) / 2;
            var leftHours = (m.TimeAtScale(Math.Max(0, mid - body / 2), scale) - m.Origin).TotalHours;
            if (m.Options.Animate)
            {
                TimelineJs.Glide(scale, leftHours, 200);
            }
            else
            {
                m.GlideTo(scale, leftHours);
            }

            return true;
        }

        // The scrollLeft that puts t onScreen pixels from the left edge at a scale that is not yet the current one, kept in range.
        public override double LeftAt(DateTime t, double onScreen, double scale)
        {
            var keep = m._pph;
            m._pph = scale;
            var left = m.ClampLeft(m.X(t) - onScreen);
            m._pph = keep;
            return left;
        }

        public override void MinimapRanges(List<double> ranges)
        {
            if (Valid is not { } valid)
            {
                return;
            }

            // Tone 8: out of range. Before the start, and after the end.
            var end = m.Hours(m.Horizon.Peek());
            ranges.Add(0);
            ranges.Add(valid.Start is { } s ? m.Hours(s) : 0);
            ranges.Add(8);
            ranges.Add(valid.End is { } e ? m.Hours(e) : end);
            ranges.Add(end);
            ranges.Add(8);
        }

        // The calendar's shading on a folded axis: a week of the days that show, and a day of the hours that show.
        public override string? Background(WorkCalendar calendar, double pph)
        {
            if (!Folds)
            {
                return null;
            }

            var (h0, span) = Day(pph);
            var day = 24 * pph;
            if (day < 6)
            {
                return "background-image:none";
            }

            var f = (Func<double, string>)Fmt;
            var image = new System.Text.StringBuilder("background-image:linear-gradient(to right");
            var at = 0;
            for (var r = 0; r < 7; r++)
            {
                if (!_visibleAt[r])
                {
                    continue;
                }

                var weekday = m.Origin.AddDays(r).DayOfWeek;
                image.Append(calendar.IsWorkingDayOfWeek(weekday) ? ",transparent " : ",var(--tl-weekend) ")
                    .Append(f(at * day)).Append("px ").Append(f((at + 1) * day)).Append("px");
                at++;
            }

            image.Append(')');
            var size = ";background-size:" + f(_perWeek * day) + "px 1px";
            if (24 * pph >= 60)
            {
                image.Append(",linear-gradient(to right");
                var x = 0d;
                foreach (var h in calendar.Hours)
                {
                    var open = Math.Min(Math.Max(h.Start.TotalHours - h0, 0), span) * day / span;
                    var close = Math.Min(Math.Max(h.End.TotalHours - h0, 0), span) * day / span;
                    image.Append(",var(--tl-night) ").Append(f(x)).Append("px ").Append(f(open)).Append("px,transparent ")
                        .Append(f(open)).Append("px ").Append(f(close)).Append("px");
                    x = close;
                }

                image.Append(",var(--tl-night) ").Append(f(x)).Append("px ").Append(f(day)).Append("px)");
                size += "," + f(day) + "px 1px";
            }

            return image.Append(size).ToString();
        }
    }
}
