// 0.7.0 part 2: Scheduling.Export's [JSImport] declarations (src/Scheduling.Export/ExportJs.cs) without a browser: what would be
// downloaded, drawn and printed is recorded. Keep in step with ExportJs.cs.
namespace Scheduling.Export;

internal static class ExportJs
{
    public static List<(string FileName, string MediaType, string Text)> Downloads { get; } = new();

    public static List<string> UrlDownloads { get; } = new();

    public static (int Width, int Height, double Scale, int Tile, string Ops, string Preview)? LastPng { get; private set; }

    /// <summary>0.9.1: the direction and the alternative text the last picture was drawn with.</summary>
    public static (bool Rtl, string Alt, string AltPart)? LastPngWords { get; private set; }

    public static (string PageCss, int Width, int Height, int ChartHeight, string Title, string Date, string Pages, string Preview)? LastPrint { get; private set; }

    public static void Download(string fileName, string mediaType, string text) => Downloads.Add((fileName, mediaType, text));

    public static void DownloadUrl(string fileName, string dataUrl) => UrlDownloads.Add(fileName);

    /// <summary>Answers at once with one "data:" URL per tile, as the page would.</summary>
    public static void DrawPng(int key, int width, int height, double scale, int tile, string ops, string preview, Action<int, int, string> done, bool rtl, string alt, string altPart)
    {
        LastPng = (width, height, scale, tile, ops, preview);
        LastPngWords = (rtl, alt, altPart);
        var count = (int)Math.Ceiling(width / (double)tile) * (int)Math.Ceiling(height / (double)tile);
        for (var i = 0; i < count; i++)
        {
            done(i, count, "data:image/png;base64,AAAA");
        }
    }

    public static void Print(int key, string pageCss, int contentWidth, int contentHeight, int chartHeight, string title, string date, string pages, string preview) =>
        LastPrint = (pageCss, contentWidth, contentHeight, chartHeight, title, date, pages, preview);
}
