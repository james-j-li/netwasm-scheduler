using System;
using System.Collections.Generic;
using System.Text;

namespace Scheduling.Recurrence;

/// <summary>0.7.0 part 3: how often a series repeats (RRULE <c>FREQ</c>).</summary>
public enum Frequency
{
    Daily,
    Weekly,
    Monthly,
    Yearly,
}

/// <summary>
/// 0.7.0 part 3: a weekday in a rule (RRULE <c>BYDAY</c>): every such day (<see cref="Ordinal"/> 0), or the n-th in the month
/// (or year): 2 is the second, -1 the last.
/// </summary>
public readonly struct WeekdayRule : IEquatable<WeekdayRule>
{
    public WeekdayRule(DayOfWeek day, int ordinal = 0)
    {
        Day = day;
        Ordinal = ordinal;
    }

    public DayOfWeek Day { get; }

    /// <summary>0: every one; 1 to 5: the first to the fifth; -1 to -5: the last to the fifth from the end.</summary>
    public int Ordinal { get; }

    public bool Equals(WeekdayRule other) => Day == other.Day && Ordinal == other.Ordinal;

    public override bool Equals(object? obj) => obj is WeekdayRule w && Equals(w);

    public override int GetHashCode() => ((int)Day * 31) ^ Ordinal;

    public override string ToString() => (Ordinal == 0 ? "" : Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture)) + RecurrenceRule.DayCode(Day);
}

/// <summary>
/// 0.7.0 part 3: a repeat rule, the RFC 5545 RRULE subset a planner needs: <c>FREQ</c> (daily, weekly, monthly, yearly),
/// <c>INTERVAL</c>, <c>BYDAY</c> (with ordinals: 2TU is the second Tuesday, -1FR the last Friday), <c>BYMONTHDAY</c> (negative
/// from the month's end), <c>BYMONTH</c>, <c>COUNT</c> or <c>UNTIL</c>, and <c>WKST</c>. Immutable; <see cref="Parse(string, List{string})"/>
/// reads the text (anything else becomes a warning, never an exception) and <see cref="ToString"/> writes it.
/// </summary>
public sealed class RecurrenceRule
{
    private static readonly WeekdayRule[] NoDays = Array.Empty<WeekdayRule>();
    private static readonly int[] NoInts = Array.Empty<int>();

    public RecurrenceRule(
        Frequency frequency,
        int interval = 1,
        IReadOnlyList<WeekdayRule>? byDay = null,
        IReadOnlyList<int>? byMonthDay = null,
        IReadOnlyList<int>? byMonth = null,
        int? count = null,
        DateTime? until = null,
        DayOfWeek weekStart = DayOfWeek.Monday)
    {
        Frequency = frequency;
        Interval = Math.Max(1, interval);
        ByDay = byDay ?? NoDays;
        ByMonthDay = byMonthDay ?? NoInts;
        ByMonth = byMonth ?? NoInts;
        Count = count is > 0 ? count : null;
        Until = count is > 0 ? null : until;
        WeekStart = weekStart;
    }

    public Frequency Frequency { get; }

    /// <summary>Every n-th day, week, month or year (1 or more).</summary>
    public int Interval { get; }

    public IReadOnlyList<WeekdayRule> ByDay { get; }

    /// <summary>Days of the month, 1 to 31, or -1 (the last) to -31.</summary>
    public IReadOnlyList<int> ByMonthDay { get; }

    /// <summary>Months, 1 to 12.</summary>
    public IReadOnlyList<int> ByMonth { get; }

    /// <summary>How many occurrences in all (null: no count). <see cref="Until"/> is null when this is set.</summary>
    public int? Count { get; }

    /// <summary>
    /// The last time an occurrence may start (inclusive; null: no end). 0.9.2: a date-only UNTIL in RRULE text
    /// (<see cref="Parse"/>) is the last tick of that day, as RFC 5545 means it.
    /// </summary>
    public DateTime? Until { get; }

    public DayOfWeek WeekStart { get; }

