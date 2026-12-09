namespace Scheduling.TimeZones;

/// <summary>zones.mjs is not there in the tests: TimeZones takes TimeZoneInfo (the test host has zone data).</summary>
internal static class ZonesJs
{
    public static bool Known(string zone) => false;

    public static string Local() => "UTC";

    public static string Year(string zone, int year) => "0";
}
