using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.MySchedule;
using Scheduling.Demos;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.Gallery;

/// <summary>
/// The feature demos (<c>?demo=</c>): a rail of every demo by group, an index of cards, and one demo at a
/// time (<c>?demo=link-drag</c>) with its steps, its controls, the live timeline, its notes and its code.
/// Plain HTML and CSS: the catalog (Scheduling.Demos) describes each demo without a UI library, and this
/// page draws it in the site's own style. Moving between demos is history.pushState (gallery.interop.mjs).
/// </summary>
internal static class Gallery
{
    // The box fits its rows (with the minimap and the summary row when shown, and room for a
    // scrollbar), up to the demo's Height; past that the timeline scrolls.
    private static int BoxHeight(FeatureDemo demo, TimelineModel model)
    {
        var content = TimelineModel.HeaderHeight + model.Height + 20
            + (model.ShowMinimap.Value ? 56 : 0)
            + (model.SummaryMode.Value != SummaryMode.Off ? 30 : 0);
        return (int)Math.Max(140, Math.Min(demo.Height, Math.Ceiling(content)));
    }

    private const string Base = "Feature demos · NetWasm Scheduler";

    public static Node Build(string search)
    {
        var route = new Signal<string>(DemoParam(search) ?? "");
        var reset = new Signal<int>(0);
        var theme = new Signal<string>(GalleryJs.GetPref("theme") switch { "dark" => "dark", "light" => "light", _ => "system" });
        var today = TimelineModel.LocalNow().Date;
        GalleryJs.NavStart(s => route.Value = DemoParam(s) ?? "");

        return Div(
            Class(() => theme.Value switch { "dark" => "gallery dark", "light" => "gallery light", _ => "gallery tl-system-theme" }),
            Header(
                Class("g-top"),
                A(Href("../"), Id("g-home"), Class("g-brand"), Attr("title", "The scheduler's home page"), Strong("NetWasm Scheduler"), Span(Class("tag"), "v" + TimelineModel.Version)),
                A(Href("?demo="), Attr("data-nav", ""), Class("g-top-title"), "Feature demos"),
                Span(Class("g-spacer")),
                A(Href("../performance/"), Class("btn"), Id("g-perf"), Attr("title", "20,000 events with every feature on"), "Performance", Span(Class("g-wide"), "demo")),
                A(Href("../docs/"), Class("btn"), Id("g-docs"), "Docs"),
                A(Href("https://github.com/james-j-li/netwasm-scheduler"), Class("btn"), "Source"),
                Button(
                    Type("button"),
                    Id("g-theme"),
                    Class("btn"),
                    Attr("title", "Light, dark, or as the system says"),
                    Attr("aria-label", () => "Theme: " + theme.Value),
                    OnClick(() =>
                    {
                        theme.Value = theme.Peek() switch { "system" => "dark", "dark" => "light", _ => "system" };
                        GalleryJs.SetPref("theme", theme.Peek());
                    }),
                    Text(() => theme.Value switch { "dark" => "Dark", "light" => "Light", _ => "System theme" }))),
            Div(
                Class("g-layout"),
                Rail(route),
                Main(
                    Class("g-main"),
                    Id("g-main"),
                    // A new page per demo, and per Reset: the old timeline goes, a fresh one is built.
                    Each(
                        () => new[] { route.Value + "#" + TimeText.Int(reset.Value) },
                        k => k,
                        k => Page(route.Peek(), today, reset)))));
    }

    /// <summary>?demo=… : the id ("" for the index), or null when the query has no demo.</summary>
    public static string? DemoParam(string search)
    {
        foreach (var pair in search.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            if (pair == "demo")
            {
                return "";
            }

            if (pair.StartsWith("demo=", StringComparison.Ordinal))
            {
                return pair[5..];
            }
        }

        return null;
    }

    private static Node Page(string id, DateTime today, Signal<int> reset)
    {
        if (id.Length > 0 && DemoCatalog.Find(id) is { } demo)
        {
            GalleryJs.SetTitle(demo.Title + " · " + Base);
            return DemoPage(demo, today, reset);
        }

        GalleryJs.SetTitle(Base);
        return Index(id.Length > 0 ? id : null);
    }

    // ---- the rail and the index -------------------------------------------------------------------

