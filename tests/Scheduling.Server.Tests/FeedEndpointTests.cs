using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Scheduling.Server;

namespace Scheduling.Server.Tests;

/// <summary>0.7.0 part 2: the event feed a timeline loads lazily (GET /events) and saves to (POST /events/save).</summary>
public sealed class FeedEndpointTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<FeedResponse> Range(HttpClient client, string query)
    {
        var response = await client.GetAsync("/events?" + query);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<FeedResponse>(Json))!;
    }

    [Fact]
    public async Task A_range_gives_the_events_that_overlap_it_out_of_100000()
    {
        using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        var week = await Range(client, "start=2027-03-01T00:00:00&end=2027-03-08T00:00:00");
        Assert.Equal(100_000, week.Total);
        Assert.InRange(week.Events.Count, 1000, 6000);
        var from = new DateTime(2027, 3, 1);
        var to = new DateTime(2027, 3, 8);
        Assert.All(week.Events, e => Assert.True(e.Start < to && e.Start.AddHours(e.WorkHours) > from, e.Id));
        Assert.Equal(week.Events.Count, week.Events.Select(e => e.Id).Distinct().Count());

        // Every event that overlaps is there: two halves give the same ids as the whole (those across the middle in both).
        var a = await Range(client, "start=2027-03-01T00:00:00&end=2027-03-04T12:00:00");
        var b = await Range(client, "start=2027-03-04T12:00:00&end=2027-03-08T00:00:00");
        Assert.Equal(week.Events.Select(e => e.Id).Order(), a.Events.Concat(b.Events).Select(e => e.Id).Distinct().Order());

        // Some resources only.
        var two = await Range(client, "start=2027-03-01T00:00:00&end=2027-03-08T00:00:00&resources=r3,r7");
        Assert.NotEmpty(two.Events);
        Assert.All(two.Events, e => Assert.Contains(e.Resource, new[] { "r3", "r7" }));

        // The same answer each time (seeded); a bad range is refused.
        Assert.Equal(week.Events.Select(e => e.Id), (await Range(client, "start=2027-03-01T00:00:00&end=2027-03-08T00:00:00")).Events.Select(e => e.Id));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/events?start=2027-03-08&end=2027-03-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/events")).StatusCode);
        Assert.Equal(500, (await client.GetFromJsonAsync<List<FeedResourceDto>>("/resources", Json))!.Count);
    }

    [Fact]
    public async Task A_save_adds_changes_and_removes_by_the_feed_ids()
    {
        using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();
        var day = await Range(client, "start=2027-05-03T00:00:00&end=2027-05-04T00:00:00");
        var moved = day.Events[0];
        var gone = day.Events[1];

        // The body exactly as SourceLoader.Changes().ToJson() writes it.
        var body = "{\"added\":[{\"clientId\":7,\"name\":\"Extra visit\",\"resource\":\"r12\",\"start\":\"2027-05-03T09:00:00\",\"workHours\":3}],"
            + "\"updated\":[{\"id\":\"" + moved.Id + "\",\"name\":\"" + moved.Name + "\",\"resource\":\"r499\",\"start\":\"2027-05-03T13:00:00\",\"workHours\":5}],"
            + "\"removed\":[\"" + gone.Id + "\",\"no-such-id\"]}";
        var response = await client.PostAsync("/events/save", new StringContent(body, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
        var saved = (await response.Content.ReadFromJsonAsync<SaveResponse>(Json))!;
        Assert.Equal(1, saved.Updated);
        Assert.Equal(1, saved.Removed);
        Assert.Equal(["no-such-id"], saved.Unknown);
        var newId = saved.Ids[7];

        var after = await Range(client, "start=2027-05-03T00:00:00&end=2027-05-04T00:00:00");
        Assert.DoesNotContain(after.Events, e => e.Id == gone.Id);
        var m = Assert.Single(after.Events, e => e.Id == moved.Id);
        Assert.Equal(("r499", new DateTime(2027, 5, 3, 13, 0, 0), 5.0), (m.Resource, m.Start, m.WorkHours));
        var made = Assert.Single(after.Events, e => e.Id == newId);
        Assert.Equal(("Extra visit", "r12"), (made.Name, made.Resource));
        Assert.Equal(100_000, after.Total);
    }
}
