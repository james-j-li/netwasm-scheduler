using System.Text.Json.Serialization;
using Scheduling;
using Scheduling.Server;

var builder = WebApplication.CreateBuilder(args);
// Link types, constraints and the direction travel by name ("StartToStart"); numbers are read too.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();

app.MapGet("/", () => "POST a project to /schedule. See README.md, 'On a server'.");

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
