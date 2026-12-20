using NetWasm.UI;
using NetWasm.UI.Server;
using Ssr;

namespace Scheduling.Server.Tests;

/// <summary>
/// 0.10.0: the timeline and the calendar rendered by NwUi.Server on .NET (their net10.0 build, docs/server-rendering.md),
/// as samples/Scheduling.Ssr's page: each render has its own request's data, ids that start at 1 (a static counter would go
/// on counting from the render before), and the timeline opened on today. RenderAsync runs renders one at a time; the
/// sample's smoke check sends 40 at once through ASP.NET Core's concurrent renders.
/// </summary>
public class ServerRenderTests
{
    private static readonly DateTime Today = new(2027, 3, 17); // a Wednesday

    private sealed class Store : ITeamSource
    {
        public async Task<TeamSchedule> LoadAsync(string team, CancellationToken ct)
        {
            await Task.Delay(team == "1" ? 20 : 5, ct); // the first render's data comes last: the two interleave
            var n = int.Parse(team);
            string[] people = [$"Person {n}a", $"Person {n}b", $"Person {n}c"];
            var bookings = new List<Booking>();
            for (var p = 0; p < people.Length; p++)
            {
                for (var d = -10; d < 20; d += 2)
                {
                    bookings.Add(new Booking($"Team {n} job {p}/{d + 10}", p, Today.AddDays(d).AddHours(8), 8));
                }
            }

            return new TeamSchedule(team, Today, people, bookings);
        }
    }

    private static Task<ServerRenderResult> Render(string team) =>
        ServerRenderer.RenderAsync(() => new AppRoot(), new ServerRenderOptions
        {
            Path = "/?team=" + team,
            Services = new Services().Add<ITeamSource>(new Store()),
            Timeout = TimeSpan.FromSeconds(10),
        });

    [Fact]
    public async Task A_page_has_the_timeline_and_the_calendar_of_its_own_data()
    {
        var r = await Render("2");
        Assert.True(r.Rendered);
        Assert.Contains("data-team=\"2\"", r.Html);
        Assert.Contains("Person 2a", r.Html);
        Assert.Contains("class=\"bar", r.Html);
        Assert.Contains("Team 2 job", r.Html);
        Assert.Contains("class=\"cal-ev", r.Html);
        Assert.Contains("data-tl=\"1\"", r.Html);
        Assert.Contains("data-cal=\"cal1\"", r.Html);
        Assert.Contains("data-opening", r.Html); // opened on today 08:00
        Assert.DoesNotContain("tl-marker now\" aria-hidden=\"true\" style=\"transform", r.Html); // no now line before the page measures
    }

    [Fact]
    public async Task Renders_one_after_another_keep_their_own_data_and_ids()
    {
        for (var round = 0; round < 5; round++)
        {
            var one = Render("1");
            var two = Render("2");
            var results = await Task.WhenAll(one, two);
            Assert.Contains("data-team=\"1\"", results[0].Html);
            Assert.DoesNotContain("Person 2a", results[0].Html);
            Assert.Contains("data-team=\"2\"", results[1].Html);
            Assert.DoesNotContain("Person 1a", results[1].Html);
            foreach (var r in results)
            {
                Assert.Contains("data-tl=\"1\"", r.Html);
                Assert.DoesNotContain("data-tl=\"2\"", r.Html);
                Assert.Contains("data-cal=\"cal1\"", r.Html);
            }
        }
    }

    [Fact]
    public async Task The_same_request_renders_the_same_html()
    {
        var a = await Render("3");
        var b = await Render("3");
        Assert.Equal(a.Html, b.Html);
    }
}
