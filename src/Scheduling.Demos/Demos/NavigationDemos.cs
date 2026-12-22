using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Navigation: zoom, the minimap, the summary row, histograms, find, and the big-data demo.</summary>
internal static class NavigationDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("zoom", DemoCatalog.Navigation, "Continuous zoom",
            "One scale from five-minute ticks to a year across the screen: Ctrl+wheel or a pinch zooms about the pointer, presets and Fit glide there.",
            Zoom,
            new DemoStep("Zoom in (Ctrl+wheel over the bars, or the slider)", (m, p) => m.Scale.Value > p.InitialScale * 1.2) { Touch = "Pinch the bars apart, double-tap empty space, or use the slider" },
            new DemoStep("Pick the Months preset", (m, p) => m.Preset.Value?.Name == "Months"),
            new DemoStep("Press Fit: the whole project across the screen", (m, p) => p.Count("fit") > 0)),

        new("minimap", DemoCatalog.Navigation, "The minimap",
            "A strip under the timeline with the whole project and how busy each moment is; the frame is what is on screen: drag it, drag its edges to zoom.",
            Minimap,
            new DemoStep("Drag the minimap's frame to the right", (m, p) => m.Rendered.Value.X0 > 0),
            new DemoStep("Drag an edge of the frame to zoom", (m, p) => Math.Abs(m.Scale.Value - p.InitialScale) > 0.01)),

        new("summary", DemoCatalog.Navigation, "The summary row",
            "A row pinned at the foot: how many events run in each column, or how many working hours are booked there, over what the filters leave.",
            Summary,
            new DemoStep("Switch to booked hours", (m, p) => m.SummaryMode.Value == SummaryMode.Hours),
            new DemoStep("Drag a bar: the numbers follow", (m, p) => m.SummaryMode.Value != SummaryMode.Off && p.Moved > 0) { Touch = "Hold a bar and drag it: the numbers follow" }),

        new("histograms", DemoCatalog.Navigation, "Resource histograms",
            "Under a row, its booked time against its capacity per column: a hairline at capacity, the part above it in the conflict colour.",
            Histograms,
            new DemoStep("Show Press's histogram too: the icon beside its name (or H on its focused row)", (m, p) => m.Histograms.Value >= 0 && m.HistogramCount > 1) { Touch = "Tap Press's name, then the bars icon beside it: its histogram too" },
            new DemoStep("Level: the over-booked crew's red part goes", (m, p) => m.HistogramCount > 0 && m.LastAction.Value.StartsWith("Levelled", StringComparison.Ordinal))),

        new("find", DemoCatalog.Navigation, "Find and reveal",
            "FindNext scrolls to the next event whose name contains the text, selects it and pulses it; Reveal does the same for an id.",
            Find,
            new DemoStep("Type “inspect” and press Enter", (m, p) => m.LastAction.Value.StartsWith("Found", StringComparison.Ordinal)),
            new DemoStep("Press Enter again for the next match", (m, p) => p.Count("found") >= 2),
            new DemoStep("Reveal an event by its id", (m, p) => p.Count("reveal") > 0)),

        new("big-data", DemoCatalog.Navigation, "20,000 and 100,000 events",
            "The performance demo: a generated project of 20,000 events (or 100,000) with every feature on, scheduled in WebAssembly as the page opens.",
            BigData)
        { HasTimeline = false },
    ];

    private static string Unit(TickUnit u) => u switch
    {
        TickUnit.FiveMinutes => "5 minutes",
        TickUnit.QuarterHour => "15 minutes",
        TickUnit.Hour => "hours",
        TickUnit.ThreeHours => "3 hours",
        TickUnit.SixHours => "6 hours",
        TickUnit.Day => "days",
        TickUnit.Week => "weeks",
        TickUnit.Month => "months",
        TickUnit.Quarter => "quarters",
        _ => "years",
    };

    /// <summary>A quarter of releases: a few teams, a job every few days.</summary>
    private static Schedule Quarter(DateTime start, int teams, int jobs)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), start);
        string[] names = ["Platform", "Mobile", "Web", "Data", "Infra", "Support"];
        string[] work = ["Spike", "Build", "Review", "Fix", "Inspect", "Ship"];
        for (var t = 0; t < teams; t++)
        {
            var team = schedule.AddResource(names[t % names.Length]);
            ScheduledEvent? last = null;
            for (var j = 0; j < jobs; j++)
            {
                var e = schedule.AddEvent(work[(t + j) % work.Length] + " " + TimeText.Int(t * jobs + j + 1), team.Id, TimeSpan.FromHours(12 + (t * 7 + j * 5) % 4 * 6),
                    start.AddDays(j * 7 + t % 3 * 2));
                if (last is not null && j % 3 != 0)
                {
                    schedule.AddDependency(last.Id, e.Id);
                }

                last = e;
            }
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static DemoInstance Zoom(DemoContext ctx)
    {
        var schedule = Quarter(ctx.Now, 5, 10); // snippet-hide
        // <snippet zoom>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        // The scale is px an hour, TimelineModel.MinScale (0.055) to MaxScale (480); a log slider reads best.
        timeline.SetScale(6);                          // Days; timeline.Scale is a signal
        // Presets glide there: Hours (40), Days (6), Weeks (1.25), Months (0.165), Quarters (0.055).
        // timeline.ZoomToPreset("Months"); timeline.ZoomToFit(); timeline.ZoomToRange(from, to);
        var units = TimelineModel.UnitsAt(timeline.Scale.Value);   // the header's (Minor, Major) units
        // </snippet>
        var p = ctx.Probe;
        var span = Math.Log(TimelineModel.MaxScale / TimelineModel.MinScale);
        var presets = new string[TimelineModel.Presets.Length];
        for (var i = 0; i < presets.Length; i++)
        {
            presets[i] = TimelineModel.Presets[i].Name;
        }

        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                var (minor, major) = TimelineModel.UnitsAt(timeline.Scale.Value);
                return TimeText.Num(timeline.Scale.Value, 3) + " px an hour: ticks of " + Unit(minor) + " under " + Unit(major)
                    + (timeline.Preset.Value is { } z ? " (" + z.Name + ")" : "") + "; drags snap to " + TimeText.Int(timeline.SnapStepMinutes) + " minutes"
                    + (timeline.Scale.Value < TimelineModel.CanvasBelow ? "; bars on a canvas" : "") + ".";
            },
            Controls =
            [
                new DemoSlider("Zoom", 0, 1000, 1,
                    () => Math.Round(1000 * Math.Log(timeline.Scale.Value / TimelineModel.MinScale) / span),
                    v => timeline.SetScale(TimelineModel.MinScale * Math.Exp(v / 1000 * span))) { Title = "timeline.SetScale(pxPerHour)" },
                new DemoChoice("Preset", presets, () => timeline.Preset.Value?.Name ?? "", v => timeline.ZoomToPreset(v)),
                new DemoAction("Fit", () =>
                {
                    timeline.ZoomToFit();
                    p.Mark("fit");
                }) { Title = "timeline.ZoomToFit() (Ctrl+0)" },
            ],
        };
    }

    private static DemoInstance Minimap(DemoContext ctx)
    {
        var schedule = Quarter(ctx.Now, 6, 12); // snippet-hide
        // <snippet minimap>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Minimap = true,                 // or timeline.SetMinimap(true); timeline.ShowMinimap is a signal
        });
        // The frame is a slider too: focus it, then ← → (Shift: half a screen), Home, End, + and −.
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "The strip's height is how many events run at each moment; overlaps are in the conflict colour.",
            Controls = [new DemoToggle("Minimap", () => timeline.ShowMinimap.Value, timeline.SetMinimap), Kit.Language(timeline)],
        };
    }

    private static DemoInstance Summary(DemoContext ctx)
    {
        // <snippet summary>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        string[] nurses = ["Nurse Ade", "Nurse Bo", "Nurse Cy", "Nurse Di"];
        for (var i = 0; i < nurses.Length; i++)
        {
            var nurse = schedule.AddResource(nurses[i]);
            schedule.AddEvent("Day shift", nurse.Id, TimeSpan.FromHours(12 + i * 4), ctx.Now.AddDays(i % 2));
            schedule.AddEvent("Late shift", nurse.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(3));
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            Summary = SummaryMode.Events,   // or Hours; timeline.SetSummary(mode) live
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => timeline.SummaryMode.Value == SummaryMode.Hours ? "Working hours booked in each column." : "Events running in each column.",
            Controls =
            [
                Kit.Choice("Summary", [("Off", SummaryMode.Off), ("Events", SummaryMode.Events), ("Hours", SummaryMode.Hours)], () => timeline.SummaryMode.Value, timeline.SetSummary),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Histograms(DemoContext ctx)
    {
        // <snippet histograms>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var press = schedule.AddResource("Press");
        var lathe = schedule.AddResource("Lathe");
        var mill = schedule.AddResource("Mill");
        schedule.AddEvent("Stamp lids", press.Id, TimeSpan.FromHours(12));
        schedule.AddEvent("Turn shafts", lathe.Id, TimeSpan.FromHours(14));
        schedule.AddEvent("Bore housings", lathe.Id, TimeSpan.FromHours(18), ctx.Now.AddHours(2));   // over-booked
        schedule.AddEvent("Face plates", mill.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + 3 });
        timeline.ShowHistogram(lathe.Id, true);     // ToggleHistogram(id), ShowAllHistograms(bool), HasHistogram(id)
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Histograms.Value; return TimeText.Int(timeline.HistogramCount) + " histogram(s) shown. " + timeline.LastAction.Value; },
            Controls =
            [
                new DemoToggle("All histograms", () => { _ = timeline.Histograms.Value; return timeline.HistogramCount == schedule.Resources.Count; },
                    v => timeline.ShowAllHistograms(v)),
                new DemoAction("Level", timeline.Level),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance Find(DemoContext ctx)
    {
        var schedule = Quarter(ctx.Now, 5, 10); // snippet-hide
        // <snippet find>
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
        // A search box: on Enter, scroll to the next event whose name contains the text, select it, pulse it.
        bool Search(string text) => timeline.FindNext(text);     // false when nothing matches
        // By id (a link from elsewhere in your app): timeline.Reveal(id);
        // </snippet>
        var p = ctx.Probe;
        var query = "";
        int last = schedule.Events.Count - 1, middle = schedule.Events.Count / 2;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Controls =
            [
                new DemoText("Find", () => query, v => query = v)
                {
                    Placeholder = "a name, e.g. inspect",
                    Submit = () =>
                    {
                        if (Search(query))
                        {
                            p.Mark("found");
                        }
                    },
                    Title = "timeline.FindNext(text)",
                },
                new DemoAction("Reveal #" + TimeText.Int(middle), () =>
                {
                    timeline.Reveal(middle);
                    p.Mark("reveal");
                }) { Title = "timeline.Reveal(id)" },
                new DemoAction("Reveal #" + TimeText.Int(last), () =>
                {
                    timeline.Reveal(last);
                    p.Mark("reveal");
                }) { Title = "timeline.Reveal(id)" },
            ],
        };
    }

    private static DemoInstance BigData(DemoContext ctx)
    {
        // <snippet big-data>
        // The performance demo (src/Scheduling.Web/App.cs): a generated project, ?resources= and ?events= size it.
        // snippet-show: var schedule = DemoProject.Create(resources: 1000, perResource: 20, shifts: true, start: start);
        var schedule = DemoProject.Create(1, 0, shifts: true, start: ctx.Now); // snippet-hide
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.IsMilestone ? 6 : e.Id % 4 });
        // Only what is on screen is rendered; under 6 px an hour the bars are drawn on a canvas.
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "Measured in headless Chromium on a 4-core container without a GPU; a laptop does better.",
            Log = () =>
                "                              20,000 events     100,000 events\n"
                + "Generate and schedule         43 ms             122 ms\n"
                + "First bars on screen          259 ms            291 ms\n"
                + "Scroll: frames over 33 ms     0 of 239          0 of 239\n"
                + "Zoom sweep: frames over 33 ms 0 of 179          0 of 179\n"
                + "A drop, to the next frame     13 ms             14 ms\n"
                + "Level everything (engine)     68 ms             440 ms\n"
                + "WebAssembly download          the same app: the demos add their own code",
            Controls =
            [
                new DemoLink("Open 20,000 events", "https://james-j-li.github.io/netwasm-scheduler/performance/"),
                new DemoLink("Open 100,000 events", "https://james-j-li.github.io/netwasm-scheduler/performance/?resources=5000&events=20"),
            ],
        };
    }
}
