using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.MySchedule;

/// <summary>0.9.0: what a line of the agenda is.</summary>
public enum MyItemKind
{
    /// <summary>Time off asked for or given (a band over the day).</summary>
    TimeOff,

    /// <summary>An event across the whole day (or a milestone).</summary>
    AllDay,

    /// <summary>An event at a time.</summary>
    Event,

    /// <summary>Free time between events, inside working hours.</summary>
    Free,

    /// <summary>The now marker (today only).</summary>
    Now,

    /// <summary>A day off, or nothing on the day.</summary>
    Empty,
}

/// <summary>0.9.0: how an event changed since the person last looked.</summary>
public enum MyChangeKind
{
    New,
    Moved,
    Removed,
}

/// <summary>0.9.0: an event of the person's that is new, moved or removed since they last looked (<see cref="MyScheduleModel.Changes"/>).</summary>
public sealed class MyChange(MyChangeKind kind, int eventId, string key, string name, DateTime? oldStart, DateTime? oldEnd)
{
    public MyChangeKind Kind { get; } = kind;

    /// <summary>The event (-1 when it was removed).</summary>
    public int EventId { get; } = eventId;

    /// <summary>Its lasting key (<see cref="MyScheduleOptions.EventKey"/>).</summary>
    public string Key { get; } = key;

    public string Name { get; } = name;

    /// <summary>Where it was (moved or removed).</summary>
    public DateTime? OldStart { get; } = oldStart;

    public DateTime? OldEnd { get; } = oldEnd;
}

/// <summary>0.9.0: a line of the agenda (<see cref="MyScheduleModel.Agenda"/>), ready to draw.</summary>
public sealed class MyItem
{
    public string Key { get; init; } = "";

    public MyItemKind Kind { get; init; }

    /// <summary>The event (-1 for free time, the now marker, time off).</summary>
    public int EventId { get; init; } = -1;

    public DateTime Start { get; init; }

    public DateTime End { get; init; }

    /// <summary>"09:00 – 10:30", "All day", or "" for the now marker.</summary>
    public string Time { get; init; } = "";

    public string Name { get; init; } = "";

    /// <summary>Where and with whom.</summary>
    public string Detail { get; init; } = "";

    /// <summary>"In progress · 40%", "Done", "Ended", "Swap: Waiting for an answer".</summary>
    public string State { get; init; } = "";

    /// <summary>"New", "Moved" (or "").</summary>
    public string Mark { get; init; } = "";

    /// <summary>"Was Tue 10:00" for a moved event.</summary>
    public string Was { get; init; } = "";

    /// <summary>The colour step (0 to 7).</summary>
    public int Colour { get; init; }

    /// <summary>0 to 1.</summary>
    public double Done { get; init; }

    /// <summary>A request's state for time off (none for the others).</summary>
    public MyRequestState Request { get; init; }

    /// <summary>Running now, or over.</summary>
    public bool Running { get; init; }

    public bool Past { get; init; }

    /// <summary>The whole line for a screen reader.</summary>
    public string Label { get; init; } = "";
}

/// <summary>0.9.0: a day in the week strip or the month (<see cref="MyScheduleModel.Week"/>, <see cref="MyScheduleModel.MonthDays"/>).</summary>
public sealed class MyDay
{
    public DateTime Date { get; init; }

    public string Key => TimeText.Iso(Date);

    /// <summary>"Tue".</summary>
    public string Weekday { get; init; } = "";

    /// <summary>"8".</summary>
    public string Number { get; init; } = "";

    /// <summary>How many events.</summary>
    public int Count { get; init; }

    /// <summary>How full the day is: 0 (nothing) to 3 dots.</summary>
    public int Load { get; init; }

    /// <summary>More booked than the working hours.</summary>
    public bool Over { get; init; }

    /// <summary>The first three events' colour steps (the month's dots).</summary>
    public int[] Dots { get; init; } = [];

    public bool Today { get; init; }

    public bool Selected { get; init; }

    /// <summary>In another month (the month grid).</summary>
    public bool Outside { get; init; }

    /// <summary>Not a working day, or approved time off.</summary>
    public bool Off { get; init; }

    /// <summary>Time off asked for and not answered yet.</summary>
    public bool Pending { get; init; }

    public string Label { get; init; } = "";
}

/// <summary>0.9.0: the next thing up (<see cref="MyScheduleModel.NextUp"/>).</summary>
public sealed class MyNext
{
    public int EventId { get; init; }

    public string Name { get; init; } = "";

    /// <summary>"Today 10:00 – 11:30" or "Wed 9 Dec 10:00 – 11:30".</summary>
    public string When { get; init; } = "";

    public string Detail { get; init; } = "";

    /// <summary>"Starts in 25 min" or "Ends in 1 h 10 min".</summary>
    public string Countdown { get; init; } = "";

    /// <summary>It has started.</summary>
    public bool Running { get; init; }

    /// <summary>How much of its time has passed, 0 to 1 (running only).</summary>
    public double Elapsed { get; init; }

    public int Colour { get; init; }

    public string Mark { get; init; } = "";
}

/// <summary>
/// 0.9.0: one person's own schedule, phone first: today (the next thing up, the day's agenda with the free time between,
/// tomorrow's start), a week strip, a month of dots, what changed since they last looked, and what they may do about
/// their own work, each through a hook the host answers. It reads a <see cref="TimelineModel"/> (the planner's, or one of its
/// own), so an edit by either is one history, and it draws the day and three-day grids with the calendar
/// (<see cref="Calendar"/>, limited to the person). <see cref="MyScheduleView"/> draws it.
/// </summary>
public sealed class MyScheduleModel : IDisposable
{
    private readonly Signal<int> _host = new(0);
    private readonly Signal<int> _changed = new(0);
    private readonly Signal<int> _seenRevision = new(0);
    private readonly HashSet<int> _told = new();
    private readonly Computed<Mine> _mine;
    private readonly Computed<IReadOnlyList<MyChange>> _changes;
    private Dictionary<string, Seen> _seen = new();
    private DateTime _lastLooked;
    private readonly Action<ChangeSet> _onChanged;
    private Effect? _drawTimeOff;
    private Effect? _askRange;
    private bool _disposed;

