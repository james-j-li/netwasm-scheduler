namespace Scheduling.Timeline;

/// <summary>0.7.0 part 3: which way the timeline runs.</summary>
public enum TimelineDirection
{
    /// <summary>Time runs left to right, the names column on the left (the default).</summary>
    Ltr,

    /// <summary>Everything mirrored: time runs right to left, the names column on the right, text right-aligned.</summary>
    Rtl,
}

/// <summary>
/// 0.7.0 part 3: the timeline's language: the names of days and months, the first day of the week, a 12 or 24 hour clock,
/// the direction, and every word the timeline itself draws (the header, the hover card, the flags, the drag pill). English
/// is the default; Scheduling.Locales has de, fr, es, it, pt, nl, sv, zh-Hans, ja and ar, and a host makes its own (an object
/// initializer of the properties that differ from English, or <see cref="Copy"/>) and adds it with <see cref="Register"/>. No .NET culture data
/// (ICU) is used: the names are this class's own arrays.
/// </summary>
public sealed class TimelineLocale
{
    // A short list, looked through (no dictionary or case-blind comparer in the download).
    private static readonly List<TimelineLocale> Registered = new();

    /// <summary>The language tag: "en", "de", "zh-Hans".</summary>
    public string Name { get; init; } = "en";

    /// <summary>The language's own name, for a picker ("Deutsch").</summary>
    public string NativeName { get; init; } = "English";

    /// <summary>Day names, Sunday first (7).</summary>
    public string[] Days { get; init; } = "Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday".Split('|');

    /// <summary>Short day names, Sunday first (7).</summary>
    public string[] ShortDays { get; init; } = "Sun|Mon|Tue|Wed|Thu|Fri|Sat".Split('|');

    /// <summary>Month names, January first (12).</summary>
    public string[] Months { get; init; } = "January|February|March|April|May|June|July|August|September|October|November|December".Split('|');

    /// <summary>Short month names, January first (12).</summary>
    public string[] ShortMonths { get; init; } = "Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec".Split('|');

    /// <summary>Where a week starts in the header.</summary>
    public DayOfWeek FirstDayOfWeek { get; init; } = DayOfWeek.Monday;

    /// <summary>A 24 hour clock ("14:30"); false: 12 hours ("2:30 PM").</summary>
    public bool Clock24 { get; init; } = true;

    /// <summary>AM and PM, for a 12 hour clock.</summary>
    public string[] AmPm { get; init; } = "AM|PM".Split('|');

    /// <summary>Right to left (Arabic, Hebrew): the whole timeline mirrored.</summary>
    public TimelineDirection Direction { get; init; } = TimelineDirection.Ltr;

    /// <summary>How a day and month are written: "{d} {m}" (14 Dec) or "{m} {d}" (Dec 14) or "{d}. {m}".</summary>
    public string DayMonthPattern { get; init; } = "{d} {m}";

    /// <summary>How a month and year are written: "{m} {y}" or "{y}年{m}".</summary>
    public string MonthYearPattern { get; init; } = "{m} {y}";

    /// <summary>The day ticks' label: "{w} {d}" ("Mon 14").</summary>
    public string DayTickPattern { get; init; } = "{w} {d}";

    // ---- the words ----------------------------------------------------------------------------------------------------

    public string Resource { get; init; } = "Resource";
    public string Rows { get; init; } = "{0} rows";
    public string RowsOf { get; init; } = "{0} of {1} rows";
    public string WeekOf { get; init; } = "Week of {0}";
    public string WeekShort { get; init; } = "W";
    public string QuarterShort { get; init; } = "Q";
    public string Now { get; init; } = "Now";
    public string Starts { get; init; } = "Starts {0}";
    public string Ends { get; init; } = "Ends {0}";
    public string HoursOfWork { get; init; } = "{0} h of work";
    public string Milestone { get; init; } = "Milestone";
    public string Done { get; init; } = "{0}% done";
    public string Deadline { get; init; } = "Deadline";
    public string MissedBy { get; init; } = "missed by";
    public string NotMet { get; init; } = "not met";
    public string Repeats { get; init; } = "Repeats: {0}";
    public string OwnCalendar { get; init; } = "Its own calendar: {0}";
    public string Priority { get; init; } = "priority {0}";
    public string DragDone { get; init; } = "Drag to set how much is done";
    public string Hours { get; init; } = "{0} h";

    /// <summary>The drag pill's words, for timeline.mjs: not before, pin at, starts {0} same end, ends {0}, part {0} starts {1}, new event.</summary>
    public string[] Drag { get; init; } = "Not before {0}|Pin at {0}|Starts {0}, same end|Ends {0}|Part {0} starts {1}|New event · {0}".Split('|');

    // ---- the locales ----------------------------------------------------------------------------------------------------

