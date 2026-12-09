using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Scheduling.Server;

namespace Scheduling.Server.Tests;

public sealed class ScheduleEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly DateTime Monday = new(2027, 1, 4, 8, 0, 0);

    /// <summary>As the server writes them: enums by name.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<ScheduleResponse> Post(ProjectRequest request)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/schedule", request, Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ScheduleResponse>(Json))!;
    }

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
        var result = (await response.Content.ReadFromJsonAsync<ScheduleResponse>(Json))!;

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

        var result = (await (await factory.CreateClient().PostAsJsonAsync("/schedule", request)).Content.ReadFromJsonAsync<ScheduleResponse>(Json))!;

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

        var result = (await (await factory.CreateClient().PostAsJsonAsync("/schedule", request)).Content.ReadFromJsonAsync<ScheduleResponse>(Json))!;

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

    [Fact]
    public async Task Link_types_and_leads_round_trip()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("A", null), new("B", null)],
            [new("Pour", 0, 4, null), new("Level", 1, 2, null), new("Cure", 1, 2, null), new("Strip", 1, 2, null), new("Seal", 1, 2, null)],
            [
                new(0, 1, 1, DependencyType.StartToStart),
                new(0, 2, 1, DependencyType.FinishToFinish),
                new(0, 3, 3, DependencyType.StartToFinish),
                new(0, 4, -1),
            ]);

        var result = await Post(request);

        Assert.Equal(Monday.AddHours(1), result.Events[1].Start);   // SS + 1 h
        Assert.Equal(Monday.AddHours(5), result.Events[2].End);     // FF + 1 h
        Assert.Equal(Monday.AddHours(3), result.Events[3].End);     // SF + 3 h
        Assert.Equal(Monday.AddHours(3), result.Events[4].Start);   // FS with an hour's lead
        Assert.Equal(
            [(0, 1, 1.0, DependencyType.StartToStart), (0, 2, 1.0, DependencyType.FinishToFinish), (0, 3, 3.0, DependencyType.StartToFinish), (0, 4, -1.0, DependencyType.FinishToStart)],
            result.Links!.Select(l => (l.From, l.To, l.LagHours, l.Type)).ToList());
        Assert.All(result.Links!, l => Assert.Equal(0, l.SlipHours));
    }

    [Fact]
    public async Task Constraints_deadlines_and_pins_round_trip()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", null), new("Other", null)],
            [
                new("Frame", 0, 9, null),
                new("Inspect", 1, 2, null, Constraint: ConstraintType.StartNoLaterThan, ConstraintDate: Monday.AddHours(2)),
                new("Order", 1, 2, null, Constraint: ConstraintType.MustStartOn, ConstraintDate: Monday.AddDays(2)),
                new("Clean", 1, 2, null, Constraint: ConstraintType.AsLateAsPossible, Deadline: Monday.AddHours(1)),
                new("Roof", 1, 2, null, PinnedStart: Monday.AddHours(4)),
                new("Gutters", 0, 1, Monday.AddDays(3)),
            ],
            [new(0, 1), new(0, 4), new(3, 5)]);

        var result = await Post(request);
        var (inspect, order, clean, roof, gutters) = (result.Events[1], result.Events[2], result.Events[3], result.Events[4], result.Events[5]);

        Assert.Equal((ConstraintType.StartNoLaterThan, Monday.AddHours(2), true), (inspect.Constraint, inspect.ConstraintDate!.Value, inspect.ConstraintViolated));
        Assert.Equal(Monday.AddDays(1), inspect.Start);                 // after Frame: the link wins
        Assert.Equal((ConstraintType.MustStartOn, Monday.AddDays(2), false), (order.Constraint, order.Start, order.ConstraintViolated));
        Assert.Equal((ConstraintType.AsLateAsPossible, Monday.AddHours(1), true), (clean.Constraint, clean.Deadline!.Value, clean.MissesDeadline));
        Assert.Equal(Monday.AddDays(2).AddHours(9), clean.End);         // as late as Gutters (Thursday 08:00) allows
        Assert.Equal((true, Monday.AddHours(4)), (roof.Pinned, roof.Start));
        Assert.Equal(5, result.Links!.Single(l => l.To == 4).SlipHours); // Frame ends at 17:00, Roof starts at 12:00
        Assert.Equal((ConstraintType.StartNoEarlierThan, Monday.AddDays(3)), (gutters.Constraint, gutters.ConstraintDate!.Value));
    }

    [Fact]
    public async Task A_backward_project_round_trips_and_needs_a_deadline()
    {
        var friday = Monday.AddDays(4).AddHours(9);
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", null)],
            [new("Design", 0, 4, null), new("Build", 0, 9, null)],
            [new(0, 1)],
            Direction: ScheduleDirection.Backward,
            Deadline: friday);

        var result = await Post(request);

        Assert.Equal(ScheduleDirection.Backward, result.Direction);
        Assert.Equal(friday, result.Events[1].End);
        Assert.Equal(friday.AddDays(-1).AddHours(-4), result.Events[0].Start);
        Assert.Equal(result.Events[0].Start, result.FirstStart);
        Assert.True(result.Events[0].Critical && result.Events[1].Critical);

        var json = await (await factory.CreateClient().PostAsJsonAsync("/schedule", request, Json)).Content.ReadAsStringAsync();
        Assert.Contains("\"direction\":\"Backward\"", json, StringComparison.Ordinal);

        var response = await factory.CreateClient().PostAsJsonAsync("/schedule", request with { Deadline = null }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var dateless = new ProjectRequest(Monday, null, [new("Crew", null)], [new("A", 0, 1, null, Constraint: ConstraintType.MustFinishOn)], null);
        Assert.Equal(HttpStatusCode.BadRequest, (await factory.CreateClient().PostAsJsonAsync("/schedule", dateless, Json)).StatusCode);
    }

    [Fact]
    public async Task Calendars_with_breaks_and_exceptions_and_an_event_calendar_round_trip()
    {
        var lunch = new CalendarDto(null, null, null, null,
            Hours: [new(TimeSpan.FromHours(8), TimeSpan.FromHours(12)), new(TimeSpan.FromHours(13), TimeSpan.FromHours(17))],
            Exceptions: [new("Shutdown", Monday.AddDays(1), Monday.AddDays(2)), new("Saturday", Monday.AddDays(5), Monday.AddDays(5), Working: true, Hours: [new(TimeSpan.FromHours(9), TimeSpan.FromHours(13))])]);
        var nights = new CalendarDto(TimeSpan.FromHours(20), TimeSpan.FromHours(24), null, null);
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Crew", lunch)],
            [new("Long", 0, 14, null), new("Night", 0, 3, null, Calendar: nights)],
            null);

        var result = await Post(request);
        var (longJob, night) = (result.Events[0], result.Events[1]);

        // Monday 08-12 and 13-17 (8 h), Tuesday and Wednesday shut, Thursday 08-12 and 13-15.
        Assert.Equal(Monday.AddDays(3).AddHours(7), longJob.End);
        Assert.Equal((Monday.AddHours(12), Monday.AddHours(15)), (night.Start, night.End));   // its own nights: 20-23
        Assert.NotNull(night.Calendar);
        Assert.Equal(TimeSpan.FromHours(20), night.Calendar!.Hours![0].Start);
        Assert.Null(longJob.Calendar);

        var saturday = new ProjectRequest(Monday.AddDays(4).AddHours(8), null, [new("Crew", lunch)], [new("Sat", 0, 3, null)], null);
        var sat = (await Post(saturday)).Events[0];
        Assert.Equal((Monday.AddDays(4).AddHours(8), Monday.AddDays(5).AddHours(3)), (sat.Start, sat.End));   // 1 h Friday, 2 h on the worked Saturday
    }
    [Fact]
    public async Task Assignments_effort_splits_buffers_and_priority_round_trip()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Ann", null), new("Bo", null), new("Cy", null)],
            [
                new("Shared", 0, 16, null, Units: 1, Assignments: [new(1, 1)], EffortDriven: true, Priority: 800),
                new("Paused", 2, 6, null, Splits: [new(2, 3)], BufferBeforeHours: 1, BufferAfterHours: 2),
                new("Half", 1, 4, null, Units: 0.5),
            ],
            null);

        var result = await Post(request);
        var (shared, paused, half) = (result.Events[0], result.Events[1], result.Events[2]);
        Assert.Equal(1, shared.Units);
        var other = Assert.Single(shared.Assignments!);
        Assert.Equal((1, 1.0), (other.Resource, other.Units));
        Assert.True(shared.EffortDriven);
        Assert.Equal(8, shared.DurationHours);                                   // two full-time resources halve 16 h
        Assert.Equal(Monday.AddHours(8), shared.End);
        Assert.Equal(800, shared.Priority);
        Assert.Equal((2.0, 3.0), (paused.Splits![0].OffsetHours, paused.Splits[0].GapHours));
        Assert.Equal(2, paused.Segments!.Count);
        Assert.Equal((Monday, Monday.AddHours(2), Monday.AddHours(5), Monday.AddHours(9)),
            (paused.Segments[0].Start, paused.Segments[0].End, paused.Segments[1].Start, paused.Segments[1].End));
        Assert.Equal((1.0, 2.0), (paused.BufferBeforeHours, paused.BufferAfterHours));
        Assert.Equal(Monday.AddDays(1).AddHours(2), paused.BufferEnd);
        Assert.Equal(0.5, half.Units);
        Assert.True(half.Conflict && other.Conflict);                           // 1 + 0.5 on Bo at once
        Assert.Equal(500, half.Priority);
    }

    [Fact]
    public async Task Levelling_options_round_trip_with_what_moved()
    {
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Ann", null)],
            [new("Low", 0, 4, null), new("High", 0, 4, null, Priority: 900)],
            null,
            Level: true,
            LevelOptions: new LevelOptionsDto(RespectPriority: true, MaxDelayHours: 10));

        var result = await Post(request);
        Assert.Equal(Monday, result.Events[1].Start);                            // the higher priority keeps its place
        var move = Assert.Single(result.Moves!);
        Assert.Equal((0, Monday, Monday.AddHours(4), 4.0, false), (move.Id, move.From, move.To, move.DelayHours, move.Split));
        Assert.Equal([0], result.Delayed);
    }

    [Fact]
    public async Task Edit_flags_and_the_area_round_trip_and_a_locked_event_is_not_levelled()
    {
        var area = new AreaDto(Monday, Monday.AddDays(5), [0, 1], new CalendarDto(null, null, null, null));
        var request = new ProjectRequest(
            Monday,
            null,
            [new("Ann", null), new("Bo", null)],
            [
                new("Locked", 0, 4, null, Editable: false),
                new("Rules", 0, 4, null, Priority: 900, StartEditable: true, DurationEditable: false, ResourceEditable: false, AllowOverlap: false, ConstrainTo: area),
                new("Plain", 1, 4, null),
            ],
            null,
            Level: true);

        var result = await Post(request);
        var (locked, rules, plain) = (result.Events[0], result.Events[1], result.Events[2]);
        Assert.False(locked.Editable);
        Assert.Null(locked.StartEditable);
        Assert.Equal((true, false, false, false), (rules.StartEditable, rules.DurationEditable, rules.ResourceEditable, rules.AllowOverlap));
        Assert.Null(rules.Editable);
        Assert.Equal((Monday, Monday.AddDays(5)), (rules.ConstrainTo!.From, rules.ConstrainTo.To));
        Assert.Equal([0, 1], rules.ConstrainTo.Resources);
        Assert.NotNull(rules.ConstrainTo.Calendar);
        Assert.Null(plain.ConstrainTo);
        Assert.Null(plain.AllowOverlap);
        // Levelling worked round the locked one: it kept its place, the higher priority one moved instead.
        Assert.Equal(Monday, locked.Start);
        Assert.Equal(Monday.AddHours(4), rules.Start);
    }
}
