using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Ssr.Client;

public static partial class Program
{
    public static void Main()
    {
    }

    /// <summary>
    /// The page passes its origin: the schedule API is on the same server. On a server-rendered page the first load of the
    /// "team" resource reads what the server wrote into the page (no request); on /csr it asks the API.
    /// </summary>
    [JSExport("start")]
    public static void Start(string origin) =>
        BrowserApp.Start(
            new AppRoot(),
            new Services().Add<ITeamSource>(new HttpTeamSource(new HttpClient { BaseAddress = new Uri(origin + "/") })),
            "#app");
}

/// <summary>The team's schedule over HTTP, for the client-only page and loads after the first.</summary>
internal sealed class HttpTeamSource(HttpClient http) : ITeamSource
{
    public async Task<TeamSchedule> LoadAsync(string team, CancellationToken ct) =>
        TeamSchedule.Read(await http.GetStringAsync("api/team?team=" + Uri.EscapeDataString(team), ct).ConfigureAwait(false));
}
