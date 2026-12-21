using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// The time scale: a continuous number of pixels per hour, its presets, the header's ticks, and the
// gestures and commands that change it (Ctrl+wheel, pinch, Ctrl+= / Ctrl+- / Ctrl+0, fit, glide).
public sealed partial class TimelineModel
{
    /// <summary>The most detail: 480 px an hour (5 minutes in 40 px).</summary>
    public const double MaxScale = 480;

    /// <summary>The least detail: about 0.055 px an hour (a quarter of a year in about 120 px).</summary>
    public const double MinScale = 0.055;

    /// <summary>Below this many pixels an hour bars are drawn on a canvas, not as elements (Weeks and further out).</summary>
    public const double CanvasBelow = 6;

    /// <summary>
    /// The three zoom levels of 0.2 to 0.5, by index (0 Hours, 1 Days, 2 Weeks): what <see cref="ZoomTo(int)"/>
    /// and <see cref="ZoomIndex"/> count in. The scale is continuous since 0.5 (<see cref="Scale"/>);
    /// <see cref="Presets"/> has these three and two further out.
    /// </summary>
    public static readonly Zoom[] Zooms =
    [
        new("Hours", 40, TickUnit.Hour, TickUnit.Day),
        new("Days", 6, TickUnit.Day, TickUnit.Week),
        new("Weeks", 1.25, TickUnit.Week, TickUnit.Month),
    ];

    /// <summary>The named scales: Hours, Days, Weeks (the <see cref="Zooms"/>), Months and Quarters.</summary>
    public static readonly Zoom[] Presets =
    [
        Zooms[0],
        Zooms[1],
        Zooms[2],
        new("Months", 0.165, TickUnit.Month, TickUnit.Quarter),
        new("Quarters", MinScale, TickUnit.Quarter, TickUnit.Year),
    ];

    // The scale as a plain field, for the geometry (X, TimeAt) that must not subscribe the expensive
    // readers to Scale: they read Rendered, which carries the scale too, so a zoom re-renders them once.
    private double _pph = 6;
    private int _scaleVersion;
    private Zoom? _custom;

    /// <summary>
    /// The current scale in pixels per hour, from <see cref="MinScale"/> to <see cref="MaxScale"/>. Change
    /// it with <see cref="SetScale"/>, a preset or a fit; Ctrl+wheel and pinch change it smoothly.
    /// </summary>
    public Signal<double> Scale { get; } = new(6);

    /// <summary>The preset the scale is at, or null between presets (after a wheel zoom or a fit).</summary>
    public Signal<Zoom?> Preset { get; } = new(Zooms[1]);

    /// <summary>
    /// The nearest of the three <see cref="Zooms"/> (0 Hours, 1 Days, 2 Weeks) to the current scale, for
    /// code written for 0.4's three levels: between presets, and at Months or Quarters, it is the
    /// nearest of the three (Weeks), so read <see cref="Scale"/> or <see cref="Preset"/> for the exact one.
    /// </summary>
    public Signal<int> ZoomIndex { get; } = new(1);

    /// <summary>The current zoom: the preset, or (between presets) one named "Custom" at the current scale, with the header's units.</summary>
    public Zoom Zoom
    {
        get
        {
            var scale = Scale.Value;
            if (Preset.Value is { } preset)
            {
                return preset;
            }

            if (_custom is null || _custom.PxPerHour != scale)
            {
                var (minor, major) = UnitsAt(scale);
                _custom = new Zoom("Custom", scale, minor, major);
            }

            return _custom;
        }
    }

    /// <summary>The current scale (a signal read: <see cref="Scale"/>).</summary>
    public double PxPerHour => Scale.Value;

    /// <summary>
    /// How far a drag snaps at the current scale, in minutes: 5 when an hour is 120 px or wider, 15 (the
    /// <see cref="SnapMinutes"/> of every release so far) down to the canvas at <see cref="CanvasBelow"/>
    /// px an hour (Days), and 60 below that (only code that turns a canvas position into a time).
    /// </summary>
    public int SnapStepMinutes => SnapAt(Scale.Value);

    private static int SnapAt(double pph) => pph >= 120 ? 5 : pph >= CanvasBelow ? SnapMinutes : 60;

    private int Snap => SnapAt(_pph);

    // ---- changing it ----------------------------------------------------------------------------