    private static Node Rail(Signal<string> route)
    {
        var groups = new List<Content> { Class("g-rail"), Attr("aria-label", "Feature demos") };
        // Under 800 px the rail is a select at the top.
        var options = new List<Content>
        {
            Id("g-pick"),
            Class("g-pick"),
            Attr("aria-label", "Go to a demo"),
            OnChange(e =>
            {
                var v = e.Value ?? "";
                GalleryJs.Navigate("?demo=" + v);
                route.Value = v;
            }),
            El("option", Attr("value", ""), Attr("selected", () => route.Value.Length == 0 ? "" : null), "All demos"),
        };
        groups.Add(A(Href("?demo="), Attr("data-nav", ""), Class(() => route.Value.Length == 0 ? "g-rail-all active" : "g-rail-all"), "All demos"));
        foreach (var g in DemoCatalog.Groups)
        {
            var items = new List<Content> { Class("g-rail-list") };
            var opts = new List<Content> { Attr("label", g) };
            foreach (var d in DemoCatalog.InGroup(g))
            {
                var id = d.Id;
                items.Add(El("li", A(
                    Href("?demo=" + id),
                    Attr("data-nav", ""),
                    Attr("data-demo", id),
                    Class(() => route.Value == id ? "active" : ""),
                    Attr("aria-current", () => route.Value == id ? "page" : null),
                    d.Title)));
                opts.Add(El("option", Attr("value", id), Attr("selected", () => route.Value == id ? "" : null), d.Title));
            }

            groups.Add(El("h2", Class("g-rail-group"), Attr("title", DemoCatalog.Description(g)), g));
            groups.Add(El("ul", [.. items]));
            options.Add(El("optgroup", [.. opts]));
        }

        return Div(
            Class("g-rail-wrap"),
            El("select", [.. options]),
            El("nav", [.. groups]));
    }

    private static Node Index(string? unknown)
    {
        // By group: its name and one line about it, then a card per demo.
        var groups = new List<Content> { Class("g-groups") };
        foreach (var g in DemoCatalog.Groups)
        {
            var cards = new List<Content> { Class("g-cards") };
            foreach (var d in DemoCatalog.InGroup(g))
            {
                cards.Add(A(
                    Href("?demo=" + d.Id),
                    Attr("data-nav", ""),
                    Attr("data-card", d.Id),
                    Class("g-card"),
                    Span(Class("g-tag"), d.Group),
                    El("h3", d.Title),
                    P(d.Summary)));
            }

            groups.Add(El("section", Class("g-group"), Attr("data-group", g), El("h2", g), P(Class("g-group-desc"), DemoCatalog.Description(g)), Div([.. cards])));
        }

        return Div(
            Class("g-index"),
            unknown is null ? Spread() : P(Class("g-notice"), Attr("role", "alert"), "There is no demo called “" + unknown + "”. Here are all of them."),
            El("h1", "Feature demos"),
            P(Class("g-lead"),
                "Every feature of the timeline and the engine, one at a time: a small schedule where the feature is in plain sight, "
                + "a few things to try (they tick themselves), the switches that matter, and the code that sets it up. "
                + "Each page is the component itself, live, in plain HTML: no UI library around it."),
            P(Class("g-lead"), "Looking for scale? The ", A(Href("../performance/"), "performance demo"), " has 20,000 events with every feature on."),
            Div([.. groups]));
    }

    // ---- 0.8.0: calendars ------------------------------------------------------------------------------

