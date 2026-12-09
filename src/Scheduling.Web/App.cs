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
        // An old ?demo= link never gets here: index.html sends it on to demos/ (src/Scheduling.Gallery).
        var search = AppJs.Search();
        var (resources, perResource) = ReadSize(search);
        var sw = Stopwatch.StartNew();
        // The project starts this week, so that "now" and Today have something to show.
        var today = TimelineModel.LocalNow().Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddHours(8);
        var schedule = DemoProject.Create(resources, perResource, shifts: true, start: monday, rules: Flag(search, "rules") > 0);
        AddMilestonesAndProgress(schedule);
        var createMs = sw.Elapsed.TotalMilliseconds;
        AppJs.Mark("sched:data");
        AppJs.Report(string.Create(CultureInfo.InvariantCulture,
            $"{{\"createMs\":{TimeText.Num(createMs)},\"events\":{schedule.EventCount},\"dependencies\":{schedule.DependencyCount}}}"));

        var menu = new Signal<ContextMenuArgs?>(null);
        var editor = new Signal<EditRequestArgs?>(null);
        var linkEditor = new Signal<DependencyRequestArgs?>(null);
        var rowMenu = new Signal<RowContextMenuArgs?>(null);
        // ?content=1 shows the BarContent hook: a badge with how much is done, the resource on a second line.
        var content = Flag(search, "content") > 0;
        // "Protect QA": the CanEdit hook refuses every edit to an event on a QA crew.
        var protect = new Signal<bool>(false);
        // The resource grid: who each crew is (Resource.Tag), and columns for it unless ?grid=0.
        foreach (var r in schedule.Resources)
        {
            r.Tag = CrewInfo.For(r);
        }

        var grid = Word(search, "grid") != "0";

        var m = new TimelineModel(schedule, new TimelineOptions
        {
            // The demo's jobs are four steps, created in order: colour each bar by its step (milestones amber).
            ColourOf = e => e.IsMilestone ? 6 : e.Id % 4,
            Now = TimelineModel.LocalNow,
            OnContextMenu = args =>
            {
                editor.Value = null;
                linkEditor.Value = null;
                menu.Value = args;
            },
            // A right-click on a grid row or a group header: a host would open its row menu; this demo names the row in the status bar.
            OnRowContextMenu = args => rowMenu.Value = args,
            OnEditRequest = args =>
            {
                menu.Value = null;
                linkEditor.Value = null;
                editor.Value = args;
            },
            OnDependencyRequest = args =>
            {
                menu.Value = null;
                editor.Value = null;
                linkEditor.Value = args;
            },
            BarContent = content
                ? e => new BarContent(e.Name, schedule.Resources[e.ResourceId].Name, e.PercentDone > 0 ? Percent(e.PercentDone) : null)
                : null,
            CanEdit = request => !protect.Peek() || !(IsQa(schedule, request.ResourceId)
                || (request.EventId is int id && IsQa(schedule, schedule.Events[id].ResourceId))),
            Columns = grid ? CrewColumns() : null,
            // ?group=1 groups the crews by department; ?tree=1 puts each crew under its department's first.
            GroupBy = Word(search, "group") == "1" ? Department : null,
            ParentOf = Word(search, "tree") == "1" ? r => r.Id >= DemoDepartments ? r.Id % DemoDepartments : null : null,
            Layout = Word(search, "layout") switch { "pack" => EventLayout.Pack, "overlap" => EventLayout.Overlap, _ => EventLayout.Stack },
            // ?minimap=1 starts with the minimap shown; ?summary=events or hours with the summary row.
            Minimap = Word(search, "minimap") == "1",
            Summary = Word(search, "summary") switch { "events" => SummaryMode.Events, "hours" => SummaryMode.Hours, _ => SummaryMode.Off },
        });
        // ?hist=50: the first fifty crews show their histograms (for the benchmark).
        for (var r = 0; r < Math.Min(schedule.Resources.Count, Flag(search, "hist")); r++)
        {
            m.ShowHistogram(r, true);
        }

        // ?scale=0.165 starts at that scale (px an hour); ?zoom=Months at a preset.
        if (TimeText.TryNum(Word(search, "scale"), out var startScale))
        {
            m.SetScale(startScale);
        }
        else if (Word(search, "zoom") is { Length: > 0 } preset)
        {
            m.ZoomToPreset(preset);
        }
        if (Word(search, "filter") is { Length: > 0 } filterText)
        {
            m.FilterResources(filterText.Replace("%20", " "));
        }

        if (Word(search, "finished") is "dim" or "hide")
        {
            m.FilterMode.Value = Word(search, "finished") == "dim" ? FilterMode.Dim : FilterMode.Hide;
            m.EventFilter.Value = Unfinished;
        }

        if (Word(search, "sort") is { Length: > 0 } sortBy)
        {
            m.Sort(sortBy, Word(search, "desc") == "1" ? SortDirection.Descending : SortDirection.Ascending);
        }

        var critical = new Signal<string>("");
        var query = "";
        m.SetRanges(DemoRanges(schedule, monday, Flag(search, "ranges")));
        if (Flag(search, "select") is int select and > 0)
        {
            // For the benchmark: a large selection, on the rows and days on screen at the start.
            // Resource by resource, each one's in start order (EventsOn keeps them sorted).
            var ids = new List<int>(select);
            for (var r = 0; r < schedule.Resources.Count && ids.Count < select; r++)
            {
                foreach (var e in schedule.EventsOn(r))
                {
                    if (e.Start < monday.AddDays(14) && ids.Count < select)
                    {
                        ids.Add(e.Id);
                    }
                }
            }

            m.SelectMany(ids);
        }

        return Div(
            Class("app"),
            Header(
                Class("toolbar"),
                Attr("data-chrome", "top"),
                Div(Class("brand"), Strong("NetWasm Scheduler"), Span(Class("tag"), "v" + TimelineModel.Version)),
                A(Href("demos/"), Id("feature-demos"), Class("btn"), Attr("title", "Every feature on its own, in small demos"), "Feature demos"),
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
                Input(
                    Type("search"),
                    Id("filter-rows"),
                    Class("find filter"),
                    Attr("placeholder", "Filter rows"),
                    Attr("aria-label", "Show only the crews whose name, role or status contains this"),
                    Value(m.FilterText ?? ""),
                    OnInput(e => m.FilterResources(e.Value))),
                Button(
                    Type("button"),
                    Id("toggle-group"),
                    Class(() => m.GroupBy.Value is null ? "btn" : "btn active"),
                    Attr("aria-pressed", () => m.GroupBy.Value is null ? "false" : "true"),
                    Attr("title", "Group the crews by department"),
                    OnClick(() => m.SetGroupBy(m.GroupBy.Peek() is null ? Department : null)),
                    "Group"),
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Overlapping events"),
                    LayoutButton(m, EventLayout.Stack, "Stack"), LayoutButton(m, EventLayout.Pack, "Pack"), LayoutButton(m, EventLayout.Overlap, "Overlap")),
                ZoomControls(m),
                Button(
                    Type("button"),
                    Id("toggle-minimap"),
                    Class(() => m.ShowMinimap.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowMinimap.Value ? "true" : "false"),
                    Attr("title", "The whole project in a strip under the timeline; drag its frame to move, its edges to zoom"),
                    OnClick(() => m.SetMinimap(!m.ShowMinimap.Peek())),
                    "Minimap"),
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Summary row"),
                    SummaryButton(m, SummaryMode.Off, "No summary"), SummaryButton(m, SummaryMode.Events, "Events"), SummaryButton(m, SummaryMode.Hours, "Hours")),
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
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Dependency lines"),
                    DependencyButton(m, DependencyMode.Off), DependencyButton(m, DependencyMode.Focus), DependencyButton(m, DependencyMode.All)),
                Button(
                    Type("button"),
                    Id("toggle-critical"),
                    Class(() => m.ShowCritical.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowCritical.Value ? "true" : "false"),
                    OnClick(() =>
                    {
                        var ms = m.ToggleCritical();
                        critical.Value = m.ShowCritical.Peek()
                            ? string.Create(CultureInfo.InvariantCulture, $"computed in {TimeText.Num(ms, 1)} ms, then kept current on every drop")
                            : "";
                    }),
                    "Critical path"),
                Button(
                    Type("button"),
                    Id("toggle-ranges"),
                    Class(() => m.ShowRanges.Value ? "btn active" : "btn"),
                    Attr("aria-pressed", () => m.ShowRanges.Value ? "true" : "false"),
                    Attr("title", "Time ranges: maintenance, a deadline, crews in training"),
                    OnClick(() => m.ShowRanges.Value = !m.ShowRanges.Peek()),
                    "Ranges"),
                ViewMenu(m, protect),
                Span(Class("hint desk"), "Drag on empty space to add an event, Alt+click for a milestone · drag the dot at a bar's end to link · F2 renames · right-click for more"),
                Span(Class("hint touch"), "Swipe to scroll · hold a bar to move it, or empty space to add one · tap a bar for its handles, again to edit · hold still for more"),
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

                    return string.Create(CultureInfo.InvariantCulture, $"Critical path: {TimeText.Thousands(count)} events, {critical.Value}");
                }))),
            new TimelineView(m).Render(),
            Footer(
                Class("statusbar"),
                Attr("data-chrome", "bottom"),
                Attr("role", "status"),
                Attr("aria-live", "polite"),
                Attr("data-row-menu", () => rowMenu.Value is { } a ? a.ResourceId is int r ? schedule.Resources[r].Name : a.Group ?? "" : ""),
                // A new element per message, so each one slides in.
                Each(() => new[] { m.LastAction.Value }, s => s, s => Span(Id("last-action"), Class("status-msg"), s)),
                // 0.6.1: selection mode (a long press, then taps): how many, and the way out.
                Button(Type("button"), Id("selecting-done"), Class(() => m.SelectionMode.Value ? "btn selecting" : "btn selecting off"), OnClick(m.ClearSelection),
                    Text(() => TimeText.Thousands(m.Selection.Value.Count) + " selected · Done")),
                Each(() => m.Selected.Value is int id ? [id] : Array.Empty<int>(), id => id, id => SelectedDetails(m, id)),
                Credit()),
            Each(() => menu.Value is { } a ? [a] : Array.Empty<ContextMenuArgs>(), a => a, a => ContextMenu(m, a, menu, editor)),
            Each(() => editor.Value is { } a ? [a] : Array.Empty<EditRequestArgs>(), a => a, a => Editor(m, a, editor)),
            Each(() => linkEditor.Value is { } a ? [a] : Array.Empty<DependencyRequestArgs>(), a => a, a => LinkEditor(m, a, linkEditor)));
    }

    private static string Percent(double done) => TimeText.Num((done * 100), 0) + "%";

    /// <summary>
    /// A milestone after every fiftieth job or so ("Job 1 · Ship", waiting for its inspection), and progress
    /// on what has started or starts within the next few days. Cheap: one pass, and a placement per milestone.
    /// </summary>
    private static void AddMilestonesAndProgress(Schedule schedule)
    {
        var now = TimelineModel.LocalNow().AddDays(4);
        foreach (var e in schedule.Events)
        {
            if (e.Start < now)
            {
                var done = Math.Min(Math.Max((now - e.Start).TotalHours / Math.Max(1, (e.End - e.Start).TotalHours), 0), 1);
                schedule.SetPercentDone(e.Id, Math.Round(done * 20) / 20);
            }
        }

        var jobs = schedule.Events.Count / 4;
        var step = Math.Max(1, jobs / 50);
        for (var j = 0; j < jobs; j += step)
        {
            var inspect = schedule.Events[j * 4 + 3];
            var ship = schedule.AddEvent($"Job {j + 1} · Ship", inspect.ResourceId, TimeSpan.Zero);
            schedule.AddDependency(inspect.Id, ship.Id);
            schedule.Reschedule(ship.Id);
        }
    }

    /// <summary>
    /// The demo's time ranges: maintenance across every crew, a "Ship by" deadline, two crews away for a
    /// while; and <paramref name="extra"/> more (?ranges=200, for the benchmark).
    /// </summary>
    private static List<TimeRange> DemoRanges(Schedule schedule, DateTime monday, int extra)
    {
        var day = monday.Date;
        var count = schedule.Resources.Count;
        var ranges = new List<TimeRange>
        {
            new("maintenance", "Maintenance", day.AddDays(7).AddHours(8), day.AddDays(8).AddHours(17), null, RangeTone.Warning),
            new("ship-by", "Ship by", day.AddDays(60).AddHours(17), day.AddDays(60).AddHours(17), null, RangeTone.Danger),
            new("training", "Training", day.AddDays(2).AddHours(8), day.AddDays(4).AddHours(17), 0, RangeTone.Accent),
        };
        if (count > 6)
        {
            ranges.Add(new("service", "Machine service", day.AddDays(8), day.AddDays(10), 6, RangeTone.Neutral));
        }

        for (var i = 0; i < extra; i++)
        {
            var start = day.AddDays(i * 3 % 70).AddHours(8);
            ranges.Add(i % 4 == 0
                ? new($"extra-{i}", $"Window {i}", start, start.AddDays(1), null, RangeTone.Accent)
                : new($"extra-{i}", $"Away {i}", start, start.AddDays(1 + i % 2), i * 37 % count, (RangeTone)(i % 4)));
        }

        return ranges;
    }

    /// <summary>The demo's own editor for a link (the OnDependencyRequest hook): its lag, or remove it.</summary>
    private static Node LinkEditor(TimelineModel m, DependencyRequestArgs a, Signal<DependencyRequestArgs?> open)
    {
        var s = m.Schedule;
        var hours = TimeText.Num((s.LagOf(a.From, a.To) ?? TimeSpan.Zero).TotalHours);
        void Close()
        {
            open.Value = null;
            AppJs.FocusSoon(".tl-viewport");
        }

        void Save()
        {
            if (TimeText.TryNum(hours, out var h))
            {
                m.SetLag(a.From, a.To, TimeSpan.FromMinutes(Math.Round(h * 4) * 15));
            }

            Close();
        }

        AppJs.FocusSoon(".link-editor input");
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
                Class("editor link-editor"),
                Attr("role", "dialog"),
                Attr("aria-label", $"Link from {s.Events[a.From].Name} to {s.Events[a.To].Name}"),
                Style(Place(a.ClientX, a.ClientY + 10)),
                OnSubmit(_ => Save()),
                OnKeyDown(ev =>
                {
                    if (ev.Key == "Escape")
                    {
                        Close();
                    }
                }),
                Div(Class("menu-title"), $"{s.Events[a.To].Name} waits for {s.Events[a.From].Name}"),
                El("label", Span("Lag (working hours)"), Input(Type("number"), Id("link-lag"), Attr("step", "0.25"), Value(() => hours), OnInput(ev => hours = ev.Value ?? ""))),
                Div(Class("editor-actions"),
                    Button(Type("button"), Id("link-remove"), Class("btn"), OnClick(() =>
                    {
                        m.Unlink(a.From, a.To);
                        Close();
                    }), "Remove link"),
                    Button(Type("button"), Class("btn"), OnClick(Close), "Cancel"),
                    Button(Type("submit"), Id("link-save"), Class("btn active"), "Save"))));
    }

    /// <summary>A number from the query string (?ranges=200), or 0.</summary>
    private static int Flag(string search, string name)
    {
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            if (kv.Length == 2 && kv[0] == name && TimeText.TryInt(kv[1], out var v))
            {
                return Math.Min(Math.Max(v, 0), 5000);
            }
        }

        return 0;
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
            ScheduledEvent? predecessor = null, successor = null;
            foreach (var d in s.PredecessorsOf(eventId))
            {
                predecessor = predecessor is null || s.Events[d.From].End > predecessor.End ? s.Events[d.From] : predecessor;
            }

            foreach (var d in s.SuccessorsOf(eventId))
            {
                successor = successor is null || s.Events[d.To].Start < successor.Start ? s.Events[d.To] : successor;
            }

            items.Add(Item("menu-rename", "Rename (F2)", () => m.StartRename(eventId), !m.ReadOnly.Peek()));
            items.Add(Item("menu-edit", "Edit… (Shift+Enter)", () => m.RequestEdit(eventId), !m.ReadOnly.Peek()));
            items.Add(Item("menu-delete", "Delete (Del)", () => m.Delete(eventId), !m.ReadOnly.Peek()));
            // 0.6.1: what a finger cannot do with a modifier key (TouchActions).
            // (Plain calls rather than RunTouchAction keep this download small; a.Actions says what applies.)
            items.Add(Item("menu-several", "Select several (Ctrl+click)", () => m.SetSelectionMode(true)));
            items.Add(Item("menu-pin", "Pin it where it is", () => m.Pin(eventId), (a.Actions & TouchActions.PinHere) != 0));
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
            title = $"{s.Resources[a.ResourceId].Name}, {TimeText.DateAndTime(at)}";
            items.Add(Item("menu-new", "New event here (4 h)", () => m.Create(a.ResourceId, at, TimeSpan.FromHours(4)), !m.ReadOnly.Peek()));
            items.Add(Item("menu-milestone", "Milestone here (Alt+click)", () => m.Create(a.ResourceId, at, TimeSpan.Zero, "Milestone"), (a.Actions & TouchActions.Milestone) != 0));
            items.Add(Item("menu-paste", "Paste here (Ctrl+V)", () => m.Paste(a.ResourceId, at), (a.Actions & TouchActions.Paste) != 0));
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

    private static Node RowMenu(TimelineModel m, RowContextMenuArgs a, Signal<RowContextMenuArgs?> rowMenu)
    {
        void Close() => rowMenu.Value = null;
        Node Item(string id, string label, Action run) => Button(
            Type("button"),
            Id(id),
            Class("menu-item"),
            Attr("role", "menuitem"),
            OnClick(() =>
            {
                Close();
                run();
            }),
            label);

        string title;
        Node item;
        if (a.ResourceId is int r)
        {
            title = m.Schedule.Resources[r].Name;
            var shown = m.HasHistogram(r);
            item = Item("rowmenu-hist", shown ? "Hide its histogram" : "Show its histogram", () => m.ShowHistogram(r, !shown));
        }
        else
        {
            var group = a.Group ?? "";
            title = group.Length == 0 ? "(none)" : group;
            var folded = m.IsCollapsed(group);
            item = Item("rowmenu-fold", folded ? "Unfold this group" : "Fold this group", () =>
            {
                if (folded)
                {
                    m.Expand(group);
                }
                else
                {
                    m.Collapse(group);
                }
            });
        }

        AppJs.FocusSoon(".ctx-menu .menu-item");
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
            Div(
                Class("ctx-menu"),
                Id("row-menu"),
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
                item));
    }

    /// <summary>
    /// The editor the timeline asks for (Enter twice, Shift+Enter, "Edit…"): the name, the work and how much
    /// is done, beside the bar, saved with TimelineModel.Edit as one undo step.
    /// </summary>
    private static Node Editor(TimelineModel m, EditRequestArgs a, Signal<EditRequestArgs?> editor)
    {
        var e = m.Schedule.Events[a.EventId];
        var name = e.Name;
        var hours = TimeText.Num(e.Work.TotalHours);
        var done = TimeText.Num((e.PercentDone * 100), 0);
        void Close()
        {
            editor.Value = null;
            AppJs.FocusSoon(".tl-viewport");
        }

        void Save()
        {
            editor.Value = null;
            TimeSpan? work = TimeText.TryNum(hours, out var h) && h >= 0
                ? TimeSpan.FromMinutes(Math.Round(h * 4) * 15)
                : null;
            double? percent = TimeText.TryNum(done, out var d) ? d / 100 : null;
            m.Edit(a.EventId, name: name, work: work, percentDone: percent);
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
                El("label", Span("Work (hours, 0 for a milestone)"), Input(Type("number"), Id("editor-work"), Attr("min", "0"), Attr("step", "0.25"), Value(() => hours), OnInput(ev => hours = ev.Value ?? ""))),
                El("label", Span("Done (%)"), Input(Type("number"), Id("editor-done"), Attr("min", "0"), Attr("max", "100"), Attr("step", "5"), Value(() => done), OnInput(ev => done = ev.Value ?? ""))),
                Div(Class("editor-actions"),
                    Button(Type("button"), Class("btn"), OnClick(Close), "Cancel"),
                    Button(Type("submit"), Id("editor-save"), Class("btn active"), "Save"))));
    }

    /// <summary>Fixed at a client point, kept inside the window.</summary>
    private static string Place(double x, double y) => string.Create(CultureInfo.InvariantCulture,
        $"left:min({TimeText.Num(x, 0)}px, calc(100vw - 17rem));top:min({TimeText.Num(y, 0)}px, calc(100vh - 16rem))");

    /// <summary>Row height, bar style, zebra rows, read-only and the CanEdit demo, in a plain disclosure.</summary>
    private static Node ViewMenu(TimelineModel m, Signal<bool> protect) => El(
        "details",
        Class("view-menu"),
        El("summary", Class("btn"), Id("view-menu"), "View"),
        Div(
            Class("view-panel"),
            Div(Class("view-row"), Span("Rows"),
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Row height"),
                    DensityButton(m, TimelineDensity.Compact, "Compact"), DensityButton(m, TimelineDensity.Default, "Default"), DensityButton(m, TimelineDensity.Comfortable, "Comfortable"))),
            Div(Class("view-row"), Span("Bars"),
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Bar style"),
                    BarStyleButton(m, BarStyle.Soft, "Soft"), BarStyleButton(m, BarStyle.Solid, "Solid"))),
            Div(Class("view-row"), Span("Finished"),
                Div(Class("segmented"), Attr("role", "group"), Attr("aria-label", "Finished events"),
                    FinishedButton(m, null, "Show"), FinishedButton(m, FilterMode.Dim, "Dim"), FinishedButton(m, FilterMode.Hide, "Hide"))),
            Toggle("toggle-zebra", "Zebra rows", m.Zebra, "Shade every other row"),
            El("label", Class("view-row check"), Attr("title", "Booked time against capacity under every row (H on a row toggles its own)"),
                Input(Type("checkbox"), Id("toggle-histograms"), OnClick(() => m.ShowAllHistograms(m.HistogramCount < m.Schedule.Resources.Count))), Span("All histograms")),
            Toggle("toggle-readonly", "Read-only", m.ReadOnly, "Nothing can be changed; selecting, find and hover still work"),
            Toggle("toggle-protect", "Protect QA crews", protect, "The CanEdit hook refuses every edit to an event on a QA crew")));

    private static Node LayoutButton(TimelineModel m, EventLayout layout, string name) => Button(
        Type("button"),
        Attr("data-layout", name),
        Class(() => m.EventLayout.Value == layout ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.EventLayout.Value == layout ? "true" : "false"),
        Attr("title", layout switch
        {
            EventLayout.Pack => "Overlapping events share one row height in thinner lanes",
            EventLayout.Overlap => "Overlapping events are drawn over each other, offset",
            _ => "Overlapping events each get a lane; the row grows",
        }),
        OnClick(() => m.SetLayout(layout)),
        name);

    /// <summary>The event filter: finished events (100% done) shown, dimmed or hidden.</summary>
    private static Node FinishedButton(TimelineModel m, FilterMode? mode, string name) => Button(
        Type("button"),
        Attr("data-finished", name),
        Class(() => (m.EventFilter.Value is null ? mode is null : mode == m.FilterMode.Value) ? "btn active" : "btn"),
        OnClick(() =>
        {
            if (mode is FilterMode f)
            {
                m.FilterMode.Value = f;
                m.EventFilter.Value = Unfinished;
            }
            else
            {
                m.EventFilter.Value = null;
            }
        }),
        name);

    private static readonly Func<ScheduledEvent, bool> Unfinished = e => e.PercentDone < 1;

    private const int DemoDepartments = 8;

    private static readonly Func<Resource, string> Department = r => ((CrewInfo)r.Tag!).Department;

    /// <summary>The demo's grid: the crew, its role, its status and its load on screen.</summary>
    private static TimelineColumn[] CrewColumns() =>
    [
        TimelineColumn.Name("Crew", 190),
        new() { Id = "role", Header = "Role", Width = 104, MinWidth = 64, Kind = ColumnKind.Text, Value = r => ((CrewInfo)r.Tag!).Role },
        new() { Id = "status", Header = "Status", Width = 100, MinWidth = 72, Kind = ColumnKind.Badge, Value = r => ((CrewInfo)r.Tag!).Status, Tone = r => ((CrewInfo)r.Tag!).Tone },
        new() { Id = "load", Header = "Load", Width = 116, MinWidth = 80, Kind = ColumnKind.Load },
    ];

    /// <summary>A word from the query string (?layout=pack), or "".</summary>
    private static string Word(string search, string name)
    {
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0 && pair.AsSpan(0, eq).SequenceEqual(name))
            {
                return pair[(eq + 1)..];
            }
        }

        return "";
    }

    private static Node DensityButton(TimelineModel m, TimelineDensity d, string name) => Button(
        Type("button"),
        Attr("data-density", name),
        Class(() => m.Density.Value == d ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.Density.Value == d ? "true" : "false"),
        OnClick(() => m.SetDensity(d)),
        name);

    private static Node BarStyleButton(TimelineModel m, BarStyle b, string name) => Button(
        Type("button"),
        Attr("data-bar-style", name),
        Class(() => m.BarStyle.Value == b ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.BarStyle.Value == b ? "true" : "false"),
        OnClick(() => m.BarStyle.Value = b),
        name);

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
    // ASCII only: ToLowerInvariant brings the culture tables' case mapping into the download.
    private static string Lower(string s) => s.Length > 0 && s[0] >= 'A' && s[0] <= 'Z' ? (char)(s[0] + 32) + s.Substring(1) : s;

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
            return next() is { } what ? $"{label} “{what}” ({keys})" : $"Nothing to {Lower(label)} ({keys})";
        }),
        OnClick(run),
        label);

    /// <summary>
    /// The zoom: a slider over the whole scale (logarithmic: each step zooms by the same factor), the five
    /// presets, and Fit (the whole project across the screen).
    /// </summary>
    private static Node ZoomControls(TimelineModel m)
    {
        var span = Math.Log(TimelineModel.MaxScale / TimelineModel.MinScale);
        return Div(
            Class("zoom-controls"),
            Attr("role", "group"),
            Attr("aria-label", "Zoom"),
            Input(
                Type("range"),
                Id("zoom-slider"),
                Class("zoom-slider"),
                Attr("min", "0"),
                Attr("max", "1000"),
                Attr("step", "1"),
                Attr("aria-label", "Zoom"),
                Attr("aria-valuetext", () => TimeText.Num(m.Scale.Value, 3) + " px an hour"),
                // Most detail on the right.
                Value(() => TimeText.Int((long)Math.Round(1000 * Math.Log(m.Scale.Value / TimelineModel.MinScale) / span))),
                OnInput(e =>
                {
                    if (TimeText.TryNum(e.Value, out var v))
                    {
                        m.SetScale(TimelineModel.MinScale * Math.Exp(v / 1000 * span));
                    }
                })),
            Div(
                [Class("segmented"), .. TimelineModel.Presets.Select(p => (Content)ZoomButton(m, p))]),
            Button(Type("button"), Id("zoom-fit"), Class("btn"), Attr("title", "The whole project across the screen (Ctrl+0)"), OnClick(() => m.ZoomToFit()), "Fit"));
    }

    private static Node ZoomButton(TimelineModel m, Zoom zoom) => Button(
        Type("button"),
        Attr("data-zoom", zoom.Name),
        Class(() => m.Preset.Value == zoom ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.Preset.Value == zoom ? "true" : "false"),
        OnClick(() => m.ZoomToPreset(zoom.Name)),
        zoom.Name);

    /// <summary>The summary row: off, events running per tick, or hours booked per tick.</summary>
    private static Node SummaryButton(TimelineModel m, SummaryMode mode, string name) => Button(
        Type("button"),
        Attr("data-summary", mode switch { SummaryMode.Events => "Events", SummaryMode.Hours => "Hours", _ => "Off" }),
        Class(() => m.SummaryMode.Value == mode ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.SummaryMode.Value == mode ? "true" : "false"),
        Attr("title", mode switch
        {
            SummaryMode.Events => "A row at the foot: how many events run in each column",
            SummaryMode.Hours => "A row at the foot: how many working hours are booked in each column",
            _ => "No summary row",
        }),
        OnClick(() => m.SetSummary(mode)),
        name);

    private static Node DependencyButton(TimelineModel m, DependencyMode mode) => Button(
        Type("button"),
        Attr("data-deps", mode switch { DependencyMode.Off => "Off", DependencyMode.Focus => "Focus", _ => "All" }),
        Class(() => m.DependencyMode.Value == mode ? "btn active" : "btn"),
        Attr("aria-pressed", () => m.DependencyMode.Value == mode ? "true" : "false"),
        Attr("title", () => m.Scale.Value < TimelineModel.CanvasBelow ? "Lines are drawn from Days zoom in" : mode switch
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
            $"{TimeText.Thousands(s.EventCount)} events · {TimeText.Thousands(s.DependencyCount)} dependencies · {TimeText.Thousands(s.ConflictCount)} overlapping · generated and scheduled in {TimeText.Num(createMs, 0)} ms");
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

                var preds = new List<string>();
                foreach (var d in s.PredecessorsOf(id))
                {
                    preds.Add(s.Events[d.From].Name);
                }

                var succs = new List<string>();
                foreach (var d in s.SuccessorsOf(id))
                {
                    succs.Add(s.Events[d.To].Name);
                }

                var count = m.Selection.Value.Count;
                return string.Create(CultureInfo.InvariantCulture,
                    $"{(count > 1 ? $"{count} selected; primary: " : "Selected: ")}{e.Name} on {s.Resources[e.ResourceId].Name}, {TimeText.DateAndTime(e.Start)} – {TimeText.DateAndTime(e.End)}" +
                    $"{(e.IsMilestone ? " (milestone)" : e.PercentDone > 0 ? $", {TimeText.Num(e.PercentDone * 100, 0)}% done" : "")}{(e.Conflict ? ", overlaps" : "")}. After: {Join(preds)}. Before: {Join(succs)}.");
            }));
    }

    private static string Join(List<string> names) => names.Count == 0 ? "nothing" : string.Join(", ", names);

    /// <summary>?resources=N&amp;events=M (events per resource), clamped to something a browser can hold.</summary>
    private static (int Resources, int PerResource) ReadSize(string search)
    {
        int resources = 1000, perResource = 20;
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2 || !TimeText.TryInt(kv[1], out var v))
            {
                continue;
            }

            if (kv[0] == "resources")
            {
                resources = Math.Min(Math.Max(v, 1), 20000);
            }
            else if (kv[0] == "events")
            {
                perResource = Math.Min(Math.Max(v, 4), 200);
            }
        }

        return (resources, perResource);
    }
}

/// <summary>What the demo knows about a crew, kept in <see cref="Resource.Tag"/>: its department, role and status.</summary>
internal sealed class CrewInfo(string department, string role, string status, RangeTone tone)
{
    private static readonly string[] Roles = ["Lead", "Technician", "Operator", "Apprentice", "Specialist"];

    public string Department { get; } = department;

    public string Role { get; } = role;

    public string Status { get; } = status;

    public RangeTone Tone { get; } = tone;

    /// <summary>"Assembly 012" is in Assembly; its role and status follow from its number.</summary>
    public static CrewInfo For(Resource r)
    {
        var space = r.Name.IndexOf(' ');
        var department = space > 0 ? r.Name[..space] : r.Name;
        var (status, tone) = (r.Id * 7 % 11) switch
        {
            0 => ("Away", RangeTone.Danger),
            1 or 2 => ("Overtime", RangeTone.Warning),
            3 => ("Training", RangeTone.Neutral),
            _ => ("Active", RangeTone.Accent),
        };
        return new CrewInfo(department, Roles[r.Id / 8 % Roles.Length], status, tone);
    }
}
