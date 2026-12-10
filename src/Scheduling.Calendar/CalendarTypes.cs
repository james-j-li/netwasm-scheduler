using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>0.8.0: what a <see cref="CalendarView"/> shows. Later parts add more views.</summary>
public enum CalendarViewKind
{
    /// <summary>A week of days as columns, hours running down (three days on a phone: <see cref="CalendarOptions.DaysOnPhone"/>).</summary>
    Week,

    /// <summary>One day, hours running down.</summary>
    Day,

    /// <summary>Six weeks of day cells around a month.</summary>
    Month,

    /// <summary>0.8.0 part 2: an agenda: the events of <see cref="CalendarOptions.ListSpan"/> as rows under day headings.</summary>
    List,

    /// <summary>
    /// 0.8.0 part 2: twelve small months, each day tinted by its load. Needs <see cref="CalendarOptions.YearScale"/> (an app
    /// that never makes a <see cref="Calendar.YearScale"/> carries none of the year's code); without it the month shows.
    /// </summary>
    Year,

    /// <summary>0.8.0 part 2: <see cref="CalendarOptions.DayCount"/> days (2 to 14) as columns of hours.</summary>
    Days,

    /// <summary>0.8.0 part 2: <see cref="CalendarOptions.WeekCount"/> weeks (2 to 8) of day cells, as the month draws them.</summary>
    Weeks,
}

/// <summary>0.8.0 part 2: the dates the list view shows (<see cref="CalendarOptions.ListSpan"/>).</summary>
public readonly struct ListSpan : IEquatable<ListSpan>
{
    private ListSpan(int kind, int days)
    {
        Kind = kind;
        Count = days;
    }

    // 0 a day, 1 a week, 2 a month, 3 a number of days.
    internal int Kind { get; }

    /// <summary>The number of days of <see cref="Days"/> (1 for a day, 7 for a week, 0 for a month).</summary>
    public int Count { get; }

    /// <summary>The day of the calendar's date.</summary>
    public static ListSpan Day => new(0, 1);

    /// <summary>The week holding the date, from the locale's first day (the default).</summary>
    public static ListSpan Week => new(1, 7);

    /// <summary>The month holding the date.</summary>
    public static ListSpan Month => new(2, 0);

    /// <summary><paramref name="days"/> days (1 to 62) from the date.</summary>
    public static ListSpan Days(int days) => new(3, Math.Max(1, Math.Min(62, days)));

    public bool Equals(ListSpan other) => Kind == other.Kind && Count == other.Count;

    public override bool Equals(object? obj) => obj is ListSpan o && Equals(o);

    public override int GetHashCode() => Kind * 100 + Count;

    public static bool operator ==(ListSpan a, ListSpan b) => a.Equals(b);

    public static bool operator !=(ListSpan a, ListSpan b) => !a.Equals(b);

    public override string ToString() => Kind switch { 0 => "Day", 1 => "Week", 2 => "Month", _ => "Days(" + TimeText.Int(Count) + ")" };
}

/// <summary>0.8.0: how weeks are numbered in the month view (<see cref="CalendarOptions.WeekNumbers"/>).</summary>
public enum WeekNumbering
{
    /// <summary>No week numbers (the default).</summary>
    None,

    /// <summary>ISO 8601: weeks start on Monday, week 1 holds the year's first Thursday.</summary>
    Iso,

    /// <summary>The locale's rule: weeks start on its first day of the week, week 1 holds 1 January.</summary>
    Locale,
}

/// <summary>0.8.0: how a calendar shows the schedule. Every hook and rule of the timeline (CanEdit, OnContextMenu, the flags...) comes from its <see cref="TimelineOptions"/>.</summary>
public sealed class CalendarOptions
{
    /// <summary>The view it opens in (Week by default).</summary>
    public CalendarViewKind View { get; init; } = CalendarViewKind.Week;

    /// <summary>The date it opens on (null: today, from <see cref="TimelineOptions.Now"/> or the clock).</summary>
    public DateTime? Date { get; init; }

    /// <summary>The resources whose events show (null: all). Change them with <see cref="CalendarModel.SetResources"/>.</summary>
    public IReadOnlyList<int>? Resources { get; init; }

    /// <summary>The resource a new event is made on (null: the first shown).</summary>
    public int? DefaultResource { get; init; }

