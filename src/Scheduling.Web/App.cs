using System.Diagnostics;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Web;

/// <summary>
/// The spike: a generated project (?resources=1000&amp;events=20 by default: 20,000 events, 15,000
/// dependencies) scheduled in WebAssembly and shown on the virtualized timeline.
/// </summary>
public sealed class App : Component
{
    protected override Node Build()
    {
        var (resources, perResource) = ReadSize(AppJs.Search());
        var sw = Stopwatch.StartNew();
        var schedule = DemoProject.Create(resources, perResource, shifts: true);
        var createMs = sw.Elapsed.TotalMilliseconds;
        AppJs.Mark("sched:data");
        AppJs.Report(string.Create(CultureInfo.InvariantCulture,
            $"{{\"createMs\":{createMs:0.##},\"events\":{schedule.Events.Count},\"dependencies\":{schedule.DependencyCount}}}"));

        // The demo's jobs are four steps, created in order: colour each bar by its step.
        var m = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.Id % 4 });
        var critical = new Signal<string>("");
        var query = "";

        return Div(
            Class("app"),
            Header(
                Class("toolbar"),
                Attr("data-chrome", "top"),
                Div(Class("brand"), Strong("NetWasm Scheduler"), Span(Class("tag"), "v" + TimelineModel.Version)),
                Input(
                    Type("search"),
                    Id("find"),
                    Class("find"),
                    Attr("placeholder", "Find a job, e.g. Job 42"),
                    Attr("aria-label", "Find an event by name (Enter for the next match)"),
                    OnInput(e => query = e.Value ?? ""),
                    OnKeyDown(e =>
                    {
                        if (e.Key == "Enter")
                        {
                            m.FindNext(query);
                        }
                    })),
                Div([Class("segmented"), Attr("role", "group"), Attr("aria-label", "Zoom"),
                    .. TimelineModel.Zooms.Select((z, i) => (Content)ZoomButton(m, z, i))]),
                Div(
                    Class("segmented"),
                    Attr("role", "group"),
                    Attr("aria-label", "History"),
                    HistoryButton(m, "undo", "Undo", "Ctrl+Z", () => m.History.NextUndo, m.Undo),
                    HistoryButton(m, "redo", "Redo", "Ctrl+Shift+Z", () => m.History.NextRedo, m.Redo)),
                Button(
                    Type("button"),
                    Id("level"),
                    Class("btn"),
                    Attr("title", "Delay events until none overlaps another on its resource, keeping every dependency and calendar (one undo takes it back)"),
                    OnClick(m.Level),
                    "Level"),
                Button(
                    Type("button"),
                    Id("toggle-deps"),
                    Class(() => m.ShowDependencies.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowDependencies.Value ? "true" : "false"),
                    Attr("title", () => m.Zoom.PxPerHour < 6 ? "Lines are drawn at Days and Hours zoom" : "Lines from each event to the events that wait for it"),
                    OnClick(() => m.ShowDependencies.Value = !m.ShowDependencies.Peek()),
                    "Dependencies"),
                Button(
                    Type("button"),
                    Id("toggle-critical"),
                    Class(() => m.ShowCritical.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowCritical.Value ? "true" : "false"),
                    OnClick(() =>
                    {
                        var ms = m.ToggleCritical();
                        critical.Value = m.ShowCritical.Peek()
                            ? string.Create(CultureInfo.InvariantCulture, $"computed in {ms:0.0} ms, then kept current on every drop")
                            : "";
                    }),
                    "Critical path"),
                Div(
                    Class("stats"),
                    Span(Text(() => Stats(m, createMs)))),
                Span(Class("stats critical-note"), Text(() =>
                {
                    if (!m.ShowCritical.Value)
                    {
                        return "";
                    }

                    _ = m.Revision.Value;
                    var count = 0;
                    foreach (var e in schedule.Events)
                    {
                        count += e.Critical ? 1 : 0;
                    }

                    return string.Create(CultureInfo.InvariantCulture, $"Critical path: {count:N0} events, {critical.Value}");
                }))),
            new TimelineView(m).Render(),
            Footer(
                Class("statusbar"),
                Attr("data-chrome", "bottom"),
                // A new element per message, so each one slides in.
                Each(() => new[] { m.LastAction.Value }, s => s, s => Span(Id("last-action"), Class("status-msg"), s)),
                Each(() => m.Selected.Value is int id ? [id] : Array.Empty<int>(), id => id, id => Details(m, id)),
                Credit()));
    }

    // The framework this builds on is somebody else's: say so on the page.
    private static Node Credit() => Span(
        Class("credit"),
        "Special thanks to ", A(Href("https://github.com/matengo/NetWasm.UI"), "NetWasm.UI"),
        " and its creator ", A(Href("https://github.com/matengo"), "matengo"), ".");

    /// <summary>Undo or redo: disabled with nothing to do, and its tooltip names what it would do.</summary>
    private static Node HistoryButton(TimelineModel m, string id, string label, string keys, Func<string?> next, Action run) => Button(
        Type("button"),
        Id(id),
        Class("btn"),
        Attr("disabled", () =>
        {
            _ = m.Revision.Value;
            return next() is null ? "" : null;
        }),
        Attr("title", () =>
        {
            _ = m.Revision.Value;
            return next() is { } what ? $"{label} “{what}” ({keys})" : $"Nothing to {label.ToLowerInvariant()} ({keys})";
        }),
        OnClick(run),
        label);

    private static Node ZoomButton(TimelineModel m, Zoom zoom, int index) => Button(
        Type("button"),
        Attr("data-zoom", zoom.Name),
        Class(() => m.ZoomIndex.Value == index ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.ZoomIndex.Value == index ? "true" : "false"),
        OnClick(() =>
        {
            if (m.ZoomIndex.Peek() != index)
            {
                m.ZoomTo(index);
            }
        }),
        zoom.Name);

    private static string Stats(TimelineModel m, double createMs)
    {
        _ = m.Revision.Value;
        var s = m.Schedule;
        return string.Create(CultureInfo.InvariantCulture,
            $"{s.Events.Count:N0} events · {s.DependencyCount:N0} dependencies · {s.ConflictCount:N0} overlapping · generated and scheduled in {createMs:0} ms");
    }

    private static Node Details(TimelineModel m, int id)
    {
        _ = m.Revision.Value;
        var e = m.Schedule.Events[id];
        var preds = m.Schedule.PredecessorsOf(id).Select(d => m.Schedule.Events[d.From].Name);
        var succs = m.Schedule.SuccessorsOf(id).Select(d => m.Schedule.Events[d.To].Name);
        return Span(
            Id("selected-details"),
            Class("details"),
            Text(() =>
            {
                _ = m.Revision.Value;
                return string.Create(CultureInfo.InvariantCulture,
                    $"Selected: {e.Name} on {m.Schedule.Resources[e.ResourceId].Name}, {e.Start:ddd d MMM HH:mm} – {e.End:ddd d MMM HH:mm}" +
                    $"{(e.Conflict ? ", overlaps" : "")}. After: {Join(preds)}. Before: {Join(succs)}.");
            }));
    }

    private static string Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count == 0 ? "nothing" : string.Join(", ", list);
    }

    /// <summary>?resources=N&amp;events=M (events per resource), clamped to something a browser can hold.</summary>
    private static (int Resources, int PerResource) ReadSize(string search)
    {
        int resources = 1000, perResource = 20;
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2 || !int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            {
                continue;
            }

            if (kv[0] == "resources")
            {
                resources = Math.Clamp(v, 1, 20000);
            }
            else if (kv[0] == "events")
            {
                perResource = Math.Clamp(v, 4, 200);
            }
        }

        return (resources, perResource);
    }
}
