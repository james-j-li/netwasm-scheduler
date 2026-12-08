using System;

namespace Scheduling;

/// <summary>
/// The few numbers and dates the engine writes (names, messages), padded by hand: format strings such as
/// "yyyy-MM-dd" or "000" bring the culture-aware formatters into a WebAssembly download.
/// </summary>
internal static class Invariant
{
    /// <summary><paramref name="v"/> with leading zeros to <paramref name="width"/> digits ("007").</summary>
    public static string Pad(int v, int width) => v.ToString().PadLeft(width, '0');

    /// <summary>"2026-12-14 09:30", or without the time.</summary>
    public static string Date(DateTime t, bool time = false) =>
        Pad(t.Year, 4) + "-" + Pad(t.Month, 2) + "-" + Pad(t.Day, 2) + (time ? " " + Pad(t.Hour, 2) + ":" + Pad(t.Minute, 2) : "");

    /// <summary>"09:30" (24:00 for a whole day).</summary>
    public static string Clock(TimeSpan t) => Pad((int)t.TotalHours, 2) + ":" + Pad(t.Minutes, 2);
}
