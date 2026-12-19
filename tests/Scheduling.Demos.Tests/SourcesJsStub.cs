// 0.7.0 part 2: Scheduling.Sources' [JSImport] declarations (src/Scheduling.Sources/SourcesJs.cs) without a browser: frames are
// run by Pump(), the shimmer is recorded, fetches answer from Feeds (url -> text) or fail. Keep in step with SourcesJs.cs.
namespace Scheduling.Sources;

internal static class SourcesJs
{
    private static readonly Queue<Action> Frames = new();
    private static int _requests;

    public static int NextRequest() => ++_requests;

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

    /// <summary>0.9.2: a fetch of a URL that starts with "hold:" waits in <see cref="Waiting"/> until a test answers it.</summary>
    public static List<(int Request, string Url, Action<int, string, string> Done)> Waiting { get; } = new();

    public static List<int> Aborted { get; } = new();

    public static void FetchText(string url, int request, Action<int, string, string> done)
    {
        Fetched.Add(url);
        if (url.StartsWith("hold:", StringComparison.Ordinal))
        {
            lock (Waiting)
            {
                Waiting.Add((request, url, done));
            }

            return;
        }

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

    public static void Abort(int request)
    {
        lock (Aborted)
        {
            Aborted.Add(request);
        }
    }
}

/// <summary>external.mjs, recorded: what C# showed and said.</summary>
internal static class ExternalJs
{
    public static readonly List<string> Calls = new();

    public static void Install(Action<string> onCommand) => Calls.Add("install");

    public static void Source(int id, string selector, int press) => Calls.Add("source " + selector);

    public static void RemoveSource(int id) => Calls.Add("remove " + id);

    public static void SetTargets(string keys) => Calls.Add("targets " + keys);

    public static void Show(int key, int top, int height, int x, int width, bool refused, string label) =>
        Calls.Add("show " + key + " " + top + " " + height + " " + x + " " + width + (refused ? " refused" : "") + " " + label);

    public static void Clear() => Calls.Add("clear");

    public static void Reveal(int key, int x, int y) => Calls.Add("reveal");

    public static void Say(string text) => Calls.Add("say " + text);

    public static void Stop() => Calls.Add("stop");

    public static void Activate(int key) => Calls.Add("activate " + key);
}