    // The host's chrome around the calendars: the title, the arrows, Today and the view switcher (the calendar draws none of
    // them), driving every calendar of the demo; then a box per calendar, and the timeline beside them when the demo asks.
    private static Node Calendars(FeatureDemo demo, DemoInstance run)
    {
        var first = run.Calendars[0];
        void All(Action<CalendarModel> act)
        {
            foreach (var c in run.Calendars)
            {
                act(c);
            }
        }

        Node ViewButton(CalendarViewKind view) => Button(
            Type("button"),
            Class("btn g-cal-view"),
            Attr("data-cal-view", view.ToString().ToLowerInvariant()),
            Attr("aria-pressed", () => first.View.Value == view ? "true" : "false"),
            OnClick(() => All(c => c.SetView(view))),
            Text(() => view switch
            {
                CalendarViewKind.Day => first.Word(CalendarText.Day),
                CalendarViewKind.Month => first.Word(CalendarText.Month),
                CalendarViewKind.List => first.Word(CalendarText.List),
                CalendarViewKind.Year => first.Word(CalendarText.Year),
                CalendarViewKind.Days => first.Count(CalendarText.DaysCount, first.Options.DayCount),
                CalendarViewKind.Weeks => first.Count(CalendarText.WeeksCount, first.Options.WeekCount),
                _ => first.Word(CalendarText.Week),
            }));
        var views = new List<Content> { Class("g-cal-views"), Attr("role", "group") };
        foreach (var v in run.CalendarViews ?? [CalendarViewKind.Day, CalendarViewKind.Week, CalendarViewKind.Month])
        {
            views.Add(ViewButton(v));
        }

        var boxes = new List<Content> { Class(run.CalendarWithTimeline ? "g-cals g-cals-split" : run.Calendars.Count > 1 ? "g-cals g-cals-multi" : "g-cals") };
        for (var i = 0; i < run.Calendars.Count; i++)
        {
            var cal = run.Calendars[i];
            boxes.Add(Div(
                Class("g-cal-col"),
                run.CalendarTitles is { } titles && i < titles.Count ? El("h2", Class("g-box-title"), titles[i]) : Spread(),
                Div(
                    Class(() => "g-box g-cal-box " + (run.BoxClass?.Invoke() ?? "")),
                    Attr(i == 0 ? "data-demo-box" : "data-demo-cal" + TimeText.Int(i), ""),
                    Style(() => "height:" + TimeText.Int(demo.Height) + "px;" + (run.BoxStyle?.Invoke() ?? "")),
                    new CalendarView(cal).Render())));
        }

        if (run.CalendarWithTimeline)
        {
            boxes.Add(Div(
                Class("g-cal-col"),
                Div(
                    Class("g-box"),
                    Attr("data-demo-box2", ""),
                    Style(() => "height:" + TimeText.Int(demo.Height) + "px;"),
                    new TimelineView(run.Model).Render())));
        }

        return Div(
            Class("g-cal-wrap"),
            Div(
                Class("g-cal-bar"),
                Attr("role", "toolbar"),
                Attr("aria-label", () => first.Title),
                Button(Type("button"), Class("btn g-cal-prev"), Attr("aria-label", "Previous"), OnClick(() => All(c => c.Previous())), Text(() => first.Rtl ? "›" : "‹")),
                Button(Type("button"), Class("btn g-cal-today"), OnClick(() => All(c => c.Today())), Text(() => { _ = first.Timeline.LocaleRevision.Value; return first.Timeline.Locale[TimelineText.Now]; })),
                Button(Type("button"), Class("btn g-cal-next"), Attr("aria-label", "Next"), OnClick(() => All(c => c.Next())), Text(() => first.Rtl ? "‹" : "›")),
                El("h2", Class("g-cal-title"), Attr("aria-live", "polite"), Text(() => first.Title)),
                Span(Class("g-spacer")),
                Div([.. views])),
            Div([.. boxes]));
    }

    // ---- one demo ---------------------------------------------------------------------------------

