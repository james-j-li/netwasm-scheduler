using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>
/// 0.8.0: a calendar over the same model as the timeline: week, day and month views of a <see cref="TimelineModel"/>'s
/// schedule. The selection, undo and redo, the hooks (OnContextMenu, OnEditRequest, OnConflict, OnRecurringEdit), the
/// callbacks, the per-event flags, CanEdit, ConstrainTo, ValidRange, HiddenDays, VisibleHours, the colours, the locale and
/// the display zone are the timeline's own objects: an edit in one view shows in the other at once, and is undone from
/// either. With no timeline on the page, <see cref="CalendarModel(Schedule, CalendarOptions?, TimelineOptions?)"/> makes
/// one that is never drawn.
/// </summary>
public sealed partial class CalendarModel
{
    private readonly bool _ownsTimeline;
    private readonly Signal<IReadOnlyList<int>?> _resources;
    private readonly Signal<int> _nowTick = new(0);

    /// <summary>A calendar over <paramref name="timeline"/>'s schedule, history, selection and hooks.</summary>
    public CalendarModel(TimelineModel timeline, CalendarOptions? options = null)
    {
        Timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
        Options = options ?? new CalendarOptions();
        if (Options.SlotMinutes < 5 || Options.SlotMinutes > 60 || 60 % Options.SlotMinutes != 0 && Options.SlotMinutes % 60 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "SlotMinutes is 5 to 60 and divides an hour.");
        }

