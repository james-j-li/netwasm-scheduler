using NetWasm.UI.Reactive;
using Scheduling.Assistant;
using Scheduling.MySchedule;
using Scheduling.Recurrence;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>
/// 0.9.2 (the Fable review's low findings 8, 10 and 11): what listens to a schedule can be disposed, the shared ICS download
/// belongs to no one caller, and an unsupported FREQ is imported once.
/// </summary>
public class LifetimeTests
{
    private static readonly DateTime Start = new(2027, 1, 4);

    private static (Schedule S, TimelineModel M) Timeline(int resources = 3)
    {
        var s = new Schedule(WorkCalendar.Standard(), Start);
        for (var r = 0; r < resources; r++)
        {
            s.AddResource("Crew " + r);
        }

        s.ScheduleAll();
        return (s, new TimelineModel(s, new TimelineOptions()));
    }

    private sealed class KeysBefore : IEventKeys
    {
        public string? KeyOf(int eventId) => "before-" + eventId;

        public string? SourceOf(int eventId) => "before";
    }

    [Fact]
    public void Effects_can_be_disposed()
    {
        // The lifetimes below stop their effects by disposing them.
        var runs = 0;
        var signal = new Signal<int>(0);
        var effect = new Effect(() => { _ = signal.Value; runs++; });
        var disposable = Assert.IsAssignableFrom<IDisposable>(effect);
        signal.Value = 1;
        Assert.Equal(2, runs);
        disposable.Dispose();
        signal.Value = 2;
        Assert.Equal(2, runs);
    }