    private static Node DemoPage(FeatureDemo demo, DateTime today, Signal<int> reset)
    {
        var run = demo.Start(new DemoContext(today));
        var prev = DemoCatalog.Step(demo, -1);
        var next = DemoCatalog.Step(demo, +1);
        var copied = new Signal<bool>(false);

        var steps = new List<Content> { Class("g-steps"), Attr("aria-label", "Try it") };
        for (var i = 0; i < demo.Steps.Count; i++)
        {
            var n = i;
            steps.Add(El(
                "li",
                Class(() => run.IsDone(n) ? "g-step done" : "g-step"),
                Attr("data-step", TimeText.Int(n + 1)),
                Span(Class("g-step-mark"), Attr("aria-hidden", "true"), Text(() => run.IsDone(n) ? "✓" : TimeText.Int(n + 1))),
                // A step for a finger (0.6.1) is shown instead on touch devices (app.css).
                demo.Steps[n].Touch is { } touch
                    ? Span(Class("g-step-text"), Span(Class("g-desk"), demo.Steps[n].Text), Span(Class("g-touch"), touch))
                    : Span(Class("g-step-text"), demo.Steps[n].Text),
                Span(Class("g-sr"), Text(() => run.IsDone(n) ? " (done)" : ""))));
        }

        return Div(
            Class("g-demo"),
            Attr("data-demo-page", demo.Id),
            Attr("data-controls", TimeText.Int(run.Controls.Count)),
            Div(
                Class("g-demo-head"),
                Span(Class("g-tag"), Attr("title", DemoCatalog.Description(demo.Group)), demo.Group),
                Span(Class("g-count"), TimeText.Int(DemoCatalog.IndexOf(demo) + 1) + " of " + TimeText.Int(DemoCatalog.All.Count)),
                El("h1", demo.Title),
                P(Class("g-lead"), demo.Summary)),
            demo.Steps.Count == 0
                ? Spread()
                : Div(
                    Class("g-try"),
                    Div(Class("g-try-head"),
                        El("h2", "Try it"),
                        Span(Class("g-try-count"), Text(() => TimeText.Int(run.DoneCount) + " of " + TimeText.Int(demo.Steps.Count) + " done")),
                        Button(Type("button"), Id("g-reset"), Class("btn"), Attr("title", "Build this demo again from the start"), OnClick(() => reset.Value = reset.Peek() + 1), "Reset demo")),
                    El("ol", [.. steps])),
            run.Controls.Count == 0 ? Spread() : Div([Class("g-controls"), Attr("aria-label", "Controls"), .. Controls(run.Controls)]),
            run.Items is { } items
                ? Div(
                    Class("g-items-wrap"),
                    run.ItemsTitle is { } it ? El("h2", Class("g-items-title"), it) : Spread(),
                    El("ul",
                        Class("g-items"),
                        Attr("aria-label", run.ItemsTitle ?? "Items"),
                        Each(items, i => i, i => El("li",
                            Class("g-item"),
                            Attr("data-drag-key", i.Key),
                            Attr("data-drag-label", i.Label),
                            Span(Class("g-item-name"), i.Label),
                            i.Detail.Length > 0 ? Span(Class("g-item-detail"), i.Detail) : Spread()))))
                : Spread(),
            run.Titles is { } titles ? El("h2", Class("g-box-title"), titles.First) : Spread(),
            run.Calendars.Count > 0 ? Calendars(demo, run) : Spread(),
            // 0.9.0: My schedule in the demo's box, in place of the timeline.
            run.MySchedule is { } my
                ? Div(
                    Class("g-box g-my-box"),
                    Attr("data-demo-box", ""),
                    Style("height:" + TimeText.Int(demo.Height) + "px"),
                    new MyScheduleView(my).Render())
                : Spread(),
            demo.HasTimeline && run.Calendars.Count == 0 && run.MySchedule is null
                ? Div(
                    Class(() => "g-box " + (run.BoxClass?.Invoke() ?? "")),
                    Attr("data-demo-box", ""),
                    Style(() => "height:" + TimeText.Int(BoxHeight(demo, run.Model)) + "px;" + (run.BoxStyle?.Invoke() ?? "")),
                    new TimelineView(run.Model).Render())
                : Spread(),
            run.Second is { } second
                ? Div(
                    run.Titles is { } t2 ? El("h2", Class("g-box-title"), t2.Second) : Spread(),
                    Div(
                        Class("g-box"),
                        Attr("data-demo-box2", ""),
                        Style(() => "height:" + TimeText.Int(BoxHeight(demo, second)) + "px;"),
                        new TimelineView(second).Render()))
                : Spread(),
            run.Css is { } css ? El("style", Text(css)) : Spread(),
            run.Notes is { } notes ? P(Class("g-notes"), Id("g-notes"), Attr("role", "status"), Attr("aria-live", "polite"), Text(notes)) : Spread(),
            run.Results is { } results ? Results(run, results) : Spread(),
            run.Preview is { } preview ? new PreviewBox(preview).Render() : Spread(),
            run.Log is { } log ? El("pre", Class("g-log"), Id("g-log"), Text(log)) : Spread(),
            Each(() => run.Popup?.Invoke() is { } p ? [p] : Array.Empty<DemoPopup>(), p => p, Popup),
            Div(
                Class("g-code"),
                Div(Class("g-code-head"),
                    Span("C#"),
                    Button(
                        Type("button"),
                        Id("g-copy"),
                        Class("btn"),
                        OnClick(() =>
                        {
                            GalleryJs.CopyText(demo.Code);
                            copied.Value = true;
                        }),
                        Text(() => copied.Value ? "Copied" : "Copy"))),
                El("pre", El("code", demo.Code))),
            Div(
                Class("g-pager"),
                prev is null ? Span() : A(Href("?demo=" + prev.Id), Attr("data-nav", ""), Id("g-prev"), Class("g-prev"), Span(Class("g-pager-dir"), "Previous"), Span(prev.Title)),
                next is null ? Span() : A(Href("?demo=" + next.Id), Attr("data-nav", ""), Id("g-next"), Class("g-next"), Span(Class("g-pager-dir"), "Next"), Span(next.Title))));
    }

