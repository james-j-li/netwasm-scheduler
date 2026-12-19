using System.Text.Json.Serialization;
using Scheduling;
using Scheduling.Server;

var builder = WebApplication.CreateBuilder(args);
// 0.7.0 part 2: the event feed (100,000 generated events) behind GET /events and POST /events/save.
builder.Services.AddSingleton<FeedStore>();
// Link types, constraints and the direction travel by name ("StartToStart"); numbers are read too.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();

app.MapGet("/", () => "POST a project to /schedule; GET /events?start=&end= for a range of the event feed, POST /events/save to save, POST /series/save for repeating series. See README.md, 'On a server'.");

// 0.7.0 part 2: a timeline's JsonFeedSource asks for the time on screen: the events that overlap [start, end), optionally on
// some resources only ("r1,r2"). The times are wall-clock times, as the engine's.
app.MapGet("/events", (DateTime? start, DateTime? end, string? resources, FeedStore store) =>
{
    if (start is not { } from || end is not { } to || to < from)
    {
        return Results.BadRequest(new Problem("Give a start and an end (ISO times), the end after the start."));
    }

    // 0.9.3: a day before 0001-01-01 (start=0001-01-01, less the longest event) threw: dates stay within RequestLimits.
    if (from < RequestLimits.Earliest || to > RequestLimits.Latest)
    {
        return Results.BadRequest(new Problem($"Ask for times from {RequestLimits.Earliest:yyyy-MM-dd} to {RequestLimits.Latest:yyyy-MM-dd}."));
    }

    if ((to - from).TotalDays > 400)
    {
        return Results.BadRequest(new Problem("Ask for at most 400 days at a time."));
    }

    var only = string.IsNullOrWhiteSpace(resources) ? null : new HashSet<string>(resources.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.Ordinal);
    return Results.Ok(new FeedResponse(store.Range(from, to, only), store.Count, store.SeriesIn(from, to, only)));
});

app.MapGet("/resources", (FeedStore store) => Results.Ok(store.AllResources()));

// 0.7.0 part 2: what the timeline changed (SourceLoader.Changes().ToJson()): made, changed and removed events by the feed's
// ids. The answer gives the new events their ids (by the client's id) for SourceLoader.MarkSaved.
app.MapPost("/events/save", (SaveRequest request, FeedStore store) =>
{
    try
    {
        return Results.Ok(store.Save(request));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new Problem(ex.Message));
    }
});

// 0.7.0 part 3: series made or changed in the timeline (SeriesJson.ToJson(SeriesSet.Changes())): an edit of one occurrence is
// an override in its series, "this and following" ends the series and adds a new one, "all" changes the series.
app.MapPost("/series/save", (SeriesSaveRequest request, FeedStore store) =>
{
    try
    {
        return Results.Ok(store.SaveSeries(request));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new Problem(ex.Message));
    }
});

// Schedules a project: every event's start and end, its lane and conflicts on its resource, its
// slack and whether it is critical; with "level": true, delayed until nothing overlaps.
app.MapPost("/schedule", (ProjectRequest request) =>
{
    try
    {
        return Results.Ok(ProjectScheduler.Schedule(request));
    }
    catch (DependencyCycleException ex)
    {
        return Results.UnprocessableEntity(new Problem(ex.Message, ex.EventIds));
    }
    catch (Exception ex) when (ex is ArgumentException)
    {
        return Results.BadRequest(new Problem(ex.Message));
    }
});

app.Run();

/// <summary>For WebApplicationFactory in the tests.</summary>
public partial class Program;