    /// <summary>Whether the rule ends (a count or an until); a rule that never ends costs nothing until a range is asked for.</summary>
    public bool Ends => Count is not null || Until is not null;

    // ---- builders ---------------------------------------------------------------------------------------

    /// <summary>On these weekdays every week (or every <paramref name="interval"/> weeks), up to <paramref name="until"/>.</summary>
    public static RecurrenceRule Weekly(IEnumerable<DayOfWeek> days, DateTime? until = null, int interval = 1)
    {
        var list = new List<WeekdayRule>();
        foreach (var d in days)
        {
            list.Add(new WeekdayRule(d));
        }

        return new RecurrenceRule(Frequency.Weekly, interval, list, until: until);
    }

    /// <summary>Every <paramref name="n"/> days.</summary>
    public static RecurrenceRule EveryNDays(int n, DateTime? until = null) => new(Frequency.Daily, n, until: until);

    /// <summary>On this day of every month (-1: the last day).</summary>
    public static RecurrenceRule MonthlyOn(int day, DateTime? until = null) => new(Frequency.Monthly, 1, byMonthDay: new[] { day }, until: until);

    /// <summary>A copy that ends with the occurrence before <paramref name="last"/> (for "this and following").</summary>
    public RecurrenceRule EndingBefore(DateTime last) => new(Frequency, Interval, ByDay, ByMonthDay, ByMonth, null, last.AddTicks(-1), WeekStart);

    /// <summary>A copy with another end: a count, an until, or neither.</summary>
    public RecurrenceRule WithEnd(int? count, DateTime? until) => new(Frequency, Interval, ByDay, ByMonthDay, ByMonth, count, until, WeekStart);

    // ---- text ------------------------------------------------------------------------------------------

    /// <summary>Reads RRULE text (with or without the <c>RRULE:</c> prefix). Unknown or bad parts are left out with a warning.</summary>
    public static RecurrenceRule Parse(string text, List<string>? warnings = null) => Read(text, warnings, out _);

    private static RecurrenceRule Read(string text, List<string>? warnings, out bool haveFrequency)
    {
        var frequency = Frequency.Daily;
        haveFrequency = false;
        var otherFrequency = false;
        var interval = 1;
        var byDay = new List<WeekdayRule>();
        var byMonthDay = new List<int>();
        var byMonth = new List<int>();
        int? count = null;
        DateTime? until = null;
        var weekStart = DayOfWeek.Monday;
        var s = (text ?? "").Trim();
        if (s.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase))
        {
            s = s.Substring(6);
        }