    /// <summary>0.9.0: a demo's answers as a plain list of buttons (a pick selects or shows what it names).</summary>
    private static Node Results(DemoInstance run, Func<IReadOnlyList<DemoResult>> results) =>
        Div(
            Class("g-results-wrap"),
            run.ResultsTitle is { } title ? El("h2", Class("g-items-title"), Text(title)) : Spread(),
            El("ul",
                Class("g-results"),
                Id("g-results"),
                Attr("aria-label", "Results"),
                Each(results, r => r.Key + (r.Picked ? "*" : "") + r.Tone + r.Text + r.Detail, r => El("li",
                    r.Pick is { } pick
                        ? Button(
                            Type("button"),
                            Class("g-result" + (r.Tone.Length > 0 ? " g-tone-" + r.Tone : "") + (r.Picked ? " active" : "")),
                            Attr("data-result", r.Key),
                            Attr("aria-pressed", r.Picked ? "true" : "false"),
                            OnClick(pick),
                            Span(Class("g-result-text"), r.Text),
                            r.Detail.Length > 0 ? Span(Class("g-result-detail"), r.Detail) : Spread())
                        : Div(
                            Class("g-result g-result-static" + (r.Tone.Length > 0 ? " g-tone-" + r.Tone : "")),
                            Attr("data-result", r.Key),
                            Span(Class("g-result-text"), r.Text),
                            r.Detail.Length > 0 ? Span(Class("g-result-detail"), r.Detail) : Spread())))));

    /// <summary>The demo's controls, as the page's plain buttons, segmented groups, text boxes, sliders and links.</summary>
    private static List<Content> Controls(IReadOnlyList<DemoControl> controls)
    {
        var list = new List<Content>();
        foreach (var c in controls)
        {
            list.Add(Control(c, menu: false));
        }

        return list;
    }