    // The stretch of time the person had seen at their last look: an event outside it (days loaded later, a month not looked
    // at) is not "new", and one gone from outside the days shown now is not "removed" (a source let it go).
    private DateTime _seenFrom = DateTime.MaxValue;
    private DateTime _seenTo = DateTime.MinValue;

    /// <summary>My schedule over the planner's timeline model (shared selection, undo, hooks and rules).</summary>
    public MyScheduleModel(TimelineModel timeline, MyScheduleOptions options)
    {
        Timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
        Options = options ?? throw new ArgumentNullException(nameof(options));
        ResourceId = options.ResourceId;
        var today = Shown(NowTime()).Date;
        Calendar = new CalendarModel(timeline, new CalendarOptions
        {
            View = options.DayView == MyDayView.ThreeDays ? CalendarViewKind.Days : CalendarViewKind.Day,
            Date = today,
            DayCount = 3,
            DaysOnPhone = 3,
            ScrollToHour = 7,
            HourHeight = 44,
            Resources = new[] { ResourceId },
            DefaultResource = ResourceId,
        });
        Tab = new Signal<MyScheduleTab>(options.StartView);
        DayView = new Signal<MyDayView>(options.DayView);
        Day = new Signal<DateTime>(today);
        Month = new Signal<DateTime>(new DateTime(today.Year, today.Month, 1));
        // Every change of the schedule (an edit by anyone, an undo, events a source loaded) rebuilds the person's index when it
        // is next read.
        _onChanged = _ => _changed.Value = _changed.Peek() + 1;
        Schedule.Changed += _onChanged;
        _mine = new Computed<Mine>(() =>
        {
            _ = _changed.Value;
            _ = Timeline.LocaleRevision.Value;
            return Index();
        });
        _changes = new Computed<IReadOnlyList<MyChange>>(() =>
        {
            _ = _seenRevision.Value;
            return FindChanges(_mine.Value);
        });
        LoadSeen();
        _drawTimeOff = new Effect(DrawTimeOff);
        _askRange = new Effect(() =>
        {
            var (from, to) = ShownRange();
            Options.OnRangeNeeded?.Invoke(from, to);
        });
    }

