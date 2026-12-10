using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0 part 2: how the year view tints a day by its load (<see cref="CalendarOptions.YearScale"/>): by the hours of its
/// events, by their count, or by a value of the host's. Five steps (the tokens <c>--cal-load-1</c> to <c>--cal-load-5</c>)
/// from a little to <c>full</c> or more; 0 for <c>full</c> takes the busiest day of the year shown. The year's code (its
/// layout, its load buckets, its view) is only in an app that makes one of these.
/// </summary>
public abstract class YearScale
{
    private protected YearScale(double full) => Full = full;

    /// <summary>The value that takes the darkest step (0: the busiest day of the year shown).</summary>
    public double Full { get; }

    /// <summary>The hours of the shown resources' events on the day (an event over midnight is cut at it).</summary>
    public static YearScale Hours(double full = 0) => new YearLoad(0, full, null);

    /// <summary>The number of the shown resources' events on the day.</summary>
    public static YearScale Count(double full = 0) => new YearLoad(1, full, null);

    /// <summary>The host's own load of a day (display date); <paramref name="full"/> takes the darkest step.</summary>
    public static YearScale Custom(Func<DateTime, double> load, double full = 1) => new YearLoad(2, full, load ?? throw new ArgumentNullException(nameof(load)));

    // The year's layout and view: overridden by the only kind there is (YearLoad), so that an app that never makes a scale
    // carries none of it.
    internal abstract CalendarLayoutResult Lay(CalendarModel m, DateTime date, (int W, int H) size, bool narrow);

    // A command from calendar.mjs the year knows ("yday", "yrange", "ymonth"), and its keys.
    internal abstract bool Command(CalendarModel m, string[] p);

    internal abstract bool Key(CalendarModel m, string key);

    // The view (CalendarView.Year.cs; the tests build the model alone).
    internal virtual object? Render(object view) => null;
}

/// <summary>0.8.0 part 2: a month of the year view: its name and its days.</summary>
public sealed class YearMonth
{
    internal YearMonth(string key) => Key = key;

    public string Key { get; }

    /// <summary>Its first day.</summary>
    public DateTime Date { get; init; }

    public string Name { get; init; } = "";

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    /// <summary>Its days, from the first.</summary>
    public IReadOnlyList<YearDay> Days { get; init; } = [];
}

/// <summary>0.8.0 part 2: a day of the year view and its load.</summary>
public sealed class YearDay
{
    internal YearDay(string key) => Key = key;

    public string Key { get; }

    /// <summary>Its place in the year (from 0, 1 January).</summary>
    public int Index { get; init; }

    public DateTime Date { get; init; }

    /// <summary>0 (nothing) to 5 (full or more).</summary>
    public int Level { get; init; }

    public int Count { get; init; }

    public double Hours { get; init; }

    public bool Today { get; init; }

    public bool Outside { get; init; }

    public bool Picked { get; init; }

    /// <summary>"12 March: 5 events, 14 h".</summary>
    public string Tip { get; init; } = "";

    public string Number { get; init; } = "";

    /// <summary>Inside its month's box.</summary>
    public int X { get; init; }

    public int Y { get; init; }
}

// The only YearScale there is: its layout here, its view in CalendarView.Year.cs (a partial: the tests build the model alone).
internal sealed partial class YearLoad(int kind, double full, Func<DateTime, double>? load) : YearScale(full)
{
    public int Kind { get; } = kind;

    public Func<DateTime, double>? Load { get; } = load;

    internal override CalendarLayoutResult Lay(CalendarModel m, DateTime date, (int W, int H) size, bool narrow) => m.BuildYear(this, date, size, narrow);