    private static Node Control(DemoControl c, bool menu)
    {
        switch (c)
        {
            case DemoToggle t:
                return Button(
                    Type("button"),
                    Attr("data-control", c.Key),
                    Class(() => t.Get() ? "btn active" : "btn"),
                    Attr("aria-pressed", () => t.Get() ? "true" : "false"),
                    Maybe("title", c.Title),
                    OnClick(() => t.Set(!t.Get())),
                    c.Label);
            case DemoChoice ch:
            {
                var buttons = new List<Content> { Class("segmented"), Attr("role", "group"), Attr("aria-label", c.Label) };
                foreach (var option in ch.Options)
                {
                    var o = option;
                    buttons.Add(Button(
                        Type("button"),
                        Attr("data-option", o),
                        Class(() => ch.Get() == o ? "btn active" : "btn"),
                        Attr("aria-pressed", () => ch.Get() == o ? "true" : "false"),
                        OnClick(() => ch.Set(o)),
                        o));
                }

                return Div(Class("g-field"), Attr("data-control", c.Key), Maybe("title", c.Title), Span(Class("g-field-label"), c.Label), Div([.. buttons]));
            }

            case DemoText { Lines: > 1 } area:
                return El(
                    "label",
                    Class("g-field g-field-area"),
                    Attr("data-control", c.Key),
                    Span(Class("g-field-label"), c.Label),
                    El(
                        "textarea",
                        Class("g-area"),
                        Attr("rows", TimeText.Int(area.Lines)),
                        Attr("spellcheck", "false"),
                        Maybe("placeholder", area.Placeholder),
                        Maybe("title", c.Title),
                        Value(() => area.Get()),
                        OnInput(e => area.Set(e.Value ?? ""))));
            case DemoFile f:
                return Button(
                    Type("button"),
                    Attr("data-control", c.Key),
                    Class(menu ? "menu-item" : "btn"),
                    Maybe("title", c.Title),
                    OnClick(() => GalleryJs.PickFile(f.Accept, (name, text) => f.Load(name, text))),
                    c.Label);
            case DemoDownload d:
                return Button(
                    Type("button"),
                    Attr("data-control", c.Key),
                    Class(menu ? "menu-item" : "btn"),
                    Maybe("title", c.Title),
                    OnClick(() =>
                    {
                        var file = d.Make();
                        GalleryJs.Download(file.FileName, file.MediaType, file.Text);
                    }),
                    c.Label);
            case DemoText x:
                return El(
                    "label",
                    Class("g-field"),
                    Attr("data-control", c.Key),
                    Span(Class("g-field-label"), c.Label),
                    Input(
                        Type("text"),
                        Class("find"),
                        Maybe("placeholder", x.Placeholder),
                        Maybe("title", c.Title),
                        Value(() => x.Get()),
                        OnInput(e => x.Set(e.Value ?? "")),
                        OnKeyDown(e =>
                        {
                            if (e.Key == "Enter")
                            {
                                x.Submit?.Invoke();
                            }
                        })));
            case DemoSlider s:
                return El(
                    "label",
                    Class("g-field"),
                    Attr("data-control", c.Key),
                    Span(Class("g-field-label"), c.Label),
                    Input(
                        Type("range"),
                        Class("zoom-slider"),
                        Attr("min", TimeText.Num(s.Min, 4)),
                        Attr("max", TimeText.Num(s.Max, 4)),
                        Attr("step", TimeText.Num(s.Step, 4)),
                        Maybe("title", c.Title),
                        Value(() => TimeText.Num(s.Get(), 4)),
                        OnInput(e =>
                        {
                            if (TimeText.TryNum(e.Value, out var v))
                            {
                                s.Set(v);
                            }
                        })),
                    s.Text is { } text ? Span(Class("g-field-value"), Text(text)) : Spread());
            case DemoLink l:
                return A(Href(l.Href), Class("btn"), Attr("data-control", c.Key), Maybe("title", c.Title), l.Label);
            case DemoAction a:
                return Button(
                    Type("button"),
                    Attr("data-control", c.Key),
                    Class(menu ? "menu-item" : "btn"),
                    Maybe("role", menu ? "menuitem" : null),
                    Maybe("title", c.Title),
                    Attr("disabled", () => a.Enabled is null || a.Enabled() ? null : ""),
                    OnClick(a.Run),
                    c.Label);
            default:
                return Span(c.Label);
        }
    }

    /// <summary>An attribute when there is a value.</summary>
    private static Content Maybe(string name, string? value) => value is null ? Spread() : Attr(name, value);

    /// <summary>A demo's menu or editor: fixed at its point, closed by Escape or a click outside.</summary>
    private static Node Popup(DemoPopup p)
    {
        var items = new List<Content>
        {
            Class("ctx-menu g-popup"),
            Attr("role", "menu"),
            Attr("aria-label", p.Title),
            Style("left:min(" + TimeText.Num(p.ClientX, 0) + "px, calc(100vw - 17rem));top:min(" + TimeText.Num(p.ClientY, 0) + "px, calc(100vh - 14rem))"),
            OnKeyDown(e =>
            {
                if (e.Key == "Escape")
                {
                    p.Close();
                    GalleryJs.FocusSoon(".tl-viewport");
                }
            }),
            Div(Class("menu-title"), p.Title),
        };
        foreach (var c in p.Items)
        {
            items.Add(Control(c, menu: true));
        }

        GalleryJs.FocusSoon(".g-popup input, .g-popup .menu-item:not([disabled])");
        Element? layer = null;
        return layer = Div(
            Class("menu-layer"),
            OnClick(e =>
            {
                if (e.IsTarget(layer!))
                {
                    p.Close();
                }
            }),
            Div([.. items]));
    }
}

/// <summary>0.7.0 part 2: the box a demo draws into (DemoInstance.Preview): once it is in the page, the demo runs in an effect.</summary>
internal sealed class PreviewBox(Action<string> preview) : Component
{
    protected override Node Build()
    {
        OnMount(() => _ = new Effect(() => preview(DemoInstance.PreviewSelector)));
        return Div(Class("g-preview"), Id(DemoInstance.PreviewSelector.Substring(1)), Attr("aria-label", "Preview"));
    }
}
