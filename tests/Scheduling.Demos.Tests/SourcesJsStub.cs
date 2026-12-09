// 0.7.0 part 2: Scheduling.Sources' [JSImport] declarations (src/Scheduling.Sources/SourcesJs.cs) without a browser: frames are
// run by Pump(), the shimmer is recorded, fetches answer from Feeds (url -> text) or fail. Keep in step with SourcesJs.cs.
namespace Scheduling.Sources;

internal static class SourcesJs
{
    private static readonly Queue<Action> Frames = new();

    public static Dictionary<string, string> Feeds { get; } = new();

    public static List<string> Fetched { get; } = new();

    public static string LastShimmer { get; private set; } = "";

    public static void NextFrame(Action<double> callback) => Frames.Enqueue(() => callback(0));

    /// <summary>Runs the frames asked for, and those they ask for, up to <paramref name="max"/>.</summary>
    public static int Pump(int max = 1000)
    {
        var n = 0;
        while (Frames.Count > 0 && n < max)
        {
            Frames.Dequeue()();
            n++;
        }

        return n;
    }

    public static void Shimmer(int key, string bands) => LastShimmer = bands;

    public static void FetchText(string url, int request, Action<int, string, string> done)
    {
        Fetched.Add(url);
        foreach (var pair in Feeds)
        {
            if (url.StartsWith(pair.Key, StringComparison.Ordinal))
            {
                done(1, "ok", pair.Value);
                return;
            }
        }

        done(0, "HTTP 404", "");
    }

    public static void Abort(int request) { }
}
