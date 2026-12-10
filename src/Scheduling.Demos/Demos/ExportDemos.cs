using NetWasm.UI.Reactive;
using Scheduling.Export;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 2: data out of the timeline (Scheduling.Export): CSV, a picture of the chart, a print layout.</summary>
internal static class ExportDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("export-csv", DemoCatalog.ImportExport, "Export to CSV",
            "TimelineExport.EventsCsv writes the events, and RowsCsv the grid's rows as shown, as CSV a spreadsheet opens: quoted where needed, dates the same in every locale, a byte order mark if wanted.",
            Csv,
            new DemoStep("Switch What to Rows as shown: one line for each row of the grid, in its order", (m, p) => p.Count("rows") > 0),
            new DemoStep("Drag a job to another day: its line in the preview changes", (m, p) => p.Moved + p.Reassigned > 0) { Touch = "Hold a job and drag it to another day: its line in the preview changes" },
            new DemoStep("Press Download CSV: OnExport hears of it, then the browser saves it", (m, p) => p.Count("csv saved") > 0)),

        new("export-png", DemoCatalog.ImportExport, "Export to an image",
            "TimelineExport.Png draws the chart from the model onto a canvas in the theme's colours, at 1x or 2x, in tiles past a size: no screenshot of the page, so every row and day is in it.",
            Png,
            new DemoStep("Drag a job: the picture below is drawn again from the model", (m, p) => p.Moved + p.Reassigned > 0 && p.Count("drawn") >= 2) { Touch = "Hold a job and drag it: the picture below is drawn again from the model" },
            new DemoStep("Set Scale to 1x: a picture with half the pixels each way", (m, p) => p.Count("drawn at 1x") > 0),
            new DemoStep("Press Download PNG", (m, p) => p.Count("png saved") > 0)),

        new("print-pdf", DemoCatalog.ImportExport, "Print and PDF",
            "TimelineExport.Print lays the chart out on pages, the header and names repeated on each, and opens the print dialog, which prints it or saves a PDF. The pages are previewed below.",
            Print,
            new DemoStep("Set Pages wide to 2: the time spreads over two pages, each with the names and the header", (m, p) => p.Count("two wide") > 0),
            new DemoStep("Set Orientation to Portrait: more rows to a page, less time", (m, p) => p.Count("portrait") > 0),
            new DemoStep("Press Print or save as PDF", (m, p) => p.Count("printed") > 0)),
    ];

    private static readonly string[] Roles = ["Fitters", "Electricians", "Painters"];
    private static readonly string[] Jobs = ["Survey", "Strip out", "First fix", "Plaster", "Second fix", "Paint", "Snag", "Hand over"];

    // Crews with a role each (on Tag) and a run of jobs from the demo's Monday, some with commas and quotes in their names.
    private static Schedule Crews(DemoContext ctx, int crews, int jobs)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        for (var i = 0; i < crews; i++)
        {
            schedule.AddResource("Crew " + TimeText.Two(i + 1)).Tag = Roles[i % Roles.Length];
        }

        for (var i = 0; i < crews; i++)
        {
            var at = ctx.Now.AddHours(i % 3 * 2);
            for (var k = 0; k < jobs; k++)
            {
                var name = Jobs[(i + k) % Jobs.Length] + (k == 2 && i == 1 ? ", flat 4 \"B\"" : "");
                var work = TimeSpan.FromHours(10 + (i * 5 + k * 3) % 7);                         // a day and a bit to two days
                schedule.AddEvent(name, i, work, at);
                var end = schedule.Calendar.AddWork(at, work);
                at = at.AddDays(2 + (i + k) % 2);
                while (at.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || at < end)
                {
                    at = at.AddDays(1);
                }
            }
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static IReadOnlyList<TimelineColumn> Columns() =>
    [
        TimelineColumn.Name("Crew", 120),
        new() { Id = "role", Header = "Role", Width = 100, Value = r => (string?)r.Tag },
        new() { Id = "load", Header = "Load", Width = 90, Kind = ColumnKind.Load },
    ];

    private static DemoInstance Csv(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crews(ctx, 6, 5);
        var rows = new Signal<bool>(false);
        var semicolon = new Signal<bool>(false);
        var bom = new Signal<bool>(true);
        var told = new Signal<string>("");
        // <snippet export-csv>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday],                                 // snippet-hide
            VisibleHours = new HourRange(7, 19),                                                  // snippet-hide
            Columns = Columns(),                                                                  // Crew, Role, Load
            OnExport = a =>                                                                       // every file, before it is saved
            {
                told.Value = "OnExport: " + a.FileName + ", " + a.MediaType + ", " + TimeText.Int(a.Text?.Length ?? 0) + " characters";
                probe.Mark("csv saved");                                                          // snippet-hide
            },
        });
        timeline.SetScale(8);                                                                    // snippet-hide
        string Text()
        {
            var options = new CsvOptions { Separator = semicolon.Value ? ';' : ',', Bom = bom.Value };
            return rows.Value ? TimelineExport.RowsCsv(timeline, options) : TimelineExport.EventsCsv(timeline, options);
        }

        void Download() => TimelineExport.SaveCsv(timeline, Text(), rows.Value ? "crews.csv" : "jobs.csv");
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => told.Value.Length > 0 ? told.Value : timeline.LastAction.Value,
            Log = () =>
            {
                _ = timeline.Revision.Value;
                _ = timeline.RowList.Value;
                var text = Text();
                return text.Length > 0 && text[0] == '﻿' ? "(byte order mark)" + text.Substring(1) : text;
            },
            Controls =
            [
                Kit.Choice("What", [("Events", false), ("Rows as shown", true)], () => rows.Value, v =>
                {
                    rows.Value = v;
                    if (v) probe.Mark("rows");                                                   // snippet-hide
                }),
                Kit.Choice("Separator", [("Comma", false), ("Semicolon", true)], () => semicolon.Value, v => semicolon.Value = v),
                new DemoToggle("Byte order mark", () => bom.Value, v => bom.Value = v) { Title = "CsvOptions.Bom: Excel reads UTF-8 right with it" },
                new DemoAction("Download CSV", Download),
            ],
        };
    }

    private static DemoInstance Png(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crews(ctx, 6, 5);
        var scale = new Signal<double>(2);
        var onScreen = new Signal<bool>(false);
        var saving = false;
        var told = new Signal<string>("");
        // <snippet export-png>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday],                                 // snippet-hide
            VisibleHours = new HourRange(7, 19),                                                  // snippet-hide
            Columns = Columns(),
            ColourOf = e => e.ResourceId % 4,
            OnExport = a =>                                                                       // a.DataUrl: the PNG
            {
                told.Value = "OnExport: " + a.FileName + ", " + TimeText.Int(a.DataUrl?.Length ?? 0) + " characters of data: URL";
                if (saving) probe.Mark("png saved");                                              // snippet-hide
            },
        });
        timeline.SetScale(8);                                                                    // snippet-hide
        PngOptions Options(bool download) => new()
        {
            Scale = scale.Value,                                                                  // 1 or 2 device pixels a CSS pixel
            VisibleOnly = onScreen.Value,                                                         // or the whole plan
            FileName = "crew-plan",
            Download = download,
            PreviewInto = "#demo-preview",                                                      // also show it here
        };
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => told.Value.Length > 0 ? told.Value : timeline.LastAction.Value,
            Preview = selector =>
            {
                _ = timeline.Revision.Value + timeline.LocaleRevision.Value;
                saving = false;
                TimelineExport.Png(timeline, Options(download: false));
                probe.Mark(scale.Peek() < 2 ? "drawn at 1x" : "drawn");
            },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var (w, h) = TimelineExport.PictureSize(timeline, Options(false));
                int pw = (int)(w * scale.Value), ph = (int)(h * scale.Value);
                var tiles = ((pw + 4095) / 4096) * ((ph + 4095) / 4096);                          // PngOptions.MaxTile: 4,096
                return (tiles == 1 ? "crew-plan.png: " : "crew-plan-1.png to -" + TimeText.Int(tiles) + ".png: ") + TimeText.Int(w) + " × " + TimeText.Int(h)
                    + " CSS pixels at " + TimeText.Num(scale.Value, 0) + "x = " + TimeText.Int(pw) + " × " + TimeText.Int(ph) + " pixels"
                    + (tiles == 1 ? "" : ", in " + TimeText.Int(tiles) + " tiles of at most 4,096 pixels a side");
            },
            Controls =
            [
                Kit.Choice("Scale", [("1x", 1.0), ("2x", 2.0)], () => scale.Value, v => scale.Value = v),
                Kit.Choice("Range", [("Whole plan", false), ("On screen", true)], () => onScreen.Value, v => onScreen.Value = v),
                Kit.Language(timeline, probe),
                new DemoAction("Download PNG", () =>
                {
                    saving = true;
                    TimelineExport.Png(timeline, Options(download: true));
                }),
            ],
        };
    }

    private static DemoInstance Print(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crews(ctx, 10, 6);
        var letter = new Signal<bool>(false);
        var portrait = new Signal<bool>(false);
        var wide = new Signal<int>(1);
        // <snippet print-pdf>
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday],                                 // snippet-hide
            VisibleHours = new HourRange(7, 19),                                                  // snippet-hide
            Columns = Columns(),
            ColourOf = e => e.ResourceId % 4,
            OnExport = a => probe.Mark("printed"),                                                // ExportKind.Print, before the dialog
        });
        timeline.SetScale(8);                                                                    // snippet-hide
        PrintOptions Options(string? preview) => new()
        {
            Paper = letter.Value ? PaperSize.Letter : PaperSize.A4,                               // or A3, Legal
            Orientation = portrait.Value ? PageOrientation.Portrait : PageOrientation.Landscape,
            PagesWide = wide.Value,                                                               // the time over N pages side by side
            Title = "Crew plan",
            PreviewInto = preview,                                                                // null: print
        };
        // </snippet>
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Preview = selector =>
            {
                _ = timeline.Revision.Value + timeline.LocaleRevision.Value;
                TimelineExport.Print(timeline, Options(selector));
            },
            Log = () =>
            {
                _ = timeline.Revision.Value;
                var layout = TimelineExport.PrintPages(timeline, Options(null));
                var across = wide.Value;
                return TimeText.Int(layout.Pages.Count) + (layout.Pages.Count == 1 ? " page, " : " pages, ") + TimeText.Int(across) + " across and " + TimeText.Int(layout.Pages.Count / across) + " down, "
                    + layout.PageCss + "; each with the title, the date, the time header, the names column and its page number";
            },
            Controls =
            [
                Kit.Choice("Paper", [("A4", false), ("Letter", true)], () => letter.Value, v => letter.Value = v),
                Kit.Choice("Orientation", [("Landscape", false), ("Portrait", true)], () => portrait.Value, v =>
                {
                    portrait.Value = v;
                    if (v) probe.Mark("portrait");                                               // snippet-hide
                }),
                Kit.Choice("Pages wide", [("1", 1), ("2", 2), ("3", 3)], () => wide.Value, v =>
                {
                    wide.Value = v;
                    if (v == 2) probe.Mark("two wide");                                          // snippet-hide
                }),
                Kit.Language(timeline, probe),
                new DemoAction("Print or save as PDF", () => TimelineExport.Print(timeline, Options(null))),
            ],
        };
    }
}
