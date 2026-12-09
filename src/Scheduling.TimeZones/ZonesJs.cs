using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.TimeZones;

/// <summary>The [JSImport] declarations for zones.mjs.</summary>
internal static partial class ZonesJs
{
    private const string Module = "zones";

    [JSImport("known", Module)]
    public static partial bool Known(string zone);

    [JSImport("local", Module)]
    public static partial string Local();

    [JSImport("year", Module)]
    public static partial string Year(string zone, int year);
}
