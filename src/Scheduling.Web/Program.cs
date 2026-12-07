using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Scheduling.Web;

public static partial class Program
{
    public static void Main()
    {
    }

    [JSExport("start")]
    public static void Start() => BrowserApp.Start(new App(), new Services(), "#app");
}
