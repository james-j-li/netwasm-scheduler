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

    [JSImport("report", Module)]
    public static partial void Report(string json);
}
