using NetWasm.UI;
using NetWasm.UI.Browser;
using Scheduling.Calendar;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

namespace Scheduling.MySchedule;

/// <summary>
/// 0.9.0: My schedule on screen: a header, three tabs (Today, Week, Month; at the bottom on a phone), and a bottom panel
/// for what the person may do about an event or for asking for time off. Styled by the timeline's --tl-* tokens and a few
/// --my-* of its own (scheduler-my.css), light and dark. Give its parent a height: the body scrolls inside it.
/// </summary>
public sealed class MyScheduleView(MyScheduleModel model) : Component
{
    private static int s_count;
    private readonly string _key = "my" + TimeText.Int(++s_count);

    protected override Node Build()
    {
        var m = model;
        var root = Div(
            Class(() => "tl-tokens my-root" + (m.Timeline.ReadOnly.Value ? " my-readonly" : "")),
            Attr("data-my", _key),
            Attr("data-tab", () => TabName(m.Tab.Value)),
            Attr("dir", () => m.Rtl ? "rtl" : null),
            Attr("lang", () => { _ = m.Timeline.LocaleRevision.Value; return m.Locale.Name; }),
            Attr("role", "region"),
            Attr("aria-label", () => m.Word(MyText.Title) + ", " + m.Name),
            Attr("aria-description", () => m.Word(MyText.Help)),
            Head(),
            Div(
                Class("my-body"),
                Attr("role", "tabpanel"),
                Attr("id", _key + "-panel"),
                Attr("aria-label", () => TabWord(m.Tab.Value)),
                Each(() => new[] { m.Tab.Value }, t => t, t => t switch
                {
                    MyScheduleTab.Week => WeekTab(),
                    MyScheduleTab.Month => MonthTab(),
                    _ => TodayTab(),
                })),
            Tabs(),
            Each(() => m.Open.Value >= 0 ? new[] { m.Open.Value } : Array.Empty<int>(), id => id, Sheet),
            Each(() => m.TimeOffOpen.Value ? new[] { 1 } : Array.Empty<int>(), k => k, _ => TimeOffSheet()),
            P(Class("my-live"), Attr("role", "status"), Attr("aria-live", "polite"), Text(() => m.Status.Value)));

        OnMount(() =>
        {
            using var handle = BrowserDom.GetHandle(root);
            MyJs.Attach(handle, _key, Command);
            MyJs.StartTimer(_key, _ => m.Tick());
            m.Tick();
            MyJs.Reveal(_key, ".my-now");
        });
        OnCleanup(() =>
        {
            MyJs.StopTimer(_key);
            MyJs.Detach(_key);
        });
        return root;
    }

    private void Command(string command)
    {
        var m = model;
        switch (command)
        {
            case "swipe:next:week":
                m.ShiftWeek(1);
                break;
            case "swipe:prev:week":
                m.ShiftWeek(-1);
                break;
            case "swipe:next:month":
                m.ShiftMonth(1);
                break;
            case "swipe:prev:month":
                m.ShiftMonth(-1);
                break;
        }
    }

    private static string TabName(MyScheduleTab t) => t switch { MyScheduleTab.Week => "week", MyScheduleTab.Month => "month", _ => "today" };

    private string TabWord(MyScheduleTab t) => t switch
    {
        MyScheduleTab.Week => model.Word(CalendarText.Week),
        MyScheduleTab.Month => model.Word(CalendarText.Month),
        _ => model.Word(CalendarText.Today),
    };

    private static bool Touch(DomEvent e) => e.PointerType is "touch" or "pen";

    // ---- the header and the tabs --------------------------------------------------------------------------------------------

