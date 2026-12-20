using System.Globalization;
using NetWasm.UI;
#if NETWASM
using NetWasm.UI.Browser;
#endif
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Scheduling.Timeline;

/// <summary>
/// The resource timeline: one scroll box holding two rows - the header row (sticky on top: the corner
/// and the time header) and the body row (the resource names, sticky on the left, and the bars). Only what is in the model's
/// rendered window exists in the DOM; nights and weekends are CSS backgrounds, not elements. Rows grow
/// with their lanes: overlapping events are stacked, not drawn over each other.
/// </summary>
public sealed class TimelineView(TimelineModel model) : Component
{
    private static bool? s_hasPage;

    /// <summary>
    /// whether the app runs on a page. False in a publish-time prerender (NetWasm.UI runs the app in Node against an
    /// in-memory DOM) and in a server render: views draw their markup but attach no scripts. Hosts' own OnMount code that
    /// takes DOM handles can check it too.
    /// </summary>
    public static bool HasPage => s_hasPage ??= TimelineJs.PageAvailable();

#if NETWASM
    private static int s_instances;

    // Element ids for aria-activedescendant, unique per timeline on the page.
    private readonly string _ids = "tl" + TimeText.Int(Interlocked.Increment(ref s_instances));
#else
    // 0.10.0: one count per server render (see TimelineModel.InstanceKey).
    private static readonly RenderLocal<int[]> s_instances = new(() => new int[1]);

    // Element ids for aria-activedescendant, unique per timeline on the page.
    private readonly string _ids = "tl" + TimeText.Int(++s_instances.Value[0]);
#endif