    /// <summary>Events that pass show (null: all), on top of <see cref="Resources"/>.</summary>
    public Func<ScheduledEvent, bool>? EventFilter { get; init; }

    /// <summary>The lines of the time grid, in minutes (30 by default; 5 to 60).</summary>
    public int SlotMinutes { get; init; } = 30;

    /// <summary>Where a drag lands, in minutes (15 by default).</summary>
    public int SnapMinutes { get; init; } = 15;

    /// <summary>Pixels an hour in the time grid (48 by default).</summary>
    public int HourHeight { get; init; } = 48;

    /// <summary>The hour the time grid is scrolled to when it opens (7 by default).</summary>
    public int ScrollToHour { get; init; } = 7;

    /// <summary>Week numbers in the month view, and on the week view's corner (None by default).</summary>
    public WeekNumbering WeekNumbers { get; init; }

    /// <summary>How many events a month cell lists before "+n more" (null: as many as its height takes).</summary>
    public int? MaxEventsPerDay { get; init; }

    /// <summary>
    /// "+n more" was clicked or tapped: the date, its events and the cell's rectangle, for the host's own popover. Null: a
    /// plain built-in list opens (on a phone, a panel from the bottom).
    /// </summary>
    public Action<MoreClickArgs>? OnMoreClick { get; init; }

    /// <summary>A day number or a week number was clicked: the date and the view it suggests. Null: the calendar switches to it.</summary>
    public Action<NavLinkArgs>? OnNavLink { get; init; }

    /// <summary>The date range shown changed (every navigation, and once at the start).</summary>
    public Action<CalendarRangeArgs>? OnVisibleRangeChanged { get; init; }

    /// <summary>Days the week view shows on a narrow screen (3 by default): a swipe moves one day.</summary>
    public int DaysOnPhone { get; init; } = 3;

    /// <summary>Under this width in pixels the calendar takes its phone layout (640 by default).</summary>
    public int NarrowBelow { get; init; } = 640;

    /// <summary>Milestones show in the all-day strip of the time grid (true by default).</summary>
    public bool MilestonesAllDay { get; init; } = true;

    // ---- 0.8.0 part 2 ----

    /// <summary>The dates the list view shows (a week by default); Next and Previous move by as much.</summary>
    public ListSpan ListSpan { get; init; } = ListSpan.Week;

    /// <summary>The list shows days that have no events too (false: they are left out).</summary>
    public bool ShowEmptyDays { get; init; }

    /// <summary>What the list says when its dates have no events (null: the locale's "No events").</summary>
    public string? NoEventsText { get; init; }

    /// <summary>The days <see cref="CalendarViewKind.Days"/> shows side by side (2 to 14; 4 by default).</summary>
    public int DayCount { get; init; } = 4;

    /// <summary>The weeks <see cref="CalendarViewKind.Weeks"/> shows (2 to 8; 2 by default).</summary>
    public int WeekCount { get; init; } = 2;

    /// <summary>
    /// How the year view tints a day: <see cref="Calendar.YearScale.Hours"/>, <see cref="Calendar.YearScale.Count"/> or
    /// <see cref="Calendar.YearScale.Custom"/>. Null (the default): no year view (<see cref="CalendarViewKind.Year"/> shows
    /// the month), and none of its code in the app.
    /// </summary>
    public YearScale? YearScale { get; init; }

    /// <summary>
    /// The day and days views show a column for each shown resource (each day split into them), under a sticky row of
    /// their names: a drag to another column moves the event to that resource, a range drawn in one is made for it.
    /// </summary>
    public bool ResourceColumns { get; init; }

    /// <summary>The least width of a resource column in pixels (120 by default): past it the grid scrolls sideways.</summary>
    public int ResourceColumnWidth { get; init; } = 120;

    /// <summary>
    /// Events are dragged between this calendar and a <c>TimelineView</c> of its <see cref="CalendarModel.Timeline"/> on the
    /// same page: a block carried out of the calendar drops on a row and a time of the timeline, a bar carried out of the
    /// timeline drops on a day or a time slot here. Each drop is one move (one undo) through the timeline's routes, with
    /// its flags, <c>CanEdit</c>, <c>ConstrainTo</c> and <c>ValidRange</c>; a place that would be refused is drawn refused
    /// and the status line says why. The drag is carried by Scheduling.Sources: the timeline needs
    /// <c>TimelineOptions.AllowEventTransfer</c> and <c>ExternalDrag.Connect(timeline)</c>. False by default.
    /// </summary>
    public bool DragWithTimeline { get; init; }

