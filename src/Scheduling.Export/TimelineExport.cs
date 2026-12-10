using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Export;

/// <summary>
/// 0.7.0 part 2: files out of a timeline. <see cref="EventsCsv"/> and <see cref="RowsCsv"/> write CSV, <see cref="Save"/> hands
/// any text file to <see cref="TimelineOptions.OnExport"/> and then to the browser, <see cref="Png"/> draws the chart into
/// PNG files, and <see cref="Print"/> lays it out on pages for the print dialog (and so for a PDF).
/// </summary>
public static partial class TimelineExport
{
    /// <summary>
    /// Tells <see cref="TimelineOptions.OnExport"/> about a text file and, unless it handled it, has the browser download it.
    /// Returns whether the browser was asked to download it.
    /// </summary>
    public static bool Save(TimelineModel timeline, ExportKind kind, string fileName, string mediaType, string text)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        var args = new ExportArgs(timeline, kind, fileName, mediaType, text, null);
        timeline.Options.OnExport?.Invoke(args);
        if (args.Handled)
        {
            return false;
        }

        ExportJs.Download(fileName, mediaType, text);
        return true;
    }

    /// <summary>Saves CSV text (from <see cref="EventsCsv"/> or <see cref="RowsCsv"/>) as <paramref name="fileName"/>.</summary>
    public static bool SaveCsv(TimelineModel timeline, string csv, string fileName = "timeline.csv") =>
        Save(timeline, ExportKind.Csv, fileName, CsvMediaType, csv);

    /// <summary>
    /// Draws the chart from the model (names column, time header, rows, days off and bars, in the theme's --tl-* colours) into
    /// PNG pictures: one, or tiles when it is bigger than <see cref="PngOptions.MaxTile"/>. Each goes to
    /// <see cref="TimelineOptions.OnExport"/> as a data: URL and then, unless handled, to the browser's downloads.
    /// </summary>
    public static void Png(TimelineModel timeline, PngOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new PngOptions();
        var window = PictureWindow(timeline, options);
        var width = window.Width;
        var height = Chart.HeightOf(timeline, window);
        var scale = Math.Clamp(options.Scale, 0.25, 4);
        if ((double)width * height * scale * scale > options.MaxPixels)
        {
            scale = Math.Max(0.25, Math.Sqrt(options.MaxPixels / ((double)width * height)));
        }

        var tile = Math.Max(256, (int)Math.Floor(Math.Max(256, options.MaxTile) / scale));
        var ops = Chart.Draw(timeline, window);
        var name = options.FileName;
        ExportJs.DrawPng(timeline.InstanceKey, width, height, scale, tile, ops, options.PreviewInto ?? "", (index, count, dataUrl) =>
        {
            var file = count == 1 ? name + ".png" : name + "-" + TimeText.Int(index + 1) + ".png";
            var args = new ExportArgs(timeline, ExportKind.Png, file, "image/png", null, dataUrl);
            timeline.Options.OnExport?.Invoke(args);
            if (!args.Handled && options.Download)
            {
                ExportJs.DownloadUrl(file, dataUrl);
            }
        }, timeline.IsRtl, timeline.Locale[TimelineText.ChartPicture], timeline.Locale[TimelineText.ChartPicturePart]);
    }

    /// <summary>The size of the picture <see cref="Png"/> draws, in CSS pixels (times <see cref="PngOptions.Scale"/> in pixels).</summary>
    public static (int Width, int Height) PictureSize(TimelineModel timeline, PngOptions? options = null)
    {
        var window = PictureWindow(timeline, options);
        return (window.Width, Chart.HeightOf(timeline, window));
    }

    /// <summary>The stretch of chart <see cref="Png"/> draws: every row as shown, at the timeline's zoom.</summary>
    public static ChartWindow PictureWindow(TimelineModel timeline, PngOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new PngOptions();
        var (x0, x1) = Span(timeline, options.From, options.To, options.VisibleOnly);
        var names = Math.Clamp(timeline.GridWidth.Peek(), 120, 320);
        return new ChartWindow(x0, x1, 0, timeline.RowCount, 1, 1, names, 44);
    }

    /// <summary>
    /// Lays the chart out on pages (<see cref="PrintPages"/>: the paper and orientation asked for, the time over
    /// <see cref="PrintOptions.PagesWide"/> pages side by side, the header and the names column on every page, the title and
    /// date at the top and "Page n of m" at the foot), in light colours whatever the theme, and opens the browser's print
    /// dialog, which prints it or saves it as a PDF; the rest of the page is hidden from the print. With
    /// <see cref="PrintOptions.PreviewInto"/> the pages are shown there instead. <see cref="TimelineOptions.OnExport"/> is
    /// told first (<see cref="ExportKind.Print"/>), and may take it over.
    /// </summary>
    public static PrintLayout Print(TimelineModel timeline, PrintOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new PrintOptions();
        var layout = PrintPages(timeline, options);
        if (options.PreviewInto is null)
        {
            var args = new ExportArgs(timeline, ExportKind.Print, options.FileName, "application/pdf", null, null);
            timeline.Options.OnExport?.Invoke(args);
            if (args.Handled)
            {
                return layout;
            }
        }

        var title = (options.Title ?? timeline.Locale[TimelineText.PrintTitle]).Replace('\t', ' ').Replace('\n', ' ');
        var sb = new StringBuilder();
        foreach (var page in layout.Pages)
        {
            if (sb.Length > 0)
            {
                sb.Append('\f');
            }

            // 0.9.1: the page's title, its words and its direction from the model as it is now (as a calendar's page has them).
            sb.Append(TimeText.Int(page.Window.Width)).Append('\t').Append(TimeText.Int(Chart.HeightOf(timeline, page.Window)))
                .Append('\t').Append(title).Append('\t').Append(timeline.Locale[TimelineText.PageOf]).Append('\t').Append(timeline.IsRtl ? '1' : '0').Append('\n');
            sb.Append(Chart.Draw(timeline, page.Window));
        }

        var date = options.Date ?? timeline.Locale.LongDay(TimelineModel.LocalNow()) + " " + TimeText.Int(TimelineModel.LocalNow().Year);
        ExportJs.Print(timeline.InstanceKey, layout.PageCss, layout.ContentWidth, layout.ContentHeight, layout.ChartHeight, title, date, sb.ToString(), options.PreviewInto ?? "");
        return layout;
    }
}
