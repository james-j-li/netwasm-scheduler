using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Assistant;

/// <summary>0.9.0: the [JSImport] declarations for assistant.mjs (the proposal preview's layer).</summary>
internal static partial class AssistantJs
{
    private const string Module = "assistant";

    /// <summary>
    /// Draws boxes ("x\u001fy\u001fw\u001fh\u001fclasses\u001ftext" a line) in a layer of their own inside the element
    /// <paramref name="host"/> finds under <paramref name="root"/>; an empty list takes the layer away. <paramref name="logical"/>: x from the inline start (the
    /// calendar); else from the left (the timeline, which mirrors itself for right to left).
    /// </summary>
    [JSImport("draw", Module)]
    public static partial void Draw(string root, string host, string boxes, bool logical);

    /// <summary>
    /// 0.9.1: calls <paramref name="callback"/> in the next animation frame (or soon, while the page is hidden), with the
    /// milliseconds that frame has run already: the asynchronous proposals work a slice a frame.
    /// </summary>
    [JSImport("nextFrame", Module)]
    public static partial void NextFrame([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> callback);
}