    internal override bool Command(CalendarModel m, string[] p)
    {
        switch (p[0])
        {
            case "yday" when p.Length >= 3:
                m.YearDayClick(TimeText.ParseInt(p[1]));
                return true;
            case "yrange" when p.Length >= 4:
                m.YearRange(TimeText.ParseInt(p[1]), TimeText.ParseInt(p[2]), p[3] == "1");
                return true;
            case "ymonth" when p.Length >= 2:
                m.YearMonthClick(TimeText.ParseInt(p[1]));
                return true;
        }

        return false;
    }

    internal override bool Key(CalendarModel m, string key) => m.YearKey(key);

    // A day's step: 0 for nothing, then five steps up to full.
    internal static int Level(double value, double full) => value <= 0 ? 0 : Math.Min(5, 1 + (int)(4.9999 * value / full));
}

public sealed partial class CalendarModel
{
    /// <summary>Pixels: a month's name over its days, the weekday letters, the gap between months.</summary>
    internal const int YearMonthHead = 30, YearWeekdays = 20, YearGap = 16;

    private readonly Signal<YearScale?> _yearScale;

    /// <summary>How the year view tints its days (<see cref="CalendarOptions.YearScale"/> to start with).</summary>
    public YearScale? YearScaleShown => _yearScale.Value;

    /// <summary>Tints the year's days by another scale.</summary>
    public void SetYearScale(YearScale scale) => _yearScale.Value = scale ?? throw new ArgumentNullException(nameof(scale));

    // The days picked by a drag in the year (the range OnSelect was given), or none.
    private readonly Signal<(DateTime From, DateTime To)> _yearPick = new(default);

    // The load of each day of a year, bucketed once per change of the schedule, the resources shown or the year.
    private (int Year, int Revision, IReadOnlyList<int>? Resources, int Zone) _loadKey = (-1, -1, null, -1);
    private double[] _loadHours = [];
    private int[] _loadCount = [];