    [Fact]
    public void A_disposed_loader_cancels_its_requests_and_asks_no_more()
    {
        var pending = new List<(SourceRange Range, CancellationToken Token, TaskCompletionSource<SourceResult> Done)>();
        var (s, m) = Timeline();
        var before = new KeysBefore();
        s.EventKeys = before;
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        Assert.Same(loader, s.EventKeys);
        loader.Add(new FunctionSource("slow", (r, token) =>
        {
            var done = new TaskCompletionSource<SourceResult>();
            pending.Add((r, token, done));
            return new ValueTask<SourceResult>(done.Task);
        }));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        Assert.Single(pending);
        Assert.True(loader.IsLoading.Peek());

        loader.Dispose();
        loader.Dispose(); // again: nothing
        Assert.True(pending[0].Token.IsCancellationRequested);
        Assert.False(loader.IsLoading.Peek());
        Assert.Same(before, s.EventKeys);

        // Scrolled far: nothing asked. The answer that arrives anyway is not placed.
        m.OnScroll(20000, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.Single(pending);
        pending[0].Done.SetResult(new SourceResult(new[] { new SourceEvent("a", "A", "0", Start.AddHours(8), TimeSpan.FromHours(2)) }));
        SourcesJs.Pump();
        Assert.Equal(0, loader.Held.Peek());
        Assert.DoesNotContain(s.Events, e => !e.IsRemoved);

        // A user edit after it is not noted (it no longer listens to the schedule).
        var count = s.Events.Count;
        s.AddEvent("Mine", 0, TimeSpan.FromHours(1));
        Assert.True(loader.Changes().IsEmpty);
        Assert.Equal(count + 1, s.Events.Count);
    }

    [Fact]
    public void A_stopped_series_timeline_expands_no_more()
    {
        var (s, m) = Timeline();
        var set = new SeriesSet(s);
        set.AddSeries(new RecurringSeries("daily", "Stand-up", 0, Start.AddHours(9), TimeSpan.FromMinutes(30), RecurrenceRule.EveryNDays(1)));
        m.OnScroll(0, 0, 1220, 400);
        var follow = SeriesTimeline.Attach(set, m);
        SourcesJs.Pump();
        Assert.True(set.Held > 0);
        string Snapshot() => string.Join(",", s.Events.Where(e => !e.IsRemoved).Select(e => e.Id + "@" + e.Start.ToString("s")));
        var before = Snapshot();

        follow.Dispose();
        follow.Dispose(); // again: nothing
        m.OnScroll(40000, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.Equal(before, Snapshot());

        // The set itself still works when asked directly, until it is disposed too.
        bool HeldIn(int day) => s.Events.Any(e => !e.IsRemoved && e.Start >= Start.AddDays(day) && e.Start < Start.AddDays(day + 7));
        Assert.True(set.ShowRange(Start.AddDays(200), Start.AddDays(207), 0));
        Assert.True(HeldIn(200));
        set.Dispose();
        Assert.True(set.ShowRange(Start.AddDays(300), Start.AddDays(307), 0));
        Assert.False(HeldIn(300));
    }

    [Fact]
    public void The_first_range_of_a_series_timeline_is_whole_whatever_the_frame_budget()
    {
        // 300 daily series: far more than a millisecond's worth, so a budgeted first range would stop part way.
        var (s, m) = Timeline();
        var set = new SeriesSet(s);
        for (var i = 0; i < 300; i++)
        {
            set.AddSeries(new RecurringSeries("d" + i, "Daily " + i, 0, Start.AddHours(9), TimeSpan.FromMinutes(30), RecurrenceRule.EveryNDays(1)));
        }

        m.OnScroll(0, 0, 1220, 400);
        var budget = SeriesTimeline.FrameBudget;
        SeriesTimeline.FrameBudget = 0.001;
        try
        {
            using var follow = SeriesTimeline.Attach(set, m);

            // Before any frame runs: nothing is left for later, so the first render is the same on any machine.
            Assert.False(set.IsShowing);
            Assert.True(set.Held >= 300);
        }
        finally
        {
            SeriesTimeline.FrameBudget = budget;
        }
    }

    [Fact]
    public void A_disposed_assistant_records_no_more_changes()
    {
        var (s, _) = Timeline();
        var job = s.AddEvent("Job", 0, TimeSpan.FromHours(4));
        s.ScheduleAll();
        var h = new EditHistory(s);
        var a = new ScheduleAssistant(s, new AssistantOptions { Now = () => Start });
        var since = s.Revision;
        h.Rename(job.Id, "Job 2");
        Assert.Single(a.WhatChanged(since).Changes);

        a.Dispose();
        a.Dispose(); // again: nothing
        since = s.Revision;
        h.Rename(job.Id, "Job 3");
        Assert.Empty(a.WhatChanged(since).Changes);
    }

    [Fact]
    public void A_disposed_my_schedule_asks_for_no_more_ranges()
    {
        var (s, m) = Timeline();
        var asked = 0;
        var my = new MyScheduleModel(m, new MyScheduleOptions { ResourceId = 0, Now = () => Start.AddHours(9), OnRangeNeeded = (_, _) => asked++ });
        var first = asked;
        Assert.True(first > 0);
        my.Day.Value = my.Day.Peek().AddDays(40);
        Assert.True(asked > first);

        my.Dispose();
        my.Dispose(); // again: nothing
        var after = asked;
        my.Day.Value = my.Day.Peek().AddDays(80);
        Assert.Equal(after, asked);
    }

    private const string Feed = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:one@test\r\nSUMMARY:One\r\nDTSTART:20270105T090000\r\nDTEND:20270105T100000\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

    [Fact]
    public async Task The_shared_ics_download_outlives_a_caller_that_cancels()
    {
        var source = new IcsFeedSource("cal", "hold:feed-a.ics");
        var range = new SourceRange(Start, Start.AddDays(7));
        using var first = new CancellationTokenSource();
        var a = source.Fetch(range, first.Token).AsTask();
        var b = source.Fetch(range, CancellationToken.None).AsTask();
        var waiting = Waiting("hold:feed-a.ics");
        Assert.Single(waiting); // one download for both

        // The first caller cancels: it stops waiting, the download goes on for the second.
        first.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.DoesNotContain(waiting[0].Request, Aborted());
        waiting[0].Done(1, "ok", Feed);
        var got = await b;
        Assert.Single(got.Events);
    }

    [Fact]
    public async Task The_shared_ics_download_is_aborted_when_every_caller_cancels()
    {
        var source = new IcsFeedSource("cal", "hold:feed-b.ics");
        var range = new SourceRange(Start, Start.AddDays(7));
        using var one = new CancellationTokenSource();
        using var two = new CancellationTokenSource();
        var a = source.Fetch(range, one.Token).AsTask();
        var b = source.Fetch(range, two.Token).AsTask();
        var waiting = Waiting("hold:feed-b.ics");
        Assert.Single(waiting);
        one.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.DoesNotContain(waiting[0].Request, Aborted());
        two.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b);
        Assert.Contains(waiting[0].Request, Aborted());
        waiting[0].Done(0, "aborted", ""); // the browser's answer to the abort changes nothing

        // The next fetch downloads again.
        var c = source.Fetch(range, CancellationToken.None).AsTask();
        waiting = Waiting("hold:feed-b.ics");
        Assert.Equal(2, waiting.Count);
        waiting[1].Done(1, "ok", Feed);
        Assert.Single((await c).Events);
    }

    private static List<(int Request, string Url, Action<int, string, string> Done)> Waiting(string url)
    {
        lock (SourcesJs.Waiting)
        {
            return SourcesJs.Waiting.Where(w => w.Url == url).ToList();
        }
    }

    private static List<int> Aborted()
    {
        lock (SourcesJs.Aborted)
        {
            return SourcesJs.Aborted.ToList();
        }
    }

    [Fact]
    public void An_hourly_rule_is_imported_once_with_a_warning()
    {
        const string text = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:hourly@test\r\nSUMMARY:Hourly\r\nDTSTART:20270105T090000\r\nDTEND:20270105T093000\r\nRRULE:FREQ=HOURLY;COUNT=8\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        var r = Ics.Import(text);
        Assert.Contains(r.Warnings, w => w.Message.Contains("has no FREQ that is supported", StringComparison.Ordinal));
        var s = new Schedule(new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>()), new DateTime(2027, 1, 4));
        var row = s.AddResource("Room").Id;
        var set = new SeriesSet(s);
        Ics.AddTo(s, r, _ => row, set);
        Assert.Empty(set.Series);
        set.ShowRange(new DateTime(2027, 1, 4), new DateTime(2027, 1, 12));
        Assert.Single(s.Events, e => !e.IsRemoved && e.Name == "Hourly");
    }
}
