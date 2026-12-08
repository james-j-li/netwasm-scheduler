using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Web;

/// <summary>The [JSImport] declarations for app.interop.mjs.</summary>
internal static partial class AppJs
{
    private const string Module = "app.interop";

    [JSImport("search", Module)]
    public static partial string Search();

    [JSImport("mark", Module)]
    public static partial void Mark(string name);

    /// <summary>Focuses the first element matching <paramref name="selector"/> once it has been rendered (next frame).</summary>
    [JSImport("focusSoon", Module)]
    public static partial void FocusSoon(string selector);

    [JSImport("report", Module)]
    public static partial void Report(string json);

    /// <summary>
    /// The feature demos' navigation: plain clicks on links marked data-nav become history.pushState, and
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
}