    /// <summary>
    /// The hours and the number of events (that show) on each day of <paramref name="year"/>, in the display zone: one pass
    /// over the schedule, kept until the schedule, the resources shown or the year change.
    /// </summary>
    public (double[] Hours, int[] Count) YearLoadOf(int year)
    {
        var key = (year, Timeline.Revision.Peek(), _resources.Peek(), Timeline.ZoneRevision.Peek());
        if (key == _loadKey)
        {
            return (_loadHours, _loadCount);
        }

        var first = new DateTime(year, 1, 1);
        var days = DateTime.IsLeapYear(year) ? 366 : 365;
        var hours = new double[days];
        var count = new int[days];
        var from = Back(first);
        var to = Back(first.AddYears(1));
        foreach (var e in Schedule.Events)
        {
            if (e.IsRemoved || e.Start >= to || e.End < from || e.End == from && e.Start < from || !Passes(e))
            {
                continue;
            }

            var s = Shown(e.Start);
            var t = Shown(e.End);
            var d0 = s.Date;
            // An event cut by the year's edges: counted on the days inside.
            var d1 = e.IsMilestone || t <= s ? d0 : t.AddTicks(-1).Date;
            var i0 = Math.Max(0, (int)(d0 - first).TotalDays);
            var i1 = Math.Min(days - 1, (int)(d1 - first).TotalDays);
            for (var i = i0; i <= i1; i++)
            {
                count[i]++;
                if (d0 == d1)
                {
                    hours[i] += e.End > e.Start ? (e.End - e.Start).TotalHours : 0;
                    continue;
                }

                // Over midnight: the hours of each day it covers (real hours: a day of 23 or 25 counts as it is).
                var day = first.AddDays(i);
                var a = Max(e.Start, Back(day));
                var b = Min(e.End, Back(day.AddDays(1)));
                if (b > a)
                {
                    hours[i] += (b - a).TotalHours;
                }
            }
        }

        (_loadKey, _loadHours, _loadCount) = (key, hours, count);
        return (hours, count);
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    // Twelve months in a grid: four across on a wide screen, three, two, one on a phone. A day's tint is one of five classes
    // (precomputed colours, no colour-mix per cell); its words are made here once per change.
    internal CalendarLayoutResult BuildYear(YearLoad scale, DateTime date, (int W, int H) size, bool narrow)
    {
        _ = _yearPick.Value;
        var l = Locale;
        var year = date.Year;
        var (hours, count) = YearLoadOf(year);
        var first = new DateTime(year, 1, 1);
        var today = TodayDate;
        // A phone: one month a row, days of 44 px or more (a finger's target).
        var across = narrow ? 1 : size.W >= 1100 ? 4 : size.W >= 820 ? 3 : 2;
        var pad = narrow ? 8 : 12;
        var boxW = (size.W - pad * 2 - YearGap * (across - 1)) / across;
        var cell = narrow ? Math.Max(44, Math.Min(56, (boxW - 8) / 7)) : Math.Max(24, Math.Min(40, (boxW - 8) / 7));
        var boxH = YearMonthHead + YearWeekdays + 6 * cell + 4;

        // The value of each day, and the full step.
        var values = new double[hours.Length];
        var full = scale.Full;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = scale.Kind switch { 0 => hours[i], 1 => count[i], _ => scale.Load!(first.AddDays(i)) };
            if (scale.Full <= 0 && values[i] > full)
            {
                full = values[i];
            }
        }

        if (full <= 0)
        {
            full = 1;
        }

        var (pick0, pick1) = _yearPick.Peek();
        var months = new List<YearMonth>(12);
        for (var mo = 0; mo < 12; mo++)
        {
            var start = first.AddMonths(mo);
            var lead = l.DayIndex(start.DayOfWeek);
            var n = DateTime.DaysInMonth(year, mo + 1);
            var list = new List<YearDay>(n);
            for (var d = 0; d < n; d++)
            {
                var day = start.AddDays(d);
                var i = (int)(day - first).TotalDays;
                var v = values[i];
                var level = YearLoad.Level(v, full);
                var h = (int)Math.Round(hours[i]);
                var tip = TimelineLocale.Fill(CalendarWords.Of(l, CalendarText.YearTip), LongDayMonth(day), Fill(CalendarText.EventsCount, TimeText.Int(count[i])),
                    Timeline.F(TimelineText.Hours, TimeText.Int(h)));
                var at = lead + d;
                var picked = pick1 >= pick0 && pick0 != default && day >= pick0 && day <= pick1;
                var x = 4 + at % 7 * cell;
                var y = YearMonthHead + YearWeekdays + at / 7 * cell;
                var key = "y" + TimeText.Iso(day) + "|" + TimeText.Int(level) + "|" + tip + (day == today ? "|t" : "") + (picked ? "|p" : "") + "|" + TimeText.Int(x) + "," + TimeText.Int(y) + "," + TimeText.Int(cell);
                list.Add(Keep(_cells2, _nextCells2, key, k => new YearDay(k)
                {
                    Index = i, Date = day, Level = level, Count = count[i], Hours = hours[i], Today = day == today, Outside = OutsideValid(day), Picked = picked,
                    Tip = tip, Number = TimeText.Int(day.Day), X = x, Y = y,
                }));
            }

            var col = mo % across;
            var row = mo / across;
            var name = l.Months[mo];
            var mkey = "m" + TimeText.Int(year) + "-" + TimeText.Int(mo) + "|" + name + "|" + TimeText.Int(col) + "," + TimeText.Int(row) + "," + TimeText.Int(boxW) + "," + TimeText.Int(cell) + "|" + TimeText.Int(list.Count) + "|" + l.Name + (narrow ? "|n" : "");
            // A month is kept while none of its days changed (its key holds the days' keys' hash).
            var hash = 17;
            foreach (var yd in list)
            {
                hash = hash * 31 + yd.Key.GetHashCode(StringComparison.Ordinal);
            }

            months.Add(Keep(_months, _nextMonths, mkey + "|" + TimeText.Int(hash), k => new YearMonth(k)
            {
                Date = start, Name = name, X = pad + col * (boxW + YearGap), Y = pad + row * (boxH + YearGap), Width = boxW, Height = boxH, Days = list,
            }));
        }

        Swap(ref _cells2, ref _nextCells2);
        Swap(ref _months, ref _nextMonths);
        var rows = (11 / across) + 1;
        var names = new List<string>(7);
        for (var c = 0; c < 7; c++)
        {
            var dow = (DayOfWeek)(((int)l.FirstDayOfWeek + c) % 7);
            var s = l.ShortDays[(int)dow];
            names.Add(s.Substring(0, Math.Min(narrow ? 1 : 2, s.Length)));
        }

        return new CalendarLayoutResult
        {
            View = CalendarViewKind.Year, Narrow = narrow, YearMonths = months, CellWidth = cell, WeekdayNames = names, YearAcross = across,
            BodyHeight = pad * 2 + rows * boxH + (rows - 1) * YearGap, Days = [],
        };
    }

