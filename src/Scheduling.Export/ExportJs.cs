using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Export;

/// <summary>The [JSImport] declarations for export.mjs.</summary>
internal static partial class ExportJs
{
    private const string Module = "export";

    /// <summary>Has the browser download <paramref name="text"/> as <paramref name="fileName"/>.</summary>
    [JSImport("download", Module)]
    public static partial void Download(string fileName, string mediaType, string text);

    /// <summary>Has the browser download a data: URL as <paramref name="fileName"/>.</summary>
    [JSImport("downloadUrl", Module)]
    public static partial void DownloadUrl(string fileName, string dataUrl);

    /// <summary>
    /// Draws <paramref name="ops"/> (Chart's operations, in CSS pixels) for timeline <paramref name="key"/> in its theme's
    /// colours, at <paramref name="scale"/>, in tiles of <paramref name="tile"/> CSS pixels; <paramref name="done"/> gets each
    /// tile's index, the count and its PNG as a data: URL. With a <paramref name="preview"/> selector, the tiles also show there.
    /// 0.9.1: the direction and the alternative text come from the model as it is now (<paramref name="rtl"/>,
    /// <paramref name="alt"/>, <paramref name="altPart"/>), not from the page, which may not have caught up with a SetLocale yet.
    /// </summary>
    [JSImport("drawPng", Module)]
    public static partial void DrawPng(int key, int width, int height, double scale, int tile, string ops, string preview, Action<int, int, string> done, bool rtl, string alt, string altPart);

    /// <summary>
    /// Builds the print layout (pages of "width\theight\n" + operations, split by form feeds) in light colours, then prints it,
    /// or shows it in <paramref name="preview"/>.
    /// </summary>
    [JSImport("print", Module)]
    public static partial void Print(int key, string pageCss, int contentWidth, int contentHeight, int chartHeight, string title, string date, string pages, string preview);
}