    protected override Node Build()
    {
        var m = model;
        // Both columns show the same rows: compute them once per change, not once per column.
        var rows = new NetWasm.UI.Reactive.Computed<IReadOnlyList<Row>>(m.VisibleRows);
        var overviewHost = Div(Class("tl-overview"), Attr("aria-hidden", "true"), Attr("title", "Zoom in to Days or Hours to drag"));
        // timeline.mjs owns this layer's children (the drag ghost, the hover card, the time beside a
        // dragged bar), so NetWasm has nothing in it to disturb.
        var fxLayer = Div(Class("tl-fx"), Attr("aria-hidden", "true"));
        // The minimap's strip: timeline.mjs owns its canvas and its frame.
        var minimapHost = Div(Class("tl-minimap"));
        // The summary row's strip and the histograms' layer over the body: timeline.mjs draws in both.
        var summaryHost = Div(Class("tl-summary"));
        var histHost = Div(Class("tl-hist"), Attr("aria-hidden", "true"));
        var body = Div(
            Class("tl-body"),
            Attr("data-snap-minutes", () => TimeText.Int(m.SnapStepMinutes)),
            // Exact (the round trip format): times are worked out from it in timeline.mjs.
            Attr("data-px-per-hour", () => TimeText.Num(m.PxPerHour, 9)),
            // What timeline.mjs needs to draw a new bar while it is dragged out, and to know whether it may.
            Attr("data-bar-height", () => Px(m, d => d.Bar)),
            Attr("data-bar-top", () => Px(m, d => d.Padding)),
            Attr("data-readonly", () => m.ReadOnly.Value ? "true" : null),
            Attr("data-deps", () => m.DependencyMode.Value == DependencyMode.Focus && m.ShowDependencies.Value ? "focus" : null),
            // 0.6.1: selection mode (a tap adds or takes out), and an event whose next drag pins it or moves it whole.
            Attr("data-selecting", () => m.SelectionMode.Value ? "true" : null),
            Attr("data-arm", () => m.Armed.Value),
            // 0.7.0: a folded axis (hidden days, visible hours) and the valid range, for timeline.mjs.
            Attr("data-fold", () => m.FoldAttr),
            Attr("data-valid", () => m.ValidAttr),
            Style(() => "width:" + TimelineModel.Fmt(m.Width) + "px;" + BodyStyle(m)),
            // First, so the rows' backgrounds are under them and every bar over them.
            Div(Class("tl-today"), Attr("aria-hidden", "true"), Style(() => m.TodayColumn is { } c ? "transform:translateX(" + TimeText.Int(c.X) + "px);width:" + TimeText.Int(c.Width) + "px" : "display:none")),
            // 0.7.0: hatched outside the valid range (its ::before and ::after).
            Div(Class("tl-out-of-range"), Attr("aria-hidden", "true"), Style(() => m.OutOfRangeStyle)),
            // Time ranges across every row: over the rows' shading, under every bar.
            Each(m.GlobalRanges, b => b.Key, RenderBand),
            Div(Class("tl-marker end"), Attr("aria-hidden", "true"), Style(() => "transform:translateX(" + TimeText.Int(m.ProjectEndX) + "px)")),
            Div(Class("tl-marker now"), Attr("aria-hidden", "true"), Style(() => m.NowX is int x ? "transform:translateX(" + TimeText.Int(x) + "px)" : "display:none")),
            Each(() => rows.Value, r => r.Key, RenderRowBody),
            // The Weeks-zoom canvas lives in here; timeline.mjs creates it, so this element has no children
            // of NetWasm's for it to disturb.
            overviewHost,
            histHost,
            fxLayer,
            // After the rows, so a row with its own (opaque) calendar background does not hide them;
            // under the bars, which sit above them by z-index.
            SvgEl(
                "svg",
                Class("tl-deps"),
                Attr("aria-hidden", "true"),
                SvgEl("path", Class("tl-dep"), Attr("d", m.DependencyPath)),
                SvgEl("path", Class("tl-dep lead"), Attr("d", m.DependencyLeadPath)),
                SvgEl("path", Class("tl-dep selected"), Attr("d", m.SelectedDependencyPath)),
                SvgEl("path", Class("tl-dep lead sel"), Attr("d", m.SelectedDependencyLeadPath)),
                SvgEl("path", Class("tl-dep broken"), Attr("d", m.DependencyBrokenPath)),
                SvgEl("path", Class("tl-dep broken sel"), Attr("d", m.SelectedDependencyBrokenPath)),
                SvgEl("path", Class("tl-dep picked"), Attr("d", m.PickedDependencyPath))),
            // The selected line's lag, at its middle.
            Div(
                Class(() => m.DependencyChip is { } c ? (c.Text.Length == 0 ? "tl-dep-chip dot" : "tl-dep-chip") : "tl-dep-chip"),
                Attr("aria-hidden", "true"),
                Style(() => m.DependencyChip is { } c ? "transform:translate(" + TimeText.Int(c.X) + "px," + TimeText.Int(c.Y) + "px)" : "display:none"),
                Text(() => m.DependencyChip?.Text ?? "")));

        var viewport = Div(
            Class(() => ViewportClasses(m)),
            // The row and bar sizes, for the stylesheet: set from the density, not to be overridden.
            Style(() => "--tl-row-height:" + Px(m, d => d.Row) + "px;--tl-bar-height:" + Px(m, d => d.Bar) + "px;--tl-group-height:" + Px(m, d => (int)Math.Round(28.0 * d.Row / TimelineModel.RowHeight)) + "px" + GridStyle(m) + m.OpeningStyle),
            Attr("tabindex", "0"),
            Attr("role", "application"),
            Attr("aria-roledescription", () => m.Word(TimelineText.RoleDescription)),
            Attr("aria-label", () => m.Word(m.ReadOnly.Value ? TimelineText.HelpReadOnly : TimelineText.Help)),
            Attr("aria-keyshortcuts", "ArrowLeft ArrowRight ArrowUp ArrowDown + - , . [ ] L Enter Shift+Enter F2 Delete Escape Control+A Control+C Control+X Control+V Control+Z Control+Shift+Z Shift+F10"),
            Attr("aria-activedescendant", () => m.Selected.Value is int id ? BarId(id) : null),
            Attr("data-menu", m.Options.OnContextMenu is null ? "false" : "true"),
            Attr("data-row-menu", m.Options.OnRowContextMenu is null ? "false" : "true"),
            // 0.7.0: the host callbacks set (letters), so timeline.mjs sends only what someone hears.
            Attr("data-hooks", m.HookFlags),
            // 0.7.0 part 2: finds this timeline's element from outside it (a loader, an export, a second timeline).
            Attr("data-tl", TimeText.Int(m.InstanceKey)),
            // 0.6.1: the long presses of a finger, in ms: on a bar, on empty space.
            Attr("data-press", () => TimeText.Int(m.LongPressDelays.Event) + "," + TimeText.Int(m.LongPressDelays.Select)),
            // 0.7.0 part 3: the display zone of a schedule of UTC instants (the drag pill's times), and the header's height.
            // One attribute for all four: "zone|head|dir|lang|clock|words..." (timeline.mjs reads it; CSS matches its start).
            Attr("data-loc", () => m.LocAttr),
            // 0.9.3: the first render from TimelineOptions.InitialViewport, before the page has measured the timeline (the
            // stylesheet draws the compact grid's layout on a narrow screen until then).
            Attr("data-initial", () => m.ShowsInitialViewport ? "" : null),
            // 0.10.0: opened on a time (TimelineViewport.Start, Today): the header and the body are drawn offset to it until
            // timeline.mjs turns the offset into the scroll position (it takes this attribute away as it does).
            Attr("data-opening", () => m.OpeningStyle is null ? null : ""),
            Div(
                Class("tl-canvas"),
                Style(() => "width:" + TimelineModel.Fmt(m.GridWidth.Value + m.Width) + "px"),
                // Two full-width rows, each with a sticky-left cell. (Not one grid: a sticky grid item
                // cannot leave its own grid cell, so the names scrolled away once you scrolled right.)
                Div(
                    Class("tl-head-row"),
                    Div([Class(m.Columns.Count > 1 ? "tl-corner tl-columns" : "tl-corner"), Attr("role", "row"), .. HeaderCells(m),
                        Span(Class("tl-zone-names"), Text(() => m.ZoneNames))]),
                    Div(
                        Class("tl-header"),
                        Attr("aria-hidden", "true"),
                        Style(() => "width:" + TimelineModel.Fmt(m.Width) + "px"),
                        Each(m.VisibleTicks, t => t.Key, RenderTick),
                        Each(m.RangeLabels, b => b.Key, RenderRangeLabel),
                        Span(Class("tl-flag end"), Style(() => "transform:translateX(" + TimeText.Int(m.ProjectEndX) + "px)"), Text(() => m.ProjectEndLabel)),
                        Span(Class("tl-flag now"), Style(() => m.NowX is int x ? "transform:translateX(" + TimeText.Int(x) + "px)" : "display:none"), Text(() => m.Word(TimelineText.Now))))),
                Div(
                    Class("tl-body-row"),
                    Style(() => "height:" + TimelineModel.Fmt(m.Height) + "px"),
                    // The grid: a tree grid of rows (a group header or a resource), one tab stop; arrows move
                    // between rows, Left and Right fold and unfold, Enter toggles (timeline.mjs).
                    Div(
                        Class("tl-labels"),
                        Attr("role", "treegrid"),
                        Attr("aria-label", () => m.Word(TimelineText.Resources)),
                        Attr("tabindex", "0"),
                        Attr("aria-rowcount", () => { _ = m.RowList.Value; return TimeText.Int(m.RowCount); }),
                        // The pane's edge, the whole height of the grid (the header has its own piece).
                        Span(Class("tl-pane-resize"), Attr("aria-hidden", "true"), Attr("title", () => m.Word(TimelineText.ResizeGrid))),
                        Each(() => rows.Value, r => r.Key, RenderRow)),
                    body),
                // The foot, pinned to the bottom: the summary row and the minimap, each with its label under the grid.
                Div(
                    Class(() => m.ShowMinimap.Value || m.SummaryMode.Value != SummaryMode.Off ? "tl-foot" : "tl-foot off"),
                    Div(
                        Class(() => m.SummaryMode.Value == SummaryMode.Off ? "tl-foot-row tl-summary-row off" : "tl-foot-row tl-summary-row"),
                        Div(Class("tl-foot-corner"), Attr("aria-hidden", "true"), Text(() => m.Word(m.SummaryMode.Value == SummaryMode.Hours ? TimelineText.BookedHours : TimelineText.Events))),
                        summaryHost),
                    Div(
                        Class(() => m.ShowMinimap.Value ? "tl-foot-row tl-minimap-row" : "tl-foot-row tl-minimap-row off"),
                        Div(Class("tl-foot-corner"), Attr("aria-hidden", "true"), Text(() => m.Word(TimelineText.Overview))),
                        minimapHost))));

#if NETWASM
        OnMount(() =>
        {
            if (!HasPage)
            {
                return; // a prerender or a server render draws the bars; the page attaches when the app starts there
            }

            using var vp = BrowserDom.GetHandle(viewport);
            using var b = BrowserDom.GetHandle(body);
            using var host = BrowserDom.GetHandle(overviewHost);
            using var fx = BrowserDom.GetHandle(fxLayer);
            TimelineJs.Attach(vp, b, m.OnScrollMessage, m.Drop, m.Select, m.Command);
            TimelineJs.FxAttach(fx, TimeText.Iso(m.Origin));
            TimelineJs.OverviewAttach(host, m.GridWidth.Peek(), TimelineModel.HeaderHeight);
            using var mini = BrowserDom.GetHandle(minimapHost);
            TimelineJs.MinimapAttach(mini);
            using var summary = BrowserDom.GetHandle(summaryHost);
            using var hist = BrowserDom.GetHandle(histHost);
            TimelineJs.AuxAttach(summary, hist);
            m.QueueAfterMount();
            TimelineJs.Mark("sched:mounted");
        });
#endif
        // The canvas gets the window's bars whenever they change (in Weeks zoom; otherwise none, which
        // hides it). Before the canvas exists, timeline.mjs keeps them for when it does.
        _ = new Effect(() => TimelineJs.OverviewSet(m.JsKey, m.OverviewRects()));
        // The minimap's density follows the schedule (worked out after the next frame, once).
        _ = new Effect(() =>
        {
            _ = m.Revision.Value;
            _ = m.Horizon.Value;
            _ = m.Ranges.Value;
            _ = m.ShowRanges.Value;
            _ = m.MinimapAxisKey;
            if (m.ShowMinimap.Value)
            {
                m.QueueMinimap();
            }
        });
        // The summary row and the histograms follow the window, the schedule, the rows and the filters.
        _ = new Effect(() =>
        {
            _ = m.Rendered.Value;
            _ = m.Revision.Value;
            _ = m.RowList.Value;
            _ = m.Layout.Value;
            _ = m.Histograms.Value;
            _ = m.EventFilter.Value;
            _ = m.FilterMode.Value;
            if (m.SummaryMode.Value != SummaryMode.Off || m.HistogramCount > 0)
            {
                m.QueueAux();
            }
            else
            {
                TimelineJs.SummarySet(m.JsKey, [], 0);
                TimelineJs.HistogramSet(m.JsKey, []);
            }
        });
        var key = TimeText.Int(m.InstanceKey);
        OnCleanup(() => TimelineJs.Detach(key));
        return viewport;
    }

