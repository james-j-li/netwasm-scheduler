using Scheduling.Timeline;

namespace Scheduling.Export;

/// <summary>0.7.0 part 2: a paper size for <see cref="PrintOptions.Paper"/>.</summary>
public enum PaperSize
{
    A4,
    A3,
    Letter,
    Legal,
}

/// <summary>0.7.0 part 2: which way up the paper is.</summary>
public enum PageOrientation
{
    Landscape,
    Portrait,
}

/// <summary>0.7.0 part 2: how <see cref="TimelineExport.Png"/> draws.</summary>
public sealed class PngOptions
{
    /// <summary>Device pixels per CSS pixel: 1, or 2 (the default) for a sharp picture on a high-density screen or in a document.</summary>
    public double Scale { get; init; } = 2;

    /// <summary>The time to draw; null takes the project's first and last days (or, with <see cref="VisibleOnly"/>, the time on screen).</summary>
    public DateTime? From { get; init; }

    /// <summary>See <see cref="From"/>.</summary>
    public DateTime? To { get; init; }

    /// <summary>Draw only the time on screen (all rows still). Default false.</summary>
    public bool VisibleOnly { get; init; }

    /// <summary>
    /// The largest side of one PNG, in device pixels (default 4,096): a bigger picture comes as tiles, left to right and then
    /// down, each a file of its own ("plan-1.png", "plan-2.png", ...).
    /// </summary>
    public int MaxTile { get; init; } = 4096;

    /// <summary>The most device pixels in all (default 40 million): past it the scale is lowered to fit.</summary>
    public long MaxPixels { get; init; } = 40_000_000;

    /// <summary>The file name without ".png". Default "timeline".</summary>
    public string FileName { get; init; } = "timeline";

    /// <summary>Have the browser download each PNG (after <see cref="TimelineOptions.OnExport"/>). Default true.</summary>
    public bool Download { get; init; } = true;

    /// <summary>A CSS selector of an element to show the pictures in as well (its content is replaced), or null.</summary>
    public string? PreviewInto { get; init; }
}

/// <summary>0.7.0 part 2: how <see cref="TimelineExport.Print"/> lays the chart out on paper.</summary>
public sealed class PrintOptions
{
    public PaperSize Paper { get; init; } = PaperSize.A4;

    public PageOrientation Orientation { get; init; } = PageOrientation.Landscape;

    /// <summary>The chart's time is spread over this many pages side by side (1 to 20); rows run on to more pages below.</summary>
    public int PagesWide { get; init; } = 1;

    /// <summary>The title at the top of every page; null: the timeline's locale's word ("Schedule").</summary>
    public string? Title { get; init; }

    /// <summary>The date at the top right of every page; null: today.</summary>
    public string? Date { get; init; }

    /// <summary>The time to print; null takes the project's first and last days.</summary>
    public DateTime? From { get; init; }

    /// <summary>See <see cref="From"/>.</summary>
    public DateTime? To { get; init; }

    /// <summary>Rows at this share of their height on screen (default 0.8), so that more fit a page.</summary>
    public double RowScale { get; init; } = 0.8;

    /// <summary>
    /// A CSS selector of an element to show the pages in, on screen, instead of printing (a preview); null prints.
    /// </summary>
    public string? PreviewInto { get; init; }

    /// <summary>The name <see cref="TimelineOptions.OnExport"/> is told (a PDF saved from the print dialog takes the page title).</summary>
    public string FileName { get; init; } = "timeline.pdf";
}

/// <summary>0.7.0 part 2: one printed page: which time and which rows it shows.</summary>
public sealed class PrintPage(int number, int column, ChartWindow window)
{
    /// <summary>From 1.</summary>
    public int Number { get; } = number;

    /// <summary>Which of the pages side by side (from 0).</summary>
    public int Column { get; } = column;

    public ChartWindow Window { get; } = window;
}

/// <summary>0.7.0 part 2: the pages <see cref="TimelineExport.Print"/> prints, in CSS pixels (96 a inch).</summary>
public sealed class PrintLayout(string pageCss, int pageWidth, int pageHeight, int contentWidth, int contentHeight, int chartHeight, IReadOnlyList<PrintPage> pages)
{
    /// <summary>The @page size ("A4 landscape").</summary>
    public string PageCss { get; } = pageCss;

    public int PageWidth { get; } = pageWidth;

    public int PageHeight { get; } = pageHeight;

