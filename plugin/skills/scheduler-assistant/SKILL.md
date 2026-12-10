---
name: scheduler-assistant
description: Ask questions of a NetWasm Scheduler schedule and propose changes to it without any AI model inside - ScheduleAssistant (FindEvents, FindFreeTime, LoadSummary, Conflicts, CriticalPath, WhatChanged, Explain), proposals worked out on a copy (ProposeMove, ProposeReassign, ProposeResize, ProposeCreate, ProposeRemove, ProposeLevel, ProposeResolve, ProposeFit) previewed as ghosts on a timeline or calendar (ProposalPreview) and accepted as one undo step, ScheduleTools (19 tools with JSON Schemas, Invoke and InvokeAsync from JSON to compact JSON, RequireHumanAccept), async proposals a slice a frame with progress and cancel (ProposeLevelAsync, ProposeResolveAsync, ProposeFitAsync) for a host to hand its own model, and QuickAsk (rule-based questions in plain English). Namespace Scheduling.Assistant, package NetWasmScheduler.Assistant. Use when adding a chat panel, an approval card, a search box or model tool use over a schedule in a NetWasm.UI app.
---

# The assistant

`Scheduling.Assistant` (package `NetWasmScheduler.Assistant`, 0.9.0; async forms 0.9.1) answers questions about a schedule and proposes
changes to it. It holds **no model, makes no network call and needs no key**: the host decides whether a model is
involved at all. It is its own assembly on the timeline and the calendar; an app that does not reference it carries
none of it (the performance demo does not). Read `scheduler-timeline` first: proposals are accepted through the
timeline's own edit routes, so the flags, `CanEdit`, the valid range and undo all apply.

Working examples: the Assistant group of the feature demos (https://james-j-li.github.io/netwasm-scheduler/demos/,
`src/Scheduling.Demos/Demos/AssistantDemos.cs`).

| Demo id | Shows |
|---|---|
| `assistant-ask` | `QuickAsk.Parse` and `Suggestions`: a question box, results that select, a move question previewed |
| `assistant-load` | `LoadSummary` and `Conflicts` for this week, next week or both; a conflict selects its events |
| `assistant-free` | `FindFreeTime` for one to three people and a length; a slot drawn as a band |
| `assistant-explain` | `Explain`: why an event sits where it does, each fact linking to the event it names |
| `assistant-preview` | `ProposeResolve` previewed as ghosts, Accept as one undo, Reject; 0.9.1: a year of work and Level the whole plan (`ProposeLevelAsync`, a progress line, Cancel) |
| `assistant-tools` | `ScheduleTools.Describe` and `Invoke`: the model's part played by hand; `accept_proposal` waits for the person |

## Setting it up

```csharp
using Scheduling.Assistant;

var assistant = new ScheduleAssistant(timeline, new AssistantOptions
{
    NotesOf = e => notes.TryGetValue(e.Id, out var n) ? n : null,   // read by find_events and explain_event
    CanEdit = r => r.Kind != EditKind.Delete,                      // asked of every change a proposal makes
    OnProposalAccepted = a => Save(a.Proposal),                    // also OnProposalPreview, OnProposalRejected
});
// or new ScheduleAssistant(schedule): no timeline, no ghosts, Accept goes through an EditHistory of its own
```

## Questions

| Method | Answer |
|---|---|
| `FindEvents(new EventQuery { Text, ResourceIds, From, To, Status, HasConflict, IsCritical, IsMilestone, Repeating, MinDuration, MaxDuration, Where, Sort, Descending, Limit, Offset })` | `EventResult`: `Events` (`EventMatch`: id, name, resource, start, end, status, done, conflict), `Total` |
| `FindFreeTime(new FreeTimeQuery { ResourceIds, Duration, From, To, WorkingTimeOnly, Hours, Limit })` | `FreeTimeResult.Slots`: times all the people are free at once, inside their working calendars |
| `LoadSummary(from, to, resources?)` | `LoadResult`: booked against capacity per person, days over, the busiest and quietest |
| `Conflicts(from?, to?)` | `ConflictResult`: overlaps, broken links, missed deadlines (each `ScheduleConflict` with a `Key` for `ProposeResolve`) |
| `CriticalPath()` | `CriticalPathResult`: the steps that decide the end |
| `WhatChanged(sinceRevision)`, `WhatChanged(sinceTime)` | `ChangesResult`: added, moved, resized, reassigned, removed |
| `Explain(eventId)` | `Explanation`: `ExplainFact`s (what it waits for, what waits for it, its calendar, constraint, deadline, lane) |

Every result has `Summary` (a sentence in the locale), `EventIds` and `ResourceIds`, so a host can show the sentence,
select the events (`timeline.SelectMany`) or jump to them. `EventStatus` is `NotStarted`, `InProgress`, `Done`, `Late` or
`AtRisk` (behind, or within `AtRiskMargin` of a deadline), measured against `Now`.

## Proposals