        foreach (var raw in s.Split(';'))
        {
            var part = raw.Trim();
            if (part.Length == 0)
            {
                continue;
            }

            var eq = part.IndexOf('=');
            if (eq <= 0)
            {
                warnings?.Add("Left out “" + part + "”: not NAME=value.");
                continue;
            }

            var name = Upper(part.Substring(0, eq).Trim());
            var value = part.Substring(eq + 1).Trim();
            switch (name)
            {
                case "FREQ":
                    switch (Upper(value))
                    {
                        case "DAILY": frequency = Frequency.Daily; haveFrequency = true; break;
                        case "WEEKLY": frequency = Frequency.Weekly; haveFrequency = true; break;
                        case "MONTHLY": frequency = Frequency.Monthly; haveFrequency = true; break;
                        case "YEARLY": frequency = Frequency.Yearly; haveFrequency = true; break;
                        default: otherFrequency = true; warnings?.Add("FREQ=" + value + " is not supported (daily, weekly, monthly or yearly); read as daily."); break;
                    }

                    break;
                case "INTERVAL":
                    if (Int(value) is int n && n >= 1)
                    {
                        interval = n;
                    }
                    else
                    {
                        warnings?.Add("Left out INTERVAL=" + value + ": not a whole number of 1 or more.");
                    }

                    break;
                case "COUNT":
                    if (Int(value) is int c && c >= 1)
                    {
                        count = c;
                    }
                    else
                    {
                        warnings?.Add("Left out COUNT=" + value + ": not a whole number of 1 or more.");
                    }

                    break;
                case "UNTIL":
                    if (Stamp(value) is DateTime u)
                    {
                        // 0.9.2: a date alone is that whole day (RFC 5545: UNTIL is inclusive), not its midnight, so a series at
                        // 09:00 keeps its occurrence on the UNTIL date.
                        until = IsDateOnly(value) ? EndOfDay(u) : u;
                    }
                    else
                    {
                        warnings?.Add("Left out UNTIL=" + value + ": not a date (YYYYMMDD or YYYYMMDDTHHMMSS).");
                    }

                    break;
                case "BYDAY":
                    foreach (var d in value.Split(','))
                    {
                        if (Weekday(d.Trim()) is WeekdayRule w)
                        {
                            byDay.Add(w);
                        }
                        else
                        {
                            warnings?.Add("Left out BYDAY “" + d + "”.");
                        }
                    }

                    break;
                case "BYMONTHDAY":
                    foreach (var d in value.Split(','))
                    {
                        if (Int(d.Trim()) is int md && md != 0 && md >= -31 && md <= 31)
                        {
                            byMonthDay.Add(md);
                        }
                        else
                        {
                            warnings?.Add("Left out BYMONTHDAY “" + d + "”.");
                        }
                    }

                    break;
                case "BYMONTH":
                    foreach (var d in value.Split(','))
                    {
                        if (Int(d.Trim()) is int mo && mo >= 1 && mo <= 12)
                        {
                            byMonth.Add(mo);
                        }
                        else
                        {
                            warnings?.Add("Left out BYMONTH “" + d + "”.");
                        }
                    }

                    break;
                case "WKST":
                    if (Day(Upper(value)) is DayOfWeek ws)
                    {
                        weekStart = ws;
                    }
                    else
                    {
                        warnings?.Add("Left out WKST=" + value + ".");
                    }

                    break;
                default:
                    warnings?.Add(name + " is not supported; left out.");
                    break;
            }
        }

        if (!haveFrequency && !otherFrequency)
        {
            warnings?.Add("No FREQ: read as daily.");
        }

        if (count is not null && until is not null)
        {
            warnings?.Add("Both COUNT and UNTIL: the count is kept.");
            until = null;
        }

