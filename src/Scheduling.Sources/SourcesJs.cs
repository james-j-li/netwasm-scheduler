using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Sources;

/// <summary>The [JSImport] declarations for sources.mjs.</summary>
internal static partial class SourcesJs
{
    private const string Module = "sources";

    /// <summary>Calls <paramref name="callback"/> in the next animation frame, with the milliseconds the frame has spent already.</summary>
    [JSImport("nextFrame", Module)]
    public static partial void NextFrame([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> callback);

    /// <summary>The shimmer bands over the header of timeline <paramref name="key"/>: "x0,x1;x0,x1" in body pixels ("" hides them).</summary>
    [JSImport("shimmer", Module)]
    public static partial void Shimmer(int key, string bands);

    /// <summary>GETs <paramref name="url"/> with the browser's fetch; <paramref name="done"/> gets "ok", the status and the text, or "error" and why.</summary>
    [JSImport("fetchText", Module)]
    public static partial void FetchText(string url, int request, Action<int, string, string> done);

    /// <summary>Aborts request <paramref name="request"/>, if it is still running.</summary>
    [JSImport("abort", Module)]
    public static partial void Abort(int request);
}
