---
name: scheduler-my-schedule
description: Show one person their own NetWasm Scheduler schedule on a phone - MyScheduleModel, MyScheduleOptions and MyScheduleView (namespace Scheduling.MySchedule, package NetWasmScheduler.MySchedule) - today's next-up card with a minute timer and an agenda with free time and a now marker, a week strip with load dots and swipes, the calendar's day and three-day grids, a month of dots, what changed since they last looked (IMyScheduleCache, MyScheduleCache.LocalStorage, MarkSeen, Acknowledge), and actions through hooks (OnProgress, OnNote, OnSwapRequest, OnTimeOffRequest, OnUpcoming, OnRangeNeeded with SourceLoader.Show), plus Ics.ExportPerson for a person's .ics. Use when building a staff or field worker's "my shifts" or "my day" screen in a NetWasm.UI app.
---

# My schedule

`Scheduling.MySchedule` (package `NetWasmScheduler.MySchedule`, 0.9.0) is one person's own schedule, made for a phone:
**Today** (a next-up card, the agenda with the free time between events, a now marker, a few of tomorrow's), **Week** (a
strip of seven days with one to three load dots, swiped by a week, over the day's agenda or the calendar's day or
three-day grid) and **Month** (days with a dot per event). It reads the same `TimelineModel` as the planner's timeline,
so a change the planner makes shows at once, and marks what changed since the person last looked. What the person does
goes to the host through hooks. It is its own assembly on the timeline and the calendar; the performance demo does not
reference it. Read `scheduler-timeline` for the model and `scheduler-calendar` for the grids.

Working examples: the My schedule group of the feature demos (https://james-j-li.github.io/netwasm-scheduler/demos/,
`src/Scheduling.Demos/Demos/MyScheduleDemos.cs`).

| Demo id | Shows |
|---|---|
| `my-day` | Today: next up, Start, the agenda, free time, tomorrow; English, العربية (right to left) or 日本語 |
| `my-week` | The week strip from a `FunctionSource` through `SourceLoader.Show` (`OnRangeNeeded`), the day and 3-day grids, `Ics.ExportPerson` |
| `my-progress` | Start, 25/50/75 %, Done through the timeline's edit path: a locked event and a `CanEdit` rule refuse; Undo |
| `my-swap` | `OnSwapRequest` and `SwapStateOf`: the planner approves or declines |
| `my-time-off` | `OnTimeOffRequest` and `TimeOff`: waiting days hatched, approved ones off |
| `my-changes` | A `localStorage` cache: New, Moved ("Was Thu 13:30"), Removed; Got it; Mark all seen |

## Setting it up

```csharp
using Scheduling.MySchedule;

var my = new MyScheduleModel(timeline, new MyScheduleOptions
{
    ResourceId = me,                                       // whose schedule
    Cache = MyScheduleCache.LocalStorage("app:"),          // what they last saw, between visits
    EventKey = e => loader.KeyOf(e),                       // a key that survives reloads (default: the event id)
    OnRangeNeeded = (from, to) => loader.Show(from, to),   // load the days shown, with no timeline on screen
    OnProgress = a => Api.Progress(a.EventId, a.PercentDone),
    OnNote = a => Api.Note(a.EventId, a.Text), NoteOf = id => notes.GetValueOrDefault(id),
    OnSwapRequest = a => Api.AskSwap(a.EventId, a.Note), SwapStateOf = id => swaps.GetValueOrDefault(id),
    OnTimeOffRequest = a => Api.AskOff(a.Start, a.End, a.Reason), TimeOff = () => requests.Value,
    OnUpcoming = (a, minutes) => Notify($"{a.Name} in {minutes} min"),
    OnAcknowledge = a => Api.Seen(a.EventId),
});
// or new MyScheduleModel(schedule, options, timelineOptions): no timeline of your own

Div(new MyScheduleView(my).Render())    // fills its box; give it the screen's height on a phone
```

