using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 2: event sources and the loader: range merging, cancelling, the cap, retry, ids and what to save.</summary>
public class SourceLoaderTests
{
    private static readonly DateTime Start = new(2027, 1, 4);

    // Ten resources; per resource one 10-hour event each working day of 2027, at 08:00 (2,600 events).
    private static List<SourceEvent> Year()
    {
        var list = new List<SourceEvent>();
        for (var r = 0; r < 10; r++)
        {
            for (var d = Start; d < Start.AddDays(364); d = d.AddDays(1))
            {
                if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                {
                    list.Add(new SourceEvent((long)(r * 1000 + (d - Start).Days), "Job " + r + "/" + (d - Start).Days, r.ToString(System.Globalization.CultureInfo.InvariantCulture), d.AddHours(8), TimeSpan.FromHours(8)));
                }
            }
        }

        return list;
    }

    private static IReadOnlyList<SourceEvent> In(List<SourceEvent> all, SourceRange range)
    {
        var hits = new List<SourceEvent>();
        foreach (var e in all)
        {
            if (range.Overlaps(e.Start, e.Start + e.Work))
            {
                hits.Add(e);
            }
        }

        return hits;
    }

    private static (Schedule S, TimelineModel M) Timeline(int resources = 10)
    {
        var s = new Schedule(WorkCalendar.Standard(), Start);
        for (var r = 0; r < resources; r++)
        {
            s.AddResource("Crew " + r);
        }

        s.ScheduleAll();
        return (s, new TimelineModel(s, new TimelineOptions()));
    }

    [Fact]
    public void Asks_for_the_screen_and_a_margin_then_only_for_the_new_time()
    {
        var all = Year();
        var asked = new List<SourceRange>();
        var (s, m) = Timeline();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        loader.Add(new FunctionSource("jobs", r => { asked.Add(r); return In(all, r); }));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        Assert.Single(asked);
        var first = asked[0];
        Assert.Equal(Start, first.Start); // the margin stops at the start
        Assert.True(first.End > m.VisibleTime.End.AddDays(5), "a screen of margin after the screen");
        Assert.True(loader.Held.Peek() > 0);
        Assert.True(loader.Holds("jobs", first.Start, first.End));

        // A little further right: one request, starting where the last one ended (adjacent, never overlapping).
        m.OnScroll(1200, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.Equal(2, asked.Count);
        Assert.Equal(first.End, asked[1].Start);
        foreach (var e in s.Events)
        {
            Assert.True(e.IsRemoved || loader.KeyOf(e.Id) is not null);
        }

        // The same place again asks nothing; the held ranges are merged into one.
        m.OnScroll(1200, 0, 1220, 400);
        m.OnScroll(600, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.Equal(2, asked.Count);
        Assert.Single(loader.HeldRanges("jobs"));

        // Each event is held once, though both ranges gave the ones across their edge.
        var keys = new HashSet<string>();
        foreach (var e in s.Events)
        {
            if (!e.IsRemoved)
            {
                Assert.True(keys.Add(loader.KeyOf(e.Id)!));
            }
        }
    }

    [Fact]
    public void A_request_for_time_scrolled_away_from_is_cancelled_and_its_answer_dropped()
    {
        var all = Year();
        var pending = new List<(SourceRange Range, CancellationToken Token, TaskCompletionSource<SourceResult> Done)>();
        var (s, m) = Timeline();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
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

        // Far away (months later): the first request is cancelled, a new one asked.
        m.OnScroll(20000, 0, 1220, 400);
        Assert.True(pending[0].Token.IsCancellationRequested);
        Assert.Equal(2, pending.Count);
        Assert.False(pending[1].Token.IsCancellationRequested);

        // The cancelled answer arrives anyway: nothing of it is placed.
        pending[0].Done.SetResult(new SourceResult(In(all, pending[0].Range)));
        SourcesJs.Pump();
        Assert.Equal(0, loader.Held.Peek());
        pending[1].Done.SetResult(new SourceResult(In(all, pending[1].Range)));
        SourcesJs.Pump();
        Assert.True(loader.Held.Peek() > 0);
        Assert.False(loader.IsLoading.Peek());
        foreach (var e in s.Events)
        {
            if (!e.IsRemoved)
            {
                Assert.True(pending[1].Range.Overlaps(e.Start, e.End));
            }
        }
    }

    [Fact]
    public void Past_the_cap_the_farthest_time_is_dropped_and_slots_are_reused()
    {
        var all = Year();
        var (s, m) = Timeline();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364), MaxEvents = 800 });
        loader.Add(new FunctionSource("jobs", r => In(all, r)));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        var max = 0;
        var slotsAfterFirst = 0;
        for (var left = 0; left < 40000; left += 900)
        {
            m.OnScroll(left, 0, 1220, 400);
            SourcesJs.Pump();
            max = Math.Max(max, loader.Held.Peek());
            Assert.True(loader.Held.Peek() <= 800, "held " + loader.Held.Peek() + " at " + left);
            if (left == 9000)
            {
                slotsAfterFirst = s.Events.Count;
            }
        }

