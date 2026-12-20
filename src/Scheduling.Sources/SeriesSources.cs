using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Recurrence;
using Scheduling.Timeline;

namespace Scheduling.Sources;

/// <summary>
/// 0.7.0 part 3: a repeating series as a source gives it (<see cref="SourceResult.Series"/>): the series, and its resource by the
/// source's key (the series' own <see cref="RecurringSeries.ResourceId"/> is replaced by the loader's mapping).
/// </summary>
public sealed class SourceSeries(RecurringSeries series, string resource)
{
    public RecurringSeries Series { get; } = series ?? throw new ArgumentNullException(nameof(series));

    public string Resource { get; } = resource ?? "";
}

/// <summary>
/// 0.7.0 part 3: a <see cref="SeriesSet"/> on a timeline: the set holds the occurrences of the time the timeline renders and
/// its margin each side (<see cref="SeriesSetOptions.Margin"/>, a screen by default), a few milliseconds a frame, and the rows
/// it changes are redrawn.
/// </summary>
public static class SeriesTimeline
{
    /// <summary>
    /// Starts it: now, and whenever the timeline scrolls or zooms. 0.9.2: dispose what it answers to stop (the timeline goes,
    /// the set is replaced): it stops following the timeline and the set's <see cref="SeriesSet.RowsChanged"/>, and a frame
    /// already asked for does nothing. The set itself is not disposed (<see cref="SeriesSet.Dispose"/>).
    /// </summary>
    public static IDisposable Attach(SeriesSet series, TimelineModel timeline)
    {
        if (series is null)
        {
            throw new ArgumentNullException(nameof(series));
        }

        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        // The timeline's refresh after a piece counts in the next frame's budget (as the loader's does).
        var refreshMs = 0.0;
        var stopped = false;
        Action<IReadOnlyCollection<int>> onRows = rows =>
        {
            if (stopped)
            {
                return;
            }

            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            timeline.Refresh(rows);
            refreshMs = Math.Min(FrameBudget / 2, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        };
        series.RowsChanged += onRows;

        // 0.9.2: the range the screen moved to, held for the next frame. The scroll handler that moves the rendered window
        // already redraws the bars of a chunk (10 ms and more on a busy chart), so the occurrences are expanded in the next
        // animation frame instead of on top of that redraw; and a frame whose own scroll work has spent most of it is passed over
        // (a few at most in a row, so that a long fling still fills in).
        (DateTime From, DateTime To)? pending = null;
        var waiting = false;
        var skipped = 0;
        void More()
        {
            if (waiting)
            {
                return;
            }

            waiting = true;
            SourcesJs.NextFrame(spent =>
            {
                waiting = false;
                if (stopped)
                {
                    return;
                }

                if (spent > BusyFrame && skipped < MaxSkipped)
                {
                    skipped++;
                    More();
                    return;
                }

                skipped = 0;
                var budget = Math.Max(1, FrameBudget - spent / 2 - refreshMs);
                var done = pending is { } p
                    ? series.ShowRange(p.From, p.To, budget)
                    : series.ContinueShowing(budget);
                pending = null;
                if (!done)
                {
                    More();
                }
            });
        }

        var first = true;
        var effect = new Effect(() =>
        {
            if (stopped)
            {
                return;
            }

            _ = timeline.Rendered.Value;
            _ = timeline.Scale.Value;
            if (timeline.Rendered.Peek().X1 <= 0)
            {
                return;
            }

            // The screen (and what the timeline renders around it); the set adds its own margin (SeriesSetOptions.Margin).
            var (start, end) = timeline.VisibleTime;
            var (rStart, rEnd) = timeline.RenderedTime;
            var from = (start < rStart ? start : rStart).Date;
            var to = (end > rEnd ? end : rEnd).Date.AddDays(1);

            // The first range at once and whole (the chart opens with its occurrences); later ones in the next frames, a few
            // milliseconds a frame: a long scroll never waits for a big expansion. The first has no time budget: with one, a slow
            // machine drew fewer occurrences than a fast one, so a server's HTML and the browser's first render could differ
            // (a block replaced at hydration).
            if (first)
            {
                first = false;
                series.ShowRange(from, to, 0);
                return;
            }

            pending = (from, to);
            More();
        });
        return new Stop(() =>
        {
            stopped = true;
            pending = null;
            series.RowsChanged -= onRows;
            (effect as IDisposable)?.Dispose();
        });
    }

    // Runs its action once, on the first Dispose.
    private sealed class Stop(Action stop) : IDisposable
    {
        private Action? _stop = stop;

        public void Dispose()
        {
            var s = _stop;
            _stop = null;
            s?.Invoke();
        }
    }

    /// <summary>
    /// 0.9.2: a frame that has already spent more than this (milliseconds, its scroll and redraw) expands nothing; the work waits
    /// for a quieter frame, at most <see cref="MaxSkipped"/> frames in a row.
    /// </summary>
    public static double BusyFrame { get; set; } = 8;

    /// <summary>0.9.2: how many busy frames in a row the expansion may wait (then it does a little anyway).</summary>
    public static int MaxSkipped { get; set; } = 3;

    /// <summary>The time a frame may spend holding occurrences, in milliseconds (4 by default).</summary>
    public static double FrameBudget { get; set; } = 4;

}

/// <summary>
/// 0.7.0 part 3: series in the feed's JSON: <c>{ "id", "name", "resource", "start", "workHours", "rule", "exdates": [...],
/// "rdates": [...], "overrides": [{ "date", "start", "workHours", "name", "resource" }], "skipNonWorking" }</c> (the times
/// wall-clock ISO, the rule RRULE text).
/// </summary>
public static class SeriesJson
{
    /// <summary>The series of a feed answer's <c>"series"</c> array (also a bare array); bad entries are left out.</summary>
    public static List<SourceSeries> Parse(string json) => Read(Json.Parse(json) switch
    {
        List<object?> bare => bare,
        Dictionary<string, object?> o when o.TryGetValue("series", out var s) => s as List<object?>,
        _ => null,
    });

