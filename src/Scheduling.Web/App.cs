using System.Diagnostics;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling.Web.Timeline;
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
        var (resources, perResource) = ReadSize(TimelineJs.Search());
        var sw = Stopwatch.StartNew();
        var schedule = DemoProject.Create(resources, perResource);
        var createMs = sw.Elapsed.TotalMilliseconds;
        TimelineJs.Mark("sched:data");
        TimelineJs.Report(string.Create(CultureInfo.InvariantCulture,
            $"{{\"createMs\":{createMs:0.##},\"events\":{schedule.Events.Count},\"dependencies\":{schedule.DependencyCount}}}"));

        var m = new TimelineModel(schedule);
        var critical = new Signal<string>("");

        return Div(
            Class("app"),
            Header(
                Class("toolbar"),
                Attr("data-chrome", "top"),
                Div(Class("brand"), Strong("NetWasm Scheduler"), Span(Class("tag"), "spike")),
                Div([Class("segmented"), Attr("role", "group"), Attr("aria-label", "Zoom"),
                    .. TimelineModel.Zooms.Select((z, i) => (Content)ZoomButton(m, z, i))]),
                Button(
                    Type("button"),
                    Id("toggle-critical"),
                    Class(() => m.ShowCritical.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowCritical.Value ? "true" : "false"),
                    OnClick(() =>
                    {
                        var ms = m.ToggleCritical();
                        critical.Value = m.ShowCritical.Peek()
                            ? string.Create(CultureInfo.InvariantCulture, $"Critical path: {schedule.Events.Count(e => e.Critical):N0} events, computed in {ms:0.0} ms")
                            : "";
                    }),
                    "Critical path"),
                Div(
                    Class("stats"),
                    Span(Text(() => Stats(m, createMs)))),
                Span(Class("stats critical-note"), Text(() => critical.Value))),
            new TimelineView(m).Render(),
            Footer(
                Class("statusbar"),
                Attr("data-chrome", "bottom"),
                Span(Id("last-action"), Text(() => m.LastAction.Value)),
                Each(() => m.Selected.Value is int id ? [id] : Array.Empty<int>(), id => id, id => Details(m, id)),
                Credit()));
    }

    // The framework and the component work this builds on are other people's: say so on the page.
    private static Node Credit() => Span(
        Class("credit"),
        "Special thanks to ", A(Href("https://github.com/matengo/NetWasm.UI"), "NetWasm.UI"),
        " and its creator ", A(Href("https://github.com/matengo"), "matengo"),
        ", and to ", A(Href("https://github.com/blaizio/blaizio"), "Blaizio"), ".");

    private static Node ZoomButton(TimelineModel m, Zoom zoom, int index) => Button(
        Type("button"),
        Attr("data-zoom", zoom.Name),
        Class(() => m.ZoomIndex.Value == index ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.ZoomIndex.Value == index ? "true" : "false"),
        OnClick(() =>
        {
            if (m.ZoomIndex.Peek() != index)
            {
                TimelineJs.ScrollToLeft(m.SetZoom(index));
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