        _yearScale = new Signal<YearScale?>(Options.YearScale);
        View = new Signal<CalendarViewKind>(Options.View == CalendarViewKind.Year && Options.YearScale is null ? CalendarViewKind.Month : Options.View);
        WeekNumbers = new Signal<WeekNumbering>(Options.WeekNumbers);
        ListSpan = new Signal<ListSpan>(Options.ListSpan);
        ShowEmptyDays = new Signal<bool>(Options.ShowEmptyDays);
        ResourceColumns = new Signal<bool>(Options.ResourceColumns);
        Date = new Signal<DateTime>(Clamp((Options.Date ?? Shown(timeline.Now())).Date));
        _resources = new Signal<IReadOnlyList<int>?>(Options.Resources);
        FocusDay = new Signal<DateTime>(Date.Peek());
        FocusMinute = new Signal<int>(Math.Max(0, Options.ScrollToHour * 60));
        Layout = new Computed<CalendarLayoutResult>(() => _layout = BuildLayout());
        // What the timeline says (not its opening hint, which is about the timeline's bars, nor that hint again in another
        // language after SetLocale or in a finger's words on a touch screen).
        _ = new Effect(() =>
        {
            var said = Timeline.LastAction.Value;
            if (said != Timeline.T(TimelineText.MouseHint) && said != Timeline.T(TimelineText.TouchHint))
            {
                Status.Value = said;
            }
        });
        _ = new Effect(ReportRange);
    }

    /// <summary>
    /// A calendar with no timeline on the page: a <see cref="TimelineModel"/> is made over <paramref name="schedule"/> with
    /// <paramref name="timelineOptions"/> (the hooks, the rules, the locale) and kept out of sight. Event sources and repeating
    /// series attached to <see cref="Timeline"/> load the dates the calendar shows.
    /// </summary>
    public CalendarModel(Schedule schedule, CalendarOptions? options = null, TimelineOptions? timelineOptions = null)
        : this(new TimelineModel(schedule, timelineOptions), options)
    {
        _ownsTimeline = true;
        DriveTimeline();
    }

    /// <summary>The timeline model whose schedule, history, selection and hooks this calendar shares.</summary>
    public TimelineModel Timeline { get; }

    public Schedule Schedule => Timeline.Schedule;

    /// <summary>The shared history: an edit in either view is one undo step in both.</summary>
    public EditHistory History => Timeline.History;

    public CalendarOptions Options { get; }

    /// <summary>The view shown. Change it with <see cref="SetView"/>.</summary>
    public Signal<CalendarViewKind> View { get; }

    /// <summary>The date the view is about (a day in the week or month shown), 00:00 in the display zone. Change it with <see cref="GoTo"/>.</summary>
    public Signal<DateTime> Date { get; }

    /// <summary>The phone layout is on (the calendar is narrower than <see cref="CalendarOptions.NarrowBelow"/>).</summary>
    public Signal<bool> Narrow { get; } = new(false);

    /// <summary>What the calendar last said (navigation and edits), for its live region and a host's status line.</summary>
    public Signal<string> Status { get; } = new("");

    /// <summary>The day and the minute (from the top of the time grid) the keyboard is on.</summary>
    public Signal<DateTime> FocusDay { get; }

    public Signal<int> FocusMinute { get; }

    /// <summary>The day whose list shows under the month on a phone (a tap on a day), or null.</summary>
    public Signal<DateTime?> PhoneDay { get; } = new(null);

    /// <summary>The day whose built-in list of events is open ("+n more" with no <see cref="CalendarOptions.OnMoreClick"/>), or null.</summary>
    public Signal<DateTime?> MoreDay { get; } = new(null);

    /// <summary>The date range shown changed (every navigation, and once at the start): event sources and series listen here.</summary>
    public event Action<CalendarRangeArgs>? RangeChanged;

    // The calendar's size in pixels (its scroll box's inner width and height), from calendar.mjs.
    internal Signal<(int W, int H)> Size { get; } = new((800, 520));

    /// <summary>The resources whose events show (null: all).</summary>
    public IReadOnlyList<int>? Resources => _resources.Value;

    /// <summary>Shows the events of these resources only (null: all), as a switcher among people does.</summary>
    public void SetResources(IReadOnlyList<int>? resourceIds)
    {
        _resources.Value = resourceIds is null ? null : new List<int>(resourceIds);
        ResourceOffset.Value = 0;
        Status.Value = Title;
    }

    /// <summary>The resource a new event is made on: <see cref="CalendarOptions.DefaultResource"/>, else the first shown, else the first.</summary>
    public int DefaultResource
    {
        get
        {
            if (Options.DefaultResource is int r && LiveResource(r) && Shows(r))
            {
                return r;
            }

            if (_resources.Peek() is { Count: > 0 } list)
            {
                foreach (var id in list)
                {
                    if (LiveResource(id))
                    {
                        return id;
                    }
                }
            }

            foreach (var res in Schedule.Resources)
            {
                if (!res.IsRemoved)
                {
                    return res.Id;
                }
            }

            return 0;
        }
    }

    private bool LiveResource(int id) => (uint)id < (uint)Schedule.Resources.Count && !Schedule.Resources[id].IsRemoved;

    private bool Shows(int resourceId)
    {
        var list = _resources.Peek();
        if (list is null)
        {
            return true;
        }

        foreach (var id in list)
        {
            if (id == resourceId)
            {
                return true;
            }
        }

        return false;
    }

    // ---- words, times, the locale ------------------------------------------------------------------------------------

    internal TimelineLocale Locale => Timeline.Locale;

    /// <summary>A calendar word in the timeline's locale (reactive: read again after SetLocale).</summary>
    public string Word(CalendarText text)
    {
        _ = Timeline.LocaleRevision.Value;
        return CalendarWords.Of(Timeline.Locale, text);
    }

    internal string Fill(CalendarText text, string a, string b = "") => TimelineLocale.Fill(CalendarWords.Of(Timeline.Locale, text), a, b);

    /// <summary>0.9.1: a word with a number ("3 events", "+2 more") in the form the language gives that number.</summary>
    public string Count(CalendarText text, long count) => TimelineLocale.Fill(Timeline.Locale.Plural(count, CalendarWords.Of(Timeline.Locale, text)), TimeText.Int(count));

    /// <summary>A time of the schedule in the display zone.</summary>
    public DateTime Shown(DateTime t) => Schedule.ToDisplay(t);

    /// <summary>A display-zone time back in the schedule's time.</summary>
    public DateTime Back(DateTime t) => Schedule.FromDisplay(t);

    /// <summary>Today (in the display zone).</summary>
    public DateTime TodayDate => Shown(Timeline.Now()).Date;

    public bool Rtl => Timeline.IsRtl;

    // ---- navigation ---------------------------------------------------------------------------------------------------

    /// <summary>Switches the view, keeping the date.</summary>
    public void SetView(CalendarViewKind view)
    {
        if (view == CalendarViewKind.Year && _yearScale.Peek() is null)
        {
            // No YearScale: no year view in this app (none of its code either); the month instead.
            view = CalendarViewKind.Month;
        }

        if (view == View.Peek())
        {
            return;
        }

        MoreDay.Value = null;
        PhoneDay.Value = null;
        View.Value = view;
        Announce();
    }

    /// <summary>Shows the day, week or month with <paramref name="date"/> in it (kept inside the valid range).</summary>
    public void GoTo(DateTime date)
    {
        var d = date.Date;
        var c = Clamp(d);
        if (c != d)
        {
            Status.Value = Fill(CalendarText.OutsideRange, Locale.DayMonth(d) + " " + TimeText.Int(d.Year));
        }

        if (c == Date.Peek())
        {
            return;
        }

        MoreDay.Value = null;
        Date.Value = c;
        FocusDay.Value = c;
        if (c == d)
        {
            Announce();
        }
    }

    /// <summary>The next week, day or month (on a phone, the next three days in the week view).</summary>
    public void Next() => Step(1);

    /// <summary>The previous week, day or month.</summary>
    public void Previous() => Step(-1);

    /// <summary>Back to today.</summary>
    public void Today() => GoTo(TodayDate);

    /// <summary>Moves the days shown by <paramref name="days"/> (a swipe on a phone), skipping hidden days; in the month, by months.</summary>
    public void Shift(int days)
    {
        if (days == 0)
        {
            return;
        }

        if (View.Peek() == CalendarViewKind.Month)
        {
            GoTo(AddMonths(Date.Peek(), days));
            return;
        }

        if (PhoneResources())
        {
            // A swipe across resource columns on a phone: the next resources, then the next day's first.
            ShiftResources(days);
            return;
        }

        if (View.Peek() is CalendarViewKind.List or CalendarViewKind.Year or CalendarViewKind.Weeks)
        {
            // A swipe on the list (or the year): its span back or on.
            Step(Math.Sign(days));
            return;
        }

        var d = Date.Peek();
        var step = Math.Sign(days);
        for (var n = Math.Abs(days); n > 0;)
        {
            d = d.AddDays(step);
            if (!Hidden(d.DayOfWeek))
            {
                n--;
            }
        }

        GoTo(d);
    }

    private void Step(int by)
    {
        var d = Date.Peek();
        switch (View.Peek())
        {
            case CalendarViewKind.Month:
                GoTo(AddMonths(d, by));
                break;
            case CalendarViewKind.Year:
                GoTo(AddMonths(d, 12 * by));
                break;
            case CalendarViewKind.Day:
                GoTo(NextShown(d, by));
                break;
            case CalendarViewKind.Days:
                GoTo(Narrow.Peek() ? NextShown(d, by * (PhoneResources() ? 1 : Math.Max(1, Options.DaysOnPhone))) : NextShown(d, by * DayCount));
                break;
            case CalendarViewKind.Weeks:
                GoTo(d.AddDays(7 * WeekCount * by));
                break;
            case CalendarViewKind.List:
                var span = ListSpan.Peek();
                GoTo(span.Kind switch { 0 => NextShown(d, by), 2 => AddMonths(d, by), 3 => d.AddDays(by * span.Count), _ => d.AddDays(7 * by) });
                break;
            default:
                if (Narrow.Peek())
                {
                    Shift(by * Math.Max(1, Options.DaysOnPhone));
                }
                else
                {
                    GoTo(d.AddDays(7 * by));
                }

                break;
        }
    }

    // The next (or previous) day that is not hidden.
    private DateTime NextShown(DateTime d, int by)
    {
        var step = Math.Sign(by);
        for (var n = Math.Abs(by); n > 0;)
        {
            d = d.AddDays(step);
            if (!Hidden(d.DayOfWeek))
            {
                n--;
            }
        }

        return d;
    }

    /// <summary>The days <see cref="CalendarViewKind.Days"/> shows (<see cref="CalendarOptions.DayCount"/>, 2 to 14).</summary>
    public int DayCount => Math.Max(2, Math.Min(14, Options.DayCount));

    /// <summary>The weeks <see cref="CalendarViewKind.Weeks"/> shows (<see cref="CalendarOptions.WeekCount"/>, 2 to 8).</summary>
    public int WeekCount => Math.Max(2, Math.Min(8, Options.WeekCount));

    private static DateTime AddMonths(DateTime d, int months)
    {
        var first = new DateTime(d.Year, d.Month, 1).AddMonths(months);
        return first.AddDays(Math.Min(d.Day, DateTime.DaysInMonth(first.Year, first.Month)) - 1);
    }

    private void Announce() => Status.Value = Fill(CalendarText.Showing, Title);

    // Inside the valid range (display dates).
    private DateTime Clamp(DateTime d)
    {
        if (Timeline.ValidRange is not { } v)
        {
            return d;
        }

        if (v.Start is DateTime s && d < Shown(s).Date)
        {
            return Shown(s).Date;
        }

        if (v.End is DateTime e && d > Shown(e).AddTicks(-1).Date)
        {
            return Shown(e).AddTicks(-1).Date;
        }

        return d;
    }

    /// <summary>Whether a display date is outside the valid range.</summary>
    internal bool OutsideValid(DateTime day)
    {
        if (Timeline.ValidRange is not { } v)
        {
            return false;
        }

        return v.Start is DateTime s && day.AddDays(1) <= Shown(s) || v.End is DateTime e && day >= Shown(e);
    }

    internal bool Hidden(DayOfWeek d)
    {
        if (Timeline.HiddenDays is not { } hidden)
        {
            return false;
        }

        foreach (var h in hidden)
        {
            if (h == d)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The first day of the week holding <paramref name="d"/>, by the locale's first day.</summary>
    public DateTime WeekStart(DateTime d) => d.Date.AddDays(-Locale.DayIndex(d.DayOfWeek));

    /// <summary>The days the view shows, in order (hidden days left out of the week and day views and of the month's columns).</summary>
    public IReadOnlyList<DateTime> Days()
    {
        _ = Timeline.AxisRevision.Value;
        _ = Timeline.LocaleRevision.Value;
        var view = View.Value;
        var date = Date.Value;
        var narrow = Narrow.Value;
        return DaysOf(view, date, narrow);
    }

    internal List<DateTime> DaysOf(CalendarViewKind view, DateTime date, bool narrow)
    {
        var days = new List<DateTime>(42);
        switch (view)
        {
            case CalendarViewKind.Day:
                var d = date;
                for (var i = 0; i < 7 && Hidden(d.DayOfWeek); i++)
                {
                    d = d.AddDays(1);
                }

                days.Add(d);
                break;
            case CalendarViewKind.Month:
                var start = WeekStart(new DateTime(date.Year, date.Month, 1));
                for (var i = 0; i < 42; i++)
                {
                    if (!Hidden(start.AddDays(i).DayOfWeek))
                    {
                        days.Add(start.AddDays(i));
                    }
                }

                break;
            case CalendarViewKind.List:
                ListDaysOf(date, days);
                break;
            case CalendarViewKind.Year:
                for (var y = new DateTime(date.Year, 1, 1); y.Year == date.Year; y = y.AddDays(1))
                {
                    days.Add(y);
                }

                break;
            case CalendarViewKind.Weeks:
                var from = WeekStart(date);
                for (var i = 0; i < 7 * WeekCount; i++)
                {
                    if (!Hidden(from.AddDays(i).DayOfWeek))
                    {
                        days.Add(from.AddDays(i));
                    }
                }

                break;
            case CalendarViewKind.Days:
                // DayCount days from the date (a phone: as the week does; resource columns on a phone: the one day).
                var want = narrow ? ResourceColumns.Peek() ? 1 : Math.Max(1, Options.DaysOnPhone) : DayCount;
                var on = date;
                for (var guard = 0; days.Count < want && guard < 60; guard++, on = on.AddDays(1))
                {
                    if (!Hidden(on.DayOfWeek))
                    {
                        days.Add(on);
                    }
                }

                break;
            default:
                if (narrow)
                {
                    var at = date;
                    for (var guard = 0; days.Count < Math.Max(1, Options.DaysOnPhone) && guard < 21; guard++, at = at.AddDays(1))
                    {
                        if (!Hidden(at.DayOfWeek))
                        {
                            days.Add(at);
                        }
                    }
                }
                else
                {
                    var w = WeekStart(date);
                    for (var i = 0; i < 7; i++)
                    {
                        if (!Hidden(w.AddDays(i).DayOfWeek))
                        {
                            days.Add(w.AddDays(i));
                        }
                    }
                }

                break;
        }

        return days;
    }

    /// <summary>The dates shown: the first day, 00:00, to the day after the last (display zone). Reactive.</summary>
    public (DateTime Start, DateTime End) VisibleRange
    {
        get
        {
            var days = Days();
            if (View.Peek() == CalendarViewKind.Month)
            {
                // Six whole weeks, hidden weekdays or not.
                var start = WeekStart(new DateTime(Date.Peek().Year, Date.Peek().Month, 1));
                return (start, start.AddDays(42));
            }

            if (View.Peek() == CalendarViewKind.List)
            {
                return ListRange(Date.Peek());
            }

            if (View.Peek() == CalendarViewKind.Year)
            {
                var y = new DateTime(Date.Peek().Year, 1, 1);
                return (y, y.AddYears(1));
            }

            if (View.Peek() == CalendarViewKind.Weeks)
            {
                // Whole weeks, hidden weekdays or not.
                var w = WeekStart(Date.Peek());
                return (w, w.AddDays(7 * WeekCount));
            }

            return (days[0], days[^1].AddDays(1));
        }
    }

    /// <summary>
    /// What the view shows, in the locale's words: "8 to 14 December 2026" for a week, "Tuesday 8 December 2026" for a day,
    /// "December 2026" for a month. Reactive.
    /// </summary>
    public string Title
    {
        get
        {
            _ = Timeline.LocaleRevision.Value;
            var view = View.Value;
            var (start, end) = VisibleRange;
            return TitleOf(view, start, end, Date.Value);
        }
    }

    internal string TitleOf(CalendarViewKind view, DateTime start, DateTime end, DateTime date)
    {
        var l = Locale;
        switch (view)
        {
            case CalendarViewKind.Month:
                return l.MonthYear(date, longName: true);
            case CalendarViewKind.Year:
                // The locale's month-and-year pattern without the month: "2026", "2026年".
                return l.MonthYearPattern.Replace("{m}", "").Replace("{y}", TimeText.Int(start.Year)).Trim();
            case CalendarViewKind.Day:
                return l.Days[(int)start.DayOfWeek] + " " + Fill(CalendarText.DateWithYear, LongDayMonth(start), TimeText.Int(start.Year));
            case CalendarViewKind.List when ListSpan.Value.Kind == 2:
                return l.MonthYear(start, longName: true);
            case CalendarViewKind.List when end == start.AddDays(1):
                return l.Days[(int)start.DayOfWeek] + " " + Fill(CalendarText.DateWithYear, LongDayMonth(start), TimeText.Int(start.Year));
            default:
                var last = end.AddDays(-1);
                if (last == start)
                {
                    return Fill(CalendarText.DateWithYear, LongDayMonth(start), TimeText.Int(start.Year));
                }

                var to = Fill(CalendarText.DateWithYear, LongDayMonth(last), TimeText.Int(last.Year));
                var from = start.Year != last.Year
                    ? Fill(CalendarText.DateWithYear, LongDayMonth(start), TimeText.Int(start.Year))
                    : start.Month != last.Month ? LongDayMonth(start) : Fill(CalendarText.DayOnly, TimeText.Int(start.Day));
                return Fill(CalendarText.TitleRange, from, to);
        }
    }

    /// <summary>"8 December" in the locale (its day and month pattern, the month in full).</summary>
    internal string LongDayMonth(DateTime t) =>
        Locale.DayMonthPattern.Replace("{d}", TimeText.Int(t.Day)).Replace("{m}", Locale.Months[t.Month - 1]);

    /// <summary>The week numbers shown (<see cref="CalendarOptions.WeekNumbers"/> to start with); set it to change them.</summary>
    public Signal<WeekNumbering> WeekNumbers { get; }

    /// <summary>The week's number of a date by <see cref="WeekNumbers"/> (ISO, or the locale's first day with week 1 holding 1 January).</summary>
    public int WeekNumber(DateTime date)
    {
        date = date.Date;
        if (WeekNumbers.Peek() == WeekNumbering.Iso)
        {
            // The Thursday of the week decides its year.
            var thursday = date.AddDays(3 - ((int)date.DayOfWeek + 6) % 7);
            return (thursday.DayOfYear - 1) / 7 + 1;
        }

        var weekStart = WeekStart(date);
        var jan1 = new DateTime(weekStart.AddDays(6).Year, 1, 1);
        var firstWeek = WeekStart(jan1);
        return (int)((weekStart - firstWeek).TotalDays / 7) + 1;
    }

    // ---- the range shown, for sources and series -------------------------------------------------------------------

    private (DateTime, DateTime, CalendarViewKind) _reported;

    private void ReportRange()
    {
        var (start, end) = VisibleRange;
        var view = View.Value;
        if ((start, end, view) == _reported)
        {
            return;
        }

        _reported = (start, end, view);
        var args = new CalendarRangeArgs(start, end, view);
        Options.OnVisibleRangeChanged?.Invoke(args);
        RangeChanged?.Invoke(args);
        if (_ownsTimeline)
        {
            DriveTimeline();
        }
    }

    // A timeline that is never drawn is given the calendar's dates as its window, so what loads by the window (event sources,
    // repeating series) loads what the calendar shows.
    private void DriveTimeline()
    {
        var (start, end) = _reported.Item1 == default ? (Date.Peek(), Date.Peek().AddDays(7)) : (_reported.Item1, _reported.Item2);
        var x0 = Math.Max(0, Timeline.X(Back(start)));
        var x1 = Math.Max(x0 + 1, Timeline.X(Back(end)));
        Timeline.OnScroll(x0, 0, x1 - x0 + Timeline.GridWidth.Peek(), 600);
    }

    // ---- the now line -------------------------------------------------------------------------------------------------

    /// <summary>calendar.mjs ticks this each minute, while today is shown: the now line moves.</summary>
    internal void Tick() => _nowTick.Value = _nowTick.Peek() + 1;
}