    internal static List<SourceSeries> Read(List<object?>? items)
    {
        var list = new List<SourceSeries>();
        foreach (var item in items ?? new List<object?>())
        {
            if (item is not Dictionary<string, object?> o || Json.Text(o, "id") is not { } id || Json.Text(o, "rule") is not { } ruleText
                || Json.Text(o, "start") is not { } startText || !Json.TryDate(startText, out var start)
                || !RecurrenceRule.TryParse(ruleText, out var rule, out _))
            {
                continue;
            }

            var hours = Json.Number(o, "workHours");
            if (double.IsNaN(hours) || hours > JsonFeedSource.MaxWorkHours)
            {
                continue;
            }

            var s = new RecurringSeries(id, Json.Text(o, "name") ?? "", -1, start, TimeSpan.FromHours(Math.Max(0, hours)), rule!)
                .WithExceptions(Dates(o, "exdates"))
                .WithExtraDates(Dates(o, "rdates"))
                .WithSkipNonWorking(o.TryGetValue("skipNonWorking", out var skip) && skip is true);
            if (o.TryGetValue("overrides", out var ov) && ov is List<object?> overrides)
            {
                foreach (var x in overrides)
                {
                    if (x is Dictionary<string, object?> c && Json.Text(c, "date") is { } dateText && Json.TryDate(dateText, out var date))
                    {
                        s = s.WithOverride(date, new OccurrenceOverride
                        {
                            Start = Json.Text(c, "start") is { } t && Json.TryDate(t, out var at) ? at : null,
                            Work = c.TryGetValue("workHours", out var w) && w is double oh && oh <= JsonFeedSource.MaxWorkHours ? TimeSpan.FromHours(Math.Max(0, oh)) : null,
                            Name = Json.Text(c, "name"),
                        });
                    }
                }
            }

            list.Add(new SourceSeries(s, Json.Text(o, "resource") ?? ""));
        }

        return list;
    }

    private static List<DateTime> Dates(Dictionary<string, object?> o, string key)
    {
        var list = new List<DateTime>();
        if (o.TryGetValue(key, out var v) && v is List<object?> items)
        {
            foreach (var item in items)
            {
                if (item is string text && Json.TryDate(text, out var d))
                {
                    list.Add(d);
                }
            }
        }

        return list;
    }

