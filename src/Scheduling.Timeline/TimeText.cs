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
            return Small[v];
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

        if (decimals > 12)
        {
            decimals = 12;
        }

        long scale = 1;
        for (var d = 0; d < decimals; d++)
        {
            scale *= 10;
        }

        var abs = v < 0 ? -v : v;
        if (abs * scale >= 9e18)
        {
            return Int((long)Math.Round(v));
        }

        var r = (long)Math.Round(abs * scale, MidpointRounding.AwayFromZero);
        var whole = r / scale;
        var frac = r % scale;
        if (frac == 0 && whole < 10 && (v >= 0 || r == 0))
        {
            return Small[whole];
        }

        // One string: the digits are written backwards into a buffer, the fraction without its trailing zeros.
        Span<char> buf = stackalloc char[48];
        var i = buf.Length;
        if (frac != 0)
        {
            var n = decimals;
            while (frac % 10 == 0)
            {
                frac /= 10;
                n--;
            }

            for (; n > 0; n--)
            {
                buf[--i] = (char)('0' + (int)(frac % 10));
                frac /= 10;
            }

            buf[--i] = '.';
        }

        do
        {
            buf[--i] = (char)('0' + (int)(whole % 10));
            whole /= 10;
        }
        while (whole > 0);
        if (v < 0 && r != 0)
        {
            buf[--i] = '-';
        }

        return new string(buf[i..]);
    }

    private static readonly string[] Small = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

    /// <summary>
    /// Reads a decimal number ("-12", "2.5", "1e-3", invariant, no separators); false for anything else.
    /// Written by hand for the same reason as the rest of this class: double.Parse brings the culture-aware
    /// parser in.
    /// </summary>
    public static bool TryNum(ReadOnlySpan<char> s, out double value)
    {
        value = 0;
        s = s.Trim();
        var i = 0;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+'))
        {
            neg = s[i] == '-';
            i++;
        }

        double whole = 0;
        var digits = 0;
        while (i < s.Length && s[i] >= '0' && s[i] <= '9')
        {
            whole = whole * 10 + (s[i++] - '0');
            digits++;
        }

        double frac = 0, unit = 1;
        if (i < s.Length && s[i] == '.')
        {
            i++;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9')
            {
                frac = frac * 10 + (s[i++] - '0');
                unit *= 10;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        var v = whole + frac / unit;
        if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
        {
            i++;
            var eneg = false;
            if (i < s.Length && (s[i] == '-' || s[i] == '+'))
            {
                eneg = s[i] == '-';
                i++;
            }

            var e = 0;
            var edigits = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9' && e < 400)
            {
                e = e * 10 + (s[i++] - '0');
                edigits++;
            }

            if (edigits == 0)
            {
                return false;
            }

            v *= Math.Pow(10, eneg ? -e : e);
        }

        if (i != s.Length)
        {
            return false;
        }

        value = neg ? -v : v;
        return true;
    }

    /// <summary>A decimal number, or 0 if <paramref name="s"/> is not one.</summary>
    public static double Num(ReadOnlySpan<char> s) => TryNum(s, out var v) ? v : 0;

    /// <summary>Reads a whole number ("-12", invariant); false for anything else or one out of range.</summary>
    public static bool TryInt(ReadOnlySpan<char> s, out int value)
    {
        value = 0;
        s = s.Trim();
        var i = 0;
        var neg = s.Length > 0 && s[0] == '-';
        if (neg || (s.Length > 0 && s[0] == '+'))
        {
            i++;
        }

        if (i >= s.Length)
        {
            return false;
        }

        long v = 0;
        for (; i < s.Length; i++)
        {
            if (s[i] < '0' || s[i] > '9')
            {
                return false;
            }

            v = v * 10 + (s[i] - '0');
            if (v > (long)int.MaxValue + 1)
            {
                return false;
            }
        }

        v = neg ? -v : v;
        if (v > int.MaxValue)
        {
            return false;
        }

        value = (int)v;
        return true;
    }

    /// <summary>A whole number; throws <see cref="FormatException"/> if <paramref name="s"/> is not one.</summary>
    public static int ParseInt(ReadOnlySpan<char> s) => TryInt(s, out var v) ? v : throw new FormatException("Not a whole number.");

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

    /// <summary>"09:30" for a time of day (24:00 for the end of one).</summary>
    public static string Clock(TimeSpan t) => Two((int)t.TotalHours) + ":" + Two(t.Minutes);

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
