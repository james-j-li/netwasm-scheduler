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
}
