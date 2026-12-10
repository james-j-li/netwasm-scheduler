using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.MySchedule;

/// <summary>
/// 0.9.0: the words My schedule writes, in this order. A <see cref="TimelineLocale"/> carries them after the calendar's and
/// the assistant's words in its <see cref="TimelineLocale.Words"/>: the shipped languages (Scheduling.Locales) have them
/// all; a host's own locale without them gets English. {0} and {1} are filled in. Today, Tomorrow, Week, Month, Day and
/// All day are the calendar's words.
/// </summary>
public enum MyText
{
    Title,
    NextUp,
    StartsIn,
    EndsIn,
    InProgress,
    Free,
    NothingBooked,
    NothingMore,
    NothingThisDay,
    DayOff,
    TimeOff,
    Pending,
    Approved,
    Declined,
    Start,
    Done,
    Started,
    Finished,
    ProgressSet,
    Note,
    NoteSaved,
    Save,
    Cancel,
    Close,
    AskSwap,
    SwapAsked,
    Swap,
    Acknowledge,
    Acknowledged,
    New,
    Moved,
    WasAt,
    Removed,
    OneChange,
    Changes,
    NoChanges,
    MarkAllSeen,
    AllSeen,
    AskTimeOff,
    Reason,
    Send,
    TimeOffAsked,
    Booked,
    PreviousWeek,
    NextWeek,
    PreviousMonth,
    NextMonth,
    Agenda,
    ThreeDays,
    Progress,
    From,
    To,
    Upcoming,
    Now,
    With,
    Ended,
    DayLabel,
    Help,
    NotAllowed,
}

/// <summary>0.9.0: My schedule's words in a <see cref="TimelineLocale"/>: <see cref="Of"/>, and English.</summary>
public static class MyWords
{
    /// <summary>How many words the assistant (Scheduling.Assistant) puts between the calendar's and these.</summary>
    public const int AssistantWordCount = 76;

    /// <summary>Where My schedule's words start in <see cref="TimelineLocale.Words"/>: after the calendar's and the assistant's.</summary>
    public static int Offset => CalendarWords.Offset + CalendarWords.English.Length + AssistantWordCount;

    /// <summary>A word in <paramref name="locale"/>, or in English when the locale does not carry My schedule's words.</summary>
    public static string Of(TimelineLocale locale, MyText text)
    {
        var i = Offset + (int)text;
        var words = locale.Words;
        return i < words.Length && words[i].Length > 0 ? words[i] : English[(int)text];
    }

    /// <summary>Whether <paramref name="locale"/> carries every word of My schedule (the shipped languages do).</summary>
    public static bool Complete(TimelineLocale locale) => locale.Words.Length >= Offset + English.Length;

    /// <summary>
    /// <paramref name="locale"/> with My schedule's words set to <paramref name="lines"/> (one a line, in <see cref="MyText"/>
    /// order), for a language of a host's own (after <see cref="CalendarWords.With"/> and the assistant's words).
    /// </summary>
    public static TimelineLocale With(TimelineLocale locale, string lines)
    {
        var mine = TimelineLocale.Lines(lines);
        var words = new string[Offset + English.Length];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = i < Offset ? (i < locale.Words.Length ? locale.Words[i] : "") : (i - Offset < mine.Length ? mine[i - Offset] : English[i - Offset]);
        }

        return new TimelineLocale
        {
            Name = locale.Name, NativeName = locale.NativeName, Days = locale.Days, ShortDays = locale.ShortDays, Months = locale.Months,
            ShortMonths = locale.ShortMonths, FirstDayOfWeek = locale.FirstDayOfWeek, Clock24 = locale.Clock24, AmPm = locale.AmPm,
            Direction = locale.Direction, DayMonthPattern = locale.DayMonthPattern, MonthYearPattern = locale.MonthYearPattern,
            DayTickPattern = locale.DayTickPattern, Words = words,
        };
    }

    /// <summary>The English words, in <see cref="MyText"/> order.</summary>
    public static readonly string[] English = TimelineLocale.Lines("""
        My schedule
        Next up
        Starts in {0}
        Ends in {0}
        In progress
        Free {0}
        Nothing booked
        Nothing more today
        Nothing on this day
        Day off
        Time off
        Waiting for an answer
        Approved
        Declined
        Start
        Done
        Started “{0}”
        Finished “{0}”
        “{0}” is {1}% done
        Note
        Note saved for “{0}”
        Save
        Cancel
        Close
        Ask to swap
        Asked to swap “{0}”
        Swap: {0}
        Got it
        Seen: “{0}”
        New
        Moved
        Was {0}
        Removed: “{0}”
        1 change since you last looked
        {0} change since you last looked|{0} changes since you last looked
        No changes since you last looked
        Mark all seen
        All changes seen
        Ask for time off
        Reason
        Send
        Asked for time off: {0}
        {0} booked
        Previous week
        Next week
        Previous month
        Next month
        Agenda
        3 days
        Progress
        From
        To
        “{0}” starts in {1}
        Now
        With {0}
        Ended
        {0}: {1}
        Today, the week and the month. Swipe the week strip to change the week; tap an event for what you can do.
        Not allowed: “{0}”
        """);
}
