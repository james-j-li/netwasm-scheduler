using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Web.Timeline;

/// <summary>The [JSImport] declarations for timeline.mjs.</summary>
internal static partial class TimelineJs
{
    private const string Module = "timeline";

    /// <summary>
    /// Starts reporting the viewport's scroll position ("left,top,width,height") and lets bars in
    /// <paramref name="body"/> be dragged ("id,move|resize,dx,dy" on drop) or clicked (the id). Keyboard
    /// commands arrive as "undo" and "redo".
    /// </summary>
    [JSImport("attach", Module)]
    public static partial void Attach(
        JSObject viewport,
        JSObject body,
        Action<string> onScroll,
        Action<string> onDrop,
        Action<string> onSelect,
        Action<string> onCommand);

    [JSImport("detach", Module)]
    public static partial void Detach();

    [JSImport("scrollToLeft", Module)]
    public static partial void ScrollToLeft(double left);

    [JSImport("search", Module)]
    public static partial string Search();

    [JSImport("mark", Module)]
    public static partial void Mark(string name);

    [JSImport("report", Module)]
    public static partial void Report(string json);
}