    private static string ViewportClasses(TimelineModel m)
    {
        var classes = "tl-viewport";
        classes += m.Options.Animate ? "" : " tl-still";
        classes += m.BarStyle.Value == BarStyle.Solid ? " tl-solid" : "";
        classes += m.Zebra.Value ? " tl-zebra" : "";
        classes += m.ReadOnly.Value ? " tl-readonly" : "";
        classes += m.Compact.Value ? (m.GridExpanded.Value ? (m.Columns.Count >= 6 ? " tl-narrow tl-grid-open tl-grid-wide" : " tl-narrow tl-grid-open") : " tl-narrow") : "";
        return classes + m.Density.Value switch
        {
            TimelineDensity.Compact => " tl-compact",
            TimelineDensity.Comfortable => " tl-comfortable",
            _ => "",
        };
    }

    private static string Px(TimelineModel m, Func<RowMetrics, int> size) =>
        TimeText.Int(size(TimelineModel.MetricsOf(m.Density.Value)));

    private string BarId(int id) => _ids + "-e" + TimeText.Int(id);

    private Node RenderBar(Bar bar)
    {
        var e = model.Schedule.Events[bar.Id];
        var content = bar.Content;
        var label = content is { Label: { } l } ? l : e.Name;
        var parts = new List<Content>
        {
            Class(bar.Classes),
            Attr("id", e.ResourceId == bar.Row || bar.Row < 0 ? BarId(bar.Id) : BarId(bar.Id) + "-r" + TimeText.Int(bar.Row)),
            Attr("role", "button"),
            Attr("aria-current", bar.Classes.Contains(" selected", StringComparison.Ordinal) ? "true" : "false"),
            Attr("data-id", TimeText.Int(bar.Id)),
            Attr("data-tip", Tip(e)),
            Attr("aria-label", e.Name),
        };
        if (e.ResourceId != bar.Row && bar.Row >= 0)
        {
            parts.Add(Attr("data-row", TimeText.Int(bar.Row)));
        }

        if (bar.IsMilestone)
        {
            // A diamond at its instant, the label beside it up to the next bar.
            parts.Add(Style(() =>
            {
                _ = bar.Moved.Value;
                return "left:" + TimelineModel.Fmt(bar.X) + "px;top:" + TimelineModel.Fmt(bar.Y) + "px";
            }));
            parts.Add(Span(Class("tl-diamond")));
            parts.Add(Span(Class("bar-label"), Style("max-width:" + TimeText.Int(bar.LabelRoom) + "px"), label));
            return Div([.. parts]);
        }

        // A zoom moves the kept bar (bar.Moved): only this attribute changes.
        var height = bar.Height > 0 ? ";height:" + TimeText.Int(bar.Height) + "px" : "";
        parts.Add(Style(() =>
        {
            _ = bar.Moved.Value;
            return "left:" + TimelineModel.Fmt(bar.X) + "px;top:" + TimelineModel.Fmt(bar.Y) + "px;width:" + TimelineModel.Fmt(bar.Width) + "px" + height;
        }));
        if (bar.Parts is { } pieces)
        {
            // A split event: its parts as bars of their own, a dotted line through the pauses.
            parts.Add(Span(Class("tl-seg-line")));
            for (var k = 0; k < pieces.Length; k++)
            {
                parts.Add(Span(Class("tl-seg"), Attr("data-seg", TimeText.Int(k)), Style(pieces[k])));
            }
        }
        else if (bar.Done > 0)
        {
            parts.Add(Span(Class("bar-done"), Style("width:" + TimeText.Int(bar.Done) + "%")));
        }

        if (bar.BufferBefore is { } b)
        {
            parts.Add(Span(Class("tl-buf before"), Style(b)));
        }

        if (bar.BufferAfter is { } a)
        {
            parts.Add(Span(Class("tl-buf after"), Style(a)));
        }

        if (bar.Units != 100)
        {
            parts.Add(Span(Class("bar-units"), TimeText.Int(bar.Units) + "%"));
        }

        if (bar.Classes.Contains(" primary", StringComparison.Ordinal))
        {
            // The progress grip, on the selected bar only (hidden while read-only).
            parts.Add(Span(Class("bar-grip"), Attr("title", model.T(TimelineText.DragDone)), Style("left:" + TimeText.Int(bar.Done) + "%")));
        }

        parts.Add(content is { Detail: { Length: > 0 } detail }
            ? Span(Class("bar-text"), Span(Class("bar-label"), label), Span(Class("bar-detail"), detail))
            : Span(Class("bar-label"), label));
        if (content is { Badge: { Length: > 0 } badge } && bar.HasBadge)
        {
            parts.Add(Span(Class("bar-badge"), badge));
        }

        if (bar.Marks is not null)
        {
            Marks(e, parts);
        }

        return Div([.. parts]);
    }