        Assert.True(max > 400);
        // Scrolling on through months: slots given up are taken again, so the schedule does not grow without end.
        Assert.True(s.Events.Count < slotsAfterFirst + 1200, s.Events.Count + " slots after " + slotsAfterFirst);
        // What is held is near the screen; the start of the year is no longer held.
        Assert.False(loader.Holds("jobs", Start, Start.AddDays(7)));
        Assert.True(loader.Holds("jobs", m.VisibleTime.Start, m.VisibleTime.End));

        // Back to the start: asked again.
        m.OnScroll(0, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.True(loader.Holds("jobs", Start, Start.AddDays(3)));
        Assert.True(loader.Held.Peek() <= 800);
    }

    [Fact]
    public void Letting_far_events_go_brings_the_end_flag_and_the_extent_back()
    {
        // 0.9.1: no End given, so the axis grows with what is loaded; scrolled on for months and back, the events far away are
        // let go, and the project end (the flag) and the axis follow them back instead of staying at the farthest point.
        var all = Year();
        var (s, m) = Timeline();
        var label = m.ProjectEndLabel;
        using var flag = new NetWasm.UI.Reactive.Effect(() => label = m.ProjectEndLabel);   // as the view reads it
        var loader = new SourceLoader(s, new SourceLoaderOptions { MaxEvents = 800 });
        loader.Add(new FunctionSource("jobs", r => In(all, r)));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        for (var left = 0; left < 30000; left += 900)
        {
            m.OnScroll(left, 0, 1220, 400);
            SourcesJs.Pump();
        }

        var farEnd = s.ProjectEnd;
        var farHorizon = m.Horizon.Peek();
        var farLabel = label;
        Assert.True(farEnd > Start.AddDays(100), "loaded far: " + farEnd);
        m.OnScroll(0, 0, 1220, 400);
        for (var i = 0; i < 20; i++)
        {
            m.OnScroll(0, 0, 1220, 400);
            SourcesJs.Pump();
        }

        var live = s.Events.Where(e => !e.IsRemoved).ToList();
        Assert.True(loader.Holds("jobs", Start, Start.AddDays(3)));
        Assert.False(loader.Holds("jobs", farEnd.AddDays(-3), farEnd));
        Assert.Equal(live.Max(e => e.EarlyEnd), s.ProjectEnd);                 // the end is what is held now
        Assert.True(s.ProjectEnd < farEnd, s.ProjectEnd + " after " + farEnd);
        Assert.NotEqual(farLabel, label);                                       // the flag moved back
        Assert.Equal(m.ProjectEndLabel, label);
        Assert.True(m.Horizon.Peek() < farHorizon, m.Horizon.Peek() + " after " + farHorizon);
        Assert.True(m.Horizon.Peek() >= m.RenderedTime.End.Date);               // never short of what is on screen
        Assert.True(m.Horizon.Peek() > s.ProjectEnd);

        // With an End, the axis keeps it.
        var (s2, m2) = Timeline();
        var loader2 = new SourceLoader(s2, new SourceLoaderOptions { End = Start.AddDays(364), MaxEvents = 800 });
        loader2.Add(new FunctionSource("jobs", r => In(all, r)));
        m2.OnScroll(0, 0, 1220, 400);
        loader2.Attach(m2);
        for (var left = 0; left < 30000; left += 900)
        {
            m2.OnScroll(left, 0, 1220, 400);
            SourcesJs.Pump();
        }

        m2.OnScroll(0, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.True(m2.Horizon.Peek() >= Start.AddDays(364));
    }

    [Fact]
    public void A_failed_fetch_is_reported_with_a_retry_that_loads_it()
    {
        var all = Year();
        var failures = new List<SourceFailedArgs>();
        var fail = true;
        var (s, m) = Timeline();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364), OnSourceFailed = failures.Add });
        loader.Add(new FunctionSource("flaky", r => fail ? throw new InvalidOperationException("The server is down.") : In(all, r)));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        Assert.Single(failures);
        Assert.Equal("flaky", failures[0].SourceId);
        Assert.Equal("The server is down.", failures[0].Error.Message);
        Assert.Equal(0, loader.Held.Peek());
        Assert.False(loader.Holds("flaky", failures[0].Range.Start, failures[0].Range.End));
        fail = false;
        failures[0].Retry();
        SourcesJs.Pump();
        Assert.True(loader.Held.Peek() > 0);
        Assert.True(loader.Holds("flaky", failures[0].Range.Start, failures[0].Range.End));
    }

    [Fact]
    public void Ids_map_both_ways_and_the_change_set_carries_them()
    {
        var all = Year();
        var (s, m) = Timeline();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        loader.Add(new FunctionSource("jobs", r => In(all, r)) { Colour = 3 });
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        var id = loader.IdOf("jobs", "2001")!.Value; // resource 2, day 1
        Assert.Equal("2001", loader.KeyOf(id));
        Assert.Equal("jobs", loader.SourceOf(id));
        Assert.Equal(3, loader.ColourOf(s.Events[id]));
        Assert.Equal(Start.AddDays(1).AddHours(8), s.Events[id].Start);
        Assert.Equal(2, s.Events[id].ResourceId);

        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        m.Move(id, Start.AddDays(1).AddHours(10), 4);
        var made = m.Create(1, Start.AddDays(2).AddHours(9), TimeSpan.FromHours(3), "Extra")!.Value;
        var gone = loader.IdOf("jobs", "5002")!.Value;
        m.Delete(gone);
        Assert.Contains(sets, c => !c.IsLoad && c.EventsUpdated.Contains(id) && c.KeyOf(id) == "2001" && c.SourceOf(id) == "jobs");
        Assert.Contains(sets, c => c.EventsRemoved.Contains(gone) && c.KeyOf(gone) == "5002");
        Assert.Null(loader.KeyOf(made));

        var changes = loader.Changes();
        Assert.Equal([made], changes.Added.Select(c => c.EventId));
        Assert.Equal(["2001"], changes.Updated.Select(c => c.Key));
        Assert.Equal("4", changes.Updated[0].Resource);
        Assert.Equal(["5002"], changes.Removed.Select(c => c.Key));
        var json = changes.ToJson();
        Assert.Contains("\"clientId\":" + made, json, StringComparison.Ordinal);
        Assert.Contains("\"id\":\"2001\"", json, StringComparison.Ordinal);
        Assert.Contains("\"removed\":[\"5002\"]", json, StringComparison.Ordinal);

        // An undo of the delete: no longer to remove.
        m.Undo();
        Assert.Empty(loader.Changes().Removed);

        // Saved: the new event takes its key, nothing is left to save.
        loader.MarkSaved("jobs", e => e == made ? "new-1" : null);
        Assert.True(loader.Changes().IsEmpty);
        Assert.Equal("new-1", loader.KeyOf(made));
        Assert.Equal(made, loader.IdOf("jobs", "new-1"));

        // Loading itself is not an edit: its sets say so.
        sets.Clear();
        m.OnScroll(3000, 0, 1220, 400);
        SourcesJs.Pump();
        Assert.NotEmpty(sets);
        Assert.All(sets, c => Assert.True(c.IsLoad));
    }

    [Fact]
    public void Several_sources_turn_off_and_on_and_resources_come_from_a_source()
    {
        var all = Year();
        var s = new Schedule(WorkCalendar.Standard(), Start);
        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions());
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        var crews = new List<SourceResource>();
        for (var r = 0; r < 10; r++)
        {
            crews.Add(new SourceResource("crew-" + r, "Crew " + r));
        }

        loader.Add(new FunctionSource("a", r => In(all, r).Where(e => e.Id.EndsWith('1')).Select(e => new SourceEvent(e.Id, e.Name, "crew-" + e.Resource, e.Start, e.Work)).ToList())
        {
            Colour = 1,
            Resources = _ => new ValueTask<IReadOnlyList<SourceResource>>(crews),
        });
        loader.Add(new FunctionSource("b", r => In(all, r).Where(e => e.Id.EndsWith('2')).Select(e => new SourceEvent(e.Id, e.Name, "crew-" + e.Resource, e.Start, e.Work)).ToList()) { Colour = 5 });
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        Assert.Equal(10, s.Resources.Count);
        Assert.Equal("crew-3", loader.ResourceKeyOf(3));
        var both = loader.Held.Peek();
        Assert.True(both > 0);
        var fromB = s.Events.Count(e => !e.IsRemoved && loader.SourceOf(e.Id) == "b");
        Assert.True(fromB > 0);
        loader.SetEnabled("b", false);
        Assert.Equal(both - fromB, loader.Held.Peek());
        Assert.DoesNotContain(s.Events, e => !e.IsRemoved && loader.SourceOf(e.Id) == "b");
        loader.SetEnabled("b", true);
        SourcesJs.Pump();
        Assert.Equal(both, loader.Held.Peek());
        Assert.True(loader.Remove("a"));
        Assert.DoesNotContain(s.Events, e => !e.IsRemoved && loader.SourceOf(e.Id) == "a");
    }

    [Fact]
    public void Refetch_asks_again_and_keeps_an_edited_event_and_the_end_flag_follows_the_loaded_events()
    {
        var all = Year();
        var asked = 0;
        var (s, m) = Timeline();
        var endBefore = m.ProjectEndLabel;
        var label = endBefore;
        using var flag = new NetWasm.UI.Reactive.Effect(() => label = m.ProjectEndLabel);   // as the view reads it
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        loader.Add(new FunctionSource("jobs", r => { asked++; return In(all, r); }));
        m.OnScroll(0, 0, 1220, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        var held = loader.Held.Peek();
        Assert.True(held > 0);
        Assert.NotEqual(endBefore, label);                                    // the flag moved with the loaded events
        Assert.Equal(m.ProjectEndLabel, label);
        Assert.True(s.ProjectEnd > Start.AddDays(7));

        var id = s.Events.First(e => !e.IsRemoved && loader.KeyOf(e.Id) == "1002").Id;
        m.Move(id, Start.AddDays(3).AddHours(8), 1);
        var askedBefore = asked;
        loader.Refetch();
        SourcesJs.Pump();
        Assert.True(asked > askedBefore);
        Assert.Equal(held, loader.Held.Peek());
        Assert.Equal(id, loader.IdOf("jobs", "1002"));                        // the edit is kept, not loaded again
        Assert.Equal(1, s.Events[id].ResourceId);
        Assert.Single(s.Events, e => !e.IsRemoved && loader.KeyOf(e.Id) == "1002");
        Assert.Single(loader.Changes().Updated, c => c.Key == "1002");
    }

    [Fact]
    public void The_json_feed_reads_the_server_sample_shape_and_a_bare_array()
    {
        var result = JsonFeedSource.Parse("""
            { "events": [
                { "id": "e1", "name": "Pour \"slab\"", "resource": "r1", "start": "2027-01-04T08:00:00", "workHours": 6.5, "percentDone": 0.25 },
                { "id": 42, "name": "By end", "resource": 2, "start": "2027-01-05T09:00", "end": "2027-01-05T12:30:00Z", "colour": 4 },
                { "name": "no id", "start": "2027-01-05T09:00" },
                { "id": "bad", "start": "next tuesday" } ],
              "resources": [ { "id": "r1", "name": "Crane" } ] }
            """);
        Assert.Equal(2, result.Events.Count);
        Assert.Equal("Pour \"slab\"", result.Events[0].Name);
        Assert.Equal(TimeSpan.FromHours(6.5), result.Events[0].Work);
        Assert.Equal(0.25, result.Events[0].PercentDone);
        Assert.Equal("42", result.Events[1].Id);
        Assert.Equal("2", result.Events[1].Resource);
        Assert.Equal(TimeSpan.FromHours(3.5), result.Events[1].Work);
        Assert.Equal(4, result.Events[1].Colour);
        Assert.Equal("Crane", Assert.Single(result.Resources!).Name);
        Assert.Single(JsonFeedSource.Parse("""[ { "id": 1, "name": "A", "resource": "0", "start": "2027-01-04", "workHours": 1 } ]""").Events);
        Assert.Throws<FormatException>(() => JsonFeedSource.Parse("{ \"events\": [ "));

        // 0.9.2: hostile input: one bad event is left out (year 0, years of work), deep nesting is refused, not a crash.
        var hostile = JsonFeedSource.Parse("""
            [ { "id": "y0", "resource": "0", "start": "0000-01-01T08:00", "workHours": 1 },
              { "id": "huge", "resource": "0", "start": "2027-01-04T08:00", "workHours": 1e300 },
              { "id": "ok", "resource": "0", "start": "2027-01-04T08:00", "workHours": 2 } ]
            """);
        Assert.Equal("ok", Assert.Single(hostile.Events).Id);
        Assert.Throws<FormatException>(() => JsonFeedSource.Parse(new string('[', 10_000) + new string(']', 10_000)));

        var feed = new JsonFeedSource("feed", "/events?start={start}&end={end}");
        Assert.Equal("/events?start=2027-01-04T08%3A00%3A00&end=2027-01-05T00%3A00%3A00", feed.UrlFor(new SourceRange(Start.AddHours(8), Start.AddDays(1))));
    }

    [Fact]
    public void An_edit_after_loading_is_not_a_load()
    {
        var s = new Schedule(WorkCalendar.Standard(), Start.AddHours(8));
        s.AddResource("A");
        s.AddResource("B");
        s.ScheduleAll();
        var loader = new SourceLoader(s, new SourceLoaderOptions { End = Start.AddDays(364) });
        loader.Add(new FunctionSource("f", r => [new SourceEvent("x1", "Job", "0", Start.AddHours(9), TimeSpan.FromHours(4))]));
        var m = new TimelineModel(s, new TimelineOptions());
        m.OnScroll(0, 0, 1400, 400);
        loader.Attach(m);
        SourcesJs.Pump();
        Assert.False(s.IsLoading);
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        var id = loader.IdOf("f", "x1")!.Value;
        m.History.Move(id, Start.AddDays(1).AddHours(9), 1);
        Assert.Contains(sets, c => !c.IsLoad && c.EventsUpdated.Contains(id));
    }

    [Fact]
    public void AddLoaded_reserves_slots_and_a_batch_reschedule_places_them_once()
    {
        var s = new Schedule(WorkCalendar.Standard(), Start);
        var r = s.AddResource("A");
        s.ScheduleAll();
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        s.BeginLoad();
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(s.AddLoaded("E" + i, r.Id, TimeSpan.FromHours(2), Start.AddDays(i)).Id);
        }

        s.Reschedule(ids);
        s.EndLoad();
        Assert.Equal(3, s.EventCount);
        Assert.True(s.Events.Count >= 64);                                   // empty slots made at once, all removed
        Assert.Equal(3, s.Events.Count(e => !e.IsRemoved));
        Assert.Equal(Start.AddDays(2).AddHours(10), s.ProjectEnd);          // the end grew while loading (08:00 + 2 h)
        var set = Assert.Single(sets);
        Assert.True(set.IsLoad);
        Assert.Equal(3, set.EventsAdded.Count);
    }

    [Fact]
    public void Unload_gives_slots_back_and_a_new_event_takes_one()
    {
        var s = new Schedule(WorkCalendar.Standard(), Start);
        var r = s.AddResource("A");
        var a = s.AddEvent("A", r.Id, TimeSpan.FromHours(4));
        var b = s.AddEvent("B", r.Id, TimeSpan.FromHours(4));
        s.ScheduleAll();
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        s.BeginLoad();
        s.Unload([a.Id]);
        s.EndLoad();
        Assert.True(Assert.Single(sets).IsLoad);
        Assert.True(s.Events[a.Id].IsRemoved);
        var c = s.AddLoaded("C", r.Id, TimeSpan.FromHours(2));
        Assert.Equal(a.Id, c.Id);
        Assert.Same(c, s.Events[a.Id]);
        s.Reschedule(c.Id);
        Assert.Equal(2, s.EventCount);
        Assert.False(s.Events[b.Id].IsRemoved);
        // Removed through history: kept for its undo, never reused.
        var h = new EditHistory(s);
        h.RemoveEvent(b.Id);
        var d = s.AddEvent("D", r.Id, TimeSpan.FromHours(1));
        Assert.NotEqual(b.Id, d.Id);
        h.Undo();
        Assert.Equal("B", s.Events[b.Id].Name);
    }

    [Fact]
    public void Event_keys_chain_so_a_loader_or_an_import_keeps_the_holder_already_there()
    {
        var s = new Schedule(WorkCalendar.Standard(), Start);
        var r = s.AddResource("Crew").Id;
        var a = s.AddEvent("Series", r, TimeSpan.FromHours(1), Start.AddHours(8)).Id;
        s.EventKeys = new Keys(a, "s1@2027", "series");
        var loader = new SourceLoader(s);
        Assert.Same(loader, s.EventKeys);
        Assert.Equal("s1@2027", loader.KeyOf(a));
        Assert.Equal("series", loader.SourceOf(a));
        Assert.Null(loader.KeyOf(a + 1));

        var first = new Keys(1, "x", "one");
        Assert.Same(first, EventKeys.Chain(first, null));
        var chained = EventKeys.Chain(first, new Keys(2, "y", "two"));
        Assert.Equal(("x", "y"), (chained.KeyOf(1), chained.KeyOf(2)));
        Assert.Equal("two", chained.SourceOf(2));
    }

    private sealed class Keys(int id, string key, string source) : IEventKeys
    {
        public string? KeyOf(int eventId) => eventId == id ? key : null;

        public string? SourceOf(int eventId) => eventId == id ? source : null;
    }
}