    private Dictionary<string, YearDay> _cells2 = new(), _nextCells2 = new();
    private Dictionary<string, YearMonth> _months = new(), _nextMonths = new();

    internal string YearCellId(int index) => InstanceKey + "-y" + TimeText.Int(index);

    // A month's name clicked: OnNavLink, or the month opens.
    internal void YearMonthClick(int month)
    {
        _yearPick.Value = default;
        NavLink(new DateTime(Date.Peek().Year, Math.Max(1, Math.Min(12, month + 1)), 1), CalendarViewKind.Month);
    }

    // A day of the year view clicked or tapped: OnNavLink, or that day opens.
    internal void YearDayClick(int index)
    {
        var day = new DateTime(Date.Peek().Year, 1, 1).AddDays(index);
        FocusDay.Value = day;
        _yearPick.Value = default;
        NavLink(day, CalendarViewKind.Day);
    }

    // Days dragged across in the year: reported (OnSelect), and kept picked until the next click.
    internal void YearRange(int a, int b, bool touch)
    {
        var first = new DateTime(Date.Peek().Year, 1, 1);
        var d0 = first.AddDays(Math.Min(a, b));
        var d1 = first.AddDays(Math.Max(a, b));
        var args = NewRange(Back(d0), Back(d1.AddDays(1)), touch);
        if (Timeline.Options.CanSelect?.Invoke(args) == false)
        {
            return;
        }

        _yearPick.Value = (d0, d1);
        ClearRange();
        _range = args;
        Timeline.LastAction.Value = Timeline.F(TimelineText.SelectedRange, Locale.DayMonth(d0), Locale.DayMonth(d1), Schedule.Resources[args.ResourceId].Name);
        Timeline.Options.OnSelect?.Invoke(args);
    }

    // The year's keys: the arrows move a day (a week up and down), Enter opens the day, Page Up and Down a year.
    internal bool YearKey(string key)
    {
        var day = FocusDay.Peek();
        var year = Date.Peek().Year;
        if (day.Year != year)
        {
            day = new DateTime(year, Math.Min(12, Math.Max(1, day.Month)), 1);
        }

        switch (key)
        {
            case "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown":
                var to = day.AddDays(key switch { "ArrowLeft" => -1, "ArrowRight" => 1, "ArrowUp" => -7, _ => 7 });
                FocusDay.Value = to;
                if (to.Year != year)
                {
                    GoTo(to);
                    FocusDay.Value = to;
                }

                if (_mounted)
                {
                    CalendarJs.Reveal(InstanceKey, YearCellId((int)(to - new DateTime(to.Year, 1, 1)).TotalDays));
                }

                return true;
            case "Enter":
                YearDayClick((int)(day - new DateTime(year, 1, 1)).TotalDays);
                return true;
            case "Escape":
                _yearPick.Value = default;
                ClearRange();
                return true;
        }

        return false;
    }
}
