using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Gallery;

/// <summary>The [JSImport] declarations for gallery.interop.mjs.</summary>
internal static partial class GalleryJs
{
    private const string Module = "gallery.interop";

    [JSImport("search", Module)]
    public static partial string Search();

    /// <summary>Focuses the first element matching <paramref name="selector"/> once it has been rendered (next frame).</summary>
    [JSImport("focusSoon", Module)]
    public static partial void FocusSoon(string selector);

    /// <summary>
    /// Navigation between demos: plain clicks on links marked data-nav become history.pushState, and
    /// <paramref name="onRoute"/> hears the new location.search (also on Back and Forward).
    /// </summary>
    [JSImport("navStart", Module)]
    public static partial void NavStart(Action<string> onRoute);

    /// <summary>history.pushState to <paramref name="search"/> ("?demo=zoom"), and back to the top.</summary>
    [JSImport("navigate", Module)]
    public static partial void Navigate(string search);

    [JSImport("setTitle", Module)]
    public static partial void SetTitle(string title);

    [JSImport("copyText", Module)]
    public static partial void CopyText(string text);

    /// <summary>A preference from localStorage, or "".</summary>
    [JSImport("getPref", Module)]
    public static partial string GetPref(string key);

    [JSImport("setPref", Module)]
    public static partial void SetPref(string key, string value);

    /// <summary>0.7.0, the bench pages only: a callback's line onto window.__hooks; <paramref name="onRevert"/> becomes window.__revert.</summary>
    [JSImport("hookLog", Module)]
    public static partial void HookLog(string line);

    /// <summary>0.7.0 part 2: opens the file picker; <paramref name="done"/> gets the name and the text of the file picked.</summary>
    [JSImport("pickFile", Module)]
    public static partial void PickFile(string accept, Action<string, string> done);

    /// <summary>0.7.0 part 2: has the browser download <paramref name="text"/> as <paramref name="fileName"/>.</summary>
    [JSImport("download", Module)]
    public static partial void Download(string fileName, string mediaType, string text);

    [JSImport("benchStart", Module)]
    public static partial void BenchStart(Action onRevert);
}
