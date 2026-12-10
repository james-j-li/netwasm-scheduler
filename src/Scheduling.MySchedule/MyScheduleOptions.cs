using Scheduling.Timeline;

namespace Scheduling.MySchedule;

/// <summary>0.9.0: the three tabs of My schedule.</summary>
public enum MyScheduleTab
{
    Today,
    Week,
    Month,
}

/// <summary>0.9.0: how the week tab shows the day picked in its strip: a list, the calendar's day grid or three days.</summary>
public enum MyDayView
{
    Agenda,
    Day,
    ThreeDays,
}

/// <summary>0.9.0: where a person's request (a swap, time off) stands, as the host says.</summary>
public enum MyRequestState
{
    None,
    Pending,
    Approved,
    Declined,
}

/// <summary>0.9.0: time off a person asked for, and the host's answer. Approved time off is shown as time they do not work.</summary>
public sealed class MyTimeOff(DateTime start, DateTime end, MyRequestState state, string reason = "")
{
    /// <summary>The first instant off (a whole day: its midnight).</summary>
    public DateTime Start { get; } = start;

    /// <summary>The end, exclusive (a whole day: the next midnight).</summary>
    public DateTime End { get; } = end;

    public MyRequestState State { get; } = state;

    public string Reason { get; } = reason;
}

/// <summary>0.9.0: an event of the person's, for a hook.</summary>
public class MyEventArgs(int eventId, string name, DateTime start, DateTime end, bool touch)
{
    public int EventId { get; } = eventId;

    public string Name { get; } = name;

    public DateTime Start { get; } = start;

    public DateTime End { get; } = end;

    /// <summary>A finger did it.</summary>
    public bool Touch { get; } = touch;
}

/// <summary>0.9.0: a note the person wrote on an event.</summary>
public sealed class MyNoteArgs(int eventId, string name, DateTime start, DateTime end, bool touch, string text) : MyEventArgs(eventId, name, start, end, touch)
{
    public string Text { get; } = text;
}

/// <summary>0.9.0: the person asks to swap or hand over an event (with whom, and whether, is the host's to ask or decide).</summary>
public sealed class MySwapArgs(int eventId, string name, DateTime start, DateTime end, bool touch, string note) : MyEventArgs(eventId, name, start, end, touch)
{
    public string Note { get; } = note;
}

/// <summary>0.9.0: the person changed how much of an event is done (already applied, one undo step).</summary>
public sealed class MyProgressArgs(int eventId, string name, DateTime start, DateTime end, bool touch, double percentDone) : MyEventArgs(eventId, name, start, end, touch)
{
    /// <summary>0 to 1.</summary>
    public double PercentDone { get; } = percentDone;
}

/// <summary>0.9.0: the person asks for time off.</summary>
public sealed class MyTimeOffArgs(DateTime start, DateTime end, string reason, bool touch)
{
    public DateTime Start { get; } = start;

    /// <summary>Exclusive: the midnight after the last day off.</summary>
    public DateTime End { get; } = end;

    public string Reason { get; } = reason;

    public bool Touch { get; } = touch;
}

/// <summary>
/// 0.9.0: what a host keeps for My schedule between visits (a phone's local storage, say): small text values by key. The
/// model keeps there what the person last saw, so "what changed since I looked" works from one visit to the next.
/// <see cref="MyScheduleCache.LocalStorage"/> is one in the browser's local storage.
/// </summary>
public interface IMyScheduleCache
{
    string? Get(string key);

    void Set(string key, string value);
}

/// <summary>0.9.0: whose schedule, when it is now, and the hooks for what the person does.</summary>
public sealed class MyScheduleOptions
{
    /// <summary>The person: the resource whose events (theirs, and those they are assigned to) are shown.</summary>
    public int ResourceId { get; init; }

    /// <summary>Now (default: the timeline's own Now, else the local time).</summary>
    public Func<DateTime>? Now { get; init; }