    private Node Head()
    {
        var m = model;
        return Div(
            Class("my-head"),
            Span(Class("my-avatar"), Attr("aria-hidden", "true"), Initials(m.Name)),
            Div(
                Class("my-who"),
                El("h2", Class("my-title"), Text(() => m.Word(MyText.Title))),
                P(Class("my-sub"), Text(() =>
                {
                    _ = m.Minute.Value;
                    _ = m.Timeline.LocaleRevision.Value;
                    return m.Name + " · " + m.Locale.LongDay(m.Today);
                }))),
            m.Options.OnTimeOffRequest is null
                ? Spread()
                : Button(
                    Type("button"),
                    Class("my-btn my-btn-quiet my-offbtn"),
                    Attr("data-my-action", "time-off"),
                    OnClick(() => { m.Open.Value = -1; m.TimeOffOpen.Value = true; MyJs.FocusIn(_key, ".my-sheet input"); }),
                    Text(() => m.Word(MyText.AskTimeOff))));
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "·" : parts.Length == 1 ? parts[0][..1] : parts[0][..1] + parts[^1][..1];
    }

    private Node Tabs()
    {
        var m = model;
        Node TabButton(MyScheduleTab t) => Button(
            Type("button"),
            Class(() => m.Tab.Value == t ? "my-tab active" : "my-tab"),
            Attr("role", "tab"),
            Attr("data-my-tab", TabName(t)),
            Attr("aria-selected", () => m.Tab.Value == t ? "true" : "false"),
            Attr("aria-controls", _key + "-panel"),
            OnClick(() => m.SetTab(t)),
            Span(Class("my-tab-icon my-icon-" + TabName(t)), Attr("aria-hidden", "true")),
            Span(Class("my-tab-text"), Text(() => TabWord(t))));
        return El(
            "nav",
            Class("my-tabs"),
            Attr("role", "tablist"),
            Attr("aria-label", () => m.Word(MyText.Title)),
            TabButton(MyScheduleTab.Today),
            TabButton(MyScheduleTab.Week),
            TabButton(MyScheduleTab.Month));
    }

    // ---- today ----------------------------------------------------------------------------------------------------------------

    private Node TodayTab()
    {
        var m = model;
        return Div(
            Class("my-page my-today"),
            Each(() => m.Changes().Count > 0 ? new[] { m.Changes().Count } : Array.Empty<int>(), n => n, _ => ChangesBox()),
            Each(() => m.NextUp() is { } n ? new[] { n } : Array.Empty<MyNext>(), n => TimeText.Int(n.EventId) + n.Countdown + n.Mark + (n.Running ? "r" : ""), NextCard),
            Each(() => m.NextUp() is null ? new[] { m.Word(MyText.NothingMore) } : Array.Empty<string>(), t => t, t => Div(Class("my-next my-next-none"), P(Class("my-next-name"), t))),
            El(
                "section",
                Class("my-section"),
                El("h3", Class("my-section-title"), Text(() => { _ = m.Minute.Value; return m.DayTitle(m.Today); })),
                Agenda(() => m.Agenda(m.Today))),
            Each(() => m.Tomorrow().Count > 0 ? new[] { 1 } : Array.Empty<int>(), k => k, _ => El(
                "section",
                Class("my-section my-tomorrow"),
                El("h3", Class("my-section-title"), Text(() => m.Word(CalendarText.Tomorrow))),
                Agenda(() => m.Tomorrow()))));
    }

