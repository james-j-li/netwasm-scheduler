using Scheduling.Timeline;

namespace Scheduling.Assistant;

// Text helpers without format strings or culture data (each would add tens of KB to the download).
internal static class Words
{
    // U+00C0..U+017F folded to a base letter (accents off, lower case); '×' and '÷' kept.
    private const string Latin =
        "aaaaaaaceeeeiiiidnooooo×ouuuuytsaaaaaaaceeeeiiiidnooooo÷ouuuuyty"
        + "aaaaaacccccccc" + "dddd" + "eeeeeeeeee" + "gggggggg" + "hhhh" + "iiiiiiiiii" + "ii" + "jj" + "kkk" + "llllllllll" + "nnnnnnn" + "nn"
        + "oooooo" + "oo" + "rrrrrr" + "ssssssss" + "tttttt" + "uuuuuuuuuuuu" + "ww" + "yyy" + "zzzzzz" + "s";

    internal static int LatinLength => Latin.Length;

    /// <summary>Lower case, accents off, every run of other characters one space, with a space before and after.</summary>
    public static string Fold(string? text) => Fold(text, false);

    /// <summary><see cref="Fold(string)"/>; with <paramref name="numbers"/>, ':' and '.' between digits stay ("10:30", "1.5").</summary>
    public static string Fold(string? text, bool numbers)
    {
        if (string.IsNullOrEmpty(text))
        {
            return " ";
        }

        var b = new char[text!.Length + 2];
        var n = 0;
        b[n++] = ' ';
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var c = numbers && ch is ':' or '.' && i > 0 && i + 1 < text.Length && char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]) ? ch : Letter(ch);
            if (c == '\0')
            {
                if (b[n - 1] != ' ')
                {
                    b[n++] = ' ';
                }
            }
            else
            {
                b[n++] = c;
            }
        }

        if (b[n - 1] != ' ')
        {
            b[n++] = ' ';
        }

        return new string(b, 0, n);
    }

    // A letter or digit folded, or '\0' for anything else.
    private static char Letter(char ch)
    {
        if (ch < 128)
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                return ch;
            }

            return ch is >= 'A' and <= 'Z' ? (char)(ch + 32) : '\0';
        }

        if (ch is >= 'À' and <= 'ſ')
        {
            var c = Latin[ch - 0xc0];
            return c is '×' or '÷' ? '\0' : c;
        }

        if (ch is '·' or '–' or '—' or '’' or '“' or '”' or '　' or '、' or '。' or '،' or ' ')
        {
            return '\0';
        }

        return char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '\0';
    }

    /// <summary>The query's words, folded.</summary>
    public static string[] Split(string? text) => Fold(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether every word starts a word of <paramref name="folded"/> (a word in a script without spaces: anywhere in it).</summary>
    public static bool Matches(string folded, string[] words)
    {
        foreach (var w in words)
        {
            if (Plain(w) ? folded.IndexOf(" " + w, StringComparison.Ordinal) < 0 : folded.IndexOf(w, StringComparison.Ordinal) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Plain(string w)
    {
        foreach (var c in w)
        {
            if (c > 'ɏ')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>yyyy-MM-ddTHH:mm (seconds only when there are any).</summary>
    public static string Iso(DateTime t)
    {
        var s = TimeText.Iso(t) + "T" + TimeText.Two(t.Hour) + ":" + TimeText.Two(t.Minute);
        return t.Second == 0 ? s : s + ":" + TimeText.Two(t.Second);
    }

    /// <summary>A length in the locale: "45 min", "6 h", "1.5 h", "3 days" (days for whole days of 24 hours and more).</summary>
    public static string Length(TimelineLocale l, TimeSpan d)
    {
        if (d < TimeSpan.Zero)
        {
            d = -d;
        }

        if (d.TotalMinutes < 60)
        {
            return TimelineLocale.Fill(l[TimelineText.Minutes], TimeText.Int((long)Math.Round(d.TotalMinutes)));
        }

        if (d.TotalHours >= 24 && d.Ticks % TimeSpan.TicksPerDay == 0)
        {
            return TimelineLocale.Fill(l.Plural(d.TotalDays, l[TimelineText.DaysCount]), TimeText.Int((long)d.TotalDays));
        }

        return TimelineLocale.Fill(l[TimelineText.Hours], TimeText.Num(Math.Round(d.TotalHours * 10) / 10, 1));
    }

    /// <summary>Hours as a number with at most one decimal.</summary>
    public static string Hours(TimeSpan d) => TimeText.Num(Math.Round(d.TotalHours * 10) / 10, 1);

    /// <summary>Names joined by ", ", at most <paramref name="max"/> and then "+n".</summary>
    public static string List(IEnumerable<string> names, int max = 3)
    {
        var parts = new List<string>();
        var more = 0;
        foreach (var n in names)
        {
            if (parts.Count < max)
            {
                parts.Add(n);
            }
            else
            {
                more++;
            }
        }

        var s = string.Join(", ", parts);
        return more > 0 ? s + " +" + TimeText.Int(more) : s;
    }
}
