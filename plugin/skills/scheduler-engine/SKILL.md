---
name: scheduler-engine
description: Schedule resources and events with the NetWasm Scheduler engine (namespace Scheduling) - working-time calendars, finish-to-start dependencies with lag, conflicts and lanes, levelling, critical path, undo/redo, and the JSON server API. Use for any scheduling logic in C#, in the browser or on a server.
---

# The scheduling engine

`Scheduling.Engine` (package id `NetWasmScheduler.Engine`, namespace `Scheduling`) is netstandard2.1
with no dependencies: the same code schedules in a WebAssembly page and on an ASP.NET server, with
identical results. Source: https://github.com/james-j-li/netwasm-scheduler, `src/Scheduling.Engine`.

## Model in one paragraph

A `Schedule` has `Resource`s and `ScheduledEvent`s. An event has an amount of **work** (working
time, not elapsed time), a resource, and an optional **NotBefore**. Dependencies are
**finish-to-start** with an optional lag in working time. Scheduling is "as soon as possible": an
event starts at the latest of its NotBefore (else the project start) and each predecessor's end
plus lag, moved to the next working instant of its resource's calendar. Two events on one resource
may overlap; both get `Conflict = true` and different `Lane`s. `Level()` removes overlaps on request.

## Build and schedule

```csharp
using Scheduling;

var schedule = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 1, 4, 8, 0, 0)); // 08-17, Mon-Fri
var crew = schedule.AddResource("Crew 1");                       // uses the schedule's calendar
var paint = schedule.AddResource("Paint", new WorkCalendar(
    TimeSpan.FromHours(6), TimeSpan.FromHours(14),
    DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday));

var cut = schedule.AddEvent("Cut", crew.Id, TimeSpan.FromHours(6));
var coat = schedule.AddEvent("Paint", paint.Id, TimeSpan.FromHours(4), notBefore: new DateTime(2027, 1, 5, 6, 0, 0));
schedule.AddDependency(cut.Id, coat.Id, lag: TimeSpan.FromHours(2));   // lag is working time

schedule.ScheduleAll();          // throws DependencyCycleException (EventIds) if the dependencies loop

foreach (var e in schedule.Events.Where(e => !e.IsRemoved))
    Console.WriteLine($"{e.Name}: {e.Start:g} - {e.End:g} lane {e.Lane}{(e.Conflict ? " CONFLICT" : "")}");
Console.WriteLine($"Ends {schedule.ProjectEnd:g}, {schedule.ConflictCount} conflicts");
```

Ids are indexes: `schedule.Events[id]`, `schedule.Resources[id]`, and they are stable. Removing an
event (`RemoveEvent`) keeps its slot, marked `ScheduledEvent.IsRemoved`: it is on no resource, has no
dependencies and counts in nothing (lanes, conflicts, `ProjectEnd`, the critical path, `Level`).
**`Events` includes removed slots**: skip `IsRemoved` when you iterate, and use `EventCount` for
the number of live events (`Events.Count` counts every slot). Resources cannot be removed.

## Calendars

- `WorkCalendar.Standard()`: 08:00-17:00, Monday to Friday.
- `new WorkCalendar(dayStart, dayEnd, params DayOfWeek[] workingDays)`; one window per day,
  `[dayStart, dayEnd)`. A night shift that crosses midnight is not one window.
- `calendar.AddHoliday(date)`.
- Arithmetic: `AddWork(start, work)`, `SubtractWork(end, work)`, `WorkBetween(from, to)`,
  `NextWorkingInstant(t)`, `PreviousWorkingInstant(t)`, `IsWorkingDay(date)`.
- An event's work is counted in its resource's calendar, else the schedule's: `schedule.CalendarOf(e)`.
- Times are wall-clock times of the place the work happens. `DateTimeKind` is ignored and there is
  **no time-zone conversion**. Convert at the edges (UI, API), never inside the engine.

## Editing

