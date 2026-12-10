using Scheduling.Export;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 2, step 4: CSV, the chart's drawing, the print layout and OnExport (Scheduling.Export; the browser side is a stub).</summary>
[Collection("export")]
public class ExportTests
{
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);

    private static TimelineModel Model(Action<ExportArgs>? onExport = null, int crews = 3)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        for (var i = 0; i < crews; i++)
        {
            s.AddResource(i == 1 ? "South, \"B\" crew" : "Crew " + (i + 1)).Tag = i % 2 == 0 ? "Fitters" : "Painters";
        }

        s.AddEvent("=Survey", 0, TimeSpan.FromHours(3));
        s.AddEvent("Strip out", 0, TimeSpan.FromHours(2), Monday.AddDays(1));
        s.AddEvent("Paint\nlobby", 1, TimeSpan.FromHours(4));
        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions
        {
            OnExport = onExport,
            Columns =
            [
                TimelineColumn.Name("Crew", 120),
                new() { Id = "role", Header = "Role", Width = 90, Value = r => (string?)r.Tag },
            ],
        });
        m.OnScroll(0, 0, 1400, 400);
        return m;
    }

    [Fact]
    public void Events_csv_quotes_guards_formulas_and_writes_invariant_dates_in_row_order()
    {
        var csv = TimelineExport.EventsCsv(Model());
        Assert.StartsWith("﻿Resource,Event,Start,End,Work (h),Done (%),Id\r\n", csv);
        var lines = csv.Substring(1).Split("\r\n");
        Assert.Equal("Crew 1,'=Survey,2027-03-15 08:00,2027-03-15 11:00,3,0,0", lines[1]);
        Assert.StartsWith("Crew 1,Strip out,2027-03-16 08:00,", lines[2]);
        Assert.StartsWith("\"South, \"\"B\"\" crew\",\"Paint\nlobby\",2027-03-15 08:00,", lines[3]);
        Assert.Equal("", lines[^1]);
    }

    [Fact]
    public void Separator_and_bom_and_range_options()
    {
        var m = Model();
        var csv = TimelineExport.EventsCsv(m, new CsvOptions { Separator = ';', Bom = false, From = Monday.AddDays(1) });
        Assert.StartsWith("Resource;Event;Start;", csv);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Crew 1;Strip out;", lines[1]);
    }

    [Fact]
    public void Rows_csv_follows_the_grid_as_shown_with_group_rows()
    {
        var m = Model();
        m.SetGroupBy(r => (string)r.Tag!);
        var lines = TimelineExport.RowsCsv(m, new CsvOptions { Bom = false }).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Crew,Role", lines[0]);
        Assert.Contains("Fitters,", lines);
        Assert.Contains("Painters,", lines);
        Assert.Contains("\"  Crew 3\",Fitters", lines); // indented under its group, as shown
        Assert.Equal(m.RowCount + 1, lines.Length);

        var plain = TimelineExport.RowsCsv(m, new CsvOptions { Bom = false, GroupRows = false }).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, plain.Length);
    }

    [Fact]
    public void Save_tells_OnExport_first_and_a_handled_export_is_not_downloaded()
    {
        var seen = new List<ExportArgs>();
        var handle = false;
        var m = Model(a =>
        {
            seen.Add(a);
            a.Handled = handle;
        });
        var before = ExportJs.Downloads.Count;
        Assert.True(TimelineExport.SaveCsv(m, "a,b\r\n", "jobs.csv"));
        Assert.Equal(before + 1, ExportJs.Downloads.Count);
        Assert.Equal(("jobs.csv", TimelineExport.CsvMediaType, "a,b\r\n"), ExportJs.Downloads[^1]);
        Assert.Equal(ExportKind.Csv, seen[0].Kind);
        Assert.Equal("a,b\r\n", seen[0].Text);

        handle = true;
        Assert.False(TimelineExport.SaveCsv(m, "c\r\n"));
        Assert.Equal(before + 1, ExportJs.Downloads.Count);
        Assert.Equal(2, seen.Count);
    }

    [Fact]
    public void Png_draws_from_the_model_in_integer_coordinates_and_tiles_a_big_picture()
    {
        var seen = new List<ExportArgs>();
        var m = Model(seen.Add);
        var (w, h) = TimelineExport.PictureSize(m);
        Assert.True(w > 120 && h > 44, w + "x" + h);

        TimelineExport.Png(m, new PngOptions { FileName = "plan", Download = false });
        var png = ExportJs.LastPng!.Value;
        Assert.Equal((w, h, 2.0), (png.Width, png.Height, png.Scale));
        Assert.Contains("\nT\t", png.Ops);
        Assert.Contains("\tCrew 1", png.Ops);
        Assert.True(png.Ops.Contains("step-"), png.Ops);
        foreach (var line in png.Ops.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts[0] is "R" or "C")
            {
                for (var i = 1; i <= 4; i++)
                {
                    Assert.True(int.TryParse(parts[i], out _), line);
                }
            }
        }

        Assert.Single(seen);
        Assert.Equal(("plan.png", ExportKind.Png), (seen[0].FileName, seen[0].Kind));
        Assert.StartsWith("data:image/png", seen[0].DataUrl);

        // A tile at most 256 CSS pixels at 1x: several files, numbered.
        seen.Clear();
        var urls = ExportJs.UrlDownloads.Count;
        TimelineExport.Png(m, new PngOptions { FileName = "plan", Scale = 1, MaxTile = 256 });
        Assert.True(seen.Count > 1);
        Assert.Equal("plan-1.png", seen[0].FileName);
        Assert.Equal(urls + seen.Count, ExportJs.UrlDownloads.Count);

        // The pixel cap lowers the scale.
        TimelineExport.Png(m, new PngOptions { Scale = 4, MaxPixels = w * h, Download = false });
        Assert.Equal(1, ExportJs.LastPng!.Value.Scale, 3);
    }

    [Fact]
    public void Print_pages_go_across_then_down_with_names_and_header_on_each()
    {
        var m = Model(crews: 60);
        var one = TimelineExport.PrintPages(m);
        Assert.Equal("A4 landscape", one.PageCss);
        Assert.Equal((1122, 793), (one.PageWidth, one.PageHeight));
        Assert.True(one.Pages.Count > 1);
        Assert.All(one.Pages, p => Assert.Equal(0, p.Column));
        Assert.Equal(0, one.Pages[0].Window.RowFrom);
        Assert.Equal(m.RowCount, one.Pages[^1].Window.RowTo);
        for (var i = 1; i < one.Pages.Count; i++)
        {
            Assert.Equal(one.Pages[i - 1].Window.RowTo, one.Pages[i].Window.RowFrom);
        }

        var two = TimelineExport.PrintPages(m, new PrintOptions { PagesWide = 2 });
        Assert.Equal(one.Pages.Count * 2, two.Pages.Count);
        Assert.Equal((0, 1), (two.Pages[0].Column, two.Pages[1].Column));
        Assert.Equal(two.Pages[0].Window.BodyX1, two.Pages[1].Window.BodyX0);
        Assert.Equal(two.Pages[0].Window.RowFrom, two.Pages[1].Window.RowFrom);
        Assert.All(two.Pages, p => Assert.True(p.Window.NamesWidth > 0 && p.Window.HeaderHeight > 0));

        var portrait = TimelineExport.PrintPages(m, new PrintOptions { Orientation = PageOrientation.Portrait, Paper = PaperSize.Letter });
        Assert.Equal("letter portrait", portrait.PageCss);
        Assert.True(portrait.Pages.Count < one.Pages.Count);
    }

    [Fact]
    public void Print_tells_OnExport_unless_previewing_and_sends_every_page()
    {
        var seen = new List<ExportArgs>();
        var m = Model(seen.Add);
        var layout = TimelineExport.Print(m, new PrintOptions { Title = "Crew plan", Date = "15 March 2027", PagesWide = 3 });
        Assert.Equal(ExportKind.Print, Assert.Single(seen).Kind);
        var print = ExportJs.LastPrint!.Value;
        Assert.Equal(("Crew plan", "15 March 2027", ""), (print.Title, print.Date, print.Preview));
        Assert.Equal(layout.Pages.Count, print.Pages.Split('\f').Length);

        TimelineExport.Print(m, new PrintOptions { PreviewInto = "#demo-preview" });
        Assert.Single(seen);
        Assert.Equal("#demo-preview", ExportJs.LastPrint!.Value.Preview);
    }

    [Fact]
    public void Right_to_left_reaches_the_picture_and_the_pages_the_moment_the_locale_changes()
    {
        var m = Model();
        m.SetLocale(Scheduling.Locales.TimelineLocales.Arabic);
        TimelineExport.Png(m, new PngOptions { Download = false });
        var words = ExportJs.LastPngWords!.Value;
        Assert.True(words.Rtl);
        Assert.Equal(m.Locale[TimelineText.ChartPicture], words.Alt);
        Assert.Equal(m.Locale[TimelineText.ChartPicturePart], words.AltPart);

        TimelineExport.Print(m, new PrintOptions { Title = "خطة", PreviewInto = "#p" });
        var head = ExportJs.LastPrint!.Value.Pages.Split('\f')[0].Split('\n')[0].Split('\t');
        Assert.Equal(["خطة", m.Locale[TimelineText.PageOf], "1"], head[2..]);

        m.SetLocale(TimelineLocale.English);
        TimelineExport.Png(m, new PngOptions { Download = false });
        Assert.False(ExportJs.LastPngWords!.Value.Rtl);
        TimelineExport.Print(m, new PrintOptions { Title = "A\tplan", PreviewInto = "#p" });
        head = ExportJs.LastPrint!.Value.Pages.Split('\f')[0].Split('\n')[0].Split('\t');
        Assert.Equal(["A plan", "Page {0} of {1}", "0"], head[2..]);
    }
}