| `MyScheduleOptions` | Default | |
|---|---|---|
| `ResourceId`, `Now` | 0, the timeline's | Whose schedule; the clock. |
| `StartView`, `DayView` | `Today`, `Agenda` | The tab it opens on; the week's view (`Agenda`, `Day`, `ThreeDays`). |
| `Days` | 14 | Days held in the index around the shown one (the month always). |
| `UpcomingMinutes`, `OnUpcoming` | 10, none | Called once per event when it comes within that many minutes. |
| `OnRangeNeeded` | none | The dates shown changed: load them (`SourceLoader.Show(from, to)`). |
| `Cache`, `CacheKey`, `EventKey` | none, `"my-schedule"`, the id | Changed-since marks: what was seen, under which key, each event's key. |
| `DetailOf`, `OnEventTap` | "With Leo, Sam" | An event's second line; a tap (the sheet opens anyway). |
| `Progress`, `OnProgress` | true, none | Start, 25/50/75 %, Done in the sheet (through flags and `CanEdit`). |
| `OnNote`, `NoteOf` | none | A note in the sheet (shown only with `OnNote`). |
| `OnAcknowledge` | none | "Got it" on a changed event. |
| `OnSwapRequest`, `SwapStateOf` | none | "Ask to swap" (shown only with the hook) and its answer. |
| `OnTimeOffRequest`, `TimeOff` | none | "Ask for time off" in the header (shown only with the hook) and the requests. |
| `ShowFree`, `MinFree`, `TomorrowCount` | true, 30 min, 3 | Free time between events, its shortest, tomorrow's preview. |

## The model

- Reading: `NextUp()` (`MyNext`: name, when, countdown "Starts in 20 min" or "Ends in 35 min", `Running`, `Elapsed`),
  `Agenda(day)` and `Tomorrow()` (`MyItem`s of kind `TimeOff`, `AllDay`, `Event`, `Free`, `Now`, `Empty`), `Week(day)`
  and `MonthDays()` (`MyDay`: `Load` 0 to 3 and `Over` against the person's working hours, `Dots`, `Off`, `Pending`),
  `EventsOn(day)`, `DayTitle`, `WeekTitle`, `MonthTitle`, `Detail(e)`, `Count`.
- Moving: `SetTab`, `GoTo(day)`, `SetDayView`, `ShiftWeek(n)`, `ShiftMonth(n)`; signals `Tab`, `Day`, `Month`, `DayView`.
- Changes: `Changes()` (`MyChange`: `New`, `Moved` with `OldStart` and `OldEnd`, `Removed`), `MarkOf(id)`,
  `ChangesText()`, `Acknowledge(id)`, `MarkSeen()`. The first visit sees everything; an event is New only inside the
  range the person had loaded, and Removed only inside the range shown.
- Actions: `Start(id)` (10 %), `SetProgress(id, pct)`, `Finish(id)`; `SaveNote`, `AskSwap`, `AskTimeOff(first, last,
  reason)`; `Tap(id)` opens the sheet (`Open`), `Close()`. Each takes `touch`. `Status` is the line a screen reader hears.
- The index is the person's events sorted by start with the longest span, so a day's events are a binary search and a
  week strip over 5,000 events swipes in a frame; it rebuilds on `Schedule.Changed`.

## The view

`MyScheduleView` is the whole screen: a header (initials, name, the date, "Ask for time off"), the tabs (at the bottom
under 560 px, 44 px targets), the page, and a bottom sheet per event (role dialog, Escape and the scrim close it). It uses
`myschedule.mjs` (the minute timer, which pauses while the page is hidden; swipes on the week strip and the month,
mirrored right to left) and `scheduler-my.css`: `--my-*` tokens (`--my-wait`, `--my-ok`, `--my-no`, `--my-new`,
`--my-moved`, `--my-free`, `--my-now`, `--my-off`, …) over the timeline's `--tl-*`, with dark values, so it takes the page's
look. A 12-hour clock widens the time column (`data-clock="12"`). The host supplies the shell around it (an app bar,
sign-in, push notifications from `OnUpcoming`).

## A person's .ics

`Ics.ExportPerson(schedule, resourceId, range?, options?)` (Scheduling.Ics) writes the person's own and assigned events
as one calendar named after them; My schedule itself does not reference Scheduling.Ics, so an app without the button
carries none of it.

## Words

`MyText` and `MyWords` (59 words after the assistant's), in all eleven languages; `MyWords.With(locale, lines)` for a
host's own. Today, Tomorrow, Week, Month, Day and All day are the calendar's words.

## Bench

`bench/assistant.mjs` opens `?bench=my&events=5000` on a Pixel 7: the agenda scrolled with swipes, the week strip swiped
eight weeks on and four back by touch, every frame timed.
