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
}
