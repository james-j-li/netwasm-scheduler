using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Scheduling.Gallery;

public static partial class Program
{
    public static void Main()
    {
    }

    [JSExport("start")]
    public static void Start() => BrowserApp.Start(new GalleryApp(), new Services(), "#app");
}

/// <summary>The page: the gallery for the location's ?demo= (the index without one).</summary>
public sealed class GalleryApp : Component
{
    protected override Node Build()
    {
        var search = GalleryJs.Search();
        if (BenchPage.Param(search) is { } bench)
        {
            GalleryJs.BenchStart(BenchPage.Revert);
            return BenchPage.Build(bench, search);
        }

        return Gallery.Build(search);
    }
}