    /// <summary>The tab shown first.</summary>
    public MyScheduleTab StartView { get; init; } = MyScheduleTab.Today;

    /// <summary>How the week tab shows a day at first.</summary>
    public MyDayView DayView { get; init; } = MyDayView.Agenda;

    /// <summary>How many days ahead "Next up" looks, and what is loaded from today (default 14).</summary>
    public int Days { get; init; } = 14;

    /// <summary>How many minutes before an event starts <see cref="OnUpcoming"/> is called (default 10).</summary>
    public int UpcomingMinutes { get; init; } = 10;

    /// <summary>
    /// An event of the person's starts within <see cref="UpcomingMinutes"/> (once per event, checked each minute while the
    /// page is shown): the event and how many minutes are left, for a notification.
    /// </summary>
    public Action<MyEventArgs, int>? OnUpcoming { get; init; }

    /// <summary>The days shown changed: the host loads them (for example <c>SourceLoader.Show(from, to)</c>).</summary>
    public Action<DateTime, DateTime>? OnRangeNeeded { get; init; }

    /// <summary>Where what the person last saw is kept between visits (null: only while the page is open).</summary>
    public IMyScheduleCache? Cache { get; init; }

    /// <summary>The cache's key prefix (the resource id is added: several people on one device).</summary>
    public string CacheKey { get; init; } = "my-schedule";

    /// <summary>
    /// An event's lasting key for "what changed" (default its id). With events loaded from sources, whose ids are new on
    /// every visit, give the source's key (<c>e => loader.KeyOf(e.Id)</c>).
    /// </summary>
    public Func<ScheduledEvent, string?>? EventKey { get; init; }

    /// <summary>Where and with whom, for an event's line ("Room 2 · with Ben"). Default: the other people on it.</summary>
    public Func<ScheduledEvent, string?>? DetailOf { get; init; }

    /// <summary>A tap on an event. Set it to show your own panel instead of the built-in one.</summary>
    public Action<MyEventArgs>? OnEventTap { get; init; }

    /// <summary>Progress was changed by the person (after the edit, which is one undo step).</summary>
    public Action<MyProgressArgs>? OnProgress { get; init; }

    /// <summary>The person saved a note on an event (the built-in panel shows a note box only when this is set).</summary>
    public Action<MyNoteArgs>? OnNote { get; init; }

    /// <summary>The note on an event, to show it (null: none).</summary>
    public Func<int, string?>? NoteOf { get; init; }

    /// <summary>The person saw a change to an event ("Got it"): its mark goes, and the host may tell the planner.</summary>
    public Action<MyEventArgs>? OnAcknowledge { get; init; }

    /// <summary>The person asks to swap or hand over an event (the built-in panel offers it only when this is set).</summary>
    public Action<MySwapArgs>? OnSwapRequest { get; init; }

    /// <summary>Where a swap of an event stands, as the host says (none, pending, approved, declined).</summary>
    public Func<int, MyRequestState>? SwapStateOf { get; init; }

    /// <summary>The person asks for time off (the built-in UI offers it only when this is set).</summary>
    public Action<MyTimeOffArgs>? OnTimeOffRequest { get; init; }

    /// <summary>The person's time off requests and their answers, as the host keeps them. Approved time off is drawn as time they do not work.</summary>
    public Func<IReadOnlyList<MyTimeOff>>? TimeOff { get; init; }

    /// <summary>Start, Done and the percent (through the timeline's edit path, its flags and CanEdit; one undo step each). Default true.</summary>
    public bool Progress { get; init; } = true;

    /// <summary>The free time between events in the agenda (default true).</summary>
    public bool ShowFree { get; init; } = true;

    /// <summary>The shortest free time shown in the agenda (default 30 minutes).</summary>
    public TimeSpan MinFree { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Tomorrow's first events shown under today (default 3; 0 for none).</summary>
    public int TomorrowCount { get; init; } = 3;
}
