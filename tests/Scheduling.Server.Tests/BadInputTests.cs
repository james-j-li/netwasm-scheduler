using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Scheduling.Server;

namespace Scheduling.Server.Tests;

/// <summary>
/// 0.9.3: input the sample used to answer 500 (an OverflowException from a TimeSpan of too many hours, a
/// NullReferenceException for a missing list, an ArgumentOutOfRangeException for a day before 0001-01-01) is a 400 with
/// a Problem saying why; and a request holds at most RequestLimits' counts.
/// </summary>
public sealed class BadInputTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string Resources = """[{ "name": "Crew" }]""";

    private static string Project(string events, string dependencies = "[]", string resources = Resources) =>
        $$"""{ "start": "2027-01-04T08:00:00", "resources": {{resources}}, "events": {{events}}, "dependencies": {{dependencies}} }""";

    private async Task<(HttpStatusCode Status, Problem? Problem)> Post(string path, string json)
    {
        var response = await factory.CreateClient().PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
        var problem = response.StatusCode == HttpStatusCode.BadRequest ? await response.Content.ReadFromJsonAsync<Problem>(Json) : null;
        return (response.StatusCode, problem);
    }

    public static TheoryData<string, string> BadProjects => new()
    {
        { "work 1e300 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 1e300 }]""") },
        { "work 1e9 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 1e9 }]""") },
        { "lag 1e15 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 2 }, { "name": "B", "resource": 0, "workHours": 2 }]""", """[{ "from": 0, "to": 1, "lagHours": 1e15 }]""") },
        { "lead -1e15 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 2 }, { "name": "B", "resource": 0, "workHours": 2 }]""", """[{ "from": 0, "to": 1, "lagHours": -1e15 }]""") },
        { "split gap 1e12 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 8, "splits": [{ "offsetHours": 2, "gapHours": 1e12 }] }]""") },
        { "split at a negative offset", Project("""[{ "name": "A", "resource": 0, "workHours": 8, "splits": [{ "offsetHours": -1e12, "gapHours": 2 }] }]""") },
        { "buffer 1e300 hours", Project("""[{ "name": "A", "resource": 0, "workHours": 8, "bufferAfterHours": 1e300 }]""") },
        { "units 1e300", Project("""[{ "name": "A", "resource": 0, "workHours": 8, "units": 1e300 }]""") },
        { "no resources", """{ "start": "2027-01-04T08:00:00", "events": [{ "name": "A", "resource": 0, "workHours": 2 }] }""" },
        { "no events", """{ "start": "2027-01-04T08:00:00", "resources": [{ "name": "Crew" }] }""" },
        { "a null event", Project("[null]") },
        { "an event without a name", Project("""[{ "resource": 0, "workHours": 2 }]""") },
        { "a start in year 1", """{ "start": "0001-01-01T00:00:00", "resources": [{ "name": "Crew" }], "events": [] }""" },
        { "a pinned start in year 9999", Project("""[{ "name": "A", "resource": 0, "workHours": 2, "pinnedStart": "9999-12-31T00:00:00" }]""") },
        { "levelling's longest delay 1e300 hours", """{ "start": "2027-01-04T08:00:00", "resources": [{ "name": "Crew" }], "events": [], "level": true, "levelOptions": { "maxDelayHours": 1e300 } }""" },
        { "a calendar's day ending at 30:00", """{ "start": "2027-01-04T08:00:00", "resources": [{ "name": "Crew", "calendar": { "dayStart": "06:00:00", "dayEnd": "1.06:00:00" } }], "events": [] }""" },
    };

    [Theory]
    [MemberData(nameof(BadProjects))]
    public async Task A_bad_project_is_answered_400_with_its_reason(string what, string json)
    {
        var (status, problem) = await Post("/schedule", json);
        Assert.True(status == HttpStatusCode.BadRequest, $"{what}: {status}");
        Assert.False(string.IsNullOrWhiteSpace(problem?.Error), what);
    }

    [Fact]
    public async Task The_largest_numbers_allowed_still_schedule()
    {
        var json = Project(
            $$"""[{ "name": "A", "resource": 0, "workHours": {{RequestLimits.MaxHours}} }, { "name": "B", "resource": 0, "workHours": 1, "splits": [{ "offsetHours": 0.5, "gapHours": 100 }] }]""",
            $$"""[{ "from": 0, "to": 1, "lagHours": {{-RequestLimits.MaxHours}} }]""");
        var response = await factory.CreateClient().PostAsync("/schedule", new StringContent(json, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_events_in_one_request_is_400_naming_the_limit()
    {
        var events = new StringBuilder("[");
        for (var i = 0; i <= RequestLimits.MaxEvents; i++)
        {
            events.Append(i == 0 ? "" : ",").Append("""{ "name": "E", "resource": 0, "workHours": 1 }""");
        }

        var (status, problem) = await Post("/schedule", Project(events.Append(']').ToString()));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(RequestLimits.MaxEvents.ToString(System.Globalization.CultureInfo.InvariantCulture), problem!.Error.Replace(",", ""));
    }

    [Theory]
    [InlineData("start=0001-01-01T00:00:00&end=0001-01-08T00:00:00")]
    [InlineData("start=9999-12-01T00:00:00&end=9999-12-31T00:00:00")]
    public async Task A_feed_range_out_of_the_years_is_400(string query)
    {
        var response = await factory.CreateClient().GetAsync("/events?" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await response.Content.ReadFromJsonAsync<Problem>(Json))?.Error));
    }

    [Fact]
    public async Task Saving_an_event_with_too_much_work_is_400()
    {
        var (status, problem) = await Post("/events/save",
            """{ "added": [{ "clientId": 1, "name": "Huge", "resource": "r1", "start": "2027-03-02T08:00:00", "workHours": 1e300 }], "updated": [], "removed": [] }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.False(string.IsNullOrWhiteSpace(problem?.Error));
    }
}
