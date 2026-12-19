// The timeline's [JSImport] declarations (src/Scheduling.Timeline/TimelineJs.cs) as no-ops, so that
// TimelineModel runs without a browser. Only the calls the model makes are here: the view's (attach and
// the canvases, which take JSObjects) are left out with TimelineView.cs. Keep in step with TimelineJs.cs.
// The reactive runtime is single-threaded, and the stub's answers (LastHookSay) are shared: one test at a time.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Scheduling.Timeline;

internal static class TimelineJs
{
    public static void OverviewSet(string key, double[] rects) { }
    public static void FlipRows(string key, bool before) { }
    public static void FlipBefore(string key) { }
    public static void FlipAfter(string key, string kind, int focus) { }
    public static void Fx(string key, string kind) { }
    public static void Pulse(string key, int id) { }
    public static void Shake(string key, int id) { }
    public static void RenameStart(string key, int id, string name) { }
    public static string BarRect(string key, int id) => "0,0,100,24";
    public static void LinkTargets(string targets) { }
    public static string ClientPoint(double x, double y) => "0,0";
    public static double LocalNowMs() => 1.8e12;
    public static double LocalOffset(double utcMs) => 60;
    public static void AfterPaint(string key, string command) { }
    public static void Glide(string key, double scale, double leftHours, int ms) { }
    public static void MinimapSet(string key, double[] density, double axisHours, double nowHours, double endHours, double[] ranges) { }
    public static void SummarySet(string key, double[] cells, int hours) => LastSummaryKey = key;
    public static string LastSummaryKey = "";
    public static void HistogramSet(string key, double[] strips) { }
    public static void ScrollTo(string key, double left, double top, bool smooth)
    {
        ScrollTos++;
        LastScrollTo = left;
    }

    // 0.8.0 part 2: the scrolls asked for (CalendarModel.Sync's tests play the browser: they report the scroll back).
    public static int ScrollTos;
    public static double LastScrollTo;
    public static void Detach(string key) { }
    public static void ScrollToLeft(string key, double left) => LastScrollLeft = left;

    public static double LastScrollLeft;
    public static string Search() => "";
    public static void Mark(string name) { }
    public static void Report(string json) { }
    public static void AreaShow(string rects, double x0, double x1, double height) => LastArea = rects;

    public static string LastArea = "";

    public static void HookSay(string key, string what) => LastHookSay = what;
    public static string LastHookSay = "";
}

internal static class PackageVersion
{
    public const string Value = "test";
}
