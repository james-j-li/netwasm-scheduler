using System.Threading.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Ssr;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["text/javascript", "application/wasm"]);
});

// One store for the process, sized by --events (20,000 by default: a bar or more a week for each person); each render resolves it from the request's scope.
var events = builder.Configuration.GetValue("events", 20000);
builder.Services.AddSingleton(new TeamStore(events));
builder.Services.AddSingleton<ITeamSource>(s => s.GetRequiredService<TeamStore>());
builder.Services.AddNetWasmUI();

// A page of 20,000 bookings takes tens of MB while it is made: a rush of visitors waits its turn instead of using all the
// memory. Files are not counted.
builder.Services.AddRateLimiter(o => o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    Path.HasExtension(context.Request.Path) || context.Request.Path == "/healthz"
        ? RateLimitPartition.GetNoLimiter("files")
        : RateLimitPartition.GetConcurrencyLimiter("pages", _ => new() { PermitLimit = 4, QueueLimit = 200 })));

var app = builder.Build();
app.UseComparison();
app.UseRateLimiter();
app.UseResponseCompression();

// The API, mapped before the pages: the client-only page (/csr) loads through it.
app.MapGet("/api/team", async (string? team, ITeamSource store, CancellationToken ct) =>
    Results.Text(TeamSchedule.Write(await store.LoadAsync(team ?? "1", ct)), "text/plain"));
app.MapGet("/healthz", () => "ok");
app.MapFallback("/api/{**path}", () => Results.NotFound());

// The same app rendered in the browser only: the client's shell, as a static host would serve it.
var shell = Path.Combine(AppContext.BaseDirectory, "client", "index.html");
app.MapGet("/csr", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-cache";
    return Results.File(shell, "text/html");
});

// Both side by side, each measured while it loads (compare.html; Comparison.cs has the server's part).
var compare = Path.Combine(AppContext.BaseDirectory, "compare.html");
app.MapGet("/compare", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-cache";
    return Results.File(compare, "text/html");
});

// Every other extension-less path: AppRoot rendered for that request (its team's data written into the page).
app.MapNetWasmUI<AppRoot>();

app.Run();