    /// <summary>English (the default).</summary>
    public static TimelineLocale English { get; } = new();

    /// <summary>Adds or replaces a locale under its <see cref="Name"/> (a host's own, or an override of one shipped).</summary>
    public static void Register(TimelineLocale locale)
    {
        for (var i = 0; i < Registered.Count; i++)
        {
            if (string.Equals(Registered[i].Name, locale.Name, StringComparison.Ordinal))
            {
                Registered[i] = locale;
                return;
            }
        }

        Registered.Add(locale);
    }

    /// <summary>A registered locale by its exact name ("de", "zh-Hans"), or English for "en"; null if none.</summary>
    public static TimelineLocale? Find(string name)
    {
        foreach (var l in Registered)
        {
            if (string.Equals(l.Name, name, StringComparison.Ordinal))
            {
                return l;
            }
        }

        return name == "en" ? English : null;
    }

    /// <summary>The registered locales (English first).</summary>
    public static IReadOnlyList<TimelineLocale> All
    {
        get
        {
            var list = new List<TimelineLocale> { English };
            foreach (var l in Registered)
            {
                if (l.Name != "en")
                {
                    list.Add(l);
                }
            }

            return list;
        }
    }

    /// <summary>A copy with another first day of the week, clock or direction (the rest kept).</summary>
    public TimelineLocale Copy(DayOfWeek? firstDay = null, bool? clock24 = null, TimelineDirection? direction = null) => new()
    {
        Name = Name, NativeName = NativeName, Days = Days, ShortDays = ShortDays, Months = Months, ShortMonths = ShortMonths,
        FirstDayOfWeek = firstDay ?? FirstDayOfWeek, Clock24 = clock24 ?? Clock24, AmPm = AmPm, Direction = direction ?? Direction,
        DayMonthPattern = DayMonthPattern, MonthYearPattern = MonthYearPattern, DayTickPattern = DayTickPattern,
        Resource = Resource, Rows = Rows, RowsOf = RowsOf, WeekOf = WeekOf, WeekShort = WeekShort, QuarterShort = QuarterShort, Now = Now,
        Starts = Starts, Ends = Ends, HoursOfWork = HoursOfWork, Milestone = Milestone, Done = Done, Deadline = Deadline, MissedBy = MissedBy,
        NotMet = NotMet, Repeats = Repeats, OwnCalendar = OwnCalendar, Priority = Priority, DragDone = DragDone,
        Hours = Hours, Drag = Drag,
    };

    // ---- formatting ---------------------------------------------------------------------------------------------------

    /// <summary>A pattern's {0} and {1} filled in.</summary>
    public static string Fill(string pattern, string a, string b = "") => pattern.Replace("{0}", a).Replace("{1}", b);

    public string ShortDay(DateTime t) => ShortDays[(int)t.DayOfWeek];

    public string DayMonth(DateTime t) => DayMonthPattern.Replace("{d}", TimeText.Int(t.Day)).Replace("{m}", ShortMonths[t.Month - 1]);

    public string LongDay(DateTime t) => Days[(int)t.DayOfWeek] + " " + DayMonthPattern.Replace("{d}", TimeText.Int(t.Day)).Replace("{m}", Months[t.Month - 1]);

    public string MonthYear(DateTime t, bool longName) => MonthYearPattern.Replace("{m}", longName ? Months[t.Month - 1] : ShortMonths[t.Month - 1]).Replace("{y}", TimeText.Int(t.Year));

    public string DayTick(DateTime t) => DayTickPattern.Replace("{w}", ShortDays[(int)t.DayOfWeek]).Replace("{d}", TimeText.Int(t.Day));

    /// <summary>"14:30", or "2:30 PM" on a 12 hour clock.</summary>
    public string Clock(DateTime t) => Clock24
        ? TimeText.Two(t.Hour) + ":" + TimeText.Two(t.Minute)
        : TimeText.Int(t.Hour % 12 == 0 ? 12 : t.Hour % 12) + ":" + TimeText.Two(t.Minute) + " " + AmPm[t.Hour < 12 ? 0 : 1];

    /// <summary>An hour tick: "09", or "9 AM".</summary>
    public string Hour(DateTime t) => Clock24 ? TimeText.Two(t.Hour) : TimeText.Int(t.Hour % 12 == 0 ? 12 : t.Hour % 12) + " " + AmPm[t.Hour < 12 ? 0 : 1];

    /// <summary>"Mon 14 Dec 09:00" in this language.</summary>
    public string DateAndTime(DateTime t) => ShortDay(t) + " " + DayMonth(t) + " " + Clock(t);

    /// <summary>A day of the week's place in this locale's week (0 for <see cref="FirstDayOfWeek"/>).</summary>
    public int DayIndex(DayOfWeek d) => ((int)d - (int)FirstDayOfWeek + 7) % 7;
}
