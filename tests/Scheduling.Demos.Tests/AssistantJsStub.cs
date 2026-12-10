// The assistant's [JSImport] declarations (src/Scheduling.Assistant/AssistantJs.cs) as no-ops that remember what was drawn.
// Keep in step with AssistantJs.cs.
namespace Scheduling.Assistant;

internal static class AssistantJs
{
    public static string LastBoxes { get; set; } = "";

    public static int Draws { get; set; }

    public static void Draw(string root, string host, string boxes, bool logical)
    {
        LastBoxes = boxes;
        Draws++;
    }

    public static int Frames { get; set; }

    // No browser: the next "frame" is the thread pool's next turn.
    public static void NextFrame(Action<double> callback)
    {
        Frames++;
        ThreadPool.QueueUserWorkItem(_ => callback(0));
    }
}
