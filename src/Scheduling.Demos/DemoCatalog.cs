namespace Scheduling.Demos;

/// <summary>
/// Every feature demo, in order, by group. A host lists <see cref="All"/> (or <see cref="Groups"/> with
/// <see cref="InGroup"/>), finds one by its URL id with <see cref="Find"/> and builds it with
/// <see cref="FeatureDemo.Start"/>.
/// </summary>
/// <example><code>
/// var demo = DemoCatalog.Find("link-drag")!;
/// var run = demo.Start(new DemoContext(today));           // or new DemoContext(today, chrome.Options)
/// Div(H2(demo.Title), P(demo.Summary),
///     Div(Style($"height:{demo.Height}px;display:flex;flex-direction:column"), Attr("data-demo-box", ""),
///         new TimelineView(run.Model).Render()));
/// </code></example>
public static class DemoCatalog
{
    public const string Editing = "Editing";
    public const string Look = "Look";
    public const string Links = "Links";
    public const string RichEvents = "Rich events";
    public const string Engine = "Engine";
    public const string Grid = "Grid";
    public const string Navigation = "Navigation";

    private static FeatureDemo[]? s_all;

    /// <summary>The groups, in order.</summary>
    public static IReadOnlyList<string> Groups { get; } = [Editing, Look, Links, RichEvents, Engine, Grid, Navigation];

    /// <summary>Every demo, in order: by group, then as the group lists them.</summary>
    public static IReadOnlyList<FeatureDemo> All => s_all ??=
    [
        .. EditingDemos.All(),
        .. LookDemos.All(),
        .. LinkDemos.All(),
        .. RichDemos.All(),
        .. EngineDemos.All(),
        .. GridDemos.All(),
        .. NavigationDemos.All(),
    ];

    /// <summary>The demo with this id, or null.</summary>
    public static FeatureDemo? Find(string? id)
    {
        foreach (var d in All)
        {
            if (d.Id == id)
            {
                return d;
            }
        }

        return null;
    }

    /// <summary>The demos of <paramref name="group"/>, in order.</summary>
    public static IReadOnlyList<FeatureDemo> InGroup(string group)
    {
        var list = new List<FeatureDemo>();
        foreach (var d in All)
        {
            if (d.Group == group)
            {
                list.Add(d);
            }
        }

        return list;
    }

    /// <summary>The demo before (-1) or after (+1) <paramref name="demo"/> in <see cref="All"/>, or null at either end.</summary>
    public static FeatureDemo? Step(FeatureDemo demo, int by)
    {
        var all = All;
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i] == demo)
            {
                var j = i + by;
                return j >= 0 && j < all.Count ? all[j] : null;
            }
        }

        return null;
    }
}