    /// <summary>An event was dropped across (<see cref="DragWithTimeline"/>): moved, or refused and why.</summary>
    public Action<DragAcrossArgs>? OnDragAcross { get; init; }
}

/// <summary>0.8.0 part 2: an event dragged between a calendar and a timeline of its model: <see cref="CalendarOptions.OnDragAcross"/>.</summary>
public sealed class DragAcrossArgs
{
    internal DragAcrossArgs(int eventId, string name, bool toTimeline, DateTime start, int resourceId, bool touch, bool moved, string? refused)
    {
        EventId = eventId;
        Name = name;
        ToTimeline = toTimeline;
        Start = start;
        ResourceId = resourceId;
        Touch = touch;
        Moved = moved;
        Refused = refused;
    }

    public int EventId { get; }

    public string Name { get; }

    /// <summary>True: from the calendar onto the timeline; false: from the timeline into the calendar.</summary>
    public bool ToTimeline { get; }

    /// <summary>Where it was dropped (its "not before": the engine starts it at the next working instant).</summary>
    public DateTime Start { get; }

    /// <summary>The resource it was dropped on (its own, unless a timeline row or a resource column said another).</summary>
    public int ResourceId { get; }

    /// <summary>A finger carried it.</summary>
    public bool Touch { get; }

    /// <summary>Whether it moved (one undo step).</summary>
    public bool Moved { get; }

    /// <summary>Why it may not go there (the flags, CanEdit, its ConstrainTo, the valid range), or null.</summary>
    public string? Refused { get; }
}

/// <summary>0.8.0: "+n more" in a day: <see cref="CalendarOptions.OnMoreClick"/>.</summary>
public sealed class MoreClickArgs
{
    internal MoreClickArgs(DateTime date, IReadOnlyList<ScheduledEvent> events, double left, double top, double width, double height, bool touch)
    {
        Date = date;
        Events = events;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        Touch = touch;
    }

    /// <summary>The day (in the display zone).</summary>
    public DateTime Date { get; }

    /// <summary>Every event of the day the calendar shows, in order.</summary>
    public IReadOnlyList<ScheduledEvent> Events { get; }

    /// <summary>The cell's rectangle in client pixels.</summary>
    public double Left { get; }

    public double Top { get; }

    public double Width { get; }

    public double Height { get; }

    /// <summary>Tapped with a finger.</summary>
    public bool Touch { get; }
}

/// <summary>0.8.0: a day number or a week number clicked: <see cref="CalendarOptions.OnNavLink"/>.</summary>
public sealed class NavLinkArgs
{
    internal NavLinkArgs(DateTime date, CalendarViewKind view)
    {
        Date = date;
        View = view;
    }

    /// <summary>The day, or the week's first day.</summary>
    public DateTime Date { get; }

    /// <summary>The view it suggests: Day for a day number, Week for a week number, Month for a month's name in the year.</summary>
    public CalendarViewKind View { get; }
}

/// <summary>0.8.0: the dates shown: <see cref="CalendarOptions.OnVisibleRangeChanged"/> and <see cref="CalendarModel.RangeChanged"/>.</summary>
public sealed class CalendarRangeArgs
{
    internal CalendarRangeArgs(DateTime start, DateTime end, CalendarViewKind view)
    {
        Start = start;
        End = end;
        View = view;
    }

    /// <summary>The first day shown, 00:00 (display zone).</summary>
    public DateTime Start { get; }

    /// <summary>The day after the last one shown, 00:00.</summary>
    public DateTime End { get; }

    public CalendarViewKind View { get; }
}

/// <summary>0.8.0: one day column of the time grid (and its header).</summary>
public sealed class DayColumn
{
    internal DayColumn(string key) => Key = key;

    public string Key { get; }

    public int Index { get; init; }

    /// <summary>The day, 00:00 in the display zone.</summary>
    public DateTime Date { get; init; }

    public bool Today { get; init; }

    /// <summary>No shown resource works that day.</summary>
    public bool Off { get; init; }

    /// <summary>Outside <see cref="TimelineModel.ValidRange"/>.</summary>
    public bool Outside { get; init; }

    /// <summary>"23 h" or "25 h" on a daylight saving day of the display zone, else null.</summary>
    public string? Dst { get; init; }

    public string Weekday { get; init; } = "";