    private Node ChangesBox()
    {
        var m = model;
        return Div(
            Class("my-changes"),
            Attr("role", "group"),
            Attr("aria-label", () => m.ChangesText()),
            Div(
                Class("my-changes-head"),
                Span(Class("my-changes-dot"), Attr("aria-hidden", "true")),
                Span(Class("my-changes-text"), Text(() => m.ChangesText())),
                Button(Type("button"), Class("my-btn my-btn-quiet"), Attr("data-my-action", "mark-seen"), OnClick(m.MarkSeen), Text(() => m.Word(MyText.MarkAllSeen)))),
            El(
                "ul",
                Class("my-changes-list"),
                Each(() => m.Changes(), c => c.Key + c.Kind, c => El(
                    "li",
                    c.Kind == MyChangeKind.Removed
                        ? Div(
                            Class("my-change removed"),
                            Span(Class("my-chip my-chip-removed"), Text(() => m.Word(MyText.Removed, c.Name))),
                            Span(Class("my-change-was"), c.OldStart is { } s ? m.Locale.ShortDay(m.Schedule.ToDisplay(s)) + " " + m.Locale.Clock(m.Schedule.ToDisplay(s)) : ""),
                            Button(Type("button"), Class("my-btn my-btn-quiet"), OnClick(() => m.Forget(c.Key)), Text(() => m.Word(MyText.Acknowledge))))
                        : Button(
                            Type("button"),
                            Class("my-change"),
                            Attr("data-id", TimeText.Int(c.EventId)),
                            OnClick(e => m.Tap(c.EventId, Touch(e))),
                            Span(Class(c.Kind == MyChangeKind.New ? "my-chip my-chip-new" : "my-chip my-chip-moved"), Text(() => c.Kind == MyChangeKind.New ? m.Word(MyText.New) : m.Word(MyText.Moved))),
                            Span(Class("my-change-name"), c.Name),
                            Span(Class("my-change-was"), c.OldStart is { } os ? m.Word(MyText.WasAt, m.Locale.ShortDay(m.Schedule.ToDisplay(os)) + " " + m.Locale.Clock(m.Schedule.ToDisplay(os))) : ""))))));
    }

    private Node NextCard(MyNext n)
    {
        var m = model;
        var e = m.Schedule.Events[n.EventId];
        return Div(
            Class("my-next step-" + TimeText.Int(n.Colour) + (n.Running ? " running" : "")),
            Attr("data-id", TimeText.Int(n.EventId)),
            Div(
                Class("my-next-top"),
                Span(Class("my-next-label"), n.Running ? m.Word(MyText.InProgress) : m.Word(MyText.NextUp)),
                n.Mark.Length > 0 ? Span(Class("my-chip my-chip-moved"), n.Mark) : Spread(),
                Span(Class("my-next-count"), n.Countdown)),
            Button(
                Type("button"),
                Class("my-next-main"),
                Attr("aria-label", n.Name + ", " + n.When + (n.Detail.Length > 0 ? ", " + n.Detail : "") + ", " + n.Countdown),
                OnClick(ev => m.Tap(n.EventId, Touch(ev))),
                Span(Class("my-next-name"), n.Name),
                Span(Class("my-next-when"), n.When),
                n.Detail.Length > 0 ? Span(Class("my-next-detail"), n.Detail) : Spread()),
            n.Running
                ? Div(Class("my-next-bar"), Attr("aria-hidden", "true"), Span(Style("width:" + TimeText.Int((int)Math.Round(n.Elapsed * 100)) + "%")))
                : Spread(),
            m.CanProgress(n.EventId) && e.PercentDone < 1
                ? Div(
                    Class("my-next-actions"),
                    e.PercentDone <= 0 && n.Running
                        ? Button(Type("button"), Class("my-btn"), Attr("data-my-action", "start"), OnClick(ev => m.Start(n.EventId, Touch(ev))), Text(() => m.Word(MyText.Start)))
                        : Spread(),
                    e.PercentDone > 0
                        ? Button(Type("button"), Class("my-btn my-btn-primary"), Attr("data-my-action", "done"), OnClick(ev => m.Finish(n.EventId, Touch(ev))), Text(() => m.Word(MyText.Done)))
                        : Spread())
                : Spread());
    }

    // ---- an agenda --------------------------------------------------------------------------------------------------------------

    private Node Agenda(Func<IReadOnlyList<MyItem>> items) =>
        El("ul", Class("my-agenda"), Each(items, i => i.Key + "|" + i.Time + i.Name + i.State + i.Mark + i.Detail + (i.Past ? "p" : "") + (i.Running ? "r" : "") + (int)i.Request, ItemNode));