    /// <summary>Inside the 10 mm margins.</summary>
    public int ContentWidth { get; } = contentWidth;

    public int ContentHeight { get; } = contentHeight;

    /// <summary>The chart's part of a page: the content less the title line and the footer.</summary>
    public int ChartHeight { get; } = chartHeight;

    /// <summary>Across, then down: for each band of rows, the pages side by side.</summary>
    public IReadOnlyList<PrintPage> Pages { get; } = pages;
}

public static partial class TimelineExport
{
    internal const int TitleBand = 30;
    internal const int FooterBand = 20;
    private const int PrintHeader = 40;

    /// <summary>The pages a print would have (also for a host's own preview or page count).</summary>
    public static PrintLayout PrintPages(TimelineModel timeline, PrintOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new PrintOptions();
        var paper = PaperOf(options.Paper, options.Orientation);
        var (pageW, pageH, contentW, contentH) = (paper.PageWidth, paper.PageHeight, paper.ContentWidth, paper.ContentHeight);
        var chartH = contentH - TitleBand - FooterBand;
        var names = Math.Min(180, contentW * 3 / 10);
        var (x0, x1) = Span(timeline, options.From, options.To, false);
        var wide = Math.Clamp(options.PagesWide, 1, 20);
        var bodyPerPage = contentW - names;
        var sx = bodyPerPage * wide / Math.Max(1, x1 - x0);
        var sy = Math.Clamp(options.RowScale, 0.3, 2);
        var room = chartH - PrintHeader;

        var pages = new List<PrintPage>();
        var rows = timeline.RowCount;
        var r0 = 0;
        do
        {
            var r1 = r0;
            var top = rows > 0 ? timeline.RowSpan(r0).Top : 0;
            while (r1 < rows)
            {
                var (t, h) = timeline.RowSpan(r1);
                if (r1 > r0 && (t + h - top) * sy > room)
                {
                    break;
                }

                r1++;
            }

            for (var c = 0; c < wide; c++)
            {
                var from = x0 + c * (x1 - x0) / wide;
                var to = x0 + (c + 1) * (x1 - x0) / wide;
                pages.Add(new PrintPage(pages.Count + 1, c, new ChartWindow(from, to, r0, r1, sx, sy, names, PrintHeader)));
            }

            r0 = r1;
        }
        while (r0 < rows);

        var css = paper.Css;
        return new PrintLayout(css, pageW, pageH, contentW, contentH, chartH, pages);
    }

    // 0.8.0 part 2: a sheet of paper in CSS pixels (96 a inch), inside 10 mm margins, and its @page size; for the calendar too.
    internal static (string Css, int PageWidth, int PageHeight, int ContentWidth, int ContentHeight) PaperOf(PaperSize size, PageOrientation orientation)
    {
        var (wMm, hMm) = size switch
        {
            PaperSize.A3 => (297.0, 420.0),
            PaperSize.Letter => (215.9, 279.4),
            PaperSize.Legal => (215.9, 355.6),
            _ => (210.0, 297.0),
        };
        if (orientation == PageOrientation.Landscape)
        {
            (wMm, hMm) = (hMm, wMm);
        }

        static int Px(double mm) => (int)Math.Floor(mm * 96 / 25.4);
        var css = (size switch { PaperSize.A3 => "A3", PaperSize.Letter => "letter", PaperSize.Legal => "legal", _ => "A4" })
            + (orientation == PageOrientation.Landscape ? " landscape" : " portrait");
        return (css, Px(wMm), Px(hMm), Px(wMm - 20), Px(hMm - 20));
    }

    // The body pixels of the time to draw: as asked, or the time on screen, or the project's first to last day.
    internal static (double X0, double X1) Span(TimelineModel m, DateTime? from, DateTime? to, bool visible)
    {
        DateTime a, b;
        if (visible && from is null && to is null)
        {
            (a, b) = m.VisibleTime;
        }
        else
        {
            var s = m.Schedule;
            var first = s.EventCount > 0 && s.FirstStart > DateTime.MinValue ? s.FirstStart : m.Origin;
            var last = s.EventCount > 0 && s.ProjectEnd > first ? s.ProjectEnd : first.AddDays(7);
            a = from ?? first.Date;
            b = to ?? (last.TimeOfDay == TimeSpan.Zero ? last : last.Date.AddDays(1));
        }

        if (b <= a)
        {
            b = a.AddDays(1);
        }

        return (Math.Floor(m.X(a)), Math.Ceiling(m.X(b)));
    }
}
