using Scheduling.Timeline;

namespace Scheduling.Locales;

/// <summary>
/// 0.7.0 part 3: the shipped languages, each a small table of its own (a language an app never names is left out of its
/// download). <see cref="RegisterAll"/> adds them to <see cref="TimelineLocale.Find"/>; a host overrides one by registering
/// its own under the same name, or changes one word with <see cref="TimelineLocale.With"/>.
/// </summary>
public static class TimelineLocales
{
    // A language: its names, its week and clock, and its words one a line (TimelineText order).
    internal static TimelineLocale Make(string name, string native, string days, string shortDays, string months, string shortMonths,
        DayOfWeek first, bool clock24, string words, string dayMonth = "{d} {m}", string monthYear = "{m} {y}", string dayTick = "{w} {d}",
        string ampm = "AM|PM", TimelineDirection direction = TimelineDirection.Ltr, PluralRule plurals = PluralRule.OneOther) => new()
    {
        Plurals = plurals,
        Name = name, NativeName = native, Days = days.Split('|'), ShortDays = shortDays.Split('|'), Months = months.Split('|'),
        ShortMonths = shortMonths.Split('|'), FirstDayOfWeek = first, Clock24 = clock24, AmPm = ampm.Split('|'), Direction = direction,
        DayMonthPattern = dayMonth, MonthYearPattern = monthYear, DayTickPattern = dayTick, Words = TimelineLocale.Lines(words),
    };

    /// <summary>German (de): Monday first, 24 hours.</summary>
    public static TimelineLocale German => GermanWords.Value;

    /// <summary>French (fr): Monday first, 24 hours.</summary>
    public static TimelineLocale French => FrenchWords.Value;

    /// <summary>Spanish (es): Monday first, 24 hours.</summary>
    public static TimelineLocale Spanish => SpanishWords.Value;

    /// <summary>Italian (it): Monday first, 24 hours.</summary>
    public static TimelineLocale Italian => ItalianWords.Value;

    /// <summary>Portuguese (pt): Sunday first, 24 hours.</summary>
    public static TimelineLocale Portuguese => PortugueseWords.Value;

    /// <summary>Dutch (nl): Monday first, 24 hours.</summary>
    public static TimelineLocale Dutch => DutchWords.Value;

    /// <summary>Swedish (sv): Monday first, 24 hours.</summary>
    public static TimelineLocale Swedish => SwedishWords.Value;

    /// <summary>Chinese, Simplified (zh-Hans): Monday first, 24 hours.</summary>
    public static TimelineLocale ChineseSimplified => ChineseSimplifiedWords.Value;

    /// <summary>Japanese (ja): Sunday first, 24 hours.</summary>
    public static TimelineLocale Japanese => JapaneseWords.Value;

    /// <summary>Arabic (ar): Saturday first, 12 hours, right to left.</summary>
    public static TimelineLocale Arabic => ArabicWords.Value;

    /// <summary>English and the ten shipped languages, in this order: en, de, fr, es, it, pt, nl, sv, zh-Hans, ja, ar.</summary>
    public static IReadOnlyList<TimelineLocale> All =>
        [TimelineLocale.English, German, French, Spanish, Italian, Portuguese, Dutch, Swedish, ChineseSimplified, Japanese, Arabic];

    /// <summary>Registers every shipped language with <see cref="TimelineLocale.Register"/> (a host's own registered later wins).</summary>
    public static void RegisterAll()
    {
        foreach (var l in All)
        {
            if (l != TimelineLocale.English && TimelineLocale.Find(l.Name) is null)
            {
                TimelineLocale.Register(l);
            }
        }
    }
}
