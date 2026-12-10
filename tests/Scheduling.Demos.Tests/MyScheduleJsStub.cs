// My schedule's [JSImport] declarations (src/Scheduling.MySchedule/MyJs.cs) as no-ops; local storage is a dictionary.
// Keep in step with MyJs.cs.
namespace Scheduling.MySchedule;

internal static class MyJs
{
    public static Dictionary<string, string> Storage { get; } = new();

    public static void StartTimer(string key, Action<string> tick)
    {
    }

    public static void StopTimer(string key)
    {
    }

    public static void Reveal(string key, string selector)
    {
    }

    public static void FocusIn(string key, string selector)
    {
    }

    public static string? StorageGet(string key) => Storage.TryGetValue(key, out var v) ? v : null;

    public static void StorageSet(string key, string value) => Storage[key] = value;
}
