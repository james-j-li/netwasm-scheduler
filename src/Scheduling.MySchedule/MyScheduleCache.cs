namespace Scheduling.MySchedule;

/// <summary>0.9.0: two <see cref="IMyScheduleCache"/>s: the browser's local storage, and memory (for tests, or one visit).</summary>
public static class MyScheduleCache
{
    /// <summary>The browser's local storage (keys start with <paramref name="prefix"/>). Blocked or full storage keeps nothing, quietly.</summary>
    public static IMyScheduleCache LocalStorage(string prefix = "") => new Local(prefix);

    /// <summary>A dictionary: kept while the app runs.</summary>
    public static IMyScheduleCache Memory() => new InMemory();

    private sealed class Local(string prefix) : IMyScheduleCache
    {
        public string? Get(string key) => MyJs.StorageGet(prefix + key);

        public void Set(string key, string value) => MyJs.StorageSet(prefix + key, value);
    }

    private sealed class InMemory : IMyScheduleCache
    {
        private readonly Dictionary<string, string> _values = new();

        public string? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

        public void Set(string key, string value) => _values[key] = value;
    }
}
