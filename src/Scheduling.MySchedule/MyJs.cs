using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.MySchedule;

/// <summary>0.9.0: the [JSImport] declarations for myschedule.mjs.</summary>
internal static partial class MyJs
{
    private const string Module = "myschedule";

    /// <summary>Calls <paramref name="tick"/> at each whole minute while the page is shown ("minute"), and at once when it is shown again ("shown").</summary>
    [JSImport("startTimer", Module)]
    public static partial void StartTimer(string key, Action<string> tick);

    [JSImport("stopTimer", Module)]
    public static partial void StopTimer(string key);

    /// <summary>Sideways swipes on the week strip and the month: "swipe:next:week", "swipe:prev:month".</summary>
    [JSImport("attach", Module)]
    public static partial void Attach(JSObject root, string key, Action<string> send);

    [JSImport("detach", Module)]
    public static partial void Detach(string key);

    /// <summary>Scrolls the body so that the element is in view.</summary>
    [JSImport("reveal", Module)]
    public static partial void Reveal(string key, string selector);

    [JSImport("focusIn", Module)]
    public static partial void FocusIn(string key, string selector);

    [JSImport("storageGet", Module)]
    public static partial string? StorageGet(string key);

    [JSImport("storageSet", Module)]
    public static partial void StorageSet(string key, string value);
}