    /// <summary>One series as JSON, its resource by <paramref name="resourceKey"/> (the loader's <see cref="SourceLoader.ResourceKeyOf"/>).</summary>
    public static string Write(RecurringSeries series, Func<int, string?>? resourceKey = null)
    {
        var sb = new StringBuilder();
        Write(sb, series, resourceKey);
        return sb.ToString();
    }

    /// <summary>
    /// What to save (<see cref="SeriesSet.Changes"/>): <c>{ "added": [series], "updated": [series], "removed": [ids] }</c>, the
    /// shape of the server sample's <c>POST /series/save</c>.
    /// </summary>
    public static string ToJson(SeriesChanges changes, Func<int, string?>? resourceKey = null)
    {
        if (changes is null)
        {
            throw new ArgumentNullException(nameof(changes));
        }

        var sb = new StringBuilder("{\"added\":[");
        for (var i = 0; i < changes.Added.Count; i++)
        {
            sb.Append(i > 0 ? "," : "");
            Write(sb, changes.Added[i], resourceKey);
        }

        sb.Append("],\"updated\":[");
        for (var i = 0; i < changes.Updated.Count; i++)
        {
            sb.Append(i > 0 ? "," : "");
            Write(sb, changes.Updated[i], resourceKey);
        }

        sb.Append("],\"removed\":[");
        for (var i = 0; i < changes.Removed.Count; i++)
        {
            sb.Append(i > 0 ? "," : "");
            Json.String(sb, changes.Removed[i]);
        }

        return sb.Append("]}").ToString();
    }

    private static void Write(StringBuilder sb, RecurringSeries s, Func<int, string?>? resourceKey)
    {
        string Key(int r) => resourceKey?.Invoke(r) ?? TimeText.Int(r);
        sb.Append("{\"id\":");
        Json.String(sb, s.Id);
        sb.Append(",\"name\":");
        Json.String(sb, s.Name);
        sb.Append(",\"resource\":");
        Json.String(sb, Key(s.ResourceId));
        sb.Append(",\"start\":\"").Append(Json.Iso(s.Start)).Append("\",\"workHours\":").Append(TimeText.Num(s.Work.TotalHours, 4));
        sb.Append(",\"rule\":");
        Json.String(sb, s.Rule.ToString());
        if (s.SkipNonWorking)
        {
            sb.Append(",\"skipNonWorking\":true");
        }

        var ex = new List<DateTime>(s.Exceptions);
        ex.Sort();
        sb.Append(",\"exdates\":[");
        for (var i = 0; i < ex.Count; i++)
        {
            sb.Append(i > 0 ? ",\"" : "\"").Append(Json.Iso(ex[i])).Append('"');
        }

        sb.Append("],\"rdates\":[");
        for (var i = 0; i < s.ExtraDates.Count; i++)
        {
            sb.Append(i > 0 ? ",\"" : "\"").Append(Json.Iso(s.ExtraDates[i])).Append('"');
        }

        sb.Append("],\"overrides\":[");
        var keys = new List<DateTime>(s.Overrides.Keys);
        keys.Sort();
        for (var i = 0; i < keys.Count; i++)
        {
            var o = s.Overrides[keys[i]];
            sb.Append(i > 0 ? ",{\"date\":\"" : "{\"date\":\"").Append(Json.Iso(keys[i])).Append('"');
            if (o.Start is { } start)
            {
                sb.Append(",\"start\":\"").Append(Json.Iso(start)).Append('"');
            }

            if (o.Work is { } work)
            {
                sb.Append(",\"workHours\":").Append(TimeText.Num(work.TotalHours, 4));
            }

            if (o.Name is { } name)
            {
                sb.Append(",\"name\":");
                Json.String(sb, name);
            }

            if (o.ResourceId is int r)
            {
                sb.Append(",\"resource\":");
                Json.String(sb, Key(r));
            }

            sb.Append('}');
        }

        sb.Append("]}");
    }
}
