using NetWasm.UI.Reactive;
using Scheduling.Assistant;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.9.0: the assistant: questions in plain words, load and conflicts, free time, why an event sits where it does, proposals previewed as ghosts, and tools for a model.</summary>
internal static class AssistantDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("assistant-ask", DemoCatalog.Assistant, "Find events by a question",
            "A plain text box read by QuickAsk, a small rule-based reader with no model: it finds the schedule's own names, the dates and the kind of question, runs the matching tool and lists the answer; a pick selects it in the chart.",
            AskDemo,
            new DemoStep("Type a question (or keep the one there) and press Ask", (m, p) => p.Count("ask") > 0) { Touch = "Tap Ask (or type your own question first)" },
            new DemoStep("Pick a result: it is selected in the chart", (m, p) => p.Count("pick") > 0 && m.SelectionCount > 0) { Touch = "Tap a result: it is selected in the chart" },
            new DemoStep("Press Another question to try a suggested one", (m, p) => p.Count("suggest") > 0) { Touch = "Tap Another question" }),
        new("assistant-load", DemoCatalog.Assistant, "Load and conflict summary",
            "LoadSummary gives each person's booked hours against capacity and the days over it; Conflicts lists overlaps, broken links and missed deadlines, each with its events and a plain reason.",
            LoadDemo,
            new DemoStep("Pick another range", (m, p) => p.Count("range") > 0) { Touch = "Tap another range" },
            new DemoStep("Pick a conflict: its events are selected", (m, p) => p.Count("conflict") > 0 && m.SelectionCount > 0) { Touch = "Tap a conflict: its events are selected" },
            new DemoStep("Pick a person to select their work in the range", (m, p) => p.Count("person") > 0) { Touch = "Tap a person to select their work" }),
        new("assistant-free", DemoCatalog.Assistant, "Find free time",
            "FindFreeTime finds stretches when everyone asked is free together, inside each one's working hours and the hours asked, soonest first; a pick shows the slot on the chart.",
            FreeDemo,
            new DemoStep("Add a second person", (m, p) => p.Count("people") > 0) { Touch = "Tap a second person" },
            new DemoStep("Change the length", (m, p) => p.Count("length") > 0) { Touch = "Tap another length" },
            new DemoStep("Pick a slot: it shows on the chart", (m, p) => p.Count("slot") > 0) { Touch = "Tap a slot: it shows on the chart" }),
        new("assistant-explain", DemoCatalog.Assistant, "Explain an event",
            "Explain says why an event sits where it does: the link, rule or pin that holds it, a wait for working time, its slack, what it holds up, its deadline and its conflicts.",
            ExplainDemo,
            new DemoStep("Select an event", (m, p) => p.Count("explain") > 0) { Touch = "Tap an event" },
            new DemoStep("Select another one", (m, p) => p.Count("explain") > 1) { Touch = "Tap another event" },
            new DemoStep("Pick a fact that names another event to go to it", (m, p) => p.Count("jump") > 0) { Touch = "Tap a fact that names another event" }),
        new("assistant-preview", DemoCatalog.Assistant, "Preview a proposal",
            "A proposal is worked out on a copy and changes nothing: it is drawn as ghosts where events would go, with what it clears and makes; Accept applies it as one undo step, Reject drops it. A large one is worked out a slice a frame, with a progress line and Cancel.",
            PreviewDemo,
            new DemoStep("Press Propose a fix: ghosts show where events would go", (m, p) => p.Count("propose") > 0) { Touch = "Tap Propose a fix: ghosts show where events would go" },
            new DemoStep("Press Accept", (m, p) => p.Count("accept") > 0) { Touch = "Tap Accept" },
            new DemoStep("Undo it: one step takes the whole proposal back", (m, p) => p.Count("accept") > 0 && p.Undos > 0) { Touch = "Tap Undo: one step takes it all back" }),
        new("assistant-tools", DemoCatalog.Assistant, "Tools for a model",
            "ScheduleTools describes every query and proposal as a tool with a JSON Schema, and runs a call from JSON to a compact JSON answer: a host hands these to its own model. Edits wait for the person.",
            ToolsDemo,
            new DemoStep("Pick a tool: its sample input fills the box", (m, p) => p.Count("tool") > 0) { Touch = "Tap a tool: its sample input fills the box" },
            new DemoStep("Press Run and read the JSON answer", (m, p) => p.Count("run") > 0) { Touch = "Tap Run and read the JSON answer" },
            new DemoStep("Run propose_move, then accept_proposal: it waits for the person", (m, p) => p.Count("waiting") > 0)),
    ];

    // A small team's week: a review, a build that testing waits for, docs, a client call that overlaps the review, a launch.
    internal static Schedule Team(DateTime start)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), start);
        var ana = schedule.AddResource("Ana");
        var ben = schedule.AddResource("Ben");
        var chen = schedule.AddResource("Chen");
        var dora = schedule.AddResource("Dóra");
        var design = schedule.AddEvent("Design review", ana.Id, TimeSpan.FromHours(10), start);
        schedule.AddEvent("Client call", ana.Id, TimeSpan.FromHours(3), start.AddHours(5));
        var build = schedule.AddEvent("Build", ben.Id, TimeSpan.FromHours(18), start);
        var testing = schedule.AddEvent("Testing", chen.Id, TimeSpan.FromHours(12));
        schedule.AddDependency(build.Id, testing.Id);
        schedule.AddDependency(design.Id, testing.Id);
        schedule.SetDeadline(testing.Id, start.AddDays(3).AddHours(4));
        schedule.AddEvent("Write docs", dora.Id, TimeSpan.FromHours(14), start.AddDays(1));
        schedule.AddEvent("Support rota", ben.Id, TimeSpan.FromHours(12), start.AddDays(1).AddHours(4));
        var release = schedule.AddEvent("Release notes", dora.Id, TimeSpan.FromHours(6));
        schedule.AddDependency(testing.Id, release.Id);
        var launch = schedule.AddEvent("Launch", ana.Id, TimeSpan.Zero);
        schedule.AddDependency(release.Id, launch.Id);
        schedule.AddEvent("Plan next sprint", chen.Id, TimeSpan.FromHours(10), start.AddDays(7));
        schedule.AddEvent("Training", dora.Id, TimeSpan.FromHours(10), start.AddDays(8));
        schedule.SetPercentDone(design.Id, 0.6);
        schedule.SetPercentDone(build.Id, 0.4);
        schedule.ScheduleAll();
        return schedule;
    }

    // The demos' "now": Tuesday 11:00 of the week shown, so that some work is done, some is late and some is ahead.
    private static DateTime NowOf(DemoContext ctx) => ctx.Now.AddDays(1).AddHours(3);

    private static TimelineModel Chart(DemoContext ctx, Schedule schedule)
    {
        var now = NowOf(ctx);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => now });
        timeline.SetScale(6);
        return timeline;
    }

    private static string Short(ScheduleAssistant a, DateTime t) => a.Locale.DateAndTime(a.Schedule.ToDisplay(t));

    // ---- find events by a question ---------------------------------------------------------------------------------------------

    private static DemoInstance AskDemo(DemoContext ctx)
    {
        // <snippet assistant-ask>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline);
        var tools = new ScheduleTools(assistant);
        // A plain search box: QuickAsk reads the question (no model), the tool runs, and its typed answer lists the events.
        string Ask(string question)
        {
            var reading = QuickAsk.Parse(question, assistant);          // e.g. find_events {"status":["late"]}
            if (!reading.Understood)
            {
                return reading.Message + " " + string.Join(" · ", reading.Suggestions);
            }

            tools.Invoke(reading.Tool!, reading.Arguments);              // the same JSON a model would get
            return tools.LastResult!.Summary;                            // and the ids: tools.LastResult.EventIds
        }
        // </snippet>
        timeline.SetScale(6); // snippet-hide
        var p = ctx.Probe;
        var question = new Signal<string>("What is late");
        var said = new Signal<string>("");
        var reading = new Signal<QuickAskResult?>(null);
        var answer = new Signal<AssistantResult?>(null);
        var picked = new Signal<string>("");
        var suggestion = 0;
        void Run()
        {
            said.Value = Ask(question.Peek());
            reading.Value = QuickAsk.Parse(question.Peek(), assistant);
            answer.Value = reading.Peek() is { Understood: true } ? tools.LastResult : null;
            if (answer.Peek() is Proposal proposal && !proposal.Refused)
            {
                timeline.Preview(proposal);
            }
            else
            {
                ProposalPreview.Current?.Reject();   // another question: the last proposal is dropped
            }

            picked.Value = "";
            p.Mark("ask");
        }

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => said.Value.Length > 0 ? said.Value : "Ask about the team's week in plain words.",
            Controls =
            [
                new DemoText("Question", () => question.Value, v => question.Value = v) { Submit = Run, Placeholder = "late tasks, free two hours for Ana and Ben…" },
                new DemoAction("Ask", Run),
                new DemoAction("Another question", () =>
                {
                    var list = QuickAsk.Suggestions(assistant);
                    question.Value = list[suggestion++ % list.Count];
                    Run();
                    p.Mark("suggest");
                }),
                new DemoAction("Accept", () => ProposalPreview.Current?.Accept()) { Enabled = () => { _ = ProposalPreview.Changed.Value; return ProposalPreview.Current is not null; } },
                .. Kit.UndoRedo(timeline),
            ],
            ResultsTitle = () => answer.Value is null ? "Try" : "Answer",
            Results = () =>
            {
                _ = timeline.Revision.Value;
                var sel = picked.Value;
                if (answer.Value is not { } r)
                {
                    return QuickAsk.Suggestions(assistant).Select(s => new DemoResult("s" + s, s, "", () => { question.Value = s; Run(); p.Mark("suggest"); })).ToList();
                }

                return Items(assistant, timeline, r, sel, key => { picked.Value = key; p.Mark("pick"); });
            },
        };
    }

    // An answer as picks: events select themselves, conflicts their events, slots and load lines their time.
    private static List<DemoResult> Items(ScheduleAssistant a, TimelineModel m, AssistantResult r, string sel, Action<string> picked)
    {
        var list = new List<DemoResult>();
        void Add(string key, string text, string detail, int[] ids, DateTime? at = null, string tone = "")
        {
            list.Add(new DemoResult(key, text, detail, () =>
            {
                if (ids.Length > 0)
                {
                    m.SelectMany(ids);
                    m.Reveal(ids[0]);
                    m.SelectMany(ids);
                }
                else if (at is DateTime t)
                {
                    m.GoTo(t);
                }

                picked(key);
            }) { Picked = sel == key, Tone = tone });
        }

        switch (r)
        {
            case EventResult er:
                foreach (var e in er.Events)
                {
                    Add("e" + e.EventId, e.Name, e.Resource + " · " + Short(a, e.Start) + " · " + a.StatusWord(e.Status), [e.EventId],
                        tone: (e.Status & (EventStatus.Late | EventStatus.AtRisk)) != 0 ? "warn" : (e.Status & EventStatus.Done) != 0 ? "ok" : "");
                }

                break;
            case ConflictResult cr:
                foreach (var c in cr.Conflicts)
                {
                    Add("c" + c.Key, c.Reason, "", c.EventIds.ToArray(), tone: "warn");
                }

                break;
            case FreeTimeResult fr:
                foreach (var s in fr.Slots)
                {
                    Add("f" + Words(s.Start), a.Span(s.Start, s.End), Kit.Hours(s.Length), [], s.Start, "ok");
                }

                break;
            case LoadResult lr:
                foreach (var l in lr.Resources)
                {
                    Add("l" + l.ResourceId, l.Name, TimeText.Num(l.Booked.TotalHours, 1) + " h of " + TimeText.Num(l.Capacity.TotalHours, 1) + " h · " + TimeText.Int(l.Percent) + "%",
                        a.FindEvents(new EventQuery { ResourceIds = [l.ResourceId], From = lr.From, To = lr.To, Limit = 200 }).EventIds.ToArray(), tone: l.OverloadedDays.Count > 0 ? "warn" : "");
                }

                break;
            case Explanation x:
                foreach (var f in x.Facts)
                {
                    Add("x" + list.Count, f.Sentence, "", f.EventId is int id ? [id] : [], f.Time);
                }

                break;
            case CriticalPathResult cp:
                foreach (var c in cp.Chain)
                {
                    Add("e" + c.EventId, c.Name, Short(a, c.Start), [c.EventId]);
                }

                break;
            case ChangesResult ch:
                foreach (var c in ch.Changes)
                {
                    Add("e" + c.EventId, c.Text, "", c.After is null ? [] : [c.EventId]);
                }

                break;
            case Proposal pr:
                foreach (var c in pr.Changes.Take(30))
                {
                    var after = c.After ?? c.Before;
                    Add("e" + c.EventId, c.Name, (c.KnockOn ? "→ " : "") + (after is { } s ? Short(a, s.Start) : ""), [], after?.Start);
                }

                break;
        }

        return list;
    }

    private static string Words(DateTime t) => TimeText.Iso(t) + "T" + TimeText.Clock(t);

    // ---- load and conflicts -----------------------------------------------------------------------------------------------------

    private static DemoInstance LoadDemo(DemoContext ctx)
    {
        // <snippet assistant-load>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline);
        var weekStart = ctx.Now.Date;
        LoadResult load = assistant.LoadSummary(weekStart, weekStart.AddDays(7));      // per person: booked, capacity, days over
        ConflictResult problems = assistant.Conflicts(weekStart, weekStart.AddDays(7)); // overlaps, broken links, missed deadlines
        // load.Summary: "95 h booked of 360 h (26%); Over capacity: Ana, Ben (up to 1 days)"
        // problems.Conflicts[0].Reason: "“Design review” and “Client call” overlap on Ana"
        // </snippet>
        _ = (load, problems);
        timeline.SetScale(6);
        timeline.ShowAllHistograms(true);
        var p = ctx.Probe;
        var weeks = new Signal<int>(1);
        var picked = new Signal<string>("");
        (DateTime From, DateTime To) Range() => weeks.Value switch
        {
            0 => (weekStart, weekStart.AddDays(7)),
            2 => (weekStart.AddDays(7), weekStart.AddDays(14)),
            _ => (weekStart, weekStart.AddDays(14)),
        };
        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                _ = timeline.Revision.Value;
                var (from, to) = Range();
                return assistant.LoadSummary(from, to).Summary + ". " + assistant.Conflicts(from, to).Summary;
            },
            Controls =
            [
                Kit.Choice("Range", [("This week", 0), ("Two weeks", 1), ("Next week", 2)], () => weeks.Value, v => { weeks.Value = v; p.Mark("range"); }),
                .. Kit.UndoRedo(timeline),
            ],
            ResultsTitle = () => "People and problems",
            Results = () =>
            {
                _ = timeline.Revision.Value;
                var (from, to) = Range();
                var sel = picked.Value;
                var list = Items(assistant, timeline, assistant.LoadSummary(from, to), sel, key => { picked.Value = key; p.Mark("person"); });
                list.AddRange(Items(assistant, timeline, assistant.Conflicts(from, to), sel, key => { picked.Value = key; p.Mark("conflict"); }));
                return list;
            },
        };
    }

    // ---- free time ---------------------------------------------------------------------------------------------------------------

    private static DemoInstance FreeDemo(DemoContext ctx)
    {
        var people = new Signal<int>(1);   // bit flags: Ana 1, Ben 2, Chen 4, Dóra 8
        var length = new Signal<double>(2);
        var mornings = new Signal<bool>(false);
        // <snippet assistant-free>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline);
        FreeTimeResult Find() => assistant.FindFreeTime(new FreeTimeQuery
        {
            ResourceIds = Enumerable.Range(0, 4).Where(r => (people.Value & (1 << r)) != 0).ToArray(),   // all free together
            Duration = TimeSpan.FromHours(length.Value),
            From = ctx.Now, To = ctx.Now.AddDays(12),
            Hours = mornings.Value ? new HourRange(8, 12) : null,                                     // only these hours of a day
            Limit = 8,
        });
        // </snippet>
        timeline.SetScale(6);
        var p = ctx.Probe;
        var picked = new Signal<string>("");
        DemoToggle Person(string name, int bit) => new(name, () => (people.Value & bit) != 0, on =>
        {
            people.Value = on ? people.Peek() | bit : people.Peek() & ~bit;
            if (people.Peek() != 0 && (people.Peek() & (people.Peek() - 1)) != 0)
            {
                p.Mark("people");
            }
        });
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Revision.Value; return Find().Summary; },
            Controls =
            [
                Person("Ana", 1), Person("Ben", 2), Person("Chen", 4), Person("Dóra", 8),
                Kit.Choice("Length", [("30 min", 0.5), ("1 h", 1.0), ("2 h", 2.0), ("4 h", 4.0)], () => length.Value, v => { length.Value = v; p.Mark("length"); }),
                new DemoToggle("Mornings only", () => mornings.Value, on => mornings.Value = on) { Title = "Hours = new HourRange(8, 12)" },
            ],
            ResultsTitle = () => "Free together",
            Results = () =>
            {
                _ = timeline.Revision.Value;
                var sel = picked.Value;
                return Find().Slots.Select(s => new DemoResult("f" + Words(s.Start), assistant.Span(s.Start, s.End), Kit.Hours(s.Length), () =>
                {
                    timeline.SetRanges([new TimeRange("slot", "Free", s.Start, s.End, null, RangeTone.Accent)]);
                    timeline.GoTo(s.Start);
                    picked.Value = "f" + Words(s.Start);
                    p.Mark("slot");
                }) { Picked = sel == "f" + Words(s.Start), Tone = "ok" }).ToList();
            },
        };
    }

    // ---- explain ------------------------------------------------------------------------------------------------------------------

    private static DemoInstance ExplainDemo(DemoContext ctx)
    {
        // <snippet assistant-explain>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline);
        // Whatever is selected, explained: facts with a sentence each (and the event or time each names).
        Explanation? Why() => timeline.Selected.Value is int id ? assistant.Explain(id) : null;
        // Why()?.Summary: "“Testing” runs from Tue 10:00 to Thu 12:00. It waits for “Build” (finish to start)."
        // </snippet>
        timeline.SetScale(6);
        var p = ctx.Probe;
        var seen = new HashSet<int>();
        _ = new Effect(() =>
        {
            if (timeline.Selected.Value is int id && seen.Add(id))
            {
                p.Mark("explain");
            }
        });
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.Revision.Value; return Why()?.Summary ?? "Select an event to see why it sits where it does."; },
            ResultsTitle = () => timeline.Selected.Value is int id ? "Why “" + schedule.Events[id].Name + "” is where it is" : "Facts",
            Results = () =>
            {
                _ = timeline.Revision.Value;
                if (Why() is not { } x)
                {
                    return [];
                }

                return x.Facts.Select((f, i) => new DemoResult("x" + TimeText.Int(i), f.Sentence, f.EventId is int other && other != x.EventId ? "Go to “" + schedule.Events[other].Name + "”" : "",
                    f.EventId is int to && to != x.EventId ? () => { timeline.Reveal(to); p.Mark("jump"); } : null)
                    { Tone = f.Kind is FactKind.Conflict ? "warn" : f.Kind is FactKind.Deadline && x.Conflicts.Count > 0 ? "warn" : "" }).ToList();
            },
            Controls = [new DemoAction("Explain Testing", () => timeline.Reveal(Kit.IdOf(schedule, "Testing")))],
        };
    }

    // ---- preview a proposal ---------------------------------------------------------------------------------------------------------

    private static DemoInstance PreviewDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        var current = new Signal<Proposal?>(null);
        // <snippet assistant-preview>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline, new AssistantOptions
        {
            OnProposalAccepted = a => p.Mark("accept"),   // also OnProposalPreview, OnProposalRejected
        });
        void Show(Proposal proposal)
        {
            current.Value = proposal;                     // proposal.Summary: what it does, clears and makes
            if (!proposal.Refused)
            {
                timeline.Preview(proposal);               // ghosts; any edit clears them
            }
        }
        // Accept: ProposalPreview.Current.Accept() (one undo step, labelled with the proposal); Reject: .Reject().

        // 0.9.1: a large proposal, a slice a frame: the page keeps drawing, a line shows how far it is, Cancel stops it.
        var done = new Signal<double>(-1);
        CancellationTokenSource? cancel = null;
        async void LevelAll()
        {
            cancel = new CancellationTokenSource();
            try
            {
                Show(await assistant.ProposeLevelAsync(progress: new Progress(f => done.Value = f), cancel: cancel.Token));
                p.Mark("propose"); // snippet-hide
            }
            catch (OperationCanceledException)
            {
                current.Value = null;                     // stopped: nothing changed
                p.Mark("cancelled"); // snippet-hide
            }

            done.Value = -1;
        }
        // </snippet>
        timeline.SetScale(6);
        var open = () => { _ = ProposalPreview.Changed.Value; return ProposalPreview.Current is not null; };
        var year = false;
        void AddYear()
        {
            // Four people's next year: 500 jobs each, a few hours to three days, many overlapping (what levelling is for).
            string[] jobs = ["Site visit", "Report", "Inspection", "Workshop", "Survey", "Fit-out", "Review", "Install"];
            var rng = new Random(7);
            schedule.BeginLoad();
            for (var r = 0; r < 4; r++)
            {
                for (var i = 0; i < 500; i++)
                {
                    var start = ctx.Now.AddDays(14 + i * 365 / 500 + rng.Next(3)).Date.AddHours(8 + rng.Next(6));
                    schedule.AddEvent(jobs[rng.Next(jobs.Length)] + " " + TimeText.Int(i + 1), r, TimeSpan.FromHours(4 + rng.Next(20)), start);
                }
            }

            schedule.ScheduleAll();
            schedule.EndLoad();
            timeline.Refresh();
            year = true;
            p.Mark("year");
        }

        return new DemoInstance(schedule, timeline)
        {
            Notes = () =>
            {
                _ = ProposalPreview.Changed.Value;
                if (done.Value >= 0)
                {
                    return "Working the levelling out, a slice a frame: " + TimeText.Int((int)(done.Value * 100)) + "%";
                }

                return current.Value is { } c ? (ProposalPreview.Current?.Proposal == c ? c.Summary : timeline.LastAction.Value) : "Ask for a proposal: nothing changes until you accept it.";
            },
            Controls =
            [
                new DemoAction("Propose a fix", () =>
                {
                    var problems = assistant.Conflicts().Conflicts;
                    var fix = problems.Select(assistant.ProposeResolve).FirstOrDefault(x => !x.Refused) ?? assistant.ProposeLevel();
                    Show(fix);
                    p.Mark("propose");
                }) { Title = "assistant.ProposeResolve(assistant.Conflicts().Conflicts[0])" },
                new DemoAction("Propose levelling", () => { Show(assistant.ProposeLevel()); p.Mark("propose"); }) { Title = "assistant.ProposeLevel()" },
                new DemoAction("Add a year of work", AddYear) { Enabled = () => { _ = done.Value; return !year; }, Title = "2,000 more events after this week, many overlapping" },
                new DemoAction("Level the whole plan", LevelAll) { Enabled = () => done.Value < 0, Title = "await assistant.ProposeLevelAsync(progress: …, cancel: …)" },
                new DemoAction("Cancel", () => cancel?.Cancel()) { Enabled = () => done.Value >= 0 },
                new DemoAction("Accept", () => ProposalPreview.Current?.Accept()) { Enabled = open },
                new DemoAction("Reject", () => ProposalPreview.Current?.Reject()) { Enabled = open },
                .. Kit.UndoRedo(timeline),
            ],
            // The thin progress line along the top of the timeline while the proposal is worked out.
            Css = () => done.Value < 0 ? ""
                : "[data-demo-box] { position: relative; } [data-demo-box]::after { content: \"\"; position: absolute; z-index: 6; inset-inline-start: 0; top: 0; height: 3px; "
                  + "background: var(--tl-accent, #2563eb); pointer-events: none; width: " + TimeText.Num(Math.Round(done.Value * 1000) / 10, 1) + "%; }",
            ResultsTitle = () => { _ = ProposalPreview.Changed.Value; return ProposalPreview.Current is not null ? "Would change" : "Changes"; },
            Results = () =>
            {
                _ = ProposalPreview.Changed.Value;
                return ProposalPreview.Current?.Proposal is { } pr ? Items(assistant, timeline, pr, "", _ => { }) : [];
            },
        };
    }

    // ---- tools for a model ----------------------------------------------------------------------------------------------------------

    private static DemoInstance ToolsDemo(DemoContext ctx)
    {
        var p = ctx.Probe;
        // <snippet assistant-tools>
        var schedule = Team(ctx.Now);
        var timeline = ctx.Model(schedule, new TimelineOptions { ColourOf = e => e.ResourceId, Now = () => NowOf(ctx) });
        var assistant = new ScheduleAssistant(timeline);
        var tools = new ScheduleTools(assistant, new ScheduleToolsOptions
        {
            RequireHumanAccept = true,                                   // accept_proposal waits for the person...
            OnAcceptRequested = a => { timeline.Preview(a.Proposal); p.Mark("waiting"); },   // ...who sees it and decides
        });
        string definitions = tools.DescribeJson();   // hand these to your model as its tools
        // and each call it makes back to: tools.Invoke(name, jsonArguments) -> JSON for the model
        // </snippet>
        _ = definitions;
        timeline.SetScale(6);
        var name = new Signal<string>("find_events");
        var input = new Signal<string>(tools.Describe()[0].SampleInput);
        var output = new Signal<string>("");
        var open = () => { _ = ProposalPreview.Changed.Value; return ProposalPreview.Current is not null; };
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => "A host passes the tool list to its own model; each call comes back to Invoke. Tool: " + name.Value,
            Controls =
            [
                new DemoText("Input (JSON)", () => input.Value, v => input.Value = v) { Lines = 3 },
                new DemoAction("Run", () =>
                {
                    var answer = tools.Invoke(name.Peek(), input.Peek());
                    output.Value = name.Peek() + " → " + Pretty(answer);
                    // A proposal's id goes straight into the next call's sample, so accept_proposal can follow it.
                    if (answer.StartsWith("{\"proposal\":\"", StringComparison.Ordinal))
                    {
                        _lastProposal = answer.Substring(13, answer.IndexOf('"', 13) - 13);
                    }

                    p.Mark("run");
                }),
                new DemoAction("Accept as the person", () => ProposalPreview.Current?.Accept()) { Enabled = open },
                new DemoDownload("Tool list (JSON)", () => new DemoFileContent("schedule-tools.json", "application/json", tools.DescribeJson())),
                .. Kit.UndoRedo(timeline),
            ],
            Log = () => output.Value.Length > 0 ? output.Value : "Pick a tool, then Run: the JSON answer shows here.",
            ResultsTitle = () => TimeText.Int(tools.Describe().Count) + " tools",
            Results = () =>
            {
                var sel = name.Value;
                return tools.Describe().Select(t => new DemoResult("t" + t.Name, t.Name, First(t.Description), () =>
                {
                    name.Value = t.Name;
                    input.Value = t.Name is "accept_proposal" or "reject_proposal" && _lastProposal is { } id ? "{\"proposal\":\"" + id + "\"}"
                        : t.Name == "propose_move" ? "{\"event\":" + TimeText.Int(Kit.IdOf(schedule, "Write docs")) + ",\"start\":\"" + Words(ctx.Now.AddDays(3).AddHours(2)) + "\"}"
                        : t.SampleInput;
                    p.Mark("tool");
                }) { Picked = sel == t.Name }).ToList();
            },
        };
    }

    [ThreadStatic]
    private static string? _lastProposal;

    private static string First(string text)
    {
        var dot = text.IndexOf(". ", StringComparison.Ordinal);
        return dot > 0 ? text.Substring(0, dot + 1) : text;
    }

    // Two spaces an indent, for reading on the page (the tools answer compact JSON); strings are copied as they are.
    private static string Pretty(string json)
    {
        var sb = new System.Text.StringBuilder(json.Length * 2);
        var depth = 0;
        var inString = false;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < json.Length)
                {
                    sb.Append(json[++i]);
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    sb.Append(c);
                    break;
                case '{' or '[':
                    // An empty object or array stays on one line.
                    if (i + 1 < json.Length && json[i + 1] is '}' or ']')
                    {
                        sb.Append(c).Append(json[++i]);
                        break;
                    }

                    sb.Append(c).Append('\n').Append(' ', ++depth * 2);
                    break;
                case '}' or ']':
                    sb.Append('\n').Append(' ', --depth * 2).Append(c);
                    break;
                case ',':
                    sb.Append(c).Append('\n').Append(' ', depth * 2);
                    break;
                case ':':
                    sb.Append(": ");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    // IProgress that calls back at once (Progress<T> posts to a synchronization context; a page has none to post to).
    private sealed class Progress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