    public string Number { get; init; } = "";

    /// <summary>The full date, for its label.</summary>
    public string Label { get; init; } = "";

    /// <summary>The non-working shading of the column (a background), or "".</summary>
    public string Shade { get; init; } = "";

    public int X { get; init; }

    public int Width { get; init; }

    /// <summary>0.8.0 part 2: the column's resource with <see cref="CalendarOptions.ResourceColumns"/> (else -1), and its name.</summary>
    public int ResourceId { get; init; } = -1;

    public string ResourceName { get; init; } = "";

    /// <summary>Resource columns over several days: the header says the day under the name.</summary>
    public bool ShowDay { get; init; }
}

/// <summary>0.8.0: an event's block in a day column of the time grid (one per day it touches).</summary>
public sealed class CalendarBlock
{
    internal CalendarBlock(string key) => Key = key;

    public string Key { get; }

    public int Id { get; init; }

    public int Column { get; init; }

    /// <summary>Its x and width change with its neighbours (an overlap that comes or goes): the instance is kept and
    /// <see cref="Moved"/> rises, so only its style is written again.</summary>
    public int X { get; internal set; }

    public int Y { get; init; }

    public int Width { get; internal set; }

    public int Height { get; init; }

    /// <summary>Rises when <see cref="X"/> or <see cref="Width"/> changed on the same block.</summary>
    public NetWasm.UI.Reactive.Signal<int> Moved { get; } = new(0);

    public string Classes { get; init; } = "";

    public string Name { get; init; } = "";

    /// <summary>"09:00 – 10:30", or the start alone on a short block.</summary>
    public string Time { get; init; } = "";

    /// <summary>The non-working stretches inside it (hatched), as "top%,height%;..." or null.</summary>
    public string? Hatch { get; init; }

    /// <summary>The first piece of the event (it has the top edge), and the last (the bottom edge).</summary>
    public bool First { get; init; }

    public bool Last { get; init; }

    /// <summary>Where the block starts on the axis, in minutes (for the drag).</summary>
    public int TopMinutes { get; init; }

    public int Minutes { get; init; }

    public string Label { get; init; } = "";
}

/// <summary>0.8.0: a bar across days: in the all-day strip (row 0) or in a week of the month (row = the week).</summary>
public sealed class CalendarBar
{
    internal CalendarBar(string key) => Key = key;

    public string Key { get; init; }

    public int Id { get; init; }

    public int Row { get; init; }

    public int Lane { get; init; }

    /// <summary>The first column it covers and how many.</summary>
    public int Column { get; init; }

    public int Span { get; init; }

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public string Classes { get; init; } = "";

    public string Name { get; init; } = "";

    /// <summary>A one-day timed event in a month cell: its start ("09:30"), drawn after a dot; null on a bar.</summary>
    public string? Time { get; init; }

    public string Label { get; init; } = "";

    /// <summary>The day index (from the view's first day) of its first and last covered column.</summary>
    public int Day0 { get; init; }

    public int Day1 { get; init; }
}

/// <summary>0.8.0: a day cell of the month view (and its "+n more").</summary>
public sealed class MonthCell
{
    internal MonthCell(string key) => Key = key;

    public string Key { get; }

    public int Index { get; init; }

    public int Row { get; init; }

    public int Column { get; init; }

    public DateTime Date { get; init; }

    public bool InMonth { get; init; }

    public bool Today { get; init; }

    public bool Off { get; init; }

    public bool Outside { get; init; }

    public int Count { get; init; }

    public int More { get; init; }

    /// <summary>On a phone: the colours (0-7) of up to three dots.</summary>
    public int[] Dots { get; init; } = [];

    public string Number { get; init; } = "";

    public string Label { get; init; } = "";

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }
}

/// <summary>0.8.0: a week's row in the month view: its number (when shown) and its place.</summary>
public sealed class MonthWeek
{
    internal MonthWeek(string key) => Key = key;

    public string Key { get; }

    public int Row { get; init; }

    public DateTime Start { get; init; }

    public string Number { get; init; } = "";

    public int Y { get; init; }

    public int Height { get; init; }
}

/// <summary>0.8.0: a time range of the timeline drawn in a day column.</summary>
public sealed class CalendarBand
{
    internal CalendarBand(string key) => Key = key;

    public string Key { get; }

    public string Name { get; init; } = "";

    public string Classes { get; init; } = "";

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }
}