```csharp
Proposal p = assistant.ProposeMove(eventId, newStart);          // nothing changes yet
if (p.Refused) Say(p.Reason);                                    // a rule said no, with why
var preview = timeline.Preview(p);                               // ghosts where each change would land
Say(p.Summary);                                                  // "Move “Design review” to Mon 14 Dec 16:00; clears 1 conflict"
// later, when the person decides:
preview.Accept();    // ONE undo step labelled with the proposal; or preview.Reject()
```

A proposal is the same edit made on `Schedule.Copy()` with the same rules, so `Changes` lists the event asked for and
everything that moves with it (`KnockOn`), with `Before` and `After`; `Removes` and `Creates` are the conflicts it clears
and makes; `EndBefore` and `EndAfter` where the plan ends. Any edit, or another preview, drops the ghosts.
`ProposalPreview.Current` and the `ProposalPreview.Changed` signal drive an approval card. A proposal made before another
edit (`IsStale`) still applies its inputs from where things are now.

**Large proposals: use the async forms (0.9.1).** Levelling a whole plan costs a copy, a level and two conflict passes:
hundreds of milliseconds at 20,000 events, which in one piece is one long frame. `ProposeLevelAsync(from?, to?,
resources?, IProgress<double>?, CancellationToken)`, `ProposeResolveAsync(conflict or key, progress, cancel)` and
`ProposeFitAsync(eventId, query, progress, cancel)` do the same work in slices of about 8 ms with a short pause between them (so a frame is painted), on
the page's one thread (no threads), reporting 0 to 1 and stopping at the token (`OperationCanceledException`); an edit
while they work starts them again. The result equals the sync form's. Accepting a levelling on the revision it was made
sets the delays it found in one propagation (one undo step, every frame in time); the preview draws only the ghosts near
the screen. Show a thin progress line and a Cancel button:

```csharp
var cancel = new CancellationTokenSource();
var p = await assistant.ProposeLevelAsync(progress: new Report(f => done.Value = f), cancel: cancel.Token);
timeline.Preview(p);
// sealed class Report(Action<double> set) : IProgress<double> { public void Report(double f) => set(f); }
```

## Tools for a model

```csharp
var tools = new ScheduleTools(assistant, new ScheduleToolsOptions
{
    RequireHumanAccept = true,                          // default: accept_proposal answers waiting_for_person
    OnAcceptRequested = a => ShowApprovalCard(a.Proposal),
    OnSelect = ids => timeline.SelectMany(ids),
    OnGoToDate = d => timeline.GoTo(d),
});
string toolList = tools.DescribeJson();                 // [{name, description, input_schema}] for the model's tool list
string answer = await tools.InvokeAsync(call.Name, call.ArgumentsJson, cancel.Token); // compact JSON, never throws
// (0.9.1: propose_level, propose_resolve and propose_fit run a slice a frame; a cancel answers {"error":{"code":"cancelled"}};
// tools.Invoke is the same in one piece)
```

The 19 tools: `find_events`, `find_free_time`, `load_summary`, `list_conflicts`, `critical_path`, `what_changed`,
`explain_event`, `propose_move`, `propose_reassign`, `propose_resize`, `propose_create`, `propose_remove`,
`propose_level`, `propose_resolve`, `propose_fit`, `select_events`, `go_to_date`, `accept_proposal`, `reject_proposal`.
Each has a plain JSON Schema generated from its parameters and a sample input that validates against it
(`tools.Describe()[i].SampleInput`). Answers are paged (`MaxItems`, `MaxChars`); bad input answers
`{"error":{"code":"bad_input","message":…,"field":…}}` (`unknown_tool`, `bad_json`, `not_found`, `failed`, `cancelled`). Times are ISO
8601 in the schedule's zone. Keep `RequireHumanAccept`: the model proposes and previews, a person accepts.

The wiring a host supplies (the chat panel, the model call, the approval card) is the host's: the assistant gives the
words, the data, the ghosts and the one-step Accept.

## QuickAsk: questions with no model

```csharp
QuickAskResult r = QuickAsk.Parse("who is free tomorrow afternoon for 2 hours", assistant);
if (r.Understood) answer = tools.Invoke(r.Tool!, r.Arguments); else Show(r.Message, r.Suggestions);
IReadOnlyList<string> examples = QuickAsk.Suggestions(assistant);   // built from the schedule's own names
```

It reads short English: late, at risk, done, in progress, conflicts, load, critical path, what changed, why is X, free
time with people, a length and a day, move X to a day and time, give X to a person, make X n hours, remove X, add X for
a person, level. `QuickAskWords` (with `Register`) adds a host's own phrasings or language. Tested on a table of 46 phrasings.

## Words

`AssistantText` and `AssistantWords` (76 words after the calendar's in `TimelineLocale.Words`), in all eleven languages;
`AssistantWords.With(locale, lines)` for a host's own.

## Bench

`bench/assistant.mjs` on the gallery's `?bench=assistant` page: each question on 20,000 events under 16 ms after the
first; a levelling proposal over about 450 events previewed, accepted and undone; the same by touch on a Pixel 7.
