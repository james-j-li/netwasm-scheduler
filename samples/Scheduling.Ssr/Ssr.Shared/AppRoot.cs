using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Ssr;

/// <summary>
/// The app, rendered on the server for each request and hydrated in the browser. <c>/?team=N</c> is server-rendered;
/// <c>/csr?team=N</c> is the same page rendered in the browser only (the server sends the bare shell), for comparison.
/// </summary>
public sealed class AppRoot : Component
{
    protected override Node Build() =>
        Div(Class("ssr-app"),
            Routes(
                () => P("Not found."),
                Route("/", p => SchedulePage.Build(NetWasm.UI.Routing.RouteQuery.Parse(p.Query)["team"])),
                Route("/csr", p => SchedulePage.Build(NetWasm.UI.Routing.RouteQuery.Parse(p.Query)["team"]))));
}