    private Node ItemNode(MyItem i)
    {
        var m = model;
        switch (i.Kind)
        {
            case MyItemKind.Now:
                return El("li", Class("my-now"), Attr("aria-label", i.Label), Span(Class("my-now-time"), i.Time), Span(Class("my-now-line"), Attr("aria-hidden", "true")));
            case MyItemKind.Free:
                return El("li", Class("my-free" + (i.Past ? " past" : "")), Span(Class("my-time"), i.Time), Span(Class("my-free-name"), i.Name));
            case MyItemKind.Empty:
                return El("li", Class("my-empty"), i.Name);
            case MyItemKind.TimeOff:
                return El(
                    "li",
                    Class("my-offrow " + (i.Request == MyRequestState.Approved ? "approved" : i.Request == MyRequestState.Pending ? "pending" : "declined")),
                    Attr("aria-label", i.Label),
                    Span(Class("my-time"), i.Time),
                    Span(Class("my-main"), Span(Class("my-name"), i.Name), i.Detail.Length > 0 ? Span(Class("my-detail"), i.Detail) : Spread()),
                    Span(Class("my-chip my-chip-" + (i.Request == MyRequestState.Approved ? "ok" : i.Request == MyRequestState.Pending ? "wait" : "no")), i.State));
        }

        var e = m.Schedule.Events[i.EventId];
        return El(
            "li",
            Button(
                Type("button"),
                Class("my-item step-" + TimeText.Int(i.Colour) + (i.Kind == MyItemKind.AllDay ? " allday" : "") + (i.Past ? " past" : "") + (i.Running ? " running" : "") + (i.Done >= 1 ? " done" : "") + (i.Mark.Length > 0 ? " marked" : "")),
                Attr("data-id", TimeText.Int(i.EventId)),
                Attr("aria-label", i.Label),
                OnClick(ev => m.Tap(i.EventId, Touch(ev))),
                Span(Class("my-time"), i.Time),
                Span(
                    Class("my-main"),
                    Span(Class("my-name"), i.Name),
                    i.Detail.Length > 0 ? Span(Class("my-detail"), i.Detail) : Spread(),
                    i.Was.Length > 0 ? Span(Class("my-was"), i.Was) : Spread()),
                Span(
                    Class("my-tags"),
                    i.Mark.Length > 0 ? Span(Class(i.Mark == m.Word(MyText.New) ? "my-chip my-chip-new" : "my-chip my-chip-moved"), i.Mark) : Spread(),
                    i.State.Length > 0 ? Span(Class("my-state" + (i.Done >= 1 ? " done" : i.Done > 0 ? " doing" : "")), i.State) : Spread()),
                i.Done > 0 && i.Done < 1
                    ? Span(Class("my-item-bar"), Attr("aria-hidden", "true"), Span(Style("width:" + TimeText.Int((int)Math.Round(e.PercentDone * 100)) + "%")))
                    : Spread()));
    }

    // ---- the week -------------------------------------------------------------------------------------------------------------

    private Node WeekTab()
    {
        var m = model;
        Node ViewButton(MyDayView v, Func<string> word) => Button(
            Type("button"),
            Class(() => m.DayView.Value == v ? "my-seg active" : "my-seg"),
            Attr("aria-pressed", () => m.DayView.Value == v ? "true" : "false"),
            Attr("data-my-view", v == MyDayView.Agenda ? "agenda" : v == MyDayView.Day ? "day" : "three"),
            OnClick(() => m.SetDayView(v)),
            Text(word));
        return Div(
            Class("my-page my-week"),
            Div(
                Class("my-nav"),
                Button(Type("button"), Class("my-btn my-arrow"), Attr("data-my-action", "prev-week"), Attr("aria-label", () => m.Word(MyText.PreviousWeek)), OnClick(() => m.ShiftWeek(-1)), Text(() => m.Rtl ? "›" : "‹")),
                El("h3", Class("my-nav-title"), Attr("aria-live", "polite"), Text(() => m.WeekTitle(m.Day.Value))),
                Button(Type("button"), Class("my-btn my-arrow"), Attr("data-my-action", "next-week"), Attr("aria-label", () => m.Word(MyText.NextWeek)), OnClick(() => m.ShiftWeek(1)), Text(() => m.Rtl ? "‹" : "›"))),
            Div(
                Class("my-strip"),
                Attr("data-my-swipe", "week"),
                Attr("role", "group"),
                Attr("aria-label", () => m.WeekTitle(m.Day.Value)),
                Each(() => m.Week(m.Day.Value), d => d.Key + (d.Selected ? "*" : "") + TimeText.Int(d.Load) + (d.Off ? "o" : "") + (d.Pending ? "p" : "") + (d.Over ? "!" : "") + (d.Today ? "t" : ""), DayChip)),
            Div(
                Class("my-segs"),
                Attr("role", "group"),
                ViewButton(MyDayView.Agenda, () => m.Word(MyText.Agenda)),
                ViewButton(MyDayView.Day, () => m.Word(CalendarText.Day)),
                ViewButton(MyDayView.ThreeDays, () => m.Word(MyText.ThreeDays))),
            Each(() => new[] { m.DayView.Value }, v => v, v => v == MyDayView.Agenda
                ? El(
                    "section",
                    Class("my-section"),
                    El("h3", Class("my-section-title"), Text(() => m.DayTitle(m.Day.Value))),
                    Agenda(() => m.Agenda(m.Day.Value)))
                : Div(Class("my-cal"), new CalendarView(m.Calendar).Render())));
    }

