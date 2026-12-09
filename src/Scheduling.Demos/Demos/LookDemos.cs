using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Look: bar styles, density, dependency lines, theming, bar content.</summary>
internal static class LookDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("bar-styles", DemoCatalog.Look, "Bar styles and colours",
            "Soft bars are a tint with a coloured edge, Solid bars the full colour; ColourOf picks one of eight colours per event.",
            BarStyles,
            new DemoStep("Switch to Solid bars", (m, p) => m.BarStyle.Value == BarStyle.Solid),
            new DemoStep("And back to Soft", (m, p) => m.BarStyle.Value == BarStyle.Soft && p.Count("solid") > 0)),

        new("density", DemoCatalog.Look, "Density and zebra rows",
            "Three row heights, Compact, Default and Comfortable, and optional zebra rows; the bars and every hit target follow.",
            Density,
            new DemoStep("Try Compact rows", (m, p) => m.Density.Value == TimelineDensity.Compact),
            new DemoStep("Try Comfortable rows", (m, p) => m.Density.Value == TimelineDensity.Comfortable),
            new DemoStep("Turn on zebra rows", (m, p) => m.Zebra.Value)),

        new("dependency-modes", DemoCatalog.Look, "Dependency lines",
            "Focus draws only the chains of the hovered and the selected event, All draws every line, Off none.",
            DependencyModes,
            new DemoStep("Hover a bar: Focus draws its chain", (m, p) => m.DependencyMode.Value == DependencyMode.Focus && m.Hovered.Value is not null) { Touch = "Tap a bar: Focus draws its chain" },
            new DemoStep("Switch to All lines", (m, p) => m.DependencyMode.Value == DependencyMode.All),
            new DemoStep("Switch them off", (m, p) => m.DependencyMode.Value == DependencyMode.Off)),

        new("theming", DemoCatalog.Look, "Theming and dark mode",
            "Every colour is a --tl-* token in plain CSS, with a dark set under .dark: here the box switches theme, accent, corners and palette.",
            Theming,
            new DemoStep("Switch the box to dark", (m, p) => p.Count("dark") > 0),
            new DemoStep("Pick another accent and select a bar to see it", (m, p) => p.Count("accent") > 0),
            new DemoStep("Try a custom palette", (m, p) => p.Count("palette") > 0)),

        new("bar-content", DemoCatalog.Look, "Bar content",
            "BarContent chooses what a bar shows: a label, a second line at Comfortable density, a badge at its end and extra classes.",
            BarContentDemo,
            new DemoStep("Switch to Comfortable to see each bar's second line", (m, p) => m.Density.Value == TimelineDensity.Comfortable),
            new DemoStep("Select a bar and press . to raise its progress: the badge follows", (m, p) => p.ProgressChanged > 0) { Touch = "Tap a bar and press the . button to raise its progress: the badge follows" }),
    ];

    private static DemoInstance BarStyles(DemoContext ctx)
    {
        // <snippet bar-styles>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        string[] departments = ["Camera", "Lighting", "Sound", "Art", "Costume", "Make-up", "Catering", "Transport"];
        for (var i = 0; i < departments.Length; i++)
        {
            var dept = schedule.AddResource(departments[i]);
            var prep = schedule.AddEvent(departments[i] + " prep", dept.Id, TimeSpan.FromHours(10 + i % 3 * 4), ctx.Now.AddHours(i * 3));
            var shoot = schedule.AddEvent("Shoot day", dept.Id, TimeSpan.FromHours(18));
            schedule.AddDependency(prep.Id, shoot.Id);
            schedule.SetPercentDone(prep.Id, i % 4 * 0.3);
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,       // 0-7: the --tl-step-0..7 colours
            BarStyle = BarStyle.Soft,           // or Solid; timeline.BarStyle.Value switches it live
        });
        // </snippet>
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "ColourOf = e => e.ResourceId: one colour per department; the done part of a bar is a mid tone of its colour.",
            Controls =
            [
                Kit.Choice("Bars", [("Soft", BarStyle.Soft), ("Solid", BarStyle.Solid)], () => timeline.BarStyle.Value, v =>
                {
                    timeline.BarStyle.Value = v;
                    if (v == BarStyle.Solid)
                    {
                        p.Mark("solid");
                    }
                }),
            ],
        };
    }

    private static DemoInstance Density(DemoContext ctx)
    {
        // <snippet density>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        string[] rooms = ["Exam 1", "Exam 2", "Exam 3", "Physio", "X-ray", "Ultrasound", "Lab", "Pharmacy"];
        for (var i = 0; i < rooms.Length; i++)
        {
            var room = schedule.AddResource(rooms[i]);
            schedule.AddEvent("Morning list", room.Id, TimeSpan.FromHours(10 + i % 3 * 3), ctx.Now.AddDays(i % 2));
            schedule.AddEvent("Clinic", room.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(2 + i % 2));
        }

        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId % 3,
            Density = TimelineDensity.Default,  // Compact 28 px rows, Default 36, Comfortable 44
            Zebra = false,
        });
        // Live: timeline.SetDensity(TimelineDensity.Compact); timeline.Zebra.Value = true;
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "Rows of " + TimeText.Int(timeline.Metrics.Row) + " px, bars of " + TimeText.Int(timeline.Metrics.Bar) + " px" + Rev(timeline),
            Controls =
            [
                Kit.Choice("Rows", [("Compact", TimelineDensity.Compact), ("Default", TimelineDensity.Default), ("Comfortable", TimelineDensity.Comfortable)],
                    () => timeline.Density.Value, timeline.SetDensity),
                new DemoToggle("Zebra rows", () => timeline.Zebra.Value, v => timeline.Zebra.Value = v),
            ],
        };
    }

    // Reads the density so a notes line that reads Metrics follows it.
    private static string Rev(TimelineModel m)
    {
        _ = m.Density.Value;
        return ".";
    }

    private static DemoInstance DependencyModes(DemoContext ctx)
    {
        // <snippet dependency-modes>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var design = schedule.AddResource("Design");
        var api = schedule.AddResource("API");
        var web = schedule.AddResource("Web");
        var qa = schedule.AddResource("QA");
        var spec = schedule.AddEvent("Spec", design.Id, TimeSpan.FromHours(16));
        var mocks = schedule.AddEvent("Mock-ups", design.Id, TimeSpan.FromHours(16));
        var endpoints = schedule.AddEvent("Endpoints", api.Id, TimeSpan.FromHours(12));
        var pages = schedule.AddEvent("Pages", web.Id, TimeSpan.FromHours(12));
        var tests = schedule.AddEvent("Test pass", qa.Id, TimeSpan.FromHours(12));
        schedule.AddDependency(spec.Id, mocks.Id);
        schedule.AddDependency(spec.Id, endpoints.Id);
        schedule.AddDependency(mocks.Id, pages.Id);
        schedule.AddDependency(endpoints.Id, pages.Id, TimeSpan.FromHours(2));   // two working hours of lag
        schedule.AddDependency(pages.Id, tests.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId,
            DependencyMode = DependencyMode.Focus,   // Off, Focus (the default) or All; timeline.DependencyMode.Value live
        });
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => timeline.DependencyMode.Value switch
            {
                DependencyMode.Off => "Off: no lines. The hover card still says what each event waits for.",
                DependencyMode.All => "All: every line on screen; the selected event's chain is drawn over the rest.",
                _ => "Focus: hover or select a bar to see what it waits for and what waits for it.",
            },
            Controls =
            [
                Kit.Choice("Lines", [("Off", DependencyMode.Off), ("Focus", DependencyMode.Focus), ("All", DependencyMode.All)],
                    () => timeline.DependencyMode.Value, v => timeline.DependencyMode.Value = v),
            ],
        };
    }

    private static DemoInstance Theming(DemoContext ctx)
    {
        // <snippet theming>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var a = schedule.AddResource("Stage A");
        var b = schedule.AddResource("Stage B");
        var c = schedule.AddResource("Stage C");
        var build = schedule.AddEvent("Build set", a.Id, TimeSpan.FromHours(14));
        var light = schedule.AddEvent("Light", b.Id, TimeSpan.FromHours(16));
        schedule.AddDependency(build.Id, light.Id);
        schedule.AddEvent("Rehearse", c.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        schedule.AddEvent("Strike", a.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(3));
        schedule.ScheduleAll();
        schedule.SetPercentDone(build.Id, 0.5);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId + e.Id % 2 * 3 });
        // The look is CSS: --tl-* tokens on .tl-viewport (dark ones under .dark or [data-theme="dark"]), e.g.
        // .tl-viewport { --tl-accent: #0d9488; --tl-bar-radius: 2px; --tl-step-0: #2563eb; --tl-step-0-soft: #dbeafe; }
        // Plain colours only: no color-mix() in tokens behind rows and bars.
        // </snippet>
        var p = ctx.Probe;
        var dark = new NetWasm.UI.Reactive.Signal<bool>(false);
        var accent = new NetWasm.UI.Reactive.Signal<string>("Violet");
        var corners = new NetWasm.UI.Reactive.Signal<string>("Rounded");
        var palette = new NetWasm.UI.Reactive.Signal<string>("Theme");
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => dark.Value ? "The box has class \"dark\": the timeline's dark tokens apply inside it." : "Light tokens. Select a bar: its ring and its lines take the accent.",
            BoxClass = () => dark.Value ? "dark" : "",
            Css = () =>
            {
                var css = "[data-demo-box] .tl-viewport {";
                css += accent.Value switch
                {
                    "Teal" => "--tl-accent:#0d9488;--tl-ring:#0d9488;--tl-line-focus:#0d9488;--tl-today:rgba(13,148,136,0.08);",
                    "Orange" => "--tl-accent:#ea580c;--tl-ring:#ea580c;--tl-line-focus:#ea580c;--tl-today:rgba(234,88,12,0.08);",
                    _ => "",
                };
                css += corners.Value switch { "Square" => "--tl-bar-radius:0px;", "Pill" => "--tl-bar-radius:12px;", _ => "" };
                if (palette.Value == "Ocean")
                {
                    css += "--tl-step-0:#2563eb;--tl-step-0-soft:#dbeafe;--tl-step-0-done:#93c5fd;--tl-step-1:#0891b2;--tl-step-1-soft:#cffafe;--tl-step-1-done:#67e8f9;"
                        + "--tl-step-2:#4f46e5;--tl-step-2-soft:#e0e7ff;--tl-step-2-done:#a5b4fc;--tl-step-3:#0f766e;--tl-step-3-soft:#ccfbf1;--tl-step-3-done:#5eead4;"
                        + "--tl-step-4:#1d4ed8;--tl-step-4-soft:#dbeafe;--tl-step-5:#0e7490;--tl-step-5-soft:#cffafe;";
                }

                css += "}";
                if (palette.Value == "Ocean")
                {
                    css += "[data-demo-box].dark .tl-viewport {--tl-step-0-soft:#172554;--tl-step-0-done:#1e40af;--tl-step-1-soft:#083344;--tl-step-1-done:#155e75;"
                        + "--tl-step-2-soft:#1e1b4b;--tl-step-2-done:#3730a3;--tl-step-3-soft:#042f2e;--tl-step-3-done:#115e59;--tl-step-4-soft:#172554;--tl-step-5-soft:#083344;}";
                }

                return css;
            },
            Controls =
            [
                new DemoToggle("Dark", () => dark.Value, v =>
                {
                    dark.Value = v;
                    p.Mark("dark");
                }) { Title = "class=\"dark\" on the box" },
                new DemoChoice("Accent", ["Violet", "Teal", "Orange"], () => accent.Value, v =>
                {
                    accent.Value = v;
                    p.Mark("accent");
                }),
                new DemoChoice("Corners", ["Rounded", "Square", "Pill"], () => corners.Value, v => corners.Value = v),
                new DemoChoice("Palette", ["Theme", "Ocean"], () => palette.Value, v =>
                {
                    palette.Value = v;
                    p.Mark("palette");
                }),
            ],
        };
    }

    private static DemoInstance BarContentDemo(DemoContext ctx)
    {
        // <snippet bar-content>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var okafor = schedule.AddResource("Dr Okafor");
        var lindqvist = schedule.AddResource("Dr Lindqvist");
        var ward = schedule.AddResource("Ward B");
        string[] rooms = ["Room 4", "Room 7", "Theatre 2", "Bay 3", "Bay 5"];
        var rounds = schedule.AddEvent("Ward rounds", okafor.Id, TimeSpan.FromHours(10));
        var urgent = schedule.AddEvent("Urgent: chest pain", lindqvist.Id, TimeSpan.FromHours(12), ctx.Now.AddHours(1));
        schedule.AddEvent("Clinic", lindqvist.Id, TimeSpan.FromHours(10), ctx.Now.AddDays(1));
        schedule.AddEvent("Discharges", ward.Id, TimeSpan.FromHours(12));
        schedule.AddEvent("Teaching", okafor.Id, TimeSpan.FromHours(16), ctx.Now.AddDays(2));
        schedule.ScheduleAll();
        schedule.SetPercentDone(rounds.Id, 0.4);
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.ResourceId + 1,
            BarContent = e => new BarContent(
                e.Name,
                Detail: rooms[e.Id % rooms.Length],                          // a second line, at Comfortable density
                Badge: e.PercentDone > 0 ? TimeText.Num(e.PercentDone * 100, 0) + "%" : null,
                CssClass: e.Id == urgent.Id ? "urgent" : null),               // style it in your own CSS
        });
        // CSS: .tl-viewport .bar.urgent { box-shadow: inset 0 0 0 2px #dc2626; }
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Css = () => "[data-demo-box] .tl-viewport .bar.urgent { box-shadow: inset 0 0 0 2px #dc2626; }",
            Controls =
            [
                Kit.Choice("Rows", [("Default", TimelineDensity.Default), ("Comfortable", TimelineDensity.Comfortable)], () => timeline.Density.Value, timeline.SetDensity),
                Kit.Key(timeline, ". (more done)", "."),
                new DemoAction("Advance ward rounds 20%", () => timeline.SetPercentDone(rounds.Id, Math.Min(1, rounds.PercentDone + 0.2))) { Title = "timeline.SetPercentDone(id, 0.6)" },
            ],
        };
    }
}
