using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Scheduling.Server;

namespace Scheduling.Server.Tests;

public sealed class ScheduleEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly DateTime Monday = new(2027, 1, 4, 8, 0, 0);

    [Fact]
    public async Task A_chain_on_two_crews_comes_back_scheduled_with_its_critical_path()
    {
        var request = new ProjectRequest(
            Monday,
            Calendar: null,
            Resources: [new("Day crew", null), new("Early crew", new CalendarDto(TimeSpan.FromHours(6), TimeSpan.FromHours(14), null, null))],
            Events: [new("Cut", 0, 6, null), new("Paint", 1, 4, null), new("Side job", 0, 2, null)],
            Dependencies: [new(0, 1)]);

        var response = await factory.CreateClient().PostAsJsonAsync("/schedule", request);
        response.EnsureSuccessStatusCode();
        var result = (await response.Content.ReadFromJsonAsync<ScheduleResponse>())!;

        var (cut, paint, side) = (result.Events[0], result.Events[1], result.Events[2]);
        Assert.Equal((Monday, Monday.AddHours(6)), (cut.Start, cut.End));          // Mon 08-14
        // Cut ends at 14:00, which is the early crew's close: Paint starts Tuesday 06:00 and takes 4 hours.
        Assert.Equal((Monday.AddDays(1).AddHours(-2), Monday.AddDays(1).AddHours(2)), (paint.Start, paint.End));
        Assert.True(cut.Critical && paint.Critical);
        Assert.True(side.Conflict); // it overlaps Cut on the day crew
        Assert.NotEqual(cut.Lane, side.Lane); // stacked, not drawn over each other
    }

    [Fact]
    public async Task Levelling_on_the_server_leaves_nothing_overlapping()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", null)],
            [new("A", 0, 4, null), new("B", 0, 4, null), new("C", 0, 4, null)],
            null,
            Level: true);

        var result = (await (await factory.CreateClient().PostAsJsonAsync("/schedule", request)).Content.ReadFromJsonAsync<ScheduleResponse>())!;

        Assert.Equal(0, result.Conflicts);
        Assert.Equal(2, result.Delayed.Count);
        Assert.All(result.Events, e => Assert.Equal(0, e.Lane));
    }

    [Fact]
    public async Task A_cycle_is_refused_with_its_events()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", null)],
            [new("A", 0, 1, null), new("B", 0, 1, null)],
            [new(0, 1), new(1, 0)]);

        var response = await factory.CreateClient().PostAsJsonAsync("/schedule", request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<Problem>())!;
        Assert.Equal([0, 1], problem.EventIds);
    }

    [Fact]
    public async Task Progress_and_a_milestone_come_back()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", null)],
            [new("Build", 0, 9, null, PercentDone: 0.6), new("Ship", 0, 0, null), new("Tidy", 0, 2, null)],
            [new(0, 1), new(1, 2)]);

        var result = (await (await factory.CreateClient().PostAsJsonAsync("/schedule", request)).Content.ReadFromJsonAsync<ScheduleResponse>())!;

        var (build, ship, tidy) = (result.Events[0], result.Events[1], result.Events[2]);
        Assert.Equal(0.6, build.PercentDone);
        Assert.True(ship.Milestone && !build.Milestone);
        Assert.Equal((Monday.AddHours(9), Monday.AddHours(9)), (ship.Start, ship.End)); // Mon 17:00, as Build ends
        Assert.Equal(Monday.AddDays(1), tidy.Start);
        Assert.True(ship.Critical);
        Assert.Equal(0, result.Conflicts);
    }

    [Fact]
    public async Task Negative_work_or_progress_outside_zero_to_one_is_a_bad_request()
    {
        foreach (var e in new EventDto[] { new("A", 0, -1, null), new("B", 0, 1, null, PercentDone: 1.5) })
        {
            var request = new ProjectRequest(Monday, null, [new("Crew", null)], [e], null);
            var response = await factory.CreateClient().PostAsJsonAsync("/schedule", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }
}