    /// <summary>
    /// Sets the scale to <paramref name="pxPerHour"/> (clamped to <see cref="MinScale"/>..<see cref="MaxScale"/>),
    /// keeping the time at body x <paramref name="anchorX"/> (by default the middle of the screen) where it is
    /// on screen, as Ctrl+wheel does. Jumps: no glide.
    /// </summary>
    public void SetScale(double pxPerHour, double? anchorX = null)
    {
        if (double.IsNaN(pxPerHour))
        {
            return;
        }

        var newLeft = ScaleAbout(ClampScale(Math.Min(Math.Max(pxPerHour, MinScale), MaxScale)), anchorX);
        TimelineJs.ScrollToLeft(JsKey, newLeft);
    }

    /// <summary>Changes the zoom keeping the time at the centre of the screen where it was.</summary>
    public void ZoomTo(int index) => ZoomTo(index, null);

    /// <summary>Changes the zoom keeping the time at body x <paramref name="anchorX"/> (or the centre) where it is on screen.</summary>
    private void ZoomTo(int index, double? anchorX)
    {
        if (index < 0 || index >= Presets.Length || Presets[index].PxPerHour == _pph)
        {
            return;
        }

        // Before the re-render, so the bars at the new scale ease in.
        if (Options.Animate)
        {
            TimelineJs.Fx(JsKey, "zoom");
        }

        TimelineJs.ScrollToLeft(JsKey, ScaleAbout(ClampScale(Presets[index].PxPerHour), anchorX));
    }

