namespace Scheduling.Sources;

/// <summary>
/// 0.7.0 part 2: events from a JSON feed over HTTP, with the browser's fetch. The URL template's <c>{start}</c> and <c>{end}</c>
/// become the range ("2027-03-15T08:00:00", escaped). <c>{resources}</c> is reserved and always becomes empty (all resources):
/// the loader asks by time only, never by resource, so a server should answer every resource for the range. The answer is
/// the server sample's shape (<c>GET /events</c>): <c>{ "events": [...], "resources": [...] }</c> or a bare array of events, each
/// <c>{ "id", "name", "resource", "start", "workHours" }</c> (or <c>"end"</c> for the work), with <c>"percentDone"</c> and
/// <c>"colour"</c> if wanted. A cancelled request is aborted.
/// </summary>
public sealed class JsonFeedSource(string id, string urlTemplate) : EventSource(id)
{

    // Ten years of hours: more is not an event's work, and TimeSpan.FromHours would overflow far beyond it.
    internal const double MaxWorkHours = 24 * 366 * 10;

    public string UrlTemplate { get; } = urlTemplate ?? throw new ArgumentNullException(nameof(urlTemplate));

    /// <summary>The URL for a range.</summary>
    public string UrlFor(SourceRange range) => UrlTemplate
        .Replace("{start}", Uri.EscapeDataString(Json.Iso(range.Start)))
        .Replace("{end}", Uri.EscapeDataString(Json.Iso(range.End)))
        // Reserved: the loader asks by time only (see the summary), so a template that has it asks for all resources.
        .Replace("{resources}", "");

    public override ValueTask<SourceResult> Fetch(SourceRange range, CancellationToken cancel)
    {
        var done = new TaskCompletionSource<SourceResult>();
        var request = SourcesJs.NextRequest();
        SourcesJs.FetchText(UrlFor(range), request, (ok, status, text) =>
        {
            if (ok > 0)
            {
                try
                {
                    done.TrySetResult(Parse(text));
                }
                catch (Exception ex)
                {
                    done.TrySetException(ex);
                }
            }
            else if (cancel.IsCancellationRequested)
            {
                done.TrySetCanceled();
            }
            else
            {
                done.TrySetException(new InvalidOperationException("The feed did not answer: " + status + "."));
            }
        });
        if (cancel.CanBeCanceled)
        {
            cancel.Register(() => SourcesJs.Abort(request));
        }

        return new ValueTask<SourceResult>(done.Task);
    }

    /// <summary>Reads the feed's JSON (also for a test or a server-side cache).</summary>
    public static SourceResult Parse(string json)
    {
        var root = Json.Parse(json);
        List<object?>? events = null;
        List<object?>? resources = null;
        List<object?>? series = null;
        if (root is List<object?> bare)
        {
            events = bare;
        }
        else if (root is Dictionary<string, object?> o)
        {
            events = o.TryGetValue("events", out var e) ? e as List<object?> : null;
            resources = o.TryGetValue("resources", out var r) ? r as List<object?> : null;
            series = o.TryGetValue("series", out var sr) ? sr as List<object?> : null;
        }

        var list = new List<SourceEvent>(events?.Count ?? 0);
        foreach (var item in events ?? new List<object?>())
        {
            if (item is not Dictionary<string, object?> e || Json.Text(e, "id") is not { } id || Json.Text(e, "start") is not { } startText
                || !Json.TryDate(startText, out var start))
            {
                continue;
            }

            // 0.9.2: an event whose work cannot be a span (NaN, years of hours) is left out, not the whole answer.
            var hours = Json.Number(e, "workHours", -1);
            if (double.IsNaN(hours) || hours > MaxWorkHours)
            {
                continue;
            }

            var work = TimeSpan.FromHours(hours);
            if (work < TimeSpan.Zero)
            {
                work = Json.Text(e, "end") is { } endText && Json.TryDate(endText, out var end) && end > start ? end - start : TimeSpan.Zero;
            }

            list.Add(new SourceEvent(id, Json.Text(e, "name") ?? Json.Text(e, "title") ?? "", Json.Text(e, "resource") ?? "", start, work)
            {
                PercentDone = Json.Number(e, "percentDone"),
                Colour = e.TryGetValue("colour", out var c) && c is double colour ? (int)colour : null,
            });
        }

        List<SourceResource>? rows = null;
        if (resources is not null)
        {
            rows = new List<SourceResource>(resources.Count);
            foreach (var item in resources)
            {
                if (item is Dictionary<string, object?> r && Json.Text(r, "id") is { } rid)
                {
                    rows.Add(new SourceResource(rid, Json.Text(r, "name") ?? rid));
                }
            }
        }

        return new SourceResult(list, rows) { Series = series is null ? null : SeriesJson.Read(series) };
    }
}