| Want | Call | Returns |
|---|---|---|
| Move an event in time or to another resource (a drag) | `Move(id, notBefore, resourceId)`; `notBefore: null` removes the constraint | ids that changed |
| Change its work (a resize) | `SetWork(id, work)` | ids that changed |
| Move its start and keep its end (a left-edge drag) | `Update(id, notBefore, resourceId, work)`: all three inputs at once, with `work = CalendarOf(e).WorkBetween(NextWorkingInstant(newStart), e.End)` | ids that changed |
| Add an event to a scheduled schedule | `AddEvent(...)` then `Reschedule(id)` (places it, and only it) | ids that changed |
| Delete an event and its dependencies | `RemoveEvent(id)`; what waited for it is rescheduled | ids that changed |
| Rename | `Rename(id, name)` (nothing is rescheduled) | - |
| Drop one dependency | `RemoveDependency(from, to)` (no undo yet) | ids that changed |
| Remove every overlap | `Level()` | ids it delayed |

Edits reschedule incrementally: only the event and what depends on it. Predecessors still hold,
so a move to before a predecessor ends starts when that predecessor ends. Editing a removed event
throws `InvalidOperationException`. `Resource.ConflictCount` counts the overlapping events per
resource and is kept current like `Schedule.ConflictCount`.

For undo, make the same edits through `EditHistory`:

```csharp
var history = new EditHistory(schedule);   // limit: 500 edits by default
history.Move(cut.Id, new DateTime(2027, 1, 6, 8, 0, 0), crew.Id);
history.Level();                            // one undo step for the whole levelling
var added = history.AddEvent("Inspect", crew.Id, TimeSpan.FromHours(2));   // scheduled at once; undo removes it
history.RemoveEvent(cut.Id);                // undo restores it, its dependencies and the exact schedule
history.Rename(coat.Id, "Coat");
history.Update(coat.Id, notBefore, paint.Id, work);   // several inputs, one undo
if (history.CanUndo) history.Undo();        // NextUndo / NextRedo give the labels
```
It records inputs, not results, so undo costs the same as the edit. Undo of an add removes the
event; redo brings the same id back. Ids never change. `TimelineModel.History` is one
of these; use it when a timeline shows the schedule.

## Critical path

- `ComputeCriticalPath()`: one backward pass; fills `LateStart`, `Slack`, `Critical` on every event.
  Resource conflicts are not taken into account.
- `TrackCriticalPath = true`: computes once, then keeps it current through every edit (`Move`,
  `SetWork`, `Update`, `Reschedule`, `RemoveEvent`, `RemoveDependency`) at the
  cost of what they touched, and reports events whose `Critical` flag changed in their result.
  Turn it on while the critical path is shown.

## Levelling

`Level()` uses the serial method: it places events one at a time, the one that can start earliest
first (ties: less slack, then id), into the first gap on its resource long enough for its work.
It keeps every dependency and calendar. Delays become inputs (each delayed event gets a NotBefore),
so they survive later edits. Deterministic, fast, not optimal. There are no priorities and no
partial levelling yet.

## Queries for views

- `EventsOn(resourceId)`: events on a resource, by start.
- `EventsInWindow(resourceId, from, to, into)`: events overlapping `[from, to)`, by binary search;
  pass a reused `List<ScheduledEvent>`. This is what a virtualized view should call per row.
- `SuccessorsOf(id)`, `PredecessorsOf(id)`: `Dependency` structs (`From`, `To`, `Lag`).
- `Resource.LaneCount`, `Schedule.LayoutVersion` (changes when any lane count changes).

## On a server

`samples/Scheduling.Server` is a minimal API around the engine: `POST /schedule` with a project as
JSON, answered with each event's start, end, lane, conflict, slack and critical flag, the project
end, and which events levelling delayed (`"level": true`). A dependency cycle is 422 naming its
events; bad input is 400. Copy `Contracts.cs` and `ProjectScheduler.cs` for your own endpoint. The
request format is in the repository README, section "On a server".

## Not supported yet (say so rather than work around it silently)

Time zones; start-to-start, finish-to-finish and start-to-finish dependencies; "must finish by"
constraints; levelling priorities or a levelling range; deleting resources; undo for dependency
edits (`RemoveDependency` exists, without history); thread safety (one schedule per request or per UI).

## Performance notes

Native .NET schedules 20,000 events in about 11 ms, and levels them in about 170 ms. Avoid calling
`ScheduleAll()` after each edit; use `Move`/`SetWork`, which touch only what changed. Run the
engine tests after any change: `dotnet test tests/Scheduling.Engine.Tests`.