        return new RecurrenceRule(frequency, interval, byDay, byMonthDay, byMonth, count, until, weekStart);
    }

    /// <summary>
    /// Reads RRULE text; false (and a null rule) when it has no FREQ that is supported (daily, weekly, monthly or yearly: 0.9.2,
    /// <c>FREQ=HOURLY</c> and the other unsupported ones are refused rather than read as daily), with a warning that says why.
    /// Never throws.
    /// </summary>
    public static bool TryParse(string text, out RecurrenceRule? rule, out IReadOnlyList<string> warnings)
    {
        var list = new List<string>();
        rule = Read(text, list, out var haveFrequency);
        warnings = list;
        if (!haveFrequency)
        {
            rule = null;
            return false;
        }

        return true;
    }

    /// <summary>The rule as RRULE text, without the <c>RRULE:</c> prefix (<c>FREQ=WEEKLY;BYDAY=MO,WE</c>).</summary>
    public override string ToString()
    {
        var b = new StringBuilder("FREQ=");
        b.Append(Frequency switch { Frequency.Daily => "DAILY", Frequency.Weekly => "WEEKLY", Frequency.Monthly => "MONTHLY", _ => "YEARLY" });
        if (Interval > 1)
        {
            b.Append(";INTERVAL=").Append(I(Interval));
        }

        if (ByDay.Count > 0)
        {
            b.Append(";BYDAY=");
            for (var i = 0; i < ByDay.Count; i++)
            {
                b.Append(i > 0 ? "," : "").Append(ByDay[i].ToString());
            }
        }

        AppendList(b, ";BYMONTHDAY=", ByMonthDay);
        AppendList(b, ";BYMONTH=", ByMonth);
        if (Count is int c)
        {
            b.Append(";COUNT=").Append(I(c));
        }

        if (Until is DateTime u)
        {
            b.Append(";UNTIL=").Append(UntilText(u));
        }

        if (WeekStart != DayOfWeek.Monday)
        {
            b.Append(";WKST=").Append(DayCode(WeekStart));
        }

        return b.ToString();
    }

    private static void AppendList(StringBuilder b, string name, IReadOnlyList<int> list)
    {
        if (list.Count == 0)
        {
            return;
        }

        b.Append(name);
        for (var i = 0; i < list.Count; i++)
        {
            b.Append(i > 0 ? "," : "").Append(I(list[i]));
        }
    }

    // ---- expansion ------------------------------------------------------------------------------------

    /// <summary>
    /// The starts of the occurrences that begin in [<paramref name="from"/>, <paramref name="to"/>), for a series that starts at
    /// <paramref name="start"/> (its first occurrence when the start matches the rule; RFC 5545 counts it as the first either way).
    /// A rule without a count starts near <paramref name="from"/>, so a rule that never ends costs only the range asked for; a
    /// counted rule walks from its start (at most its count).
    /// </summary>
    public List<DateTime> Expand(DateTime start, DateTime from, DateTime to, int max = 100_000)
    {
        var result = new List<DateTime>();
        if (to <= from)
        {
            return result;
        }

        var time = start.TimeOfDay;
        var seen = 0;
        if (start >= from && start < to && (Until is null || start <= Until))
        {
            // DTSTART is always the first occurrence.
            result.Add(start);
        }

        seen++;
        if (Count is int c0 && seen >= c0)
        {
            return result;
        }

        var first = Count is null ? FirstPeriodNear(start, from) : 0;
        var buffer = new List<DateTime>();
        var dry = 0;
        var maxDry = MaxDryPeriods();
        for (var p = first; p < first + 1_000_000; p++)
        {
            var periodStart = PeriodStart(start, p);
            if (periodStart == DateTime.MaxValue)
            {
                break;
            }

            if (periodStart.Date > to.Date && Count is null)
            {
                break;
            }

            if (Until is DateTime u0 && periodStart.Date > u0)
            {
                break;
            }

            buffer.Clear();
            Candidates(start, periodStart, buffer);
            if (buffer.Count == 0)
            {
                // 0.9.2: the calendar repeats every 400 years, so a rule that gives no day in that many years' periods never
                // will (FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30;COUNT=5): stop instead of walking a million periods.
                if (++dry >= maxDry)
                {
                    break;
                }

                continue;
            }

            dry = 0;
            buffer.Sort();
            foreach (var day in buffer)
            {
                var t = day.Date + time;
                if (t <= start)
                {
                    continue;
                }

                if (Until is DateTime u && t > u)
                {
                    return result;
                }

                seen++;
                if (t >= to && Count is null)
                {
                    return result;
                }

                if (t >= from && t < to)
                {
                    result.Add(t);
                    if (result.Count >= max)
                    {
                        return result;
                    }
                }

                if (Count is int c && seen >= c)
                {
                    return result;
                }

                if (t >= to && Count is not null)
                {
                    return result;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The first time on or after <paramref name="start"/>, at its time of day, that the rule's parts give (a good DTSTART for a
    /// new series: RFC 5545 counts DTSTART as an occurrence even when the rule would not give it); null if none within ten years.
    /// </summary>
    public DateTime? FirstOnOrAfter(DateTime start)
    {
        var buffer = new List<DateTime>();
        Candidates(start, PeriodStart(start, 0), buffer);
        foreach (var d in buffer)
        {
            if (d.Date == start.Date)
            {
                return start;
            }
        }

        var next = WithEnd(null, Until).Expand(start, start.AddTicks(1), start.AddYears(10), 1);
        return next.Count > 0 ? next[0] : null;
    }

    /// <summary>Whether <paramref name="at"/> is an occurrence start of a series that starts at <paramref name="start"/>.</summary>
    public bool Occurs(DateTime start, DateTime at)
    {
        var list = Expand(start, at, at.AddTicks(1));
        return list.Count == 1;
    }

    // A period a little before `from`, so that no occurrence in range is missed.
    private int FirstPeriodNear(DateTime start, DateTime from)
    {
        if (from <= start)
        {
            return 0;
        }

        double units = Frequency switch
        {
            Frequency.Daily => (from.Date - start.Date).TotalDays,
            Frequency.Weekly => (from.Date - start.Date).TotalDays / 7,
            Frequency.Monthly => (from.Year - start.Year) * 12 + from.Month - start.Month,
            _ => from.Year - start.Year,
        };
        return Math.Max(0, (int)Math.Floor(units / Interval) - 1);
    }

    // Periods in a row with no day at all after which the rule is known to give none: the Gregorian calendar repeats every
    // 400 years (146,097 days, a whole number of weeks), so that many years' periods have seen every case.
    private int MaxDryPeriods() => Frequency switch
    {
        Frequency.Daily => 146_097,
        Frequency.Weekly => 20_871,
        Frequency.Monthly => 4_800,
        _ => 400,
    };

    // The first day of the p-th period (in steps of the interval); DateTime.MaxValue past the calendar's end.
    private DateTime PeriodStart(DateTime start, int p)
    {
        try
        {
            var d = start.Date;
            // 0.9.2: in long arithmetic, so a huge INTERVAL (up to 999,999,999) is past the end, not an overflow that wraps
            // back to an earlier period.
            var steps = (long)p * Interval;
            switch (Frequency)
            {
                case Frequency.Daily:
                    return steps > 3_700_000 ? DateTime.MaxValue : d.AddDays(steps);
                case Frequency.Weekly:
                    var back = ((int)d.DayOfWeek - (int)WeekStart + 7) % 7;
                    return steps > 530_000 ? DateTime.MaxValue : d.AddDays(-back + 7 * steps);
                case Frequency.Monthly:
                    return steps > 120_000 ? DateTime.MaxValue : new DateTime(d.Year, d.Month, 1).AddMonths((int)steps);
                default:
                    return steps > 10_000 ? DateTime.MaxValue : new DateTime(d.Year, 1, 1).AddYears((int)steps);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MaxValue;
        }
    }

    private void Candidates(DateTime start, DateTime period, List<DateTime> into)
    {
        switch (Frequency)
        {
            case Frequency.Daily:
                if (MonthOk(period.Month) && MonthDayOk(period) && WeekdayOk(period))
                {
                    into.Add(period);
                }

                break;
            case Frequency.Weekly:
                for (var i = 0; i < 7; i++)
                {
                    var d = period.AddDays(i);
                    var ok = ByDay.Count > 0 ? WeekdayOk(d) : d.DayOfWeek == start.DayOfWeek;
                    if (ok && MonthOk(d.Month) && (ByMonthDay.Count == 0 || MonthDayOk(d)))
                    {
                        into.Add(d);
                    }
                }

                break;
            case Frequency.Monthly:
                if (MonthOk(period.Month))
                {
                    InMonth(start, period.Year, period.Month, into);
                }

                break;
            default:
                if (ByMonth.Count > 0 || ByDay.Count == 0 || ByMonthDay.Count > 0)
                {
                    for (var m = 1; m <= 12; m++)
                    {
                        if (ByMonth.Count > 0 ? MonthOk(m) : m == start.Month)
                        {
                            InMonth(start, period.Year, m, into);
                        }
                    }
                }
                else
                {
                    // BYDAY alone in a yearly rule: the n-th weekday of the year.
                    InSpan(new DateTime(period.Year, 1, 1), new DateTime(period.Year, 12, 31), into);
                }

                break;
        }
    }

    private void InMonth(DateTime start, int year, int month, List<DateTime> into)
    {
        var days = DateTime.DaysInMonth(year, month);
        if (ByMonthDay.Count == 0 && ByDay.Count == 0)
        {
            if (start.Day <= days)
            {
                into.Add(new DateTime(year, month, start.Day));
            }

            return;
        }

        if (ByDay.Count == 0)
        {
            foreach (var md in ByMonthDay)
            {
                var day = md > 0 ? md : days + md + 1;
                if (day >= 1 && day <= days)
                {
                    Add(into, new DateTime(year, month, day));
                }
            }

            return;
        }

        var before = into.Count;
        InSpan(new DateTime(year, month, 1), new DateTime(year, month, days), into);
        if (ByMonthDay.Count > 0)
        {
            for (var i = into.Count - 1; i >= before; i--)
            {
                if (!MonthDayOk(into[i]))
                {
                    into.RemoveAt(i);
                }
            }
        }
    }

    // Each BYDAY entry inside [first, last]: every such weekday, or the n-th from the start or the end.
    private void InSpan(DateTime first, DateTime last, List<DateTime> into)
    {
        foreach (var w in ByDay)
        {
            if (w.Ordinal == 0)
            {
                for (var d = first.AddDays(((int)w.Day - (int)first.DayOfWeek + 7) % 7); d <= last; d = d.AddDays(7))
                {
                    Add(into, d);
                }
            }
            else if (w.Ordinal > 0)
            {
                var d = first.AddDays(((int)w.Day - (int)first.DayOfWeek + 7) % 7 + 7 * (w.Ordinal - 1));
                if (d <= last)
                {
                    Add(into, d);
                }
            }
            else
            {
                var d = last.AddDays(-(((int)last.DayOfWeek - (int)w.Day + 7) % 7) - 7 * (-w.Ordinal - 1));
                if (d >= first)
                {
                    Add(into, d);
                }
            }
        }
    }

    private static void Add(List<DateTime> into, DateTime d)
    {
        if (!into.Contains(d))
        {
            into.Add(d);
        }
    }

    private bool MonthOk(int month)
    {
        if (ByMonth.Count == 0)
        {
            return true;
        }

        foreach (var m in ByMonth)
        {
            if (m == month)
            {
                return true;
            }
        }

        return false;
    }

    private bool MonthDayOk(DateTime d)
    {
        if (ByMonthDay.Count == 0)
        {
            return true;
        }

        var days = DateTime.DaysInMonth(d.Year, d.Month);
        foreach (var md in ByMonthDay)
        {
            if ((md > 0 ? md : days + md + 1) == d.Day)
            {
                return true;
            }
        }

        return false;
    }

    private bool WeekdayOk(DateTime d)
    {
        if (ByDay.Count == 0)
        {
            return true;
        }

        foreach (var w in ByDay)
        {
            if (w.Day == d.DayOfWeek)
            {
                return true;
            }
        }

        return false;
    }

    // ---- small readers and writers (ASCII and invariant: no culture tables) ------------------------------

    internal static string DayCode(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "MO",
        DayOfWeek.Tuesday => "TU",
        DayOfWeek.Wednesday => "WE",
        DayOfWeek.Thursday => "TH",
        DayOfWeek.Friday => "FR",
        DayOfWeek.Saturday => "SA",
        _ => "SU",
    };

    private static DayOfWeek? Day(string code) => code switch
    {
        "MO" => DayOfWeek.Monday,
        "TU" => DayOfWeek.Tuesday,
        "WE" => DayOfWeek.Wednesday,
        "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday,
        "SA" => DayOfWeek.Saturday,
        "SU" => DayOfWeek.Sunday,
        _ => null,
    };

    private static WeekdayRule? Weekday(string text)
    {
        var s = Upper(text);
        if (s.Length < 2 || Day(s.Substring(s.Length - 2)) is not DayOfWeek day)
        {
            return null;
        }

        var head = s.Substring(0, s.Length - 2);
        if (head.Length == 0)
        {
            return new WeekdayRule(day);
        }

        return Int(head) is int n && n != 0 && n >= -53 && n <= 53 ? new WeekdayRule(day, n) : null;
    }

    internal static int? Int(string s)
    {
        s = s.Trim();
        if (s.Length == 0 || s.Length > 9)
        {
            return null;
        }

        var i = 0;
        var neg = false;
        if (s[0] == '-' || s[0] == '+')
        {
            neg = s[0] == '-';
            i = 1;
            if (s.Length == 1)
            {
                return null;
            }
        }

        var v = 0;
        for (; i < s.Length; i++)
        {
            if (s[i] < '0' || s[i] > '9')
            {
                return null;
            }

            v = v * 10 + (s[i] - '0');
        }

        return neg ? -v : v;
    }

    /// <summary>YYYYMMDD or YYYYMMDDTHHMMSS[Z] as a wall-clock time (a trailing Z is read as given).</summary>
    internal static DateTime? Stamp(string s)
    {
        s = s.Trim();
        if (s.EndsWith("Z", StringComparison.Ordinal))
        {
            s = s.Substring(0, s.Length - 1);
        }

        if (s.Length != 8 && s.Length != 15)
        {
            return null;
        }

        // 0.9.2: digits only (a sign inside, "20270110T-10000", used to reach new DateTime with a negative hour and throw).
        for (var i = 0; i < s.Length; i++)
        {
            if ((s[i] < '0' || s[i] > '9') && !(i == 8 && s[i] == 'T'))
            {
                return null;
            }
        }

        int? N(int at, int len) => Int(s.Substring(at, len));
        if (N(0, 4) is not int y || N(4, 2) is not int mo || N(6, 2) is not int d || mo < 1 || mo > 12 || y < 1 || d < 1 || d > DateTime.DaysInMonth(y, mo))
        {
            return null;
        }

        if (s.Length == 8)
        {
            return new DateTime(y, mo, d);
        }

        if (s[8] != 'T' || N(9, 2) is not int h || N(11, 2) is not int mi || N(13, 2) is not int se || h > 23 || mi > 59 || se > 59)
        {
            return null;
        }

        return new DateTime(y, mo, d, h, mi, se);
    }

    private static bool IsDateOnly(string value)
    {
        var v = value.Trim();
        return (v.EndsWith("Z", StringComparison.Ordinal) ? v.Length - 1 : v.Length) == 8;
    }

    // The last tick of the day.
    private static DateTime EndOfDay(DateTime d) => d.Date == DateTime.MaxValue.Date ? DateTime.MaxValue : d.Date.AddDays(1).AddTicks(-1);

    // UNTIL as text that reads back the same: the last tick of a day as the date alone (a date-only UNTIL is that whole day),
    // any other time with its time (midnight too, which a date alone would no longer mean).
    private static string UntilText(DateTime t) =>
        t == EndOfDay(t)
            ? D4(t.Year) + D2(t.Month) + D2(t.Day)
            : D4(t.Year) + D2(t.Month) + D2(t.Day) + "T" + D2(t.Hour) + D2(t.Minute) + D2(t.Second);

    /// <summary>YYYYMMDDTHHMMSS (or YYYYMMDD at midnight).</summary>
    internal static string StampText(DateTime t) =>
        t.TimeOfDay == TimeSpan.Zero
            ? D4(t.Year) + D2(t.Month) + D2(t.Day)
            : D4(t.Year) + D2(t.Month) + D2(t.Day) + "T" + D2(t.Hour) + D2(t.Minute) + D2(t.Second);

    private static string D2(int v) => v < 10 ? "0" + I(v) : I(v);

    private static string D4(int v) => v < 10 ? "000" + I(v) : v < 100 ? "00" + I(v) : v < 1000 ? "0" + I(v) : I(v);

    internal static string I(int v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static string Upper(string s)
    {
        var chars = s.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= 'a' && chars[i] <= 'z')
            {
                chars[i] = (char)(chars[i] - 32);
            }
        }

        return new string(chars);
    }
}
