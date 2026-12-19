using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Timeline;

/// <summary>The [JSImport] declarations for timeline.mjs.</summary>
internal static partial class TimelineJs
{
    private const string Module = "timeline";

    /// <summary>whether there is a page: false in a publish-time prerender (Node) or a server render.</summary>
    [JSImport("pageAvailable", Module)]
    public static partial bool PageAvailable();

    /// <summary>
    /// Starts reporting the viewport's scroll position ("left,top,width,height") and lets bars in
    /// <paramref name="body"/> be dragged ("id,move|resize|start,dx,dy" on drop) or clicked (the id).
    /// Everything else arrives as a command (<see cref="TimelineModel.Command"/>).
    /// </summary>
    [JSImport("attach", Module)]
    public static partial void Attach(
        JSObject viewport,
        JSObject body,
        Action<string> onScroll,
        Action<string> onDrop,
        Action<string> onSelect,
        Action<string> onCommand);

    /// <summary>Creates the Weeks-zoom canvas inside <paramref name="host"/>, kept over the visible body.</summary>
    [JSImport("overviewAttach", Module)]
    public static partial void OverviewAttach(JSObject host, int labelWidth, int headerHeight);

    /// <summary>The bars to draw: x, y, width, flags, id for each; empty hides the canvas.</summary>
    [JSImport("overviewSet", Module)]
    public static partial void OverviewSet(string key, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] rects);

    /// <summary>
    /// Gives timeline.mjs the layer it owns inside the body (the drag ghost, the hover card, the drag
    /// time) and the axis origin, "yyyy-MM-dd", to tell times from pixels.
    /// </summary>
    [JSImport("fxAttach", Module)]
    public static partial void FxAttach(JSObject layer, string origin);

    /// <summary>Rows glide to new places (a sort, a fold): before (true) notes where each row on screen is, after (false) moves them from there.</summary>
    [JSImport("flipRows", Module)]
    public static partial void FlipRows(string key, bool before);

    /// <summary>Notes where the bars on screen are, before an edit.</summary>
    [JSImport("flipBefore", Module)]
    public static partial void FlipBefore(string key);

    /// <summary>After the edit has rendered: each bar glides from where it was noted to where it is.</summary>
    [JSImport("flipAfter", Module)]
    public static partial void FlipAfter(string key, string kind, int focus);

    /// <summary>A short-lived class on the timeline for an effect: "zoom" or "critical".</summary>
    [JSImport("fxClass", Module)]
    public static partial void Fx(string key, string kind);

    /// <summary>A ring that pulses out of the event's bar, once it is on screen.</summary>
    [JSImport("pulse", Module)]
    public static partial void Pulse(string key, int id);

    /// <summary>The bar shakes: an edit of it was refused.</summary>
    [JSImport("shake", Module)]
    public static partial void Shake(string key, int id);

    /// <summary>
    /// A text box over the bar, holding <paramref name="name"/>: Enter sends "rename:id:new name" as a
    /// command, Escape closes it.
    /// </summary>
    [JSImport("renameStart", Module)]
    public static partial void RenameStart(string key, int id, string name);

    /// <summary>"left,top,width,height" of the bar in client pixels, or "" when it is not rendered.</summary>
    [JSImport("barRect", Module)]
    public static partial string BarRect(string key, int id);

    /// <summary>
    /// For a link being drawn from the handle (0.9.3: not keyed: only ever called inside the "linkstart" command, which comes
    /// from the attached timeline's own handle, so it is for that one): "loop ids|linked ids" (comma-separated), the events a link
    /// may not reach because it would close a loop, and those already linked.
    /// </summary>
    [JSImport("linkTargets", Module)]
    public static partial void LinkTargets(string targets);

    /// <summary>"x,y" in client pixels of a point in body pixels (0.9.3: not keyed: only inside a key command, Enter on a line, of the attached timeline).</summary>
    [JSImport("clientPoint", Module)]
    public static partial string ClientPoint(double x, double y);

    /// <summary>The browser's wall-clock time now, as milliseconds since 1970-01-01 00:00 in local time.</summary>
    [JSImport("localNow", Module)]
    public static partial double LocalNowMs();

    /// <summary>0.7.0 part 2: the browser's offset from UTC in minutes at <paramref name="utcMs"/> (ms since 1970, UTC).</summary>
    [JSImport("localOffset", Module)]
    public static partial double LocalOffset(double utcMs);

    /// <summary>Sends <paramref name="command"/> back (to <see cref="TimelineModel.Command"/>) once the next frame is painted.</summary>
    [JSImport("afterPaint", Module)]
    public static partial void AfterPaint(string key, string command);

    /// <summary>
    /// Glides over <paramref name="ms"/> to <paramref name="scale"/> px an hour with <paramref name="leftHours"/>
    /// hours after the origin at the left edge: each frame sends "glide:&lt;scale&gt;:&lt;left hours&gt;" (one
    /// step, the last, under reduced motion).
    /// </summary>
    [JSImport("glide", Module)]
    public static partial void Glide(string key, double scale, double leftHours, int ms);

    /// <summary>Gives timeline.mjs the minimap's host element: it builds the canvas and the frame inside.</summary>
    [JSImport("minimapAttach", Module)]
    public static partial void MinimapAttach(JSObject host);

    /// <summary>
    /// The minimap's picture: per bucket two numbers (events running, of them over-booked), the axis length,
    /// now and the project end in hours from the origin (now -1: none), and the ranges (start, end, tone).
    /// </summary>
    [JSImport("minimapSet", Module)]
    public static partial void MinimapSet(
        string key,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] density,
        double axisHours,
        double nowHours,
        double endHours,
        [JSMarshalAs<JSType.Array<JSType.Number>>] double[] ranges);

    /// <summary>Gives timeline.mjs the summary row's strip and the histograms' layer (over the body): it builds a canvas in each.</summary>
    [JSImport("auxAttach", Module)]
    public static partial void AuxAttach(JSObject summary, JSObject histograms);

    /// <summary>The summary row's cells: x, width (body pixels) and value each; <paramref name="hours"/> 1 when the values are hours.</summary>
    [JSImport("summarySet", Module)]
    public static partial void SummarySet(string key, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] cells, int hours);

    /// <summary>The histograms on screen: per row top, height, bucket count, then x, width, booked and available hours per bucket.</summary>
    [JSImport("histogramSet", Module)]
    public static partial void HistogramSet(string key, [JSMarshalAs<JSType.Array<JSType.Number>>] double[] strips);

    /// <summary>
    /// 0.7.0: while a bar with an area is dragged, tint "x,y,w,h;..." (body px) and dim the rest of x0..x1 by height. 0.9.3: not
    /// keyed: only ever called inside the "area:id" command that the attached timeline's own drag sends.
    /// </summary>
    [JSImport("areaShow", Module)]
    public static partial void AreaShow(string rects, double x0, double x1, double height);

    /// <summary>0.7.0: the callbacks' answer to timeline.mjs: "ok" or "no" (a range being drawn may be, or not), "clear" (the drawn range goes), "vr" (the scale changed).</summary>
    [JSImport("hookSay", Module)]
    public static partial void HookSay(string key, string what);

    [JSImport("scrollTo", Module)]
    public static partial void ScrollTo(string key, double left, double top, bool smooth);

    /// <summary>0.9.2: lets go of the timeline whose viewport has <c>data-tl</c> <paramref name="key"/> (not whichever is attached).</summary>
    [JSImport("detach", Module)]
    public static partial void Detach(string key);

    [JSImport("scrollToLeft", Module)]
    public static partial void ScrollToLeft(string key, double left);

    [JSImport("search", Module)]
    public static partial string Search();

    [JSImport("mark", Module)]
    public static partial void Mark(string name);

    [JSImport("report", Module)]
    public static partial void Report(string json);
}
