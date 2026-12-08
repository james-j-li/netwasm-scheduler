using System.Diagnostics;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Web;

/// <summary>
/// The demo: a generated project (?resources=1000&amp;events=20 by default: 20,000 events, 15,000
/// dependencies) scheduled in WebAssembly and shown on the virtualized timeline, with a toolbar, a plain
/// context menu and a small editor of its own, built on the timeline's hooks.
/// </summary>
public sealed class App : Component
{
    protected override Node Build()
    {
        var (resources, perResource) = ReadSize(AppJs.Search());
        var sw = Stopwatch.StartNew();
        // The project starts this week, so that "now" and Today have something to show.
        var today = DateTime.Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddHours(8);
        var schedule = DemoProject.Create(resources, perResource, shifts: true, start: monday);
        var createMs = sw.Elapsed.TotalMilliseconds;
        AppJs.Mark("sched:data");
        AppJs.Report(string.Create(CultureInfo.InvariantCulture,
            $"{{\"createMs\":{createMs:0.##},\"events\":{schedule.EventCount},\"dependencies\":{schedule.DependencyCount}}}"));

        var menu = new Signal<ContextMenuArgs?>(null);
        var editor = new Signal<EditRequestArgs?>(null);
        // "Protect QA": the CanEdit hook refuses every edit to an event on a QA crew.
        var protect = new Signal<bool>(false);

        var m = new TimelineModel(schedule, new TimelineOptions
        {
            // The demo's jobs are four steps, created in order: colour each bar by its step.
            ColourOf = e => e.Id % 4,
            Now = () => DateTime.Now,
            OnContextMenu = args =>
            {
                editor.Value = null;
                menu.Value = args;
            },
            OnEditRequest = args =>
            {
                menu.Value = null;
                editor.Value = args;
            },
            CanEdit = request => !protect.Peek() || !(IsQa(schedule, request.ResourceId)
                || (request.EventId is int id && IsQa(schedule, schedule.Events[id].ResourceId))),
        });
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
                Button(Type("button"), Id("today"), Class("btn"), Attr("title", "Scroll to now"), OnClick(m.GoToToday), "Today"),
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
                Div([Class("segmented"), Attr("role", "group"), Attr("aria-label", "Dependency lines"),
                    .. new[] { DependencyMode.Off, DependencyMode.Focus, DependencyMode.All }.Select(mode => (Content)DependencyButton(m, mode))]),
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
                ViewMenu(m, protect),
                Span(Class("hint"), "Drag on empty space to add an event · F2 or double-click renames · right-click for more"),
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
                Attr("role", "status"),
                Attr("aria-live", "polite"),
                // A new element per message, so each one slides in.
                Each(() => new[] { m.LastAction.Value }, s => s, s => Span(Id("last-action"), Class("status-msg"), s)),
                Each(() => m.Selected.Value is int id ? [id] : Array.Empty<int>(), id => id, id => SelectedDetails(m, id)),
                Credit()),
            Each(() => menu.Value is { } a ? [a] : Array.Empty<ContextMenuArgs>(), a => a, a => ContextMenu(m, a, menu, editor)),
            Each(() => editor.Value is { } a ? [a] : Array.Empty<EditRequestArgs>(), a => a, a => Editor(m, a, editor)));
    }

    private static bool IsQa(Schedule s, int resourceId) => s.Resources[resourceId].Name.StartsWith("QA", StringComparison.Ordinal);

    // ---- the menu and the editor: plain HTML, through the timeline's hooks --------------------------

    /// <summary>
    /// The context menu: what to do with the event under the pointer (or with the empty space there).
    /// A transparent layer under it closes it on a click elsewhere; Escape closes it too.
    /// </summary>
    private static Node ContextMenu(TimelineModel m, ContextMenuArgs a, Signal<ContextMenuArgs?> menu, Signal<EditRequestArgs?> editor)
    {
        var s = m.Schedule;
        void Close() => menu.Value = null;
        Node Item(string id, string label, Action run, bool enabled = true) => Button(
            Type("button"),
            Id(id),
            Class("menu-item"),
            Attr("role", "menuitem"),
            Attr("disabled", () => enabled ? null : ""),
            OnClick(() =>
            {
                Close();
                run();
            }),
            label);

        var items = new List<Content>();
        string title;
        if (a.EventId is int eventId)
        {
            var e = s.Events[eventId];
            title = e.Name;
            var predecessor = s.PredecessorsOf(eventId).Select(d => s.Events[d.From]).OrderByDescending(p => p.End).FirstOrDefault();
            var successor = s.SuccessorsOf(eventId).Select(d => s.Events[d.To]).OrderBy(x => x.Start).FirstOrDefault();
            items.Add(Item("menu-rename", "Rename (F2)", () => m.StartRename(eventId), !m.ReadOnly.Peek()));
            items.Add(Item("menu-edit", "Edit… (Shift+Enter)", () => m.RequestEdit(eventId), !m.ReadOnly.Peek()));
            items.Add(Item("menu-delete", "Delete (Del)", () => m.Delete(eventId), !m.ReadOnly.Peek()));
            items.Add(Item("menu-predecessor", predecessor is null ? "Waits for nothing" : $"Go to what it waits for: {predecessor.Name}", () =>
            {
                if (predecessor is not null)
                {
                    m.Reveal(predecessor.Id);
                }
            }, predecessor is not null));
            items.Add(Item("menu-successor", successor is null ? "Nothing waits for it" : $"Go to what waits for it: {successor.Name}", () =>
            {
                if (successor is not null)
                {
                    m.Reveal(successor.Id);
                }
            }, successor is not null));
        }
        else
        {
            var at = new DateTime(a.Time.Year, a.Time.Month, a.Time.Day, a.Time.Hour, 0, 0);
            title = $"{s.Resources[a.ResourceId].Name}, {at.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture)}";
            items.Add(Item("menu-new", "New event here (4 h)", () => m.Create(a.ResourceId, at, TimeSpan.FromHours(4)), !m.ReadOnly.Peek()));
            items.Add(Item("menu-today", "Go to today", m.GoToToday));
        }

        AppJs.FocusSoon(".ctx-menu .menu-item:not([disabled])");
        Element? layer = null;
        return layer = Div(
            Class("menu-layer"),
            OnClick(e =>
            {
                if (e.IsTarget(layer!))
                {
                    Close();
                }
            }),
            Div([
                Class("ctx-menu"),
                Attr("role", "menu"),
                Attr("aria-label", title),
                Style(Place(a.ClientX, a.ClientY)),
                OnKeyDown(e =>
                {
                    if (e.Key == "Escape")
                    {
                        Close();
                        AppJs.FocusSoon(".tl-viewport");
                    }
                }),
                Div(Class("menu-title"), title),
                .. items]));
    }

    /// <summary>The editor the timeline asks for (Enter twice, Shift+Enter, "Edit…"): a name and the work, beside the bar.</summary>
    private static Node Editor(TimelineModel m, EditRequestArgs a, Signal<EditRequestArgs?> editor)
    {
        var e = m.Schedule.Events[a.EventId];
        var name = e.Name;
        var hours = e.Work.TotalHours.ToString("0.##", CultureInfo.InvariantCulture);
        void Close()
        {
            editor.Value = null;
            AppJs.FocusSoon(".tl-viewport");
        }

        void Save()
        {
            editor.Value = null;
            m.Rename(a.EventId, name);
            if (double.TryParse(hours, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0 && TimeSpan.FromHours(h) != e.Work)
            {
                m.SetWork(a.EventId, TimeSpan.FromMinutes(Math.Max(15, Math.Round(h * 4) * 15)));
            }

            AppJs.FocusSoon(".tl-viewport");
        }

        AppJs.FocusSoon(".editor input");
        Element? layer = null;
        return layer = Div(
            Class("menu-layer"),
            OnClick(ev =>
            {
                if (ev.IsTarget(layer!))
                {
                    Close();
                }
            }),
            Form(
                Class("editor"),
                Attr("role", "dialog"),
                Attr("aria-label", "Edit " + e.Name),
                Style(Place(a.Left, a.Top + a.Height + 6)),
                OnSubmit(_ => Save()),
                OnKeyDown(ev =>
                {
                    if (ev.Key == "Escape")
                    {
                        Close();
                    }
                }),
                El("label", Span("Name"), Input(Type("text"), Id("editor-name"), Value(() => name), OnInput(ev => name = ev.Value ?? ""))),
                El("label", Span("Work (hours)"), Input(Type("number"), Id("editor-work"), Attr("min", "0.25"), Attr("step", "0.25"), Value(() => hours), OnInput(ev => hours = ev.Value ?? ""))),
                Div(Class("editor-actions"),
                    Button(Type("button"), Class("btn"), OnClick(Close), "Cancel"),
                    Button(Type("submit"), Class("btn active"), "Save"))));
    }

    /// <summary>Fixed at a client point, kept inside the window.</summary>
    private static string Place(double x, double y) => string.Create(CultureInfo.InvariantCulture,
        $"left:min({x:0}px, calc(100vw - 17rem));top:min({y:0}px, calc(100vh - 16rem))");

    /// <summary>Row height, bar style, zebra rows, read-only and the CanEdit demo, in a plain disclosure.</summary>
    private static Node ViewMenu(TimelineModel m, Signal<bool> protect) => El(
        "details",
        Class("view-menu"),
        El("summary", Class("btn"), Id("view-menu"), "View"),
        Div(
            Class("view-panel"),
            Div(Class("view-row"), Span("Rows"),
                Div([Class("segmented"), Attr("role", "group"), Attr("aria-label", "Row height"),
                    .. new[] { TimelineDensity.Compact, TimelineDensity.Default, TimelineDensity.Comfortable }.Select(d => (Content)Button(
                        Type("button"),
                        Attr("data-density", d.ToString()),
                        Class(() => m.Density.Value == d ? "btn active" : "btn"),
                        Attr("aria-pressed", () => m.Density.Value == d ? "true" : "false"),
                        OnClick(() => m.SetDensity(d)),
                        d.ToString()))])),
            Div(Class("view-row"), Span("Bars"),
                Div([Class("segmented"), Attr("role", "group"), Attr("aria-label", "Bar style"),
                    .. new[] { BarStyle.Soft, BarStyle.Solid }.Select(b => (Content)Button(
                        Type("button"),
                        Attr("data-bar-style", b.ToString()),
                        Class(() => m.BarStyle.Value == b ? "btn active" : "btn"),
                        Attr("aria-pressed", () => m.BarStyle.Value == b ? "true" : "false"),
                        OnClick(() => m.BarStyle.Value = b),
                        b.ToString()))])),
            Toggle("toggle-zebra", "Zebra rows", m.Zebra, "Shade every other row"),
            Toggle("toggle-readonly", "Read-only", m.ReadOnly, "Nothing can be changed; selecting, find and hover still work"),
            Toggle("toggle-protect", "Protect QA crews", protect, "The CanEdit hook refuses every edit to an event on a QA crew")));

    private static Node Toggle(string id, string label, Signal<bool> on, string title) => El(
        "label",
        Class("view-row check"),
        Attr("title", title),
        Input([Type("checkbox"), Id(id), .. Bind(on)]),
        Span(label));

    // ---- the toolbar ----------------------------------------------------------------------------------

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
            return next() is null || m.ReadOnly.Value ? "" : null;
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

    private static Node DependencyButton(TimelineModel m, DependencyMode mode) => Button(
        Type("button"),
        Attr("data-deps", mode.ToString()),
        Class(() => m.DependencyMode.Value == mode ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.DependencyMode.Value == mode ? "true" : "false"),
        Attr("title", () => m.Zoom.PxPerHour < 6 ? "Lines are drawn at Days and Hours zoom" : mode switch
        {
            DependencyMode.Off => "No dependency lines",
            DependencyMode.Focus => "Lines of the selected event and the one under the pointer",
            _ => "Every line on screen",
        }),
        OnClick(() => m.DependencyMode.Value = mode),
        mode == DependencyMode.Off ? "No lines" : mode == DependencyMode.Focus ? "Focus" : "All lines");

    private static string Stats(TimelineModel m, double createMs)
    {
        _ = m.Revision.Value;
        var s = m.Schedule;
        return string.Create(CultureInfo.InvariantCulture,
            $"{s.EventCount:N0} events · {s.DependencyCount:N0} dependencies · {s.ConflictCount:N0} overlapping · generated and scheduled in {createMs:0} ms");
    }

    private static Node SelectedDetails(TimelineModel m, int id)
    {
        var s = m.Schedule;
        return Span(
            Id("selected-details"),
            Class("details"),
            Text(() =>
            {
                _ = m.Revision.Value;
                var e = s.Events[id];
                if (e.IsRemoved)
                {
                    return "";
                }

                var preds = s.PredecessorsOf(id).Select(d => s.Events[d.From].Name);
                var succs = s.SuccessorsOf(id).Select(d => s.Events[d.To].Name);
                return string.Create(CultureInfo.InvariantCulture,
                    $"Selected: {e.Name} on {s.Resources[e.ResourceId].Name}, {e.Start:ddd d MMM HH:mm} – {e.End:ddd d MMM HH:mm}" +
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
