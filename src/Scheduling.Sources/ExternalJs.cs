using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Sources;

/// <summary>The [JSImport] declarations for external.mjs (ExternalDrag).</summary>
internal static partial class ExternalJs
{
    private const string Module = "external";

    [JSImport("install", Module)]
    public static partial void Install([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> onCommand);

    [JSImport("source", Module)]
    public static partial void Source(int id, string selector, int press);

    [JSImport("removeSource", Module)]
    public static partial void RemoveSource(int id);

    [JSImport("setTargets", Module)]
    public static partial void SetTargets(string keys);

    [JSImport("show", Module)]
    public static partial void Show(int key, int top, int height, int x, int width, bool refused, string label);

    [JSImport("clear", Module)]
    public static partial void Clear();

    [JSImport("reveal", Module)]
    public static partial void Reveal(int key, int x, int y);

    [JSImport("say", Module)]
    public static partial void Say(string text);

    [JSImport("activate", Module)]
    public static partial void Activate(int key);

    [JSImport("stop", Module)]
    public static partial void Stop();
}
