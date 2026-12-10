using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0: the words the calendar draws, in this order. A <see cref="TimelineLocale"/> carries them after the timeline's own
/// words (<see cref="TimelineText"/>) in its <see cref="TimelineLocale.Words"/>: the shipped languages (Scheduling.Locales)
/// have them all; a host's own locale without them shows these in English. {0} and {1} are filled in.
/// </summary>
public enum CalendarText
{
    AllDay,
    More,
    Week,
    Day,
    Month,
    WeekNumber,
    WeekShort,
    TitleRange,
    DateWithYear,
    DayOnly,
    Showing,
    MovedTo,
    EndsAt,
    EndMoved,
    MadeAllDay,
    OutsideRange,
    EventsOn,
    Close,
    NoEvents,
    EventsCount,
    RoleDescription,
    Help,

    // 0.8.0 part 2: the list, the year and the spans.
    List,
    Today,
    Tomorrow,
    DayOfDays,
    FromTime,
    UntilTime,
    ListHelp,
    Year,
    YearTip,
    LoadLess,
    LoadMore,
    YearHelp,
    DaysCount,
    WeeksCount,
}

/// <summary>0.8.0: the calendar's words in a <see cref="TimelineLocale"/>: <see cref="Of"/>, and English.</summary>
public static class CalendarWords
{
    /// <summary>Where the calendar's words start in <see cref="TimelineLocale.Words"/>: after every <see cref="TimelineText"/>.</summary>
    public static int Offset => (int)TimelineText.PageOf + 1;

    /// <summary>A word in <paramref name="locale"/>, or in English when the locale does not carry the calendar's words.</summary>
    public static string Of(TimelineLocale locale, CalendarText text)
    {
        var i = Offset + (int)text;
        var words = locale.Words;
        return i < words.Length && words[i].Length > 0 ? words[i] : English[(int)text];
    }

    /// <summary>Whether <paramref name="locale"/> carries every calendar word (the shipped languages do).</summary>
    public static bool Complete(TimelineLocale locale) => locale.Words.Length >= Offset + English.Length;

    /// <summary>
    /// A locale with the calendar's words appended (one a line, <see cref="CalendarText"/> order), for a host's own
    /// language: <c>CalendarWords.With(myLocale, "Ganztägig\n+{0} weitere\n...")</c>.
    /// </summary>
    public static TimelineLocale With(TimelineLocale locale, string lines)
    {
        var add = TimelineLocale.Lines(lines);
        var words = new string[Offset + English.Length];
        for (var i = 0; i < Offset; i++)
        {
            words[i] = locale[(TimelineText)i];
        }

        for (var i = 0; i < English.Length; i++)
        {
            words[Offset + i] = i < add.Length && add[i].Length > 0 ? add[i] : English[i];
        }

        return new TimelineLocale
        {
            Name = locale.Name, NativeName = locale.NativeName, Days = locale.Days, ShortDays = locale.ShortDays, Months = locale.Months,
            ShortMonths = locale.ShortMonths, FirstDayOfWeek = locale.FirstDayOfWeek, Clock24 = locale.Clock24, AmPm = locale.AmPm,
            Direction = locale.Direction, DayMonthPattern = locale.DayMonthPattern, MonthYearPattern = locale.MonthYearPattern,
            DayTickPattern = locale.DayTickPattern, Words = words,
        };
    }

    /// <summary>The English words, in <see cref="CalendarText"/> order.</summary>
    public static readonly string[] English = TimelineLocale.Lines("""
        All day
        +{0} more
        Week
        Day
        Month
        Week {0}
        Wk
        {0} to {1}
        {0} {1}
        {0}
        Showing {0}
        “{0}” now starts {1}
        “{0}” now ends {1}
        “{0}” ends {1}: the end moved to where its working time ends
        “{0}” is now all day on {1}
        {0} is outside the dates that may be shown
        Events on {0}
        Close
        No events
        {0} event|{0} events
        calendar
        Arrows move between days and times, Enter adds or opens, Page Up and Page Down go back and on
        List
        Today
        Tomorrow
        Day {0} of {1}
        From {0}
        Until {0}
        Up and down move between events, Enter opens one, Page Up and Page Down go back and on
        Year
        {0}: {1}, {2}
        Less
        More
        Arrows move between days, Enter opens the day, Page Up and Page Down change the year
        {0} day|{0} days
        {0} week|{0} weeks
        """);
}
