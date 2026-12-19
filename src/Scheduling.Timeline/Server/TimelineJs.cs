namespace Scheduling.Timeline;

/// <summary>
/// 0.10.0: the server build's twin of TimelineJs.cs (net10.0, docs/server-rendering.md). A server render has no page, as a
/// publish-time prerender has none: timeline.mjs's exports do nothing there, and so does every call here. Only the clock
/// answers, from the server's own (a render's "now" waits for the page anyway: TimelineOptions.InitialViewport). The calls
/// that take a page's elements (attach and the canvases' hosts) are not here: the view makes them only in the browser build.
/// Keep in step with TimelineJs.cs (and tests/Scheduling.Demos.Tests/TimelineJsStub.cs).
/// </summary>
internal static class TimelineJs
{
    public static bool PageAvailable() => false;

    public static void OverviewSet(string key, double[] rects) { }

    public static void FlipRows(string key, bool before) { }

    public static void FlipBefore(string key) { }

    public static void FlipAfter(string key, string kind, int focus) { }

    public static void Fx(string key, string kind) { }

    public static void Pulse(string key, int id) { }

    public static void Shake(string key, int id) { }

    public static void RenameStart(string key, int id, string name) { }

    public static string BarRect(string key, int id) => "";

    public static void LinkTargets(string targets) { }

    public static string ClientPoint(double x, double y) => "0,0";

    public static double LocalNowMs() => Math.Floor((DateTime.Now - new DateTime(1970, 1, 1)).TotalMilliseconds);

    public static double LocalOffset(double utcMs) => TimeZoneInfo.Local.GetUtcOffset(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(utcMs)).TotalMinutes;

    public static void AfterPaint(string key, string command) { }

    public static void Glide(string key, double scale, double leftHours, int ms) { }

    public static void MinimapSet(string key, double[] density, double axisHours, double nowHours, double endHours, double[] ranges) { }

    public static void SummarySet(string key, double[] cells, int hours) { }

    public static void HistogramSet(string key, double[] strips) { }

    public static void AreaShow(string rects, double x0, double x1, double height) { }

    public static void HookSay(string key, string what) { }

    public static void ScrollTo(string key, double left, double top, bool smooth) { }

    public static void Detach(string key) { }

    public static void ScrollToLeft(string key, double left) { }

    public static string Search() => "";

    public static void Mark(string name) { }

    public static void Report(string json) { }
}