    private Node DayChip(MyDay d)
    {
        var m = model;
        var dots = new List<Content> { Class("my-load" + (d.Over ? " over" : "")), Attr("aria-hidden", "true") };
        for (var i = 0; i < 3; i++)
        {
            dots.Add(Span(Class(i < d.Load ? "on" : "")));
        }

        return Button(
            Type("button"),
            Class("my-chipday" + (d.Selected ? " selected" : "") + (d.Today ? " today" : "") + (d.Off ? " off" : "") + (d.Pending ? " pending" : "")),
            Attr("data-day", d.Key),
            Attr("aria-pressed", d.Selected ? "true" : "false"),
            d.Today ? Attr("aria-current", "date") : Spread(),
            Attr("aria-label", d.Label),
            OnClick(() => m.GoTo(d.Date)),
            Span(Class("my-chipday-name"), d.Weekday),
            Span(Class("my-chipday-num"), d.Number),
            Span([.. dots]));
    }

    // ---- the month ------------------------------------------------------------------------------------------------------------

    private Node MonthTab()
    {
        var m = model;
        return Div(
            Class("my-page my-monthpage"),
            Div(
                Class("my-nav"),
                Button(Type("button"), Class("my-btn my-arrow"), Attr("data-my-action", "prev-month"), Attr("aria-label", () => m.Word(MyText.PreviousMonth)), OnClick(() => m.ShiftMonth(-1)), Text(() => m.Rtl ? "›" : "‹")),
                El("h3", Class("my-nav-title"), Attr("aria-live", "polite"), Text(() => m.MonthTitle)),
                Button(Type("button"), Class("my-btn my-arrow"), Attr("data-my-action", "next-month"), Attr("aria-label", () => m.Word(MyText.NextMonth)), OnClick(() => m.ShiftMonth(1)), Text(() => m.Rtl ? "‹" : "›"))),
            Div(
                Class("my-month"),
                Attr("data-my-swipe", "month"),
                Attr("role", "group"),
                Attr("aria-label", () => m.MonthTitle),
                Each(() => m.WeekdayNames(), n => n, n => Span(Class("my-month-wd"), Attr("aria-hidden", "true"), n)),
                Each(() => m.MonthDays(), d => d.Key + (d.Selected ? "*" : "") + TimeText.Int(d.Count) + string.Concat(d.Dots) + (d.Off ? "o" : "") + (d.Pending ? "p" : "") + (d.Outside ? "x" : "") + (d.Today ? "t" : ""), MonthCell)),
            El(
                "section",
                Class("my-section"),
                El("h3", Class("my-section-title"), Text(() => m.DayTitle(m.Day.Value))),
                Agenda(() => m.Agenda(m.Day.Value))));
    }