    /// <summary>Jumps to a preset by name ("Hours", "Days", "Weeks", "Months", "Quarters"; any case). Returns whether there is one.</summary>
    public bool ZoomToPreset(string name)
    {
        for (var i = 0; i < Presets.Length; i++)
        {
            if (string.Equals(Presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                ZoomTo(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>Jumps to a preset by its index in <see cref="Presets"/> (0 Hours .. 4 Quarters).</summary>
    public void ZoomToPreset(int index) => ZoomTo(index);

    /// <summary>
    /// Changes the zoom to <c>Zooms[index]</c> keeping the time at body x <paramref name="anchorX"/> where it
    /// was on screen (by default the centre of the screen). Returns the new scrollLeft (it does not scroll).
    /// </summary>
    public double SetZoom(int index, double? anchorX = null) =>
        index < 0 || index >= Presets.Length ? _viewport.Left : ScaleAbout(ClampScale(Presets[index].PxPerHour), anchorX);

    /// <summary>Glides so that the whole project, start to end, fits the visible width. Returns false before the timeline has a size.</summary>
    public bool ZoomToFit() => ZoomToRange(Schedule.ProjectStart, Schedule.ProjectEnd);

    /// <summary>Glides so that every selected event fits the visible width. Returns false with nothing selected.</summary>
    public bool ZoomToSelection()
    {
        DateTime? from = null, to = null;
        foreach (var id in SelectedIds())
        {
            if (!Live(id))
            {
                continue;
            }

            var e = Schedule.Events[id];
            from = from is { } f && f <= e.Start ? f : e.Start;
            to = to is { } t && t >= e.End ? t : e.End;
        }

        return from is { } a && to is { } b && ZoomToRange(a, b);
    }

    /// <summary>
    /// Glides (200 ms; at once with reduced motion or <see cref="TimelineOptions.Animate"/> off) to the scale
    /// at which <paramref name="from"/> to <paramref name="to"/> fills the visible width, with a little room
    /// at each side; a span too short for <see cref="MaxScale"/> is centred. Returns false before the
    /// timeline has a size.
    /// </summary>
    public bool ZoomToRange(DateTime from, DateTime to)
    {
        var body = Math.Max(0, _viewport.Width - GridWidth.Peek());
        if (body < 40)
        {
            return false;
        }

        if (to < from)
        {
            (from, to) = (to, from);
        }

        if (_limits is not null)
        {
            return _limits.ZoomToRange(from, to, body);
        }

        var hours = Math.Max(1.0 / 60, (to - from).TotalHours);
        var scale = Math.Min(Math.Max(body / (hours * 1.04), MinScale), MaxScale);
        var mid = ((from - Origin).TotalHours + hours / 2) * scale;
        var leftHours = Math.Max(0, mid - body / 2) / scale;
        if (Options.Animate)
        {
            TimelineJs.Glide(JsKey, scale, leftHours, 200);
        }
        else
        {
            GlideTo(scale, leftHours);
        }

        return true;
    }

    /// <summary>One step of a glide (from timeline.mjs) or its end: this scale, and this time at the left edge.</summary>
    private void GlideTo(double scale, double leftHours)
    {
        scale = ClampScale(Math.Min(Math.Max(scale, MinScale), MaxScale));
        // 0.7.0: with limits the hours are a time (from the origin), placed on the axis as it is at that scale.
        var left = _limits is null ? Math.Max(0, leftHours * scale) : _limits.LeftAt(Origin.AddHours(leftHours), 0, scale);
        left = ApplyScale(scale, left);
        TimelineJs.ScrollToLeft(JsKey, left);
    }

    /// <summary>The new scrollLeft for <paramref name="scale"/> about body x <paramref name="anchorX"/>; applies the scale.</summary>
    private double ScaleAbout(double scale, double? anchorX)
    {
        var (left, _, width, _) = _viewport;
        var body = Math.Max(0, width - GridWidth.Peek());
        var onScreen = anchorX is double a ? Math.Min(Math.Max(a - left, 0), body) : body / 2;
        var anchorHours = (left + onScreen) / _pph;
        var newLeft = _limits is null ? Math.Max(0, anchorHours * scale - onScreen) : _limits.LeftAt(TimeAt(left + onScreen), onScreen, scale);
        return ApplyScale(scale, newLeft);
    }

    /// <summary>
    /// The scale and the scroll position change together: the cheap readers (widths, markers) follow
    /// <see cref="Scale"/>, then the window (which carries the scale) is set once, so the rows, bars and
    /// ticks are worked out once per zoom step. Returns the scroll position it set.
    /// </summary>
    private double ApplyScale(double scale, double newLeft)
    {
        var (_, top, width, height) = _viewport;
        _viewport = (newLeft, top, width, height);
        if (scale != _pph)
        {
            _pph = scale;
            _scaleVersion++;
            Scale.Value = scale;
            var preset = PresetAt(scale);
            if (!ReferenceEquals(Preset.Peek(), preset))
            {
                Preset.Value = preset;
            }

            var nearest = NearestZoom(scale);
            if (ZoomIndex.Peek() != nearest)
            {
                ZoomIndex.Value = nearest;
            }

            _hooks?.Zoomed();
        }

        // 0.10.1: a first render opened on a time (TimelineViewport.Start, Today) that is zoomed before the page measures it
        // (a host's SetScale in its setup) stays opened on that time: the window is the one around it at the new scale, as
        // the offset the stylesheet draws (OpeningStyle). Zoomed about any other point, the HTML showed one day's window
        // drawn at another day's offset, and the page scrolled there when it started.
        if (_opening is not null && _firstView?.Peek() == true)
        {
            newLeft = OpeningLeft(width);
            _viewport = (newLeft, top, width, height);
        }

        Rewindow(newLeft, top, width, height);
        return newLeft;
    }

    private static Zoom? PresetAt(double scale)
    {
        foreach (var p in Presets)
        {
            if (Math.Abs(scale - p.PxPerHour) <= p.PxPerHour * 1e-6)
            {
                return p;
            }
        }

        return null;
    }

    /// <summary>Of the three <see cref="Zooms"/>, the one nearest the scale (on a log scale).</summary>
    private static int NearestZoom(double scale)
    {
        var best = 0;
        for (var i = 1; i < Zooms.Length; i++)
        {
            if (Math.Abs(Math.Log(scale / Zooms[i].PxPerHour)) < Math.Abs(Math.Log(scale / Zooms[best].PxPerHour)))
            {
                best = i;
            }
        }

        return best;
    }

    // ---- the header ---------------------------------------------------------------------------------

    // From finest to coarsest, with a typical length in hours (a month and longer: the average).
    private static readonly TickUnit[] Ladder =
    [
        TickUnit.FiveMinutes, TickUnit.QuarterHour, TickUnit.Hour, TickUnit.ThreeHours, TickUnit.SixHours,
        TickUnit.Day, TickUnit.Week, TickUnit.Month, TickUnit.Quarter, TickUnit.Year,
    ];

    private static double HoursOf(TickUnit unit) => unit switch
    {
        TickUnit.FiveMinutes => 5.0 / 60,
        TickUnit.QuarterHour => 0.25,
        TickUnit.Hour => 1,
        TickUnit.ThreeHours => 3,
        TickUnit.SixHours => 6,
        TickUnit.Day => 24,
        TickUnit.Week => 168,
        TickUnit.Month => 730.5,
        TickUnit.Quarter => 2191.5,
        _ => 8766,
    };

    /// <summary>
    /// The narrowest a minor tick may be: 48 px, or 40 px for an hour and finer (their labels are two to five
    /// characters; this keeps the Hours preset's hourly ticks, 40 px wide, as they have always been).
    /// </summary>
    private static double MinTickWidth(TickUnit unit) => unit is TickUnit.FiveMinutes or TickUnit.QuarterHour or TickUnit.Hour or TickUnit.ThreeHours or TickUnit.SixHours ? 40 : 48;

    /// <summary>
    /// The header's units at a scale: the minor unit is the finest whose tick is wide enough
    /// (<see cref="MinTickWidth"/>); the major is the next natural one up (minutes and hours: the day; a
    /// day: the week; a week: the month; a month: the quarter when a quarter is 160 px or wider, else the
    /// year; a quarter: the year).
    /// </summary>
    public static (TickUnit Minor, TickUnit Major) UnitsAt(double pxPerHour)
    {
        var minor = TickUnit.Year;
        foreach (var unit in Ladder)
        {
            if (HoursOf(unit) * pxPerHour >= MinTickWidth(unit) - 1e-6)
            {
                minor = unit;
                break;
            }
        }

        var major = minor switch
        {
            TickUnit.Day => TickUnit.Week,
            TickUnit.Week => TickUnit.Month,
            TickUnit.Month => HoursOf(TickUnit.Quarter) * pxPerHour >= 160 ? TickUnit.Quarter : TickUnit.Year,
            TickUnit.Quarter or TickUnit.Year => TickUnit.Year,
            _ => TickUnit.Day,
        };
        return (minor, major);
    }

    /// <summary>The header's minor unit now (the group load strips and the summary row count in it).</summary>
    private TickUnit MinorUnit => UnitsAt(_pph).Minor;

    public IReadOnlyList<Tick> VisibleTicks()
    {
        var w = Rendered.Value;
        _ = _axisVersion.Value;
        var pph = _pph;
        var (minor, major) = UnitsAt(pph);
        var from = TimeAt(w.X0);
        var to = TimeAt(w.X1);
        // 0.9.3: no day marked as today before the page has measured the timeline (InitialViewport: a prerender's today is old).
        var today = _firstView?.Value == true ? DateTime.MinValue : Shown(Now()).Date;
        var ticks = new List<Tick>();
        _ = _zoneVersion.Value;
        var zone = _fold is null ? DisplayZone : null;
        if (major != minor)
        {
            AddTicks(ticks, major, true, from, to, pph, today, zone);
        }

        AddTicks(ticks, minor, false, from, to, pph, today, zone);

        // 0.7.0 part 3: the second zone's row, after them (RenderTick knows its ticks by their keys).
        if (_secondZone is not null)
        {
            AddSecondZone(ticks, minor, from, to);
        }

        (_ticks, _nextTicks) = (_nextTicks, _ticks);
        _nextTicks.Clear();
        return ticks;
    }

    /// <summary>
    /// 0.7.0 part 2 (exports): the header's ticks from <paramref name="from"/> to <paramref name="to"/> as they would be with the
    /// time drawn <paramref name="scale"/> times as wide (the units chosen for that width), majors first; X and Width stay in
    /// the body's pixels at the current zoom. Hidden days and hours have no tick.
    /// </summary>
    public IReadOnlyList<Tick> TicksBetween(DateTime from, DateTime to, double scale = 1)
    {
        var pph = _pph * scale;
        var (minor, major) = UnitsAt(pph);
        var ticks = new List<Tick>();
        foreach (var (unit, isMajor) in major != minor ? [(major, true), (minor, false)] : new[] { (minor, false) })
        {
            if (DisplayZone is { } zone && _fold is null)
            {
                // 0.7.0 part 3: in the display zone (exports).
                var at = ticks.Count;
                AddTicks(ticks, unit, isMajor, from, to, pph, default, zone, false);
                for (var i = at; i < ticks.Count; i++)
                {
                    ticks[i] = ticks[i] with { X = ticks[i].X / scale, Width = ticks[i].Width / scale };
                }

                continue;
            }

            for (var t = Floor(from, unit); t < to; t = Next(t, unit))
            {
                var x = X(t);
                var w = X(Next(t, unit)) - x;
                if (w * scale >= 0.5)
                {
                    ticks.Add(new Tick("", x, w, TickLabel(_fold is null ? t : TimeAt(x), unit, isMajor, HoursOf(unit) * pph), isMajor));
                }
            }
        }

        return ticks;
    }

    // 0.7.0 part 3: with a zone (a schedule of UTC instants), t runs through the zone's own times (a day there may be 23 or 25
    // hours long, and is marked) and each tick stands at its UTC instant; without one t is the axis time itself.
    private void AddTicks(List<Tick> ticks, TickUnit unit, bool major, DateTime from, DateTime to, double pph, DateTime today, TimeZoneRules? zone = null, bool keep = true)
    {
        var width = HoursOf(unit) * pph;
        for (var t = Floor(zone is null ? from : zone.ToLocal(from), unit); ; t = Next(t, unit))
        {
            var u = zone is null ? t : zone.ToUtc(t);
            if (u >= to)
            {
                break;
            }

            var next = Next(t, unit);
            var nu = zone is null ? next : zone.ToUtc(next);
            var x = _fold is null ? (u - Origin).TotalHours * pph : X(u);
            var isToday = unit == TickUnit.Day && t == today;
            var weekend = unit == TickUnit.Day && !Schedule.Calendar.IsWorkingDayOfWeek(t.DayOfWeek);
            var key = keep ? string.Concat(major ? "M" : "m", TimeText.Int(u.Ticks), "|", TimeText.Int(_scaleVersion), isToday ? "|today" : "") : "";
            if (!keep || !_ticks.TryGetValue(key, out var tick))
            {
                var tw = _fold is null ? (nu - u).TotalHours * pph : X(nu) - x;
                if (tw < 0.5)
                {
                    // 0.7.0: a hidden day or hour has no tick (nor an hour the clocks skip).
                    continue;
                }

                // A tick whose start is folded away is labelled with the first time that shows (07 rather than 06).
                var hours = (nu - u).Ticks / TimeSpan.TicksPerHour;
                tick = new Tick(key, x, tw, TickLabel(_fold is null ? t : TimeAt(x), unit, major, width), major, isToday, weekend)
                {
                    Mark = zone is not null && unit == TickUnit.Day && hours != 24 ? F(TimelineText.Hours, TimeText.Int(hours)) : null,
                };
            }

            if (keep)
            {
                _nextTicks[key] = tick;
            }

            ticks.Add(tick);
        }
    }

    /// <summary>A tick's label: "09:15", "09", "Mon 14" (a major: "Monday 14 December"), "14 Dec" or "W51" (a major: "Week of 14 Dec"), "Dec 2026" or "Dec" (a major: "December 2026"), "Q4 2026", "2026".</summary>
    // 0.7.0 part 3: in the timeline's locale (names, clock, patterns).
    internal string TickLabel(DateTime t, TickUnit unit, bool major, double width) => unit switch
    {
        TickUnit.FiveMinutes or TickUnit.QuarterHour => Locale.Clock(t),
        TickUnit.Hour or TickUnit.ThreeHours or TickUnit.SixHours => Locale.Hour(t),
        TickUnit.Day => major ? Locale.LongDay(t) : Locale.DayTick(t),
        TickUnit.Week => major ? F(TimelineText.WeekOf, Locale.DayMonth(t)) : width >= 64 ? Locale.DayMonth(t) : T(TimelineText.WeekShort) + TimeText.Int(TimeText.IsoWeek(t)),
        TickUnit.Month => major ? Locale.MonthYear(t, true) : width >= 72 ? Locale.MonthYear(t, false) : Locale.ShortMonths[t.Month - 1],
        TickUnit.Quarter => T(TimelineText.QuarterShort) + TimeText.Int((t.Month + 2) / 3) + (major || width >= 64 ? " " + TimeText.Int(t.Year) : ""),
        _ => TimeText.Int(t.Year),
    };

    private DateTime Floor(DateTime t, TickUnit unit) => unit switch
    {
        TickUnit.FiveMinutes => new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute / 5 * 5, 0),
        TickUnit.QuarterHour => new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute / 15 * 15, 0),
        TickUnit.Hour => new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0),
        TickUnit.ThreeHours => new DateTime(t.Year, t.Month, t.Day, t.Hour / 3 * 3, 0, 0),
        TickUnit.SixHours => new DateTime(t.Year, t.Month, t.Day, t.Hour / 6 * 6, 0, 0),
        TickUnit.Day => t.Date,
        TickUnit.Week => t.Date.AddDays(-Locale.DayIndex(t.DayOfWeek)),
        TickUnit.Month => new DateTime(t.Year, t.Month, 1),
        TickUnit.Quarter => new DateTime(t.Year, (t.Month - 1) / 3 * 3 + 1, 1),
        _ => new DateTime(t.Year, 1, 1),
    };

    private static DateTime Next(DateTime t, TickUnit unit) => unit switch
    {
        TickUnit.FiveMinutes => t.AddMinutes(5),
        TickUnit.QuarterHour => t.AddMinutes(15),
        TickUnit.Hour => t.AddHours(1),
        TickUnit.ThreeHours => t.AddHours(3),
        TickUnit.SixHours => t.AddHours(6),
        TickUnit.Day => t.AddDays(1),
        TickUnit.Week => t.AddDays(7),
        TickUnit.Month => t.AddMonths(1),
        TickUnit.Quarter => t.AddMonths(3),
        _ => t.AddYears(1),
    };
}
