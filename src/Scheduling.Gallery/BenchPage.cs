using NetWasm.UI;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Gallery;

/// <summary>
/// 0.7.0: pages for bench/timeline.mjs only (<c>?bench=callbacks&amp;resources=1000&amp;events=20</c>): a big schedule with
/// every callback set, each call logged to <c>window.__hooks</c>; <c>?bench=timeline</c> sets none. <c>&amp;hidden=1</c> on
/// either hides the weekend and folds the hours to 07-19 (HiddenDays, VisibleHours) and limits the axis to its second to
/// ninth weeks (ValidRange). They live here, not in the performance demo, so that
/// the demo's download carries none of the callbacks' code (it sets none of them).
/// </summary>
internal static class BenchPage
{
    /// <summary>?bench=… : the page's name, or null.</summary>
    public static string? Param(string search) => Word(search, "bench") is { Length: > 0 } w ? w : null;

    public static Node Build(string name, string search)
    {
        var resources = Math.Clamp(Number(search, "resources", 1000), 1, 5000);
        var perResource = Math.Clamp(Number(search, "events", 20), 1, 200);
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddHours(8);
        var schedule = DemoProject.Create(resources, perResource, shifts: true, start: monday);
        var hidden = Number(search, "hidden", 0) == 1;
        var options = name == "timeline" ? new TimelineOptions { ColourOf = e => e.Id % 4, Now = TimelineModel.LocalNow } : Callbacks();
        var model = new TimelineModel(schedule, hidden ? Folded(options, monday) : options);
        GalleryJs.SetTitle("Bench: " + name);
        return Div(
            Class("gallery"),
            Div(Class("g-box"), Style("height:calc(100vh - 2rem);max-height:none"), new TimelineView(model).Render()),
            P(Id("bench-status"), Style("margin:0;height:1.5rem;overflow:hidden;font-size:0.8rem"), Text(() => model.LastAction.Value)));
    }

    private static void Log(string line) => GalleryJs.HookLog(line);

    // The page's options with the weekend hidden, 07-19 shown and the axis kept to weeks 2 to 9.
    private static TimelineOptions Folded(TimelineOptions o, DateTime start) => new()
    {
        ColourOf = o.ColourOf,
        Now = o.Now,
        OnEventClick = o.OnEventClick,
        OnEventDoubleClick = o.OnEventDoubleClick,
        OnEventHover = o.OnEventHover,
        OnDateClick = o.OnDateClick,
        SelectMode = o.SelectMode,
        CanSelect = o.CanSelect,
        OnSelect = o.OnSelect,
        OnUnselect = o.OnUnselect,
        OnDragStart = o.OnDragStart,
        OnDragMove = o.OnDragMove,
        OnDragEnd = o.OnDragEnd,
        OnResizeStart = o.OnResizeStart,
        OnResizeMove = o.OnResizeMove,
        OnResizeEnd = o.OnResizeEnd,
        OnSelectionChanged = o.OnSelectionChanged,
        OnVisibleRangeChanged = o.OnVisibleRangeChanged,
        OnResourceAdded = o.OnResourceAdded,
        OnResourceChanged = o.OnResourceChanged,
        OnResourceRemoved = o.OnResourceRemoved,
        HiddenDays = new[] { DayOfWeek.Saturday, DayOfWeek.Sunday },
        VisibleHours = new HourRange(7, 19),
        ValidRange = new TimeWindow { Start = start.Date.AddDays(7), End = start.Date.AddDays(63) },
    };

    private static string When(DateTime t) => TimeText.Date(t) + " " + TimeText.Clock(t);

    // Minutes since 2000, for comparing times in the bench.
    private static string Min(DateTime t) => TimeText.Int((int)(t - new DateTime(2000, 1, 1)).TotalMinutes);

    private static string Drag(string what, DragArgs a) =>
        what + " " + TimeText.Int(a.EventId) + " " + a.Edge + (a.Touch ? " touch" : "") + (a.Keyboard ? " keys" : "")
        + " old " + When(a.OldStart) + " " + TimeText.Num(a.OldWork.TotalHours) + "h r" + TimeText.Int(a.OldResourceId)
        + " now " + When(a.Start) + " " + TimeText.Num(a.Work.TotalHours) + "h r" + TimeText.Int(a.ResourceId)
        + " m" + Min(a.Start)
        + (what.EndsWith("end", StringComparison.Ordinal) ? (a.Committed ? " committed" : " not committed") : "");

    // Every callback of 0.7.0, logged. OnDragEnd keeps the last committed drag for window.__revert (via the hook log's "revert" reply).
    private static TimelineOptions Callbacks() => new()
    {
        ColourOf = e => e.Id % 4,
        Now = TimelineModel.LocalNow,
        OnEventClick = a => Log("click " + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnEventDoubleClick = a => Log("dblclick " + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnEventHover = a => Log((a.Entered ? "hover " : "leave ") + TimeText.Int(a.EventId) + (a.Touch ? " touch" : "")),
        OnDateClick = a => Log("date r" + TimeText.Int(a.ResourceId) + " " + When(a.SnappedTime) + (a.IsWorkingTime ? " working" : " off") + (a.Touch ? " touch" : "")),
        SelectMode = SelectMode.Report,
        CanSelect = a => true,
        OnSelect = a => Log("select r" + TimeText.Int(a.ResourceId) + " " + When(a.Start) + " " + When(a.End) + (a.Touch ? " touch" : "")),
        OnUnselect = a => Log("unselect"),
        OnDragStart = a => Log(Drag("start", a)),
        OnDragMove = a => Log(Drag("move", a)),
        OnDragEnd = a =>
        {
            Log(Drag("end", a));
            _last = a;
        },
        OnResizeStart = a => Log(Drag("rstart", a)),
        OnResizeMove = a => Log(Drag("rmove", a)),
        OnResizeEnd = a =>
        {
            Log(Drag("rend", a));
            _last = a;
        },
        OnSelectionChanged = a => Log("selection " + TimeText.Int(a.EventIds.Count) + (a.PrimaryId is int p ? " p" + TimeText.Int(p) : "") + (a.Touch ? " touch" : "")),
        OnVisibleRangeChanged = a => Log("range " + When(a.Start) + " " + When(a.End) + " " + (a.Preset ?? "custom") + (a.Touch ? " touch" : "")),
        OnResourceAdded = a => Log("resource+ " + a.Resource.Name),
        OnResourceChanged = a => Log("resource~ " + a.Resource.Name),
        OnResourceRemoved = a => Log("resource- " + a.Resource.Name),
    };

    private static DragArgs? _last;

    /// <summary>window.__revert(): the last drag's Revert(), answered into the log.</summary>
    public static void Revert() => Log("revert " + (_last?.Revert() == true ? "yes" : "no"));

    private static string? Word(string search, string name)
    {
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            if (kv.Length == 2 && kv[0] == name)
            {
                return kv[1];
            }
        }

        return null;
    }

    private static int Number(string search, string name, int fallback) => Word(search, name) is { } w && TimeText.TryInt(w, out var v) ? v : fallback;
}