    private Node MonthCell(MyDay d)
    {
        var m = model;
        var dots = new List<Content> { Class("my-dots"), Attr("aria-hidden", "true") };
        foreach (var c in d.Dots)
        {
            dots.Add(Span(Class("step-" + TimeText.Int(c))));
        }

        return Button(
            Type("button"),
            Class("my-cell" + (d.Selected ? " selected" : "") + (d.Today ? " today" : "") + (d.Outside ? " outside" : "") + (d.Off ? " off" : "") + (d.Pending ? " pending" : "")),
            Attr("data-day", d.Key),
            Attr("aria-pressed", d.Selected ? "true" : "false"),
            d.Today ? Attr("aria-current", "date") : Spread(),
            Attr("aria-label", d.Label),
            OnClick(() => m.GoTo(d.Date)),
            Span(Class("my-cell-num"), d.Number),
            Span([.. dots]));
    }

    // ---- the bottom panel: an event ---------------------------------------------------------------------------------------------

    private Node Sheet(int id)
    {
        var m = model;
        if (id < 0 || id >= m.Schedule.Events.Count || m.Schedule.Events[id].IsRemoved)
        {
            return Span();
        }

        var e = m.Schedule.Events[id];
        var note = new NetWasm.UI.Reactive.Signal<string>(m.NoteOf(id));
        var detail = m.Options.DetailOf?.Invoke(e) ?? "";
        Node Pct(double v, string label) => Button(
            Type("button"),
            Class(() => { _ = m.Timeline.Revision.Value; return Math.Abs(e.PercentDone - v) < 0.005 ? "my-seg active" : "my-seg"; }),
            Attr("data-pct", TimeText.Int((int)Math.Round(v * 100))),
            OnClick(ev => m.SetProgress(id, v, Touch(ev))),
            label);
        return Div(
            Class("my-sheet-wrap"),
            Div(Class("my-sheet-back"), Attr("aria-hidden", "true"), OnClick(m.Close)),
            Div(
                Class("my-sheet step-" + TimeText.Int(m.Timeline.Options.ColourOf(e) & 7)),
                Attr("role", "dialog"),
                Attr("aria-modal", "true"),
                Attr("aria-label", e.Name),
                Attr("tabindex", "-1"),
                OnKeyDown(k =>
                {
                    if (k.Key == "Escape")
                    {
                        m.Close();
                    }
                }),
                Span(Class("my-grab"), Attr("aria-hidden", "true")),
                Div(
                    Class("my-sheet-head"),
                    El("h3", Class("my-sheet-title"), e.Name),
                    Button(Type("button"), Class("my-btn my-btn-quiet my-close"), Attr("data-my-action", "close"), Attr("aria-label", () => m.Word(MyText.Close)), OnClick(m.Close), "×")),
                P(Class("my-sheet-when"), Text(() => { _ = m.Timeline.Revision.Value; return m.Locale.LongDay(m.Schedule.ToDisplay(e.Start)) + " · " + m.Calendar.TimeOf(e); })),
                Each(() => { _ = m.Timeline.Revision.Value; var d = ItemDetail(e); return d.Length > 0 ? new[] { d } : Array.Empty<string>(); }, d => d, d => P(Class("my-sheet-detail"), d)),
                Each(() => m.MarkOf(id) is { } c ? new[] { c } : Array.Empty<MyChange>(), c => c.Kind.ToString() + c.OldStart, c => Div(
                    Class("my-sheet-row my-sheet-mark"),
                    Span(Class(c.Kind == MyChangeKind.New ? "my-chip my-chip-new" : "my-chip my-chip-moved"), c.Kind == MyChangeKind.New ? m.Word(MyText.New) : m.Word(MyText.Moved)),
                    Span(Class("my-change-was"), c.OldStart is { } os ? m.Word(MyText.WasAt, m.Locale.ShortDay(m.Schedule.ToDisplay(os)) + " " + m.Locale.Clock(m.Schedule.ToDisplay(os))) : ""),
                    Button(Type("button"), Class("my-btn my-btn-primary"), Attr("data-my-action", "acknowledge"), OnClick(ev => m.Acknowledge(id, Touch(ev))), Text(() => m.Word(MyText.Acknowledge))))),
                m.Options.Progress && !e.IsMilestone
                    ? Div(
                        Class("my-sheet-block"),
                        Div(Class("my-sheet-label"), Span(Text(() => m.Word(MyText.Progress))), Span(Class("my-sheet-pct"), Text(() => { _ = m.Timeline.Revision.Value; return TimeText.Num(Math.Round(e.PercentDone * 100), 0) + "%"; }))),
                        Div(Class("my-meter"), Attr("aria-hidden", "true"), Span(Style(() => { _ = m.Timeline.Revision.Value; return "width:" + TimeText.Int((int)Math.Round(e.PercentDone * 100)) + "%"; }))),
                        Div(
                            Class("my-sheet-row my-progress"),
                            Button(Type("button"), Class("my-btn"), Attr("data-my-action", "start"), Attr("disabled", () => { _ = m.Timeline.Revision.Value; return e.PercentDone > 0 ? "" : null; }), OnClick(ev => m.Start(id, Touch(ev))), Text(() => m.Word(MyText.Start))),
                            Div(Class("my-segs my-segs-pct"), Attr("role", "group"), Attr("aria-label", () => m.Word(MyText.Progress)), Pct(0.25, "25%"), Pct(0.5, "50%"), Pct(0.75, "75%")),
                            Button(Type("button"), Class("my-btn my-btn-primary"), Attr("data-my-action", "done"), Attr("disabled", () => { _ = m.Timeline.Revision.Value; return e.PercentDone >= 1 ? "" : null; }), OnClick(ev => m.Finish(id, Touch(ev))), Text(() => m.Word(MyText.Done)))))
                    : Spread(),
                m.Options.OnSwapRequest is null
                    ? Spread()
                    : Div(
                        Class("my-sheet-row"),
                        Each(() => new[] { m.SwapState(id) }, s => s, s => s == MyRequestState.None
                            ? Button(Type("button"), Class("my-btn"), Attr("data-my-action", "swap"), OnClick(ev => m.AskSwap(id, note.Peek(), Touch(ev))), Text(() => m.Word(MyText.AskSwap)))
                            : Span(Class("my-chip my-chip-" + (s == MyRequestState.Approved ? "ok" : s == MyRequestState.Pending ? "wait" : "no")), Attr("data-swap", s.ToString().ToLowerInvariant()),
                                m.Word(MyText.Swap, s == MyRequestState.Approved ? m.Word(MyText.Approved) : s == MyRequestState.Pending ? m.Word(MyText.Pending) : m.Word(MyText.Declined))))),
                m.Options.OnNote is null
                    ? Spread()
                    : Div(
                        Class("my-sheet-block"),
                        El("label", Class("my-sheet-label"), Attr("for", _key + "-note"), Text(() => m.Word(MyText.Note))),
                        El("textarea", Class("my-input my-note"), Attr("id", _key + "-note"), Attr("rows", "2"), Value(() => note.Value), OnInput(ev => note.Value = ev.Value ?? "")),
                        Div(Class("my-sheet-row"), Button(Type("button"), Class("my-btn"), Attr("data-my-action", "save-note"), OnClick(ev => m.SaveNote(id, note.Peek(), Touch(ev))), Text(() => m.Word(MyText.Save)))))));
    }