    /// <summary>
    /// A bar's marks: a pin at its top left; its constraint's date as a bracket ("no earlier" opens, "no later"
    /// closes) or a filled pin ("must"), in the conflict colour when it is not met; its deadline as a flag, and
    /// the part of the bar past a missed one shaded.
    /// </summary>
    private static void Marks(ScheduledEvent e, List<Content> parts)
    {
        if (e.IsPinned)
        {
            parts.Add(Span(Class("bar-pin")));
        }

        // "Start no earlier than" is what every drag sets: not marked, or every moved bar would carry one.
        if (e.ConstraintDate is DateTime c && e.Constraint != ConstraintType.StartNoEarlierThan)
        {
            parts.Add(Span(
                Class("bar-cons " + TimelineModel.ConstraintMark(e.Constraint) + (e.ConstraintViolated ? " violated" : "")),
                Style("left:" + TimelineModel.PercentAlong(e, c) + "%")));
        }

        if (e.Deadline is DateTime d)
        {
            var at = TimelineModel.PercentAlong(e, d);
            if (e.MissesDeadline && !e.IsMilestone)
            {
                parts.Add(Span(Class("bar-late"), Style("left:" + (d <= e.Start ? "0" : at) + "%")));
            }

            parts.Add(Span(Class(e.MissesDeadline ? "bar-deadline missed" : "bar-deadline"), Style("left:" + at + "%")));
        }
    }

    /// <summary>A range across every row: a faint band (or a deadline's line) behind the bars.</summary>
    private static Node RenderBand(RangeBand b) => Div(
        Class(b.Classes),
        Attr("aria-hidden", "true"),
        Style("left:" + TimeText.Int(b.X) + "px;width:" + TimeText.Int(b.Width) + "px"));

    /// <summary>A range's name on a pill hanging from the header, kept readable while the range is on screen.</summary>
    private static Node RenderRangeLabel(RangeBand b) => Div(
        Class(b.Classes),
        Style("left:" + TimeText.Int(b.X) + "px;width:" + TimeText.Int(b.Width) + "px"),
        Span(Attr("title", RangeTitle(b.Range)), b.Range.Name));

    /// <summary>A range of one resource, inside its row: hatched, its name at its top-left.</summary>
    private static Node RenderRowRange(RangeBand b) => Div(
        Class(b.Classes),
        Attr("title", RangeTitle(b.Range)),
        Style("left:" + TimeText.Int(b.X) + "px;width:" + TimeText.Int(b.Width) + "px"),
        Span(Class("tl-row-range-label"), b.Range.Name));

    // A range's own times (in the schedule's time, not converted to a display zone).
    private static string RangeTitle(TimeRange r) => r.IsDeadline
        ? r.Name + ": " + TimeText.DateAndTime(r.Start)
        : r.Name + ": " + TimeText.DateAndTime(r.Start) + " – " + TimeText.DateAndTime(r.End);

