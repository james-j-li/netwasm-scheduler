namespace Scheduling.Timeline;

/// <summary>
/// Dates and numbers as the timeline writes them, in English and without culture data: "Mon 14 Dec 09:30",
/// "14 Dec", "December 2026", "1,234", "2.5". Written by hand because culture-aware formatting
/// (<c>ToString("ddd d MMM")</c>, "N0", "0.##") brings formatting tables and code into the WebAssembly download.
/// </summary>
public static class TimeText
{
    private static readonly string[] Days3 = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] DaysLong = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] Months3 = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] MonthsLong = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary>A whole number, invariant ("-12").</summary>
    public static string Int(long v)
    {
        if (v >= 0 && v < 10)
        {
            return ((char)('0' + v)).ToString();
        }

        Span<char> buf = stackalloc char[24];
        var i = buf.Length;
        var neg = v < 0;
        var u = neg ? (ulong)(-(v + 1)) + 1 : (ulong)v;
        do
        {
            buf[--i] = (char)('0' + (int)(u % 10));
            u /= 10;
        }
        while (u > 0);
        if (neg)
        {
            buf[--i] = '-';
        }

        return new string(buf[i..]);
    }

    /// <summary>A whole number with thousands separators ("12,345"), as "N0" wrote it.</summary>
    public static string Thousands(long v)
    {
        var s = Int(v < 0 ? -v : v);
        if (s.Length <= 3)
        {
            return v < 0 ? "-" + s : s;
        }

        var sb = new System.Text.StringBuilder(s.Length + s.Length / 3 + 1);
        if (v < 0)
        {
            sb.Append('-');
        }

        var head = s.Length % 3;
        if (head > 0)
        {
            sb.Append(s, 0, head);
        }

        for (var i = head; i < s.Length; i += 3)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(s, i, 3);
        }

        return sb.ToString();
    }

    /// <summary>A number with at most <paramref name="decimals"/> decimals and no trailing zeros ("2.5", "3"), as "0.##" wrote it.</summary>
    public static string Num(double v, int decimals = 2)
    {
        if (double.IsNaN(v) || double.IsInfinity(v))
        {
            return "0";
        }

        long scale = decimals switch { 0 => 1, 1 => 10, 2 => 100, 3 => 1000, _ => 10000 };
        var r = (long)Math.Round(Math.Abs(v) * scale, MidpointRounding.AwayFromZero);
        var whole = r / scale;
        var frac = r % scale;
        var s = (v < 0 && r != 0 ? "-" : "") + Int(whole);
        if (frac == 0)
        {
            return s;
        }

        var digits = Int(frac).PadLeft(decimals, '0').TrimEnd('0');
        return s + "." + digits;
    }

    /// <summary>Two digits ("07").</summary>
    public static string Two(int v) => v < 10 && v >= 0 ? "0" + (char)('0' + v) : Int(v);

    /// <summary>"Mon".</summary>
    public static string Day3(DateTime t) => Days3[(int)t.DayOfWeek];

    /// <summary>"Dec".</summary>
    public static string Month3(DateTime t) => Months3[t.Month - 1];

    /// <summary>"December".</summary>
    public static string LongMonth(DateTime t) => MonthsLong[t.Month - 1];

    /// <summary>"Monday 14 December".</summary>
    public static string LongDay(DateTime t) => DaysLong[(int)t.DayOfWeek] + " " + Int(t.Day) + " " + MonthsLong[t.Month - 1];

    /// <summary>"14 Dec".</summary>
    public static string DayMonth(DateTime t) => Int(t.Day) + " " + Months3[t.Month - 1];

    /// <summary>"09:30".</summary>
    public static string Clock(DateTime t) => Two(t.Hour) + ":" + Two(t.Minute);

    /// <summary>"Mon 14 Dec".</summary>
    public static string Date(DateTime t) => Day3(t) + " " + DayMonth(t);

    /// <summary>"Mon 14 Dec 09:30".</summary>
    public static string DateAndTime(DateTime t) => Date(t) + " " + Clock(t);

    /// <summary>The ISO 8601 week number (weeks start on Monday; week 1 has the year's first Thursday).</summary>
    public static int IsoWeek(DateTime t)
    {
        var weekday = ((int)t.DayOfWeek + 6) % 7 + 1;
        var week = (t.DayOfYear - weekday + 10) / 7;
        if (week < 1)
        {
            return WeeksIn(t.Year - 1);
        }

        return week > WeeksIn(t.Year) ? 1 : week;
    }

    private static int WeeksIn(int year)
    {
        static int P(int y) => (y + y / 4 - y / 100 + y / 400) % 7;
        return P(year) == 4 || P(year - 1) == 3 ? 53 : 52;
    }

    /// <summary>"2026-12-14".</summary>
    public static string Iso(DateTime t) => Int(t.Year).PadLeft(4, '0') + "-" + Two(t.Month) + "-" + Two(t.Day);
}