    /// <summary>
    /// 0.9.2: stops: no longer listens to <see cref="Schedule.Changed"/>, and its effects (time off drawn, the range asked of
    /// <see cref="MyScheduleOptions.OnRangeNeeded"/>) stop. The timeline model and the schedule are left as they are. Calling
    /// it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Schedule.Changed -= _onChanged;
        (_drawTimeOff as IDisposable)?.Dispose();
        (_askRange as IDisposable)?.Dispose();
        _drawTimeOff = null;
        _askRange = null;
    }

    /// <summary>My schedule with a timeline model of its own over <paramref name="schedule"/>.</summary>
    public MyScheduleModel(Schedule schedule, MyScheduleOptions options, TimelineOptions? timelineOptions = null)
        : this(new TimelineModel(schedule, timelineOptions ?? new TimelineOptions()), options)
    {
    }

    public TimelineModel Timeline { get; }

    public Schedule Schedule => Timeline.Schedule;

    public MyScheduleOptions Options { get; }

    /// <summary>The calendar that draws the day and three-day grids: the same model, limited to the person.</summary>
    public CalendarModel Calendar { get; }

    /// <summary>The person.</summary>
    public int ResourceId { get; }

    /// <summary>The person's name.</summary>
    public string Name => ResourceId >= 0 && ResourceId < Schedule.Resources.Count ? Schedule.Resources[ResourceId].Name : "";

    /// <summary>The tab shown.</summary>
    public Signal<MyScheduleTab> Tab { get; }

    /// <summary>How the week tab shows its day.</summary>
    public Signal<MyDayView> DayView { get; }

    /// <summary>The day picked in the week strip or the month (a display date).</summary>
    public Signal<DateTime> Day { get; }

    /// <summary>The first day of the month the month tab shows.</summary>
    public Signal<DateTime> Month { get; }

    /// <summary>Rises once a minute while the page is shown (the view's timer; <see cref="Tick"/>): what reads the time reads it.</summary>
    public Signal<int> Minute { get; } = new(0);

    /// <summary>The event whose panel is open (-1: none).</summary>
    public Signal<int> Open { get; } = new(-1);

    /// <summary>The time off form is open.</summary>
    public Signal<bool> TimeOffOpen { get; } = new(false);

    /// <summary>What the last action did, for a polite live region.</summary>
    public Signal<string> Status { get; } = new("");

    /// <summary>The locale (the timeline's).</summary>
    public TimelineLocale Locale => Timeline.Locale;

    public bool Rtl => Timeline.IsRtl;

    /// <summary>Now, in the schedule's time.</summary>
    public DateTime Now => NowTime();

    /// <summary>Today, as shown.</summary>
    public DateTime Today => Shown(NowTime()).Date;

    /// <summary>When the person last marked everything seen (or first opened it).</summary>
    public DateTime LastLooked => _lastLooked;

    /// <summary>A word in the timeline's locale.</summary>
    public string Word(MyText text)
    {
        _ = Timeline.LocaleRevision.Value;
        return MyWords.Of(Timeline.Locale, text);
    }

    /// <summary>A word with {0} and {1} filled in.</summary>
    public string Word(MyText text, string a, string b = "") => TimelineLocale.Fill(Word(text), a, b);

    /// <summary>A calendar word (Today, Tomorrow, Week, Month, Day, All day).</summary>
    public string Word(CalendarText text) => Calendar.Word(text);

    /// <summary>A calendar word with {0} and {1} filled in.</summary>
    public string Word(CalendarText text, string a, string b = "") => TimelineLocale.Fill(Calendar.Word(text), a, b);

    /// <summary>Whether the event is the person's: theirs or assigned to them, and through the calendar's filter.</summary>
    public bool IsMine(ScheduledEvent e) => !e.IsRemoved && e.IsAssignedTo(ResourceId) && Calendar.Passes(e);

    /// <summary>The host's state changed (time off, swaps, notes): read it again.</summary>
    public void Refresh() => _host.Value = _host.Peek() + 1;

    // ---- navigation ------------------------------------------------------------------------------------------------------

    public void SetTab(MyScheduleTab tab)
    {
        Tab.Value = tab;
        Close();
    }

    /// <summary>Shows a day in the week tab (and the month it is in).</summary>
    public void GoTo(DateTime day)
    {
        day = day.Date;
        Day.Value = day;
        Month.Value = new DateTime(day.Year, day.Month, 1);
        Calendar.GoTo(day);
    }

    public void SetDayView(MyDayView view)
    {
        DayView.Value = view;
        if (view != MyDayView.Agenda)
        {
            Calendar.SetView(view == MyDayView.Day ? CalendarViewKind.Day : CalendarViewKind.Days);
            Calendar.GoTo(Day.Peek());
        }
    }

    /// <summary>The week before or after (the same weekday).</summary>
    public void ShiftWeek(int weeks) => GoTo(Day.Peek().AddDays(7 * weeks));

    /// <summary>The month before or after.</summary>
    public void ShiftMonth(int months)
    {
        var m = Month.Peek().AddMonths(months);
        Month.Value = m;
        var d = Day.Peek();
        var day = Math.Min(d.Day, DateTime.DaysInMonth(m.Year, m.Month));
        Day.Value = new DateTime(m.Year, m.Month, day);
        Calendar.GoTo(Day.Peek());
    }

    /// <summary>The first day of the week that holds <paramref name="day"/> (the locale's first day of the week).</summary>
    public DateTime WeekStart(DateTime day) => Calendar.WeekStart(day);

    // ---- what the person has -----------------------------------------------------------------------------------------------

    /// <summary>The person's events on a display day: those across the whole day first, then by start.</summary>
    public IReadOnlyList<ScheduledEvent> EventsOn(DateTime day)
    {
        var mine = _mine.Value;
        day = day.Date;
        var from = Back(day);
        var to = Back(day.AddDays(1));
        var list = new List<ScheduledEvent>();
        var at = mine.FirstFrom(from);
        for (var i = at; i < mine.Events.Count; i++)
        {
            var e = mine.Events[i];
            if (e.Start >= to)
            {
                break;
            }

            if (e.End < from || (e.End == from && e.Start < from))
            {
                continue;
            }

            list.Add(e);
        }

        // All day first (kept in start order), then the rest by start.
        var sorted = new List<ScheduledEvent>(list.Count);
        foreach (var e in list)
        {
            if (Calendar.IsAllDay(e))
            {
                sorted.Add(e);
            }
        }

        foreach (var e in list)
        {
            if (!Calendar.IsAllDay(e))
            {
                sorted.Add(e);
            }
        }

        return sorted;
    }

    /// <summary>How many events the person has in all (the index's size).</summary>
    public int Count => _mine.Value.Events.Count;

    /// <summary>The event on now, or the next one within <see cref="MyScheduleOptions.Days"/> (null: nothing).</summary>
    public MyNext? NextUp()
    {
        _ = Minute.Value;
        var now = NowTime();
        var mine = _mine.Value;
        ScheduledEvent? best = null;
        var limit = now.AddDays(Math.Max(1, Options.Days));
        for (var i = mine.FirstFrom(now); i < mine.Events.Count; i++)
        {
            var e = mine.Events[i];
            if (e.Start > limit)
            {
                break;
            }

            if (e.End <= now || e.IsMilestone || Calendar.IsAllDay(e) || e.PercentDone >= 1)
            {
                continue;
            }

            best = e;
            break;
        }

        if (best is null)
        {
            return null;
        }

        var running = best.Start <= now;
        var span = best.End - best.Start;
        return new MyNext
        {
            EventId = best.Id,
            Name = best.Name,
            When = WhenText(best),
            Detail = DetailOf(best),
            Countdown = running ? Word(MyText.EndsIn, Duration(best.End - now)) : Word(MyText.StartsIn, Duration(best.Start - now)),
            Running = running,
            Elapsed = running && span.Ticks > 0 ? Math.Min(1, (now - best.Start).Ticks / (double)span.Ticks) : 0,
            Colour = Timeline.Options.ColourOf(best) & 7,
            Mark = MarkOf(best.Id) is { } c ? MarkWord(c) : "",
        };
    }

    /// <summary>
    /// A day's agenda: time off, all-day events, then events in order with the free time between them (inside the person's
    /// working hours) and, today, the now marker; a day with nothing says so.
    /// </summary>
    public IReadOnlyList<MyItem> Agenda(DateTime day)
    {
        _ = Minute.Value;
        _ = _host.Value;
        _ = _seenRevision.Value;
        day = day.Date;
        var items = new List<MyItem>();
        var now = NowTime();
        var today = Shown(now).Date == day;
        var off = TimeOffOn(day);
        foreach (var t in off)
        {
            items.Add(new MyItem
            {
                Key = "off" + TimeText.Int(t.Start.Day) + TimeText.Int((int)t.State),
                Kind = MyItemKind.TimeOff,
                Start = t.Start,
                End = t.End,
                Time = Word(CalendarText.AllDay),
                Name = t.State == MyRequestState.Approved ? Word(MyText.DayOff) : Word(MyText.TimeOff),
                Detail = t.Reason,
                State = StateWord(t.State),
                Request = t.State,
                Label = Word(MyText.TimeOff) + ", " + StateWord(t.State) + (t.Reason.Length > 0 ? ", " + t.Reason : ""),
            });
        }

        var events = EventsOn(day);
        var timed = new List<ScheduledEvent>();
        foreach (var e in events)
        {
            if (Calendar.IsAllDay(e))
            {
                items.Add(Item(e, MyItemKind.AllDay, now));
            }
            else
            {
                timed.Add(e);
            }
        }

        var approvedOff = false;
        foreach (var t in off)
        {
            approvedOff |= t.State == MyRequestState.Approved;
        }

        // Free time: the working hours not covered by an event (nor approved time off).
        var free = Options.ShowFree && !approvedOff ? FreeOn(day, timed) : new List<(DateTime, DateTime)>();
        var nowPlaced = !today;
        var fi = 0;
        var placed = items.Count;
        foreach (var e in timed)
        {
            while (fi < free.Count && free[fi].Item1 < e.Start)
            {
                AddFree(items, free[fi++], now, ref nowPlaced);
            }

            if (!nowPlaced && e.Start > now)
            {
                items.Add(NowItem(now));
                nowPlaced = true;
            }

            items.Add(Item(e, MyItemKind.Event, now));
        }

        while (fi < free.Count)
        {
            AddFree(items, free[fi++], now, ref nowPlaced);
        }

        if (!nowPlaced)
        {
            items.Add(NowItem(now));
        }

        if (items.Count == placed + (today ? 1 : 0) && timed.Count == 0)
        {
            var working = WorkingHoursOn(day).Count > 0;
            var empty = new MyItem
            {
                Key = "empty",
                Kind = MyItemKind.Empty,
                Name = approvedOff || !working ? Word(MyText.DayOff) : placed > 0 ? Word(MyText.NothingBooked) : Word(MyText.NothingThisDay),
            };
            items.Insert(placed, empty);
        }

        return items;
    }

    /// <summary>Tomorrow's first events (<see cref="MyScheduleOptions.TomorrowCount"/>).</summary>
    public IReadOnlyList<MyItem> Tomorrow()
    {
        _ = Minute.Value;
        _ = _seenRevision.Value;
        var list = new List<MyItem>();
        if (Options.TomorrowCount <= 0)
        {
            return list;
        }

        var now = NowTime();
        foreach (var e in EventsOn(Shown(now).Date.AddDays(1)))
        {
            list.Add(Item(e, Calendar.IsAllDay(e) ? MyItemKind.AllDay : MyItemKind.Event, now));
            if (list.Count >= Options.TomorrowCount)
            {
                break;
            }
        }

        return list;
    }

    /// <summary>The seven days of the week that holds <paramref name="anyDay"/>, with their load.</summary>
    public IReadOnlyList<MyDay> Week(DateTime anyDay)
    {
        _ = Minute.Value;
        _ = _host.Value;
        var start = WeekStart(anyDay.Date);
        var picked = Day.Value;
        var list = new MyDay[7];
        for (var i = 0; i < 7; i++)
        {
            list[i] = DayOf(start.AddDays(i), picked, outside: false);
        }

        return list;
    }

    /// <summary>Six weeks for the month tab (from the week that holds the first of <see cref="Month"/>).</summary>
    public IReadOnlyList<MyDay> MonthDays()
    {
        _ = _host.Value;
        var first = Month.Value;
        var start = WeekStart(first);
        var picked = Day.Value;
        var list = new MyDay[42];
        for (var i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            list[i] = DayOf(d, picked, outside: d.Month != first.Month);
        }

        return list;
    }

    /// <summary>The weekday names in the locale's order, short ("Mon").</summary>
    public IReadOnlyList<string> WeekdayNames()
    {
        _ = Timeline.LocaleRevision.Value;
        var names = new string[7];
        var first = (int)Locale.FirstDayOfWeek;
        for (var i = 0; i < 7; i++)
        {
            names[i] = Locale.ShortDays[(first + i) % 7];
        }

        return names;
    }

    /// <summary>"Tuesday 8 December" (the agenda's heading).</summary>
    public string DayTitle(DateTime day)
    {
        _ = Timeline.LocaleRevision.Value;
        var today = Shown(NowTime()).Date;
        var name = Locale.LongDay(day);
        return day == today ? Word(CalendarText.Today) + " · " + name : day == today.AddDays(1) ? Word(CalendarText.Tomorrow) + " · " + name : name;
    }

    /// <summary>"December 2026".</summary>
    public string MonthTitle => Locale.MonthYear(Month.Value, longName: true);

    /// <summary>"7 to 13 December 2026" for the week strip.</summary>
    public string WeekTitle(DateTime anyDay)
    {
        var s = WeekStart(anyDay);
        return Word(CalendarText.TitleRange, Locale.DayMonth(s), Locale.DayMonth(s.AddDays(6)));
    }

    // ---- what changed since the person looked ------------------------------------------------------------------------------

    /// <summary>The person's events new, moved or removed since they last looked (today and later), soonest first.</summary>
    public IReadOnlyList<MyChange> Changes() => _changes.Value;

    /// <summary>How an event changed since the person looked (null: it did not).</summary>
    public MyChange? MarkOf(int eventId)
    {
        foreach (var c in _changes.Value)
        {
            if (c.EventId == eventId)
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>"3 changes since you last looked".</summary>
    public string ChangesText()
    {
        var n = _changes.Value.Count;
        return n == 0 ? Word(MyText.NoChanges) : n == 1 ? Word(MyText.OneChange) : TimelineLocale.Fill(Timeline.Locale.Plural(n, Word(MyText.Changes)), TimeText.Thousands(n));
    }

    /// <summary>Everything as it is now counts as seen (kept in the cache): the marks go.</summary>
    public void MarkSeen()
    {
        SeeAll();
        SaveSeen();
        Status.Value = Word(MyText.AllSeen);
    }

    /// <summary>The person saw the change to one event ("Got it"): its mark goes, and <see cref="MyScheduleOptions.OnAcknowledge"/> is told.</summary>
    public bool Acknowledge(int eventId, bool touch = false)
    {
        var c = MarkOf(eventId);
        if (c is null || !Live(eventId))
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        _seen[c.Key] = new Seen(e.Start, e.End, e.Name);
        SaveSeen();
        Status.Value = Word(MyText.Acknowledged, e.Name);
        Options.OnAcknowledge?.Invoke(Args(e, touch));
        return true;
    }

    /// <summary>A removed event's mark goes (its key from <see cref="Changes"/>).</summary>
    public void Forget(string key)
    {
        if (_seen.Remove(key))
        {
            SaveSeen();
        }
    }

    // ---- what the person does -------------------------------------------------------------------------------------------------

    /// <summary>Whether the person may change the event's progress (options, read-only, the flags; CanEdit is asked when they try).</summary>
    public bool CanProgress(int eventId) =>
        Options.Progress && Live(eventId) && !Schedule.Events[eventId].IsMilestone && !Timeline.ReadOnly.Value
        && Schedule.Events[eventId].Editable != false;

    /// <summary>Marks the event started (10% done, unless more is done already). One undo step.</summary>
    public bool Start(int eventId, bool touch = false) =>
        Live(eventId) && SetProgress(eventId, Math.Max(Schedule.Events[eventId].PercentDone, 0.1), touch, MyText.Started);

    /// <summary>Marks the event done (100%). One undo step.</summary>
    public bool Finish(int eventId, bool touch = false) => SetProgress(eventId, 1, touch, MyText.Finished);

    /// <summary>Sets how much is done (0 to 1) through the timeline's edit path: read-only, the flags and CanEdit refuse it. One undo step.</summary>
    public bool SetProgress(int eventId, double percentDone, bool touch = false) => SetProgress(eventId, percentDone, touch, MyText.ProgressSet);

    private bool SetProgress(int eventId, double value, bool touch, MyText said)
    {
        if (!Options.Progress || !Live(eventId))
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        var before = Timeline.History.Recorded;
        if (!Timeline.SetPercentDoneByUser(eventId, value))
        {
            Status.Value = Timeline.History.Recorded == before && Math.Abs(e.PercentDone - value) < 1e-9 ? Status.Peek() : Word(MyText.NotAllowed, e.Name);
            return false;
        }

        Status.Value = said == MyText.ProgressSet ? Word(said, e.Name, TimeText.Num(Math.Round(e.PercentDone * 100), 0)) : Word(said, e.Name);
        Options.OnProgress?.Invoke(new MyProgressArgs(e.Id, e.Name, e.Start, e.End, touch, e.PercentDone));
        return true;
    }

    /// <summary>The note on an event (the host's).</summary>
    public string NoteOf(int eventId)
    {
        _ = _host.Value;
        return Options.NoteOf?.Invoke(eventId) ?? "";
    }

    /// <summary>Saves a note through <see cref="MyScheduleOptions.OnNote"/>.</summary>
    public bool SaveNote(int eventId, string text, bool touch = false)
    {
        if (Options.OnNote is not { } note || !Live(eventId))
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        note(new MyNoteArgs(e.Id, e.Name, e.Start, e.End, touch, text.Trim()));
        Status.Value = Word(MyText.NoteSaved, e.Name);
        Refresh();
        return true;
    }

    /// <summary>Where a swap of the event stands (the host's).</summary>
    public MyRequestState SwapState(int eventId)
    {
        _ = _host.Value;
        return Options.SwapStateOf?.Invoke(eventId) ?? MyRequestState.None;
    }

    /// <summary>Asks to swap or hand over the event through <see cref="MyScheduleOptions.OnSwapRequest"/>.</summary>
    public bool AskSwap(int eventId, string note = "", bool touch = false)
    {
        if (Options.OnSwapRequest is not { } swap || !Live(eventId))
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        swap(new MySwapArgs(e.Id, e.Name, e.Start, e.End, touch, note.Trim()));
        Status.Value = Word(MyText.SwapAsked, e.Name);
        Refresh();
        return true;
    }

    /// <summary>The person's time off and its answers (the host's).</summary>
    public IReadOnlyList<MyTimeOff> TimeOff()
    {
        _ = _host.Value;
        return Options.TimeOff?.Invoke() ?? Array.Empty<MyTimeOff>();
    }

    /// <summary>Asks for whole days off, <paramref name="first"/> to <paramref name="last"/>, through <see cref="MyScheduleOptions.OnTimeOffRequest"/>.</summary>
    public bool AskTimeOff(DateTime first, DateTime last, string reason = "", bool touch = false)
    {
        if (Options.OnTimeOffRequest is not { } ask)
        {
            return false;
        }

        first = first.Date;
        last = last.Date < first ? first : last.Date;
        ask(new MyTimeOffArgs(first, last.AddDays(1), reason.Trim(), touch));
        Status.Value = Word(MyText.TimeOffAsked, first == last ? Locale.DayMonth(first) : Word(CalendarText.TitleRange, Locale.DayMonth(first), Locale.DayMonth(last)));
        TimeOffOpen.Value = false;
        Refresh();
        return true;
    }

    /// <summary>Opens the event's panel, or calls <see cref="MyScheduleOptions.OnEventTap"/> when the host draws its own.</summary>
    public void Tap(int eventId, bool touch = false)
    {
        if (!Live(eventId))
        {
            return;
        }

        Timeline.Select(TimeText.Int(eventId));
        if (Options.OnEventTap is { } tap)
        {
            tap(Args(Schedule.Events[eventId], touch));
            return;
        }

        TimeOffOpen.Value = false;
        Open.Value = eventId;
    }

    /// <summary>Closes the panel or the form.</summary>
    public void Close()
    {
        Open.Value = -1;
        TimeOffOpen.Value = false;
    }

    /// <summary>
    /// The minute timer (the view calls it once a minute while the page is shown, and when it is shown again): the
    /// countdowns move on and <see cref="MyScheduleOptions.OnUpcoming"/> hears about events about to start.
    /// </summary>
    public void Tick()
    {
        Minute.Value = Minute.Peek() + 1;
        if (Options.OnUpcoming is not { } upcoming)
        {
            return;
        }

        var now = NowTime();
        var lead = now.AddMinutes(Math.Max(0, Options.UpcomingMinutes));
        var mine = _mine.Value;
        for (var i = mine.FirstFrom(now); i < mine.Events.Count; i++)
        {
            var e = mine.Events[i];
            if (e.Start > lead)
            {
                break;
            }

            if (e.Start > now && _told.Add(e.Id))
            {
                upcoming(Args(e, false), (int)Math.Ceiling((e.Start - now).TotalMinutes));
            }
        }
    }

    /// <summary>"25 min", "1 h 10 min", "2 d" in the locale.</summary>
    public string Duration(TimeSpan span)
    {
        var m = (int)Math.Ceiling(Math.Max(0, span.TotalMinutes));
        var l = Locale;
        if (m < 60)
        {
            return TimelineLocale.Fill(l[TimelineText.Minutes], TimeText.Int(m));
        }

        if (m < 24 * 60)
        {
            var h = TimelineLocale.Fill(l[TimelineText.Hours], TimeText.Int(m / 60));
            return m % 60 == 0 ? h : h + " " + TimelineLocale.Fill(l[TimelineText.Minutes], TimeText.Int(m % 60));
        }

        var days = (int)Math.Round(m / 1440.0);
        return TimelineLocale.Fill(l.Plural(days, l[TimelineText.DaysCount]), TimeText.Int(days));
    }

    // ---- inside -----------------------------------------------------------------------------------------------------------------

    private DateTime NowTime() => Options.Now?.Invoke() ?? Timeline.Now();

    private DateTime Shown(DateTime t) => Schedule.ToDisplay(t);

    private DateTime Back(DateTime t) => Schedule.FromDisplay(t);

    private bool Live(int id) => id >= 0 && id < Schedule.Events.Count && !Schedule.Events[id].IsRemoved;

    private static MyEventArgs Args(ScheduledEvent e, bool touch) => new(e.Id, e.Name, e.Start, e.End, touch);

    private string KeyOf(ScheduledEvent e) => (Options.EventKey?.Invoke(e) ?? TimeText.Int(e.Id)).Replace('\t', ' ').Replace('\n', ' ');

    private string StateWord(MyRequestState s) => s switch
    {
        MyRequestState.Pending => Word(MyText.Pending),
        MyRequestState.Approved => Word(MyText.Approved),
        MyRequestState.Declined => Word(MyText.Declined),
        _ => "",
    };

    private string MarkWord(MyChange c) => c.Kind == MyChangeKind.New ? Word(MyText.New) : Word(MyText.Moved);

    // The person's events sorted by start, and the longest one, rebuilt once per schedule revision.
    private Mine Index()
    {
        var list = new List<ScheduledEvent>();
        long longest = 0;
        foreach (var e in Schedule.Events)
        {
            if (IsMine(e))
            {
                list.Add(e);
                longest = Math.Max(longest, (e.End - e.Start).Ticks);
            }
        }

        list.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Id.CompareTo(b.Id));
        return new Mine(list, new TimeSpan(longest));
    }

    private string WhenText(ScheduledEvent e)
    {
        var s = Shown(e.Start);
        var today = Shown(NowTime()).Date;
        var day = s.Date == today ? Word(CalendarText.Today) : s.Date == today.AddDays(1) ? Word(CalendarText.Tomorrow) : Locale.ShortDay(s) + " " + Locale.DayMonth(s);
        return day + " · " + Calendar.TimeOf(e);
    }

    /// <summary>Where and with whom: the host's <see cref="MyScheduleOptions.DetailOf"/>, else the other people on the event ("With Leo, Sam").</summary>
    public string Detail(ScheduledEvent e) => DetailOf(e);

    private string DetailOf(ScheduledEvent e)
    {
        if (Options.DetailOf?.Invoke(e) is { } own)
        {
            return own;
        }

        var others = new List<string>();
        foreach (var a in e.Assignments)
        {
            if (a.ResourceId != ResourceId && a.ResourceId < Schedule.Resources.Count && !Schedule.Resources[a.ResourceId].IsRemoved)
            {
                others.Add(Schedule.Resources[a.ResourceId].Name);
            }
        }

        return others.Count == 0 ? "" : Word(MyText.With, string.Join(", ", others));
    }

    private MyItem Item(ScheduledEvent e, MyItemKind kind, DateTime now)
    {
        var mark = MarkOf(e.Id);
        var running = e.Start <= now && now < e.End && !e.IsMilestone;
        var past = e.End <= now && !e.IsMilestone;
        var state = "";
        if (e.PercentDone >= 1)
        {
            state = Word(MyText.Done);
        }
        else if (e.PercentDone > 0)
        {
            state = Word(MyText.InProgress) + " · " + TimeText.Num(Math.Round(e.PercentDone * 100), 0) + "%";
        }
        else if (running)
        {
            state = Word(MyText.Now);
        }
        else if (past)
        {
            state = Word(MyText.Ended);
        }

        if (SwapState(e.Id) is var swap && swap != MyRequestState.None)
        {
            state = (state.Length > 0 ? state + " · " : "") + Word(MyText.Swap, StateWord(swap));
        }

        var time = Calendar.TimeOf(e);
        var detail = DetailOf(e);
        var was = mark is { Kind: MyChangeKind.Moved, OldStart: { } os } ? Word(MyText.WasAt, Locale.ShortDay(Shown(os)) + " " + Locale.Clock(Shown(os))) : "";
        var markWord = mark is null ? "" : MarkWord(mark);
        var label = time + ", " + e.Name;
        foreach (var part in new[] { detail, state, markWord, was })
        {
            if (part.Length > 0)
            {
                label += ", " + part;
            }
        }

        return new MyItem
        {
            Key = "e" + TimeText.Int(e.Id),
            Kind = kind,
            EventId = e.Id,
            Start = e.Start,
            End = e.End,
            Time = time,
            Name = e.Name,
            Detail = detail,
            State = state,
            Mark = markWord,
            Was = was,
            Colour = Timeline.Options.ColourOf(e) & 7,
            Done = e.PercentDone,
            Running = running,
            Past = past,
            Label = label,
        };
    }

    private MyItem NowItem(DateTime now) => new()
    {
        Key = "now",
        Kind = MyItemKind.Now,
        Start = now,
        End = now,
        Time = Locale.Clock(Shown(now)),
        Name = Word(MyText.Now),
        Label = Word(MyText.Now) + " " + Locale.Clock(Shown(now)),
    };

    private void AddFree(List<MyItem> items, (DateTime Start, DateTime End) f, DateTime now, ref bool nowPlaced)
    {
        if (!nowPlaced && f.Start > now)
        {
            items.Add(NowItem(now));
            nowPlaced = true;
        }

        var text = Word(MyText.Free, Duration(f.End - f.Start));
        var time = Locale.Clock(Shown(f.Start)) + " – " + Locale.Clock(Shown(f.End));
        items.Add(new MyItem
        {
            Key = "f" + TimeText.Int((int)(f.Start.Ticks / TimeSpan.TicksPerMinute % 100000000)),
            Kind = MyItemKind.Free,
            Start = f.Start,
            End = f.End,
            Time = time,
            Name = text,
            Running = f.Start <= now && now < f.End,
            Past = f.End <= now,
            Label = time + ", " + text,
        });
        if (!nowPlaced && f.Start <= now && now < f.End)
        {
            // The marker goes after the free time it falls in.
            items.Add(NowItem(now));
            nowPlaced = true;
        }
    }

    // The person's working hours on a display day (their calendar's), in schedule time.
    private List<(DateTime Start, DateTime End)> WorkingHoursOn(DateTime day)
    {
        var list = new List<(DateTime, DateTime)>();
        var cal = ResourceId >= 0 && ResourceId < Schedule.Resources.Count ? Schedule.Resources[ResourceId].Calendar ?? Schedule.Calendar : Schedule.Calendar;
        foreach (var h in cal.HoursOf(day))
        {
            list.Add((Back(day + h.Start), Back(day + h.End)));
        }

        return list;
    }

    private List<(DateTime Start, DateTime End)> FreeOn(DateTime day, List<ScheduledEvent> timed)
    {
        var free = new List<(DateTime, DateTime)>();
        foreach (var (ws, we) in WorkingHoursOn(day))
        {
            var at = ws;
            foreach (var e in timed)
            {
                if (e.IsMilestone || e.End <= at || e.Start >= we)
                {
                    continue;
                }

                if (e.Start > at && e.Start - at >= Options.MinFree)
                {
                    free.Add((at, e.Start < we ? e.Start : we));
                }

                if (e.End > at)
                {
                    at = e.End;
                }
            }

            if (we > at && we - at >= Options.MinFree)
            {
                free.Add((at, we));
            }
        }

        return free;
    }

    private List<MyTimeOff> TimeOffOn(DateTime day)
    {
        var list = new List<MyTimeOff>();
        var from = Back(day);
        var to = Back(day.AddDays(1));
        foreach (var t in TimeOff())
        {
            if (t.Start < to && t.End > from)
            {
                list.Add(t);
            }
        }

        return list;
    }

    private MyDay DayOf(DateTime d, DateTime picked, bool outside)
    {
        var events = EventsOn(d);
        var hours = WorkingHoursOn(d);
        var working = TimeSpan.Zero;
        foreach (var (s, e) in hours)
        {
            working += e - s;
        }

        var from = Back(d);
        var to = Back(d.AddDays(1));
        var booked = TimeSpan.Zero;
        var dots = new List<int>();
        foreach (var e in events)
        {
            if (dots.Count < 3)
            {
                dots.Add(Timeline.Options.ColourOf(e) & 7);
            }

            if (e.IsMilestone)
            {
                continue;
            }

            if (Calendar.IsAllDay(e))
            {
                booked += working;
                continue;
            }

            var s = e.Start < from ? from : e.Start;
            var t = e.End > to ? to : e.End;
            if (t > s)
            {
                booked += t - s;
            }
        }

        var off = hours.Count == 0;
        var pending = false;
        foreach (var t in TimeOffOn(d))
        {
            off |= t.State == MyRequestState.Approved;
            pending |= t.State == MyRequestState.Pending;
        }

        var ratio = working.Ticks > 0 ? booked.Ticks / (double)working.Ticks : booked.Ticks > 0 ? 1 : 0;
        var load = booked.Ticks == 0 ? (events.Count > 0 ? 1 : 0) : ratio <= 0.34 ? 1 : ratio <= 0.67 ? 2 : 3;
        var today = Shown(NowTime()).Date;
        var label = Locale.LongDay(d) + ": " + (events.Count == 0 ? Word(MyText.NothingThisDay) : TimeText.Int(events.Count) + " · " + Word(MyText.Booked, Duration(booked)));
        if (off)
        {
            label += ", " + Word(MyText.DayOff);
        }

        if (pending)
        {
            label += ", " + Word(MyText.TimeOff) + " " + Word(MyText.Pending);
        }

        return new MyDay
        {
            Date = d,
            Weekday = Locale.ShortDay(d),
            Number = TimeText.Int(d.Day),
            Count = events.Count,
            Load = load,
            Over = ratio > 1.0001,
            Dots = dots.ToArray(),
            Today = d == today,
            Selected = d == picked,
            Outside = outside,
            Off = off,
            Pending = pending,
            Label = label,
        };
    }

    // What the screens show from today: the range the host should load.
    private (DateTime From, DateTime To) ShownRange()
    {
        var today = Shown(NowTime()).Date;
        var tab = Tab.Value;
        var day = Day.Value;
        var from = today;
        var to = today.AddDays(Math.Max(2, Options.Days));
        if (tab == MyScheduleTab.Week)
        {
            var ws = WeekStart(day);
            from = ws < from ? ws : from;
            to = ws.AddDays(7) > to ? ws.AddDays(7) : to;
        }
        else if (tab == MyScheduleTab.Month)
        {
            var ms = WeekStart(Month.Value);
            from = ms < from ? ms : from;
            to = ms.AddDays(42) > to ? ms.AddDays(42) : to;
        }

        return (Back(from), Back(to));
    }

    // Approved time off is time the person does not work: a neutral band on their row (the calendar's grids and a
    // timeline show it); asked for, a warning band. Declined: none.
    private void DrawTimeOff()
    {
        var off = TimeOff();
        var ranges = new List<TimeRange>();
        foreach (var r in Timeline.Ranges.Peek())
        {
            if (!r.Id.StartsWith("my-off-", StringComparison.Ordinal))
            {
                ranges.Add(r);
            }
        }

        var n = 0;
        foreach (var t in off)
        {
            if (t.State is MyRequestState.Approved or MyRequestState.Pending)
            {
                var name = Word(MyText.TimeOff) + (t.State == MyRequestState.Pending ? " · " + Word(MyText.Pending) : "");
                ranges.Add(new TimeRange("my-off-" + TimeText.Int(n++), name, t.Start, t.End, ResourceId,
                    t.State == MyRequestState.Approved ? RangeTone.Neutral : RangeTone.Warning));
            }
        }

        if (n > 0 || ranges.Count != Timeline.Ranges.Peek().Count)
        {
            Timeline.SetRanges(ranges);
        }
    }

    private IReadOnlyList<MyChange> FindChanges(Mine mine)
    {
        var list = new List<MyChange>();
        var from = Back(Shown(NowTime()).Date);
        var (shownFrom, shownTo) = ShownRange();
        var keys = new HashSet<string>();
        foreach (var e in mine.Events)
        {
            var key = KeyOf(e);
            keys.Add(key);
            if (!_seen.TryGetValue(key, out var was))
            {
                if (e.End >= from && e.Start >= _seenFrom && e.Start < _seenTo)
                {
                    list.Add(new MyChange(MyChangeKind.New, e.Id, key, e.Name, null, null));
                }
            }
            else if ((was.Start != e.Start || was.End != e.End) && (e.End >= from || was.End >= from))
            {
                list.Add(new MyChange(MyChangeKind.Moved, e.Id, key, e.Name, was.Start, was.End));
            }
        }

        foreach (var kv in _seen)
        {
            if (!keys.Contains(kv.Key) && kv.Value.End >= from && kv.Value.Start >= shownFrom && kv.Value.Start < shownTo)
            {
                list.Add(new MyChange(MyChangeKind.Removed, -1, kv.Key, kv.Value.Name, kv.Value.Start, kv.Value.End));
            }
        }

        list.Sort((a, b) => Soonest(a).CompareTo(Soonest(b)));
        return list;

        DateTime Soonest(MyChange c) => c.EventId >= 0 ? Schedule.Events[c.EventId].Start : c.OldStart ?? DateTime.MaxValue;
    }

    // Everything known now counts as seen, over the stretch it covers.
    private void SeeAll()
    {
        _seen = new Dictionary<string, Seen>();
        _seenFrom = DateTime.MaxValue;
        _seenTo = DateTime.MinValue;
        foreach (var e in _mine.Value.Events)
        {
            _seen[KeyOf(e)] = new Seen(e.Start, e.End, e.Name);
            _seenFrom = e.Start < _seenFrom ? e.Start : _seenFrom;
            _seenTo = e.End > _seenTo ? e.End : _seenTo;
        }

        _lastLooked = NowTime();
    }

    // ---- the cache: "v1\t<last looked>\t<seen from>\t<seen to>" (ticks) then "<key>\t<start ticks>\t<end ticks>\t<name>" a line --------------------------

    private string CacheKey => Options.CacheKey + ":" + TimeText.Int(ResourceId);

    private void LoadSeen()
    {
        var text = Options.Cache?.Get(CacheKey);
        if (text is null || !text.StartsWith("v1\t", StringComparison.Ordinal))
        {
            // The first look: everything there is now counts as seen.
            SeeAll();
            SaveSeen();
            return;
        }

        var lines = text.Split('\n');
        var head = lines[0].Split('\t');
        _lastLooked = new DateTime(ParseLong(head[1]));
        if (head.Length >= 4)
        {
            _seenFrom = new DateTime(ParseLong(head[2]));
            _seenTo = new DateTime(ParseLong(head[3]));
        }
        for (var i = 1; i < lines.Length; i++)
        {
            var p = lines[i].Split('\t');
            if (p.Length >= 4)
            {
                _seen[p[0]] = new Seen(new DateTime(ParseLong(p[1])), new DateTime(ParseLong(p[2])), p[3]);
            }
        }
    }

    private void SaveSeen()
    {
        _seenRevision.Value = _seenRevision.Peek() + 1;
        if (Options.Cache is not { } cache)
        {
            return;
        }

        var sb = new System.Text.StringBuilder();
        sb.Append("v1\t").Append(TimeText.Int(_lastLooked.Ticks)).Append('\t').Append(TimeText.Int(_seenFrom.Ticks)).Append('\t').Append(TimeText.Int(_seenTo.Ticks));
        foreach (var kv in _seen)
        {
            sb.Append('\n').Append(kv.Key).Append('\t').Append(TimeText.Int(kv.Value.Start.Ticks)).Append('\t')
                .Append(TimeText.Int(kv.Value.End.Ticks)).Append('\t').Append(kv.Value.Name.Replace('\t', ' ').Replace('\n', ' '));
        }

        cache.Set(CacheKey, sb.ToString());
    }

    private static long ParseLong(string s)
    {
        long v = 0;
        foreach (var c in s)
        {
            if (c < '0' || c > '9')
            {
                break;
            }

            v = v * 10 + (c - '0');
        }

        return v < DateTime.MinValue.Ticks || v > DateTime.MaxValue.Ticks ? 0 : v;
    }

    private readonly record struct Seen(DateTime Start, DateTime End, string Name);

    private sealed class Mine(List<ScheduledEvent> events, TimeSpan longest)
    {
        public List<ScheduledEvent> Events { get; } = events;

        // The first event that may still be on at `t` (it starts no earlier than `t` less the longest event).
        public int FirstFrom(DateTime t)
        {
            var key = t - longest;
            int lo = 0, hi = Events.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (Events[mid].Start < key)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }
    }
}