    /// <summary>
    /// The hover card's lines (timeline.mjs lays them out): the name, the resource, the times, the
    /// work; then flags, "!" for a warning and "*" for the critical path.
    /// </summary>
    private string Tip(ScheduledEvent e)
    {
        var s = model.Schedule;
        var tip = new System.Text.StringBuilder()
            .Append(e.Name).Append('\n')
            .Append(s.Resources[e.ResourceId].Name).Append('\n')
            .Append(model.When(e.Start)).Append(" – ")
            .Append((model.Shown(e.End).Date == model.Shown(e.Start).Date ? model.Locale.Clock(model.Shown(e.End)) : model.When(e.End))).Append('\n')
            .Append(e.IsMilestone ? model.T(TimelineText.Milestone) : model.F(TimelineText.HoursOfWork, TimeText.Num(e.Work.TotalHours)));
        if (e.PercentDone > 0 && !e.IsMilestone)
        {
            tip.Append(" · ").Append(model.F(TimelineText.Done, TimeText.Num(e.PercentDone * 100, 0)));
        }

        var waitsFor = s.PredecessorsOf(e.Id).Count;
        var waiting = s.SuccessorsOf(e.Id).Count;
        if (waitsFor + waiting > 0)
        {
            tip.Append(" · ").Append(model.F(TimelineText.WaitsFor, TimeText.Int(waitsFor), TimeText.Int(waiting)));
        }

        // A date rule ("start no earlier than", what a drag sets, only where it holds the event), a deadline, a pin.
        var rule = e.Constraint;
        if (rule != ConstraintType.AsSoonAsPossible && (rule != ConstraintType.StartNoEarlierThan || e.NotBefore is DateTime nb && nb > e.Start.AddMinutes(-1) && nb <= e.Start))
        {
            tip.Append(e.ConstraintViolated ? "\n!" : "\n").Append(TimelineModel.ConstraintName(rule, model.Locale));
            if (e.ConstraintDate is DateTime date)
            {
                tip.Append(' ').Append(model.When(date));
            }

            if (e.ConstraintViolated)
            {
                tip.Append(": ").Append(model.T(TimelineText.NotMet));
            }
        }

        if (e.Deadline is DateTime deadline)
        {
            tip.Append(e.MissesDeadline ? "\n!" : "\n").Append(model.T(TimelineText.Deadline)).Append(' ').Append(model.When(deadline));
            if (e.MissesDeadline)
            {
                tip.Append(": ").Append(model.T(TimelineText.MissedBy)).Append(" ").Append(Slack(s.CalendarOf(e).WorkBetween(deadline, e.End)));
            }
        }

        // Its other resources, effort, parts, buffers and priority: one line, for what it has.
        var more = e.AssignmentCount > 1 ? "\n" + model.F(e.AssignmentCount > 2 ? TimelineText.MoreResources : TimelineText.MoreResource, TimeText.Int(e.AssignmentCount - 1)) : "";
        more += e.EffortDriven ? (more.Length > 0 ? ", " + model.T(TimelineText.EffortDriven) : "\n" + model.T(TimelineText.EffortDrivenFirst)) : "";
        more += e.SegmentCount > 1 ? (more.Length > 0 ? ", " : "\n") + model.F(TimelineText.InParts, TimeText.Int(e.SegmentCount)) : "";
        more += e.BufferStart != e.Start || e.BufferEnd != e.End ? (more.Length > 0 ? ", " : "\n") + model.T(TimelineText.Buffers) : "";
        more += e.Priority != 500 ? (more.Length > 0 ? ", " : "\n") + model.F(TimelineText.Priority, TimeText.Int(e.Priority)) : "";
        tip.Append(more);

        // 0.7.0 part 3: an occurrence of a repeating series (Scheduling.Recurrence) names it.
        if (e.SeriesName is { } series)
        {
            tip.Append('\n').Append(model.F(TimelineText.Repeats, series));
        }

        if (e.Calendar is { } own)
        {
            tip.Append('\n').Append(model.F(TimelineText.OwnCalendar, TimeText.Clock(own.DayStart) + "–" + TimeText.Clock(own.DayEnd)));
        }

        if (e.IsPinned)
        {
            tip.Append('\n').Append(model.T(TimelineText.Pinned));
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var d in pass == 0 ? s.PredecessorsOf(e.Id) : s.SuccessorsOf(e.Id))
                {
                    var slip = s.LinkSlip(d.From, d.To);
                    if (slip > TimeSpan.Zero)
                    {
                        tip.Append("\n!").Append(model.F(TimelineText.BreaksLink, s.Events[pass == 0 ? d.From : d.To].Name, Slack(slip)));
                    }
                }
            }
        }

        if (model.ShowCritical.Peek())
        {
            tip.Append(e.Critical ? "\n*" + model.T(TimelineText.Critical) : "\n" + model.F(TimelineText.Slack, Slack(e.Slack)));
        }

        if (e.Conflict)
        {
            tip.Append("\n!").Append(model.T(TimelineText.Overlaps));
        }

        return tip.ToString();
    }

    private string Slack(TimeSpan slack) => slack.TotalHours >= 24
        ? model.P(TimelineText.DaysCount, Math.Round(slack.TotalDays * 10) / 10, TimeText.Num(slack.TotalDays, 1))
        : model.F(TimelineText.Hours, TimeText.Num(slack.TotalHours, 1));

    /// <summary>The grid's widths, for the stylesheet: the pane, and each column (--tl-col-0, --tl-col-1, ...).</summary>
    private static string GridStyle(TimelineModel m)
    {
        var sb = new System.Text.StringBuilder(";--tl-grid-width:").Append(m.GridWidth.Value).Append("px");
        // Compact and folded: the first column takes the narrow pane alone. Compact and open: the columns shrink together
        // to the pane, less the handle's 26 px, when they are wider than it.
        var narrow = m.Compact.Value && !m.GridExpanded.Value;
        var scale = 1.0;
        // 0.7.0: six columns or more keep their widths and scroll sideways instead (timeline.mjs, --tl-grid-x).
        if (m.Compact.Value && !narrow && m.Columns.Count < 6)
        {
            var sum = 0;
            for (var i = 0; i < m.Columns.Count; i++)
            {
                sum += m.ColumnWidth(m.Columns[i].Id).Value;
            }

            var room = m.GridWidth.Value - 26;
            scale = sum > room && sum > 0 ? (double)room / sum : 1.0;
        }

        for (var i = 0; i < m.Columns.Count; i++)
        {
            var w = narrow && i == 0 ? m.GridWidth.Value : (int)(m.ColumnWidth(m.Columns[i].Id).Value * scale);
            sb.Append(";--tl-col-").Append(i).Append(':').Append(w).Append("px");
        }

        return sb.ToString();
    }

    /// <summary>The header row of the grid: each column's name (a sort button when it sorts), its resize grip, the row count in the first.</summary>
    // 0.7.0 part 3: the default name column's title in the locale's word.
    private static string HeaderText(TimelineModel m, string header) =>
        header == "Resource" ? m.Word(TimelineText.Resource) : header;

    private Content[] HeaderCells(TimelineModel m)
    {
        var cells = new List<Content>(m.Columns.Count + 1);
        for (var i = 0; i < m.Columns.Count; i++)
        {
            var column = m.Columns[i];
            var id = column.Id;
            var parts = new List<Content>
            {
                Class(CellClass(column, i, m.Columns.Count, "tl-col-head")),
                Attr("role", "columnheader"),
                Attr("data-col", id),
                Attr("data-index", TimeText.Int(i)),
                Attr("data-min", TimeText.Int(column.MinWidth)),
            };
            if (column.CanSort && m.Options.Columns is not null)
            {
                parts.Add(Attr("aria-sort", () => m.SortColumn.Value != id ? "none" : m.SortDirection.Value == SortDirection.Descending ? "descending" : "ascending"));
                parts.Add(Button(
                    Type("button"),
                    Class("tl-sort"),
                    Attr("title", () => m.F(TimelineText.SortBy, HeaderText(m, column.Header))),
                    OnClick(() => m.CycleSort(id)),
                    Span(Class("tl-col-title"), Text(() => HeaderText(m, column.Header))),
                    Span(Class("tl-sort-arrow"), Attr("aria-hidden", "true"), Text(() => m.SortColumn.Value != id ? "" : m.SortDirection.Value == SortDirection.Descending ? "↓" : "↑"))));
            }
            else
            {
                parts.Add(Span(Class("tl-col-title"), Text(() => HeaderText(m, column.Header))));
            }

            if (i == 0)
            {
                parts.Add(Span(Class("tl-count"), Text(() => m.CountText)));
            }

            parts.Add(Span(Class("tl-col-resize"), Attr("aria-hidden", "true"), Attr("title", () => m.Word(TimelineText.ResizeColumn))));
            cells.Add(Div([.. parts]));
        }

        cells.Add(Span(Class("tl-pane-resize"), Attr("aria-hidden", "true"), Attr("title", () => m.Word(TimelineText.ResizeGrid))));
        // 0.6.1: on a narrow timeline (TimelineOptions.CompactBelow) the grid shows its first column; this opens the rest over the time.
        cells.Add(Button(
            Type("button"),
            Class("tl-grid-toggle"),
            Attr("aria-expanded", () => m.GridExpanded.Value ? "true" : "false"),
            Attr("aria-label", () => m.Word(m.GridExpanded.Value ? TimelineText.FoldGrid : TimelineText.ShowGrid)),
            OnClick(() => m.SetGridExpanded(!m.GridExpanded.Peek()))));
        return [.. cells];
    }

    private static string CellClass(TimelineColumn column, int index, int count, string kind) =>
        kind + " c" + TimeText.Int(index)
        + (index == count - 1 ? " last" : "")
        + column.EffectiveAlign switch { ColumnAlign.End => " end", ColumnAlign.Center => " center", _ => "" };

    private Node RenderRow(Row row) => row.Kind == RowKind.Group ? RenderGroupLabel(row) : RenderResourceLabel(row);

    /// <summary>A resource's cells in the grid.</summary>
    private Node RenderResourceLabel(Row row)
    {
        var m = model;
        var resource = m.Schedule.Resources[row.Index];
        var columns = m.Columns;
        var parts = new List<Content>(columns.Count + 4)
        {
            Class(() => row.Position.Value % 2 == 1 ? "tl-row-label odd" : "tl-row-label"),
            Attr("data-key", TimeText.Int(row.Key)),
            Attr("role", "row"),
            Attr("tabindex", "-1"),
            Attr("aria-rowindex", () => TimeText.Int((row.Position.Value + 1))),
            Attr("aria-level", TimeText.Int((row.Level + 1))),
            Attr("aria-expanded", row.HasChildren ? () => row.Expanded.Value == 1 ? "true" : "false" : () => null),
            Style(() => "top:" + TimeText.Int(row.Top.Value) + "px;height:" + TimeText.Int(row.Height.Value) + "px"),
        };
        for (var i = 0; i < columns.Count; i++)
        {
            parts.Add(RenderCell(row, resource, columns[i], i, columns.Count));
        }

        return Div([.. parts]);
    }

    private Node RenderCell(Row row, Resource resource, TimelineColumn column, int index, int count)
    {
        var m = model;
        var cls = CellClass(column, index, count, "tl-cell");
        switch (column.Kind)
        {
            case ColumnKind.Name:
                return Div(
                    Class(cls + " tl-cell-name"),
                    Attr("role", "gridcell"),
                    Style(row.Level > 0 ? "padding-left:calc(0.75rem + " + TimeText.Int(16 * row.Level) + "px)" : ""),
                    Chevron(row),
                    Span(Class("tl-row-name"), column.Value is null ? resource.Name : Text(() => Value(m, column, resource))),
                    CalendarTag(resource.Calendar),
                    HistogramToggle(resource.Id),
                    Span(
                        Class(() => row.Conflicts.Value > 0 ? "tl-conflicts" : "tl-conflicts none"),
                        Attr("title", () => row.Conflicts.Value > 0 ? m.F(TimelineText.RowConflicts, TimeText.Int(row.Conflicts.Value)) : null),
                        Text(() => row.Conflicts.Value > 0 ? TimeText.Int(row.Conflicts.Value) : "")),
                    Span(
                        Class("tl-lanes"),
                        Attr("title", () => row.Lanes.Value > 1 ? m.F(TimelineText.RowLanes, TimeText.Int(row.Lanes.Value)) : null),
                        Text(() => row.Lanes.Value > 1 ? "×" + TimeText.Int(row.Lanes.Value) : "")));
            case ColumnKind.Number:
                return Div(Class(cls + " tl-cell-number"), Attr("role", "gridcell"), Text(() => Value(m, column, resource)));
            case ColumnKind.Badge:
                return Div(
                    Class(cls),
                    Attr("role", "gridcell"),
                    Span(
                        Class(() => { _ = m.GridRevision.Value; return "tl-badge" + Tone(column.Tone?.Invoke(resource) ?? RangeTone.Neutral); }),
                        Text(() => Value(m, column, resource))));
            case ColumnKind.Avatar:
                return Div(
                    Class(cls + " tl-cell-avatar"),
                    Attr("role", "gridcell"),
                    Style(row.Level > 0 ? "padding-left:calc(0.75rem + " + TimeText.Int(16 * row.Level) + "px)" : ""),
                    Chevron(row),
                    Span(
                        Class(() => { _ = m.GridRevision.Value; return "tl-avatar step-" + TimeText.Int(((column.Colour?.Invoke(resource) ?? NameColour(resource.Name)) & 7)); }),
                        Attr("aria-hidden", "true"),
                        Text(() => Initials(Value(m, column, resource)))),
                    Span(
                        Class("tl-avatar-text"),
                        Span(Class("tl-row-name"), Text(() => Value(m, column, resource))),
                        column.Detail is { } detail ? Span(Class("tl-avatar-detail"), Text(() => { _ = m.GridRevision.Value; return detail(resource) ?? ""; })) : Text("")),
                    HistogramToggle(resource.Id));
            case ColumnKind.Load:
                return Div(
                    Class(cls + " tl-cell-load"),
                    Attr("role", "gridcell"),
                    Attr("title", () => LoadTitle(m, resource.Id)),
                    Span(
                        Class("tl-load-track"),
                        Span(Class("tl-load-fill"), Style(() => "width:" + TimeText.Int(m.LoadCell(resource.Id).Fill) + "%")),
                        Span(Class("tl-load-over"), Style(() => m.LoadCell(resource.Id).Over is var o and > 0 ? "width:" + TimeText.Int(o) + "%" : "display:none"))),
                    Span(Class(() => m.LoadCell(resource.Id).Over > 0 ? "tl-load-pct over" : "tl-load-pct"), Text(() => m.LoadCell(resource.Id).Label)));
            default:
                return Div(Class(cls + " tl-cell-text"), Attr("role", "gridcell"), Text(() => Value(m, column, resource)));
        }
    }

    private static string Value(TimelineModel m, TimelineColumn column, Resource resource)
    {
        _ = m.GridRevision.Value;
        return TimelineModel.CellText(column, resource);
    }

    private static string LoadTitle(TimelineModel m, int resourceId)
    {
        var load = m.LoadIn(resourceId);
        return m.F(TimelineText.LoadTitle, TimeText.Num(load.Booked.TotalHours, 1), TimeText.Num(load.Available.TotalHours, 1));
    }

    private static string Tone(RangeTone tone) => tone switch
    {
        RangeTone.Accent => " accent",
        RangeTone.Warning => " warning",
        RangeTone.Danger => " danger",
        _ => "",
    };

    /// <summary>"Ada Lovelace" is AL, "crew" is CR.</summary>
    private static string Initials(string name)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            return "";
        }

        var space = name.LastIndexOf(' ');
        var second = space > 0 && space + 1 < name.Length ? name[space + 1] : name.Length > 1 ? name[1] : '\0';
        return second == '\0'
            ? char.ToUpperInvariant(name[0]).ToString()
            : string.Concat(char.ToUpperInvariant(name[0]).ToString(), char.ToUpperInvariant(second).ToString());
    }

    private static int NameColour(string name)
    {
        var h = 0;
        foreach (var c in name)
        {
            h = (h * 31) + c;
        }

        return h & 7;
    }

    /// <summary>The small bars button that shows the row's histogram (H on the focused row does the same): seen on hover, focus, and while on.</summary>
    private Node HistogramToggle(int resourceId) => Button(
        Type("button"),
        Class(() => { _ = model.Histograms.Value; return model.HasHistogram(resourceId) ? "tl-hist-toggle on" : "tl-hist-toggle"; }),
        Attr("tabindex", "-1"),
        Attr("aria-pressed", () => { _ = model.Histograms.Value; return model.HasHistogram(resourceId) ? "true" : "false"; }),
        Attr("aria-label", model.T(TimelineText.Histogram)),
        Attr("title", model.T(TimelineText.HistogramTitle)),
        OnClick(() => model.ToggleHistogram(resourceId)),
        Span(Class("tl-hist-glyph"), Attr("aria-hidden", "true")));

    /// <summary>A tree row's fold button (nothing on a leaf).</summary>
    private Content Chevron(Row row)
    {
        if (!row.HasChildren)
        {
            return model.ParentOf.Peek() is null ? Text("") : Span(Class("tl-chevron leaf"), Attr("aria-hidden", "true"));
        }

        return Button(
            Type("button"),
            Class(() => row.Expanded.Value == 1 ? "tl-chevron open" : "tl-chevron"),
            Attr("tabindex", "-1"),
            Attr("aria-label", () => model.T(row.Expanded.Value == 1 ? TimelineText.Fold : TimelineText.Unfold)),
            OnClick(() => model.ToggleRow(row)));
    }

    /// <summary>A group's header in the grid: a chevron, the name and how many resources it has.</summary>
    private Node RenderGroupLabel(Row row) => Div(
        Class("tl-group-label"),
        Attr("data-key", TimeText.Int(row.Key)),
        Attr("role", "row"),
        Attr("tabindex", "-1"),
        Attr("aria-rowindex", () => TimeText.Int((row.Position.Value + 1))),
        Attr("aria-level", "1"),
        Attr("aria-expanded", () => row.Expanded.Value == 1 ? "true" : "false"),
        Attr("aria-label", model.F(TimelineText.GroupLabel, row.Group!.Length == 0 ? model.T(TimelineText.NoGroup) : row.Group)),
        Style(() => "top:" + TimeText.Int(row.Top.Value) + "px;height:" + TimeText.Int(row.Height.Value) + "px"),
        Button(
            Type("button"),
            Class(() => row.Expanded.Value == 1 ? "tl-chevron open" : "tl-chevron"),
            Attr("tabindex", "-1"),
            Attr("aria-label", () => model.F(row.Expanded.Value == 1 ? TimelineText.FoldGroup : TimelineText.UnfoldGroup, row.Group!)),
            OnClick(() => model.ToggleRow(row))),
        Span(Class("tl-group-name"), row.Group!.Length == 0 ? model.T(TimelineText.NoGroup) : row.Group),
        Span(Class("tl-group-count"), Text(() => TimeText.Thousands(row.Count.Value))));

    /// <summary>"06–14" (and "Sat" for a sixth day) beside a resource that keeps its own hours.</summary>
    private Content CalendarTag(WorkCalendar? calendar)
    {
        if (calendar is null)
        {
            return Text("");
        }

        // "06–14" when the hours are whole, which they usually are; the days only when not Monday to Friday.
        static string Two(int v) => (v < 10 ? "0" : "") + TimeText.Int(v);
        static string Clock(TimeSpan t) => t.Minutes == 0 ? Two(t.Hours) : Two(t.Hours) + ":" + Two(t.Minutes);
        static string Full(TimeSpan t) => Two(t.Hours) + ":" + Two(t.Minutes);
        var hours = Clock(calendar.DayStart) + "–" + Clock(calendar.DayEnd);
        var weekdays = 0;
        for (var d = DayOfWeek.Sunday; d <= DayOfWeek.Saturday; d++)
        {
            weekdays += calendar.IsWorkingDayOfWeek(d) ? 1 : 0;
        }

        var standardWeek = weekdays == 5 && !calendar.IsWorkingDayOfWeek(DayOfWeek.Saturday) && !calendar.IsWorkingDayOfWeek(DayOfWeek.Sunday);
        var extra = standardWeek ? "" : " · " + TimeText.Int(weekdays) + "d";
        var breaks = calendar.Hours.Count > 1 ? " · " + model.T(TimelineText.Breaks) : "";
        return Span(Class("tl-cal"), Attr("title", model.F(TimelineText.OwnCalendar, Full(calendar.DayStart) + "–" + Full(calendar.DayEnd) + breaks + ", " + model.F(TimelineText.DaysAWeek, TimeText.Int(weekdays)))), hours + breaks + extra);
    }

    /// <summary>A row across the body: its line, and its bars. It moves when a row above it grows; its bars do not change.</summary>
    private Node RenderRowBody(Row row)
    {
        if (row.Kind == RowKind.Group)
        {
            return Div(
                Class("tl-row tl-group-row"),
                Attr("data-key", TimeText.Int(row.Key)),
                Attr("aria-hidden", "true"),
                Style(() => "top:" + TimeText.Int(row.Top.Value) + "px;height:" + TimeText.Int(row.Height.Value) + "px"),
                Div(Class("tl-group-load"), Style(() => model.GroupLoadStyle(row))));
        }

        // A resource on its own calendar covers the standard background with its own.
        var calendar = model.Schedule.Resources[row.Index].Calendar;
        var classes = calendar is null ? "tl-row" : "tl-row own-calendar";
        return Div(
            Class(() => row.Position.Value % 2 == 1 ? classes + " odd" : classes),
            Attr("role", "group"),
            Attr("aria-label", model.Schedule.Resources[row.Index].Name),
            Attr("data-row", TimeText.Int(row.Index)),
            Attr("data-key", TimeText.Int(row.Key)),
            Style(() => "top:" + TimeText.Int(row.Top.Value) + "px;height:" + TimeText.Int(row.Height.Value) + "px"
                + (calendar is null ? "" : ";" + CalendarBackground(model, calendar))),
            Each(() => model.RangesIn(row), b => b.Key, RenderRowRange),
            Each(() => model.BarsIn(row), b => b.Key, RenderBar));
    }

    // 0.7.0 part 3: a daylight saving day of the display zone has its length in a tag (Mark); a tick of the second zone's
    // row has a key that starts with "z".
    private static Node RenderTick(Tick t) => Div(
        Class((t.Major ? "tl-tick major" : t.Key.StartsWith('z') ? "tl-tick zone2" : "tl-tick") + (t.Today ? " today" : "") + (t.Weekend ? " weekend" : "") + (t.Mark is null ? "" : " dst")),
        Style("left:" + TimelineModel.Fmt(t.X) + "px;width:" + TimelineModel.Fmt(t.Width) + "px"),
        t.Mark is null ? Span(t.Label) : Span(t.Label, Span(Class("tl-dst"), t.Mark)));

    /// <summary>The standard calendar's nights and days off, behind every row.</summary>
    private static string BodyStyle(TimelineModel m) => CalendarBackground(m, m.Schedule.Calendar);

    /// <summary>
    /// A calendar's nights and days off as gradients, so they cost no elements at any size: one layer
    /// for the week (each non-working day shaded), one for the hours outside the working day. Each is one
    /// period of a plain gradient in a tile one pixel high, repeated: the browser draws a tile that small
    /// at once, so a zoom (a new tile every frame) costs nothing, where a repeating gradient over the whole
    /// body cost hundreds of milliseconds a frame.
    /// </summary>
    private static string CalendarBackground(TimelineModel m, WorkCalendar calendar)
    {
        if (m.FoldedBackground(calendar) is { } folded)
        {
            return folded;
        }

        var pph = m.PxPerHour;
        var day = 24 * pph;
        var f = (Func<double, string>)TimelineModel.Fmt;

        // Days off only while a day is 6 px or wider, nights while it is 60 px or wider: further out
        // the stripes would be finer than the screen can draw.
        if (day < 6)
        {
            return "background-image:none";
        }

        // The week starts at x = 0 on m.Origin's weekday, so the stops run from that day. 0.7.0 part 3: a calendar in a zone
        // (a schedule of UTC instants) starts at that zone's midnight, a few hours either side of the origin.
        var (firstDay, shift) = m.ZonePhase(calendar);
        var image = new System.Text.StringBuilder("background-image:linear-gradient(to right");
        for (var i = 0; i < 7; i++)
        {
            var weekday = firstDay.AddDays(i);
            image.Append(calendar.IsWorkingDayOfWeek(weekday.DayOfWeek) ? ",transparent " : ",var(--tl-weekend) ")
                .Append(f(i * day)).Append("px ").Append(f((i + 1) * day)).Append("px");
        }

        image.Append(')');
        var size = ";background-size:" + f(7 * day) + "px 1px";
        if (day >= 60)
        {
            // Outside the working stretches: the night, and any break between two stretches (lunch).
            image.Append(",linear-gradient(to right");
            var at = 0d;
            foreach (var h in calendar.Hours)
            {
                var open = h.Start.TotalHours * pph;
                var close = h.End.TotalHours * pph;
                image.Append(",var(--tl-night) ").Append(f(at)).Append("px ").Append(f(open)).Append("px,transparent ")
                    .Append(f(open)).Append("px ").Append(f(close)).Append("px");
                at = close;
            }

            image.Append(",var(--tl-night) ").Append(f(at)).Append("px ").Append(f(day)).Append("px)");
            size += "," + f(day) + "px 1px";
        }

        return image.Append(size).Append(shift == 0 ? "" : ";background-position:" + f(shift * pph) + "px 0").ToString();
    }
}
