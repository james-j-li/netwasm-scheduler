using NetWasm.UI.Reactive;
using Scheduling.Sources;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Sources (0.7.0 part 2): events loaded from event sources, only for the time on screen.</summary>
internal static class SourceDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("function-source", DemoCatalog.Sources, "Function source",
            "A FunctionSource is asked for the events of the time on screen and a screen each side; scroll on and it is asked only for the days it has not given yet.",
            Function,
            new DemoStep("Scroll to the next weeks: only the new days are asked for", (m, p) => p.Count("asked") >= 2) { Touch = "Swipe to the next weeks: only the new days are asked for" },
            new DemoStep("Drag a loaded job to another crew", (m, p) => p.Reassigned + p.Moved > 0) { Touch = "Hold a loaded job and drag it to another crew" },
            new DemoStep("Press Refetch: the source is asked again", (m, p) => p.Count("refetch") > 0)),

        new("lazy-loading", DemoCatalog.Sources, "Lazy loading",
            "A slow source behind a delay: the header shimmers where the time is not loaded yet, the chart stays usable, and past the cap the weeks farthest away are dropped.",
            Lazy,
            new DemoStep("Scroll a few weeks on: the header shimmers until the jobs arrive", (m, p) => p.Count("loaded") >= 2) { Touch = "Swipe a few weeks on: the header shimmers until the jobs arrive" },
            new DemoStep("Set the delay to a second or more, then scroll on again", (m, p) => p.Count("slow load") > 0) { Touch = "Set the delay to a second or more, then swipe on again" },
            new DemoStep("Keep going until the first weeks are dropped (held stays under the cap)", (m, p) => p.Count("dropped") > 0) { Touch = "Keep swiping until the first weeks are dropped (held stays under the cap)" }),

        new("load-retry", DemoCatalog.Sources, "Failed load and retry",
            "The server answers once, then goes down: OnSourceFailed gets the source, the range and the error with a Retry, and the time stays unloaded (and shimmering) until the host retries.",
            Retry,
            new DemoStep("Scroll on: the next weeks fail, and their header keeps shimmering", (m, p) => p.Count("failed") > 0) { Touch = "Swipe on: the next weeks fail, and their header keeps shimmering" },
            new DemoStep("Turn Server down off and press Retry: the weeks load", (m, p) => p.Count("retried") > 0 && p.Count("loaded after retry") > 0),
            new DemoStep("Scroll on again: the next weeks load at once", (m, p) => p.Count("loaded after retry") >= 2) { Touch = "Swipe on again: the next weeks load at once" }),

        new("several-sources", DemoCatalog.Sources, "Several sources",
            "Two sources on one timeline, each with its own colour and edit flags: crew bookings to edit, deliveries read-only; turn either off and on.",
            Several,
            new DemoStep("Turn Deliveries off: its events go", (m, p) => p.Count("deliveries off") > 0),
            new DemoStep("Turn it on again: they are fetched again", (m, p) => p.Count("deliveries on") > 0),
            new DemoStep("Click a delivery: its lock says it is read-only", (m, p) => m.Selected.Value is int id && m.Schedule.Events[id].Name.StartsWith("Delivery", StringComparison.Ordinal)) { Touch = "Tap a delivery: its lock says it is read-only" }),

        new("load-edit-save", DemoCatalog.Sources, "Load, edit, save",
            "Edits to loaded events are ordinary edits with undo; SourceLoader.Changes() lists what to save by the source's own ids, and MarkSaved gives new events theirs.",
            Save,
            new DemoStep("Move a job", (m, p) => p.Moved + p.Reassigned > 0) { Touch = "Hold a job and drag it" },
            new DemoStep("Draw a new event on empty space", (m, p) => p.EventsAdded > 0) { Touch = "Hold empty space until it marks, then drag along the row" },
            new DemoStep("Press Save: the change set is sent and new events get ids", (m, p) => p.Count("saved") > 0)),
    ];

    private static readonly string[] Crews = ["North crew", "South crew", "Night crew", "Fitters"];
    private static readonly string[] Jobs = ["Survey", "Install", "Inspect", "Repair", "Wire", "Paint", "Test", "Fit out"];

    /// <summary>
    /// A made-up job list without end: per crew, a job of two working days, then a day off, again and again (the crews take
    /// turns), the same each time a day is asked for. The id says crew and day, so a day fetched twice gives the same ids.
    /// </summary>
    internal static List<SourceEvent> JobsIn(SourceRange range, int crews, DateTime origin, string prefix = "")
    {
        var list = new List<SourceEvent>();
        for (var day = range.Start.Date.AddDays(-4); day < range.End; day = day.AddDays(1))
        {
            var w = WorkingDay(day, origin);
            if (w < 0)
            {
                continue;                                                                         // a weekend, or before the axis starts
            }

            var n = (int)((day - origin.Date).Ticks / TimeSpan.TicksPerDay);
            var next = day.AddDays(day.DayOfWeek == DayOfWeek.Friday ? 3 : 1);
            for (var c = 0; c < crews; c++)
            {
                if (Mod3(w + c) != 0)
                {
                    continue;                                                                     // the second day of a job, or the day off
                }

                var seed = (n * 7 + c * 13) & 0x7fffffff;
                var hours = 18 - seed % 2;                                                        // a working day is 9 hours: no overlaps
                var start = day.AddHours(8);
                var e = new SourceEvent(prefix + (c * 100000 + n), Jobs[(seed + c) % Jobs.Length] + " " + (n + 1), TimeText.Int(c), start, TimeSpan.FromHours(hours));
                if (range.Overlaps(start, next.AddHours(8 + hours - 9)))
                {
                    list.Add(e);
                }
            }
        }

        return list;
    }

    // Working days (Monday to Friday) counted from the origin's Monday; int.MinValue for a weekend day.
    private static int WorkingDay(DateTime day, DateTime origin)
    {
        if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return int.MinValue;
        }

        var n = (int)((day.Date - origin.Date).Ticks / TimeSpan.TicksPerDay);
        var weeks = n >= 0 ? n / 7 : -((6 - n) / 7);
        return weeks * 5 + (int)day.DayOfWeek - 1;
    }

    private static int Mod3(int x) => ((x % 3) + 3) % 3;

    private static Schedule Rows(DemoContext ctx, int rows)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        for (var i = 0; i < rows; i++)
        {
            schedule.AddResource(Crews[i % Crews.Length]);
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static Func<string> Held(SourceLoader loader, TimelineModel timeline, string extra = "") => () =>
        TimeText.Thousands(loader.Held.Value) + " events held" + extra + (loader.IsLoading.Value ? " · loading…" : "") + " · " + timeline.LastAction.Value;

    private static DemoInstance Function(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        // <snippet function-source>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);                            // the axis starts here
        foreach (var crew in new[] { "North crew", "South crew", "Night crew" })
        {
            schedule.AddResource(crew);
        }

        schedule.ScheduleAll();
        var loader = new SourceLoader(schedule, new SourceLoaderOptions { End = ctx.Now.AddDays(90) });
        loader.Add(new FunctionSource("jobs", range =>
        {
            probe.Mark("asked");                                                                  // snippet-hide
            return JobsIn(range, 3, ctx.Now);                                                    // your data for [Start, End)
        }) { Colour = 2 });
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => loader.ColourOf(e) ?? 0 });
        loader.Attach(timeline);                                                                  // asks for the screen and a margin
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => TimeText.Int(probe.Version.Value >= 0 ? probe.Count("asked") : 0) + " requests · " + Held(loader, timeline)(),
            Controls =
            [
                new DemoAction("Refetch", () =>
                {
                    probe.Mark("refetch");
                    loader.Refetch();
                }) { Title = "loader.Refetch(): forget what was given (except edits) and ask again" },
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Lazy(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var delay = new Signal<double>(400);
        var status = new Signal<string>("");
        var held = new SourceLoader?[1];                                                          // snippet-hide
        // <snippet lazy-loading>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        foreach (var crew in new[] { "North crew", "South crew", "Night crew", "Fitters" })
        {
            schedule.AddResource(crew);
        }

        schedule.ScheduleAll();
        var loader = new SourceLoader(schedule, new SourceLoaderOptions
        {
            End = ctx.Now.AddDays(365),
            MaxEvents = 160,                                                                      // past it, the farthest weeks go
            OnLoading = busy => status.Value = busy ? "Loading…" : "",                            // a quiet word, never a spinner
            OnSourceLoaded = a => Loaded(probe, delay, held, ctx.Now),                            // snippet-hide
        });
        held[0] = loader;                                                                         // snippet-hide
        loader.Add(new FunctionSource("jobs", async (range, cancel) =>
        {
            await Task.Delay((int)delay.Peek(), cancel);                                         // a slow server
            return new SourceResult(JobsIn(range, 4, ctx.Now));
        }) { Colour = 1 });
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => loader.ColourOf(e) ?? 0 });
        loader.Attach(timeline);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => status.Value + (status.Value.Length > 0 ? " " : "") + Held(loader, timeline, " (cap 160)")(),
            Controls =
            [
                new DemoSlider("Delay", 0, 2000, 100, () => delay.Value, v => delay.Value = v) { Text = () => TimeText.Int((int)delay.Value) + " ms", Title = "How long the source takes to answer" },
                new DemoAction("Refetch", loader.Refetch) { Title = "loader.Refetch()" },
            ],
        };
    }

    private static void Loaded(DemoProbe probe, Signal<double> delay, SourceLoader?[] held, DateTime start)
    {
        probe.Mark("loaded");
        if (delay.Peek() >= 1000)
        {
            probe.Mark("slow load");
        }

        if (held[0] is { } l && !l.Holds("jobs", start, start.AddDays(5)))
        {
            probe.Mark("dropped");
        }
    }

    private static DemoInstance Retry(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var down = new Signal<bool>(false);
        var retried = false;                                                                      // snippet-hide
        var loads = 0;
        var failed = new Signal<SourceFailedArgs?>(null);
        // <snippet load-retry>
        var schedule = Rows(ctx, 3);                                                              // snippet-hide
        // snippet-show: var schedule = new Schedule(WorkCalendar.Standard(), start);              // three crews, scheduled
        var loader = new SourceLoader(schedule, new SourceLoaderOptions
        {
            End = ctx.Now.AddDays(120),
            OnSourceFailed = a =>
            {
                failed.Value = a;                                                                 // the host shows a.Error and offers a.Retry()
                probe.Mark("failed");                                                             // snippet-hide
            },
            OnSourceLoaded = a =>
            {
                if (loads++ == 0) down.Value = true;                                              // the server goes down after its first answer
                if (retried) probe.Mark("loaded after retry");                                    // snippet-hide
            },
        });
        loader.Add(new FunctionSource("jobs", range => down.Peek()
            ? throw new InvalidOperationException("The server did not answer (503).")
            : JobsIn(range, 3, ctx.Now)) { Colour = 4 });
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => loader.ColourOf(e) ?? 0 });
        loader.Attach(timeline);
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => failed.Value is { } f
                ? "Could not load " + Kit.When(f.Range.Start) + " to " + Kit.When(f.Range.End) + " from “" + f.SourceId + "”: " + f.Error.Message
                : Held(loader, timeline)(),
            Controls =
            [
                new DemoToggle("Server down", () => down.Value, v =>
                {
                    down.Value = v;
                }) { Title = "The source throws while this is on" },
                new DemoAction("Retry", () =>
                {
                    if (failed.Peek() is not { } f) return;
                    failed.Value = null;
                    retried = true;
                    probe.Mark("retried");
                    f.Retry();
                }) { Enabled = () => failed.Value is not null, Title = "SourceFailedArgs.Retry(): ask for the range again" },
            ],
        };
    }

    private static DemoInstance Several(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var on = new Signal<bool>(true);
        // <snippet several-sources>
        var schedule = Rows(ctx, 3);                                                              // snippet-hide
        // snippet-show: var schedule = new Schedule(WorkCalendar.Standard(), start);              // three crews, scheduled
        var loader = new SourceLoader(schedule, new SourceLoaderOptions { End = ctx.Now.AddDays(120) });
        loader.Add(new FunctionSource("bookings", range => JobsIn(range, 3, ctx.Now)) { Colour = 2 });
        loader.Add(new FunctionSource("deliveries", range => Deliveries(range, ctx.Now))
        {
            Colour = 6,
            EditFlags = new EventEditFlags { Editable = false },                                  // read-only: a lock on each
        });
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => loader.ColourOf(e) ?? 0 });
        loader.Attach(timeline);
        // A toggle per source: loader.SetEnabled("deliveries", false) unloads them; true fetches them again.
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Held(loader, timeline),
            Controls =
            [
                new DemoToggle("Bookings", () => { _ = timeline.Revision.Value; return loader.IsEnabled("bookings"); }, v => loader.SetEnabled("bookings", v)) { Title = "loader.SetEnabled(\"bookings\", on)" },
                new DemoToggle("Deliveries", () => on.Value, v =>
                {
                    on.Value = v;
                    probe.Mark(v ? "deliveries on" : "deliveries off");
                    loader.SetEnabled("deliveries", v);
                }) { Title = "loader.SetEnabled(\"deliveries\", on)" },
            ],
        };
    }

    // A delivery on every other day off of each crew, at noon: a milestone (no work), read-only.
    private static List<SourceEvent> Deliveries(SourceRange range, DateTime origin)
    {
        var list = new List<SourceEvent>();
        for (var day = range.Start.Date.AddDays(-1); day < range.End; day = day.AddDays(1))
        {
            var w = WorkingDay(day, origin);
            if (w == int.MinValue)
            {
                continue;
            }

            var n = (int)((day - origin.Date).Ticks / TimeSpan.TicksPerDay);
            for (var c = 0; c < 3; c++)
            {
                var at = day.AddHours(12);
                if (Mod3(w + c) == 2 && (w + c + 300) / 3 % 2 == 0 && at >= range.Start && at < range.End)
                {
                    list.Add(new SourceEvent("d" + (c * 100000 + n), "Delivery", TimeText.Int(c), at, TimeSpan.Zero));
                }
            }
        }

        return list;
    }

    private static DemoInstance Save(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var sent = new Signal<string>("");
        var saves = 0;
        // <snippet load-edit-save>
        var schedule = Rows(ctx, 3);                                                              // snippet-hide
        // snippet-show: var schedule = new Schedule(WorkCalendar.Standard(), start);              // three crews, scheduled
        var loader = new SourceLoader(schedule, new SourceLoaderOptions { End = ctx.Now.AddDays(60) });
        loader.Add(new FunctionSource("jobs", range => JobsIn(range, 3, ctx.Now, "job-")) { Colour = 3 });
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => loader.ColourOf(e) ?? 0 });
        loader.Attach(timeline);

        // Save: what changed, by the source's ids; the server's answer gives the new events their ids.
        void SaveNow()
        {
            var changes = loader.Changes();
            sent.Value = changes.ToJson();                                                        // POST /events/save
            loader.MarkSaved("jobs", id => "job-new-" + ++saves);                                 // the ids the server gave
            probe.Mark("saved");                                                                  // snippet-hide
        }
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var c = loader.Changes();
                var lines = "To save: " + TimeText.Int(c.Added.Count) + " new, " + TimeText.Int(c.Updated.Count) + " changed, " + TimeText.Int(c.Removed.Count) + " removed";
                foreach (var a in c.Added)
                {
                    lines += "\n  new      #" + TimeText.Int(a.EventId) + " “" + a.Name + "” on " + a.Resource + " at " + Kit.When(a.Start);
                }

                foreach (var u in c.Updated)
                {
                    lines += "\n  changed  " + u.Key + " “" + u.Name + "” on " + u.Resource + " at " + Kit.When(u.Start);
                }

                foreach (var r in c.Removed)
                {
                    lines += "\n  removed  " + r.Key;
                }

                return lines + (sent.Value.Length == 0 ? "" : "\n\nLast sent: " + sent.Value);
            },
            Controls =
            [
                new DemoAction("Save", SaveNow) { Title = "loader.Changes().ToJson(), then loader.MarkSaved(...)" },
                Kit.Key(timeline, "Delete selected", "Delete"),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