    private string ItemDetail(ScheduledEvent e)
    {
        var m = model;
        if (m.Options.DetailOf is { } of)
        {
            return of(e) ?? "";
        }

        var names = new List<string>();
        foreach (var a in e.Assignments)
        {
            if (a.ResourceId != m.ResourceId && a.ResourceId < m.Schedule.Resources.Count)
            {
                names.Add(m.Schedule.Resources[a.ResourceId].Name);
            }
        }

        return names.Count == 0 ? "" : m.Word(MyText.With, string.Join(", ", names));
    }

    // ---- the bottom panel: time off -------------------------------------------------------------------------------------------

    private Node TimeOffSheet()
    {
        var m = model;
        var first = new NetWasm.UI.Reactive.Signal<string>(TimeText.Iso(m.Day.Peek() < m.Today ? m.Today : m.Day.Peek()));
        var last = new NetWasm.UI.Reactive.Signal<string>(first.Peek());
        var reason = new NetWasm.UI.Reactive.Signal<string>("");
        return Div(
            Class("my-sheet-wrap"),
            Div(Class("my-sheet-back"), Attr("aria-hidden", "true"), OnClick(m.Close)),
            Div(
                Class("my-sheet"),
                Attr("role", "dialog"),
                Attr("aria-modal", "true"),
                Attr("aria-label", () => m.Word(MyText.AskTimeOff)),
                OnKeyDown(k =>
                {
                    if (k.Key == "Escape")
                    {
                        m.Close();
                    }
                }),
                Span(Class("my-grab"), Attr("aria-hidden", "true")),
                Div(
                    Class("my-sheet-head"),
                    El("h3", Class("my-sheet-title"), Text(() => m.Word(MyText.AskTimeOff))),
                    Button(Type("button"), Class("my-btn my-btn-quiet my-close"), Attr("aria-label", () => m.Word(MyText.Close)), OnClick(m.Close), "×")),
                Div(
                    Class("my-fields"),
                    El("label", Class("my-field"), Span(Text(() => m.Word(MyText.From))), Input(Type("date"), Class("my-input"), Attr("data-my-field", "from"), Value(() => first.Value), OnInput(ev =>
                    {
                        first.Value = ev.Value ?? "";
                        if (string.CompareOrdinal(last.Peek(), first.Peek()) < 0)
                        {
                            last.Value = first.Peek();
                        }
                    }))),
                    El("label", Class("my-field"), Span(Text(() => m.Word(MyText.To))), Input(Type("date"), Class("my-input"), Attr("data-my-field", "to"), Value(() => last.Value), OnInput(ev => last.Value = ev.Value ?? "")))),
                El("label", Class("my-field my-field-wide"), Span(Text(() => m.Word(MyText.Reason))), Input(Type("text"), Class("my-input"), Attr("data-my-field", "reason"), Value(() => reason.Value), OnInput(ev => reason.Value = ev.Value ?? ""))),
                Div(
                    Class("my-sheet-row my-sheet-end"),
                    Button(Type("button"), Class("my-btn my-btn-quiet"), OnClick(m.Close), Text(() => m.Word(MyText.Cancel))),
                    Button(Type("button"), Class("my-btn my-btn-primary"), Attr("data-my-action", "send-time-off"), OnClick(ev =>
                    {
                        if (ParseDay(first.Peek()) is { } a)
                        {
                            m.AskTimeOff(a, ParseDay(last.Peek()) ?? a, reason.Peek(), Touch(ev));
                        }
                    }), Text(() => m.Word(MyText.Send)))),
                Each(() => m.TimeOff(), t => TimeText.Iso(t.Start) + (int)t.State, t => Div(
                    Class("my-request"),
                    Span(Class("my-request-days"), t.End.AddDays(-1).Date == t.Start.Date ? m.Locale.DayMonth(t.Start) : m.Locale.DayMonth(t.Start) + " – " + m.Locale.DayMonth(t.End.AddDays(-1))),
                    Span(Class("my-request-reason"), t.Reason),
                    Span(Class("my-chip my-chip-" + (t.State == MyRequestState.Approved ? "ok" : t.State == MyRequestState.Pending ? "wait" : "no")),
                        t.State == MyRequestState.Approved ? m.Word(MyText.Approved) : t.State == MyRequestState.Pending ? m.Word(MyText.Pending) : m.Word(MyText.Declined))))));
    }

    // "2026-12-08" (an <input type="date"> value) or null.
    internal static DateTime? ParseDay(string s)
    {
        if (s.Length != 10 || s[4] != '-' || s[7] != '-')
        {
            return null;
        }

        if (!TimeText.TryInt(s.AsSpan(0, 4), out var y) || !TimeText.TryInt(s.AsSpan(5, 2), out var mo) || !TimeText.TryInt(s.AsSpan(8, 2), out var d))
        {
            return null;
        }

        return y is >= 1 and <= 9998 && mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo) ? new DateTime(y, mo, d) : null;
    }
}
