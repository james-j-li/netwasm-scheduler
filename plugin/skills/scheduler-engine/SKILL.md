---
name: scheduler-engine
description: Schedule resources and events with the NetWasm Scheduler engine (namespace Scheduling) - working-time calendars, dependencies of four types with lag or lead (adding, removing, changing lag or type, refusing loops), date constraints, deadlines, pinned events, backward and as-late-as-possible scheduling, calendars with breaks and exceptions, several resources per event with units, effort-driven work, split events, buffers, priorities, levelling options, milestones, progress, conflicts and lanes, levelling, critical path, undo/redo with batches (and BatchEnded), a change log, 0.7.0's resource add/rename/remove, per-event edit flags (Editable, StartEditable, DurationEditable, ResourceEditable, AllowOverlap) and EventArea limits, 0.7.0 part 2's loaded events (AddLoaded, Unload, BeginLoad, EventKeys and ChangeSet.KeyOf/IsLoad) and iCalendar files on a server (Scheduling.Ics), and the JSON server API with its event feed. Use for any scheduling logic in C#, in the browser or on a server.
---

# The scheduling engine

`Scheduling.Engine` (package id `NetWasmScheduler.Engine`, namespace `Scheduling`) is netstandard2.1
with no dependencies: the same code schedules in a WebAssembly page and on an ASP.NET server, with
identical results. Source: https://github.com/james-j-li/netwasm-scheduler, `src/Scheduling.Engine`.

## Model in one paragraph

A `Schedule` has `Resource`s and `ScheduledEvent`s. An event has an amount of **work** (working
time, not elapsed time), a resource, and optionally a **constraint** with a date (`NotBefore` is the
"start no earlier than" one), a **deadline** and a **pin**. Dependencies tie one end of an event to
one end of another (`DependencyType`: FinishToStart, the default, StartToStart, FinishToFinish,
StartToFinish) with a lag in working time (negative: a lead). Scheduling is forward and "as soon as
possible" by default: an event starts at the latest its constraint, the project start and each link
allow, moved to the next working instant of its resource's calendar. Two events on one resource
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

## Milestones and progress

- An event with zero work is a **milestone** (`ScheduledEvent.IsMilestone`): `Start == End`, at its
  predecessors' end (or its NotBefore). It takes no lane time, never conflicts, is left alone by
  `Level()`, and is a zero-length node on the critical path. Create it with `AddEvent(name, resource,
  TimeSpan.Zero)`; zero work is allowed everywhere (`SetWork`, `Update`).
- `ScheduledEvent.PercentDone` (0 to 1) is how much is done: shown, never scheduled. Set it with
  `Schedule.SetPercentDone(id, 0.6)` or, undoable, `EditHistory.SetPercentDone`.

## Calendars

- `WorkCalendar.Standard()`: 08:00-17:00, Monday to Friday.
- `new WorkCalendar(dayStart, dayEnd, params DayOfWeek[] workingDays)`; one window per day,
  `[dayStart, dayEnd)`. A night shift that crosses midnight is not one window.
- 0.6: `new WorkCalendar(new[] { new WorkInterval(8h, 12h), new WorkInterval(13h, 17h) }, days...)`: several
  stretches a day (the gap is not working time); `Hours`, `WorkPerDay`, `HoursOf(date)`.
- `calendar.AddHoliday(date)`; 0.6: `AddException(new CalendarException(name, first, last, working: false, hours: null))`
  for a range of days off, or `working: true` (with its own `hours`, or the calendar's) for days worked out of the
  week; `RemoveException`, `Exceptions`, `IsHoliday(date)`. A changed calendar is not rescheduled by itself: call
  `ScheduleAll()` (and a timeline's `RefreshCalendars()`).
- 0.6: an event's own calendar, in place of its resource's: `SetCalendar(id, calendar)` (null: back), `e.Calendar`.
- Arithmetic: `AddWork(start, work)`, `SubtractWork(end, work)`, `WorkBetween(from, to)`,
  `NextWorkingInstant(t)`, `PreviousWorkingInstant(t)`, `IsWorkingDay(date)`.
- An event's work is counted in its resource's calendar, else the schedule's: `schedule.CalendarOf(e)`.
- By default (`TimeKind.Local`) times are wall-clock times of the place the work happens, `DateTimeKind` is ignored
  and nothing is converted: that is the fast path, unchanged.
- 0.7.0 part 3, time zones: `schedule.TimeKind = TimeKind.Utc` keeps UTC instants; `schedule.DisplayTimeZone`
  (a `TimeZoneRules`) is the zone they are shown in, `ToDisplay(t)` / `FromDisplay(t)` convert. Give the calendars a
  zone, `calendar.TimeZone = zone`: their hours are that zone's wall clock (08:00 in Stockholm all year), the
  arithmetic takes and gives UTC and counts work in real time (a round-the-clock day of 23 hours holds 23 hours of
  work; 24 hours from Sunday 00:00 on the spring day end at Monday 01:00). `TimeZoneRules`: `Id`, `OffsetAt(utc)`,
  `ToLocal`, `ToUtc` (a skipped time lands after the change, a repeated one on its first instant), `IsSkipped`,
  `DayLength(date)`, `Fixed(offset, id)`, `Utc`. Real zones come from `Scheduling.TimeZones`: `TimeZones.Find("Europe/Stockholm")`
  (`TimeZoneInfo` where the runtime has zone data, as on a server; in the browser download it has none, so `Intl`).
  Nothing is ever placed in the hour the clocks skip.

## Editing

| Want | Call | Returns |
|---|---|---|
| Move an event in time or to another resource (a drag) | `Move(id, notBefore, resourceId)`; `notBefore: null` removes the constraint | ids that changed |
| Change its work (a resize) | `SetWork(id, work)` | ids that changed |
| Move its start and keep its end (a left-edge drag) | `Update(id, notBefore, resourceId, work)`: all three inputs at once, with `work = CalendarOf(e).WorkBetween(NextWorkingInstant(newStart), e.End)` | ids that changed |
| Add an event to a scheduled schedule | `AddEvent(...)` then `Reschedule(id)` (places it, and only it) | ids that changed |
| Delete an event and its dependencies | `RemoveEvent(id)`; what waited for it is rescheduled | ids that changed |
| Rename | `Rename(id, name)` (nothing is rescheduled) | - |
| Add a dependency | `AddDependency(from, to, lag)` (throws on a loop only at the next `ScheduleAll`); `bool TryAddDependency(from, to, lag, out int[] cycle)` refuses a loop at once (false, nothing changed, `cycle` names it; a cheap search of what follows `to`). Neither reschedules: call `Reschedule(to)`, or use `EditHistory.AddDependency`, which does | - |
| Would a link loop? | `int[] CycleIfLinked(from, to)` (empty: no) | the loop |
| Change a lag | `SetLag(from, to, lag)`; `TimeSpan? LagOf(from, to)` reads it (null: no such dependency) | ids that changed |
| Drop one dependency | `RemoveDependency(from, to)` | ids that changed |
| Progress | `SetPercentDone(id, 0..1)` (nothing is rescheduled) | - |
| Remove every overlap | `Level()` | ids it delayed |
| 0.6: another resource on it | `AddAssignment(id, resourceId, units = 1)` (units above 0, up to 100; 1 is full time), `RemoveAssignment(id, resourceId)` (off the primary, the next becomes primary; not its only one), `SetUnits(id, resourceId, units)`, `Reassign(id, from, to)` (one assignment to another row) | ids that changed |
| 0.6: effort-driven | `SetEffortDriven(id, true)`: `e.Duration` = `Work` / `e.TotalUnits` (to the minute); off: `Duration == Work` on every row | ids that changed |
| 0.6: split it | `Split(id, at, gap)` (at a time inside it; inside a pause it lengthens that pause), `SetSplits(id, splits)` (`EventSplit(offset into its duration, gap)`; null: one piece) | ids that changed |
| 0.6: buffers | `SetBuffers(id, before, after)`: working time kept free on its rows (overlaps, levelling), not for links; `e.BufferStart`, `e.BufferEnd` | ids that changed |
| 0.6: priority | `SetPriority(id, 0..1000)` (500 by default; nothing is rescheduled): `Level` books the higher first | - |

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
history.AddDependency(cut.Id, coat.Id, TimeSpan.FromHours(1));   // rescheduled; throws DependencyCycleException on a loop (check CycleIfLinked first)
history.SetLag(cut.Id, coat.Id, TimeSpan.Zero);
history.RemoveDependency(cut.Id, coat.Id);
history.SetPercentDone(cut.Id, 0.5);
history.AddAssignment(cut.Id, paint.Id, 0.5); history.SetEffortDriven(cut.Id, true);   // 0.6, each one undo
history.Split(cut.Id, t1, TimeSpan.FromHours(3)); history.SetBuffers(cut.Id, TimeSpan.FromHours(1), TimeSpan.Zero);
var result = history.Level(new LevelOptions { Resources = new[] { crew.Id }, AllowSplits = true });   // one undo
history.MoveMany(new[] { (cut.Id, (DateTime?)t1, crew.Id), (coat.Id, (DateTime?)t2, paint.Id) });   // one propagation, one undo
using (history.Batch("Plan the week"))      // every edit inside is ONE undo step; nested batches join it
{
    history.Move(cut.Id, t1, crew.Id);
    history.Rename(cut.Id, "Cut, first pass");
}
history.Batch("Tidy", () => history.SetPercentDone(coat.Id, 1));   // the same, as a lambda
if (history.CanUndo) history.Undo();        // NextUndo / NextRedo give the labels
```
`CanUndo` and `CanRedo` are false while a batch is open (`IsBatching`). For a history list:
`UndoCount` and `RedoCount`, and `UndoLabel(back)` / `RedoLabel(ahead)` (0 is the next one).
It records inputs, not results, so undo costs the same as the edit. Undo of an add removes the
event; redo brings the same id back. Ids never change. `TimelineModel.History` is one
of these; use it when a timeline shows the schedule.

## Repeating events (0.7.0 part 3, `Scheduling.Recurrence`)

`RecurrenceRule` (RRULE: `Parse(text, warnings)` never throws, `Weekly(days)`, `EveryNDays(n)`, `MonthlyOn(day)`,
`Expand(start, from, to)`, `FirstOnOrAfter`, `Occurs`, `ToString()` writes RRULE). `RecurringSeries(id, name,
resourceId, start, work, rule)` is immutable: `WithRule`, `WithStart`, `WithException(date)`, `WithExtraDates`,
`WithOverride(date, new OccurrenceOverride { Start, Work, Name, ResourceId })`, `OccurrencesIn(from, to)`.
`SeriesSet(schedule, history, options)` holds the occurrences in a range as normal events (`ShowRange(from, to)`;
`Held`), so a series that never ends costs only what is shown: `AddSeries`, `UpdateSeries`, `RemoveSeries`,
`Detach(eventId)`, `SeriesOf(eventId)`, `OccurrenceOf(eventId)`, `EventOf(seriesId, date)`, `Changes()`/`MarkSaved()`,
`SeriesChanged`. An edit of an occurrence asks `SeriesSetOptions.OnRecurringEdit` (`RecurringEditArgs`: `Series`,
`OccurrenceDate`, `EventId`, `Kind`, `Choices`; `Apply(ThisOne | ThisAndFollowing | All)` or `Cancel()`); each answer
is one undo step with the edit. On a server, `SeriesSet` works the same with no timeline.

## Resources and edit rules (0.7.0)

| Want | Call |
|---|---|
| Add a resource | `schedule.AddResource(name, calendar)`; `history.AddResource(...)` is one undo (redo brings back the same id) |
| Rename it | `RenameResource(id, name)` (both) |
| Remove it | `schedule.RemoveResource(id)` throws while it has events; `bool history.RemoveResource(id, moveEventsTo)` moves them there first (an event already on that one just loses this one), one undo; false and nothing changed when it has events and no valid target. The slot stays (`Resource.IsRemoved`, `schedule.RestoreResource(id)`), so ids never change; `Resources` includes removed slots, `ResourceCount` does not; `ResourceVersion` rises on every change. |
| Lock an event, or part of it | `SetEditFlags(id, new EventEditFlags { Editable, StartEditable, DurationEditable, ResourceEditable, AllowOverlap })` (`bool?` each; null = the timeline's default); read `e.Editable` ... `e.AllowOverlap` and `e.EditFlags`. `history.SetEditFlags` is one undo. |
| Where it may go | `SetConstrainTo(id, new EventArea { From, To, ResourceIds, Calendar })` (null: anywhere); `area.Allows(start, end, resourceId)`, `area.AllowsResource(id)`; `e.ConstrainTo` |
| Levelling and locks | `Level` never moves an event with `Editable` or `StartEditable` false; null takes `schedule.EditableByDefault` (true; a timeline with `Editable = false` sets it false) |

The engine stores the flags and areas and honours them in levelling; refusing a user's drag or drop by them is the
timeline's job (the engine's `Move` still moves a locked event when code calls it).

`history.BatchEnded` (event) is raised after the outermost batch closes (after its `Changed`): something that reacts per
edit (the timeline's conflict prompt) waits for it while `IsBatching`, so a batch prompts once.

## The change log

`schedule.Changed += set => ...` raises one `ChangeSet` per edit, per `EditHistory` edit, undo or
redo, and per batch: `Revision` (always rising, also on undo), `EventsAdded`, `EventsRemoved`,
`EventsUpdated` (including every event an edit rescheduled), `DependenciesAdded`,
`DependenciesRemoved`, `DependenciesUpdated` (lag changes) as `(From, To)` pairs, and `IsEmpty`. Use
it to sync a store or a server; replaying the sets onto a copy gives identical starts and ends. It
costs nothing while nobody listens. Do not edit the schedule from the handler. `Schedule.Revision`
is the current number.

### Loaded events and outside ids (0.7.0 part 2)

For data that comes and goes (the `SourceLoader` in `Scheduling.Sources`, see the `scheduler-data` skill):
`schedule.AddLoaded(name, resourceId, work, notBefore)` adds an event in a slot `Unload(ids)` gave up (a new event
under a reused id), so memory stays bounded; never unload an event an `EditHistory` step refers to. Changes made
between `BeginLoad()` and `EndLoad()` raise sets with `IsLoad` true (data arriving, not an edit to save).
`schedule.EventKeys` (`IEventKeys`: `KeyOf(id)`, `SourceOf(id)`) holds the outside ids (0.9.2: a `SourceLoader`, a `SeriesSet` and an ICS import each keep the holder already there and ask it for the events they do not know; `EventKeys.Chain(first, then)` does the same for your own); every `ChangeSet` carries
them (`set.KeyOf(id)`, `set.SourceOf(id)`), also for removed events, so a save can name them.

### iCalendar on a server

`Scheduling.Ics` is netstandard2.1 too: `Ics.Import(text, new IcsImportOptions { FindZone = Ics.SystemZone,
UtcOffset = Ics.UtcOffsetIn(zone) })` reads a .ics file (never throws; warnings by line), `Ics.AddTo(schedule, events,
resourceOf)` places the events, `Ics.Export(schedule, range, options)` writes one. See the `scheduler-data` skill.

## Critical path

- `ComputeCriticalPath()`: one backward pass; fills `LateStart`, `Slack`, `Critical` on every event.
  Resource conflicts are not taken into account.
- `TrackCriticalPath = true`: computes once, then keeps it current through every edit (`Move`,
  `SetWork`, `Update`, `Reschedule`, `RemoveEvent`, `RemoveDependency`, `SetLag`) at the
  cost of what they touched, and reports events whose `Critical` flag changed in their result.
  Turn it on while the critical path is shown.

## Levelling

`Level()` uses the serial method: it places events one at a time, the one that can start earliest
first (ties: less slack, then id), into the first gap on its resource long enough for its work.
It keeps every dependency and calendar. Delays become inputs (each delayed event gets a NotBefore),
so they survive later edits. Deterministic, fast, not optimal. Load counts units: two half-time
events side by side do not overlap; buffers count, a split event's pauses do not.

0.6: `LevelResult Level(LevelOptions? options)`, with `LevelOptions { From, To }` (only events starting in that
range may move), `Resources` (only events on these rows), `Events` (only these), `RespectPriority` (default true:
higher `Priority` booked first, so it keeps its place), `AllowSplits` (an event may be split around what is in the
way into parts of an hour or more, when that ends it sooner; not one with buffers or splits already) and
`MaxDelay` (one that would be delayed more stays where it is, overlapping). What may not move is booked first and
worked around. `LevelResult.Delayed` lists what it delayed or split; `Moves` every event that moved (`EventId`,
`From`, `To`, `Delay`, `Split`), followers included. `Level()` is `Level(null).Delayed`.

## Queries for views

- `EventsOn(resourceId)`: events on a resource, by start.
- `EventsInWindow(resourceId, from, to, into)`: events overlapping `[from, to)`, by binary search;
  pass a reused `List<ScheduledEvent>`. This is what a virtualized view should call per row.
- `SuccessorsOf(id)`, `PredecessorsOf(id)`: `Dependency` structs (`From`, `To`, `Lag`).
- `Resource.LaneCount`, `Schedule.LayoutVersion` (changes when any lane count changes).
- `LoadOf(resourceId, from, to)` (0.5): a `ResourceLoad` with `Booked` (the working time of every
  event's part in the range; two overlapping events count twice), `Available` (the resource
  calendar's working time there) and `Ratio` (above 1 is over-booked). Milestones book nothing.
- `LoadSeries(resourceId, from, bucket, count, booked, available?)` and
  `LoadSeries(resourceId, edges, count, booked, available?)` (0.5): `LoadOf` for many buckets in one
  pass (uniform buckets, or `count + 1` edges such as a header's ticks), into arrays you pass and
  reuse. `LoadSeries(include, ...)` sums the resources `include` passes (null: all), e.g. a group.
- `Resource.Tag` (0.5): the host's own object (a department, a person record). The engine never reads
  it; a timeline's columns, filters and groups do.

## Link types, constraints, deadlines, pins, direction (0.6)

| Want | Call |
|---|---|
| A link of another type, or a lead | `AddDependency(from, to, lag, DependencyType.StartToStart)`; `TryAddDependency(from, to, lag, type, out cycle)`; a negative lag is a lead. `SetDependencyType(from, to, type)`, `Dependency? DependencyOf(from, to)` (its `Type` and `Lag`); `EditHistory.AddDependency(from, to, lag, type)` and `SetDependencyType` are one undo |
| A date rule | `SetConstraint(id, ConstraintType.FinishNoLaterThan, date)`: `StartNoEarlierThan` (what `NotBefore` and every move set), `StartNoLaterThan`, `FinishNoEarlierThan`, `FinishNoLaterThan`, `MustStartOn`, `MustFinishOn` (with a date), `AsSoonAsPossible`, `AsLateAsPossible` (without). Links win: a rule they break leaves `e.ConstraintViolated` true. A move keeps a rule when its date does not change |
| A deadline | `SetDeadline(id, date or null)`: nothing is rescheduled; `e.MissesDeadline` says whether it ends after it |
| Pin an event | `Pin(id, start?)` (null: where it is), `Unpin(id)`, `e.IsPinned`, `e.PinnedStart`. Never moved; what follows is scheduled from it; `LinkSlip(from, to)` is the working time by which a link is broken. `EditHistory.Pin(id, start, resourceId)` moves and pins as one undo |
| Schedule backward | `SetDirection(ScheduleDirection.Backward, deadline)`: each event as late as what waits for it (or the deadline) allows; a move sets "start no later than". `FirstStart` is where the project starts; `ProjectDeadline`; `SetDirection(Forward)` goes back. Levelling does nothing in a backward project |
| As late as possible, forward | `SetConstraint(id, ConstraintType.AsLateAsPossible)`: placed as late as its successors (or the project end) allow, without delaying anything; its slack counts from where it could start |

Every rule (0.6 part 2 too: calendars, assignments, splits, buffers, levelling) keeps the incremental
reschedule, tested against a full reschedule (300 random edits per rule) and undo back to the exact original (150 edits). Backward, the critical path is a full pass
after each edit.

## On a server

`samples/Scheduling.Server` is a minimal API around the engine: `POST /schedule` with a project as
JSON, answered with each event's start, end, lane, conflict, slack and critical flag, the project
end, and which events levelling delayed (`"level": true`). A dependency cycle is 422 naming its
events; bad input is 400 (0.9.3: never a 500: `RequestLimits` caps a request at 2,000 resources, 20,000 events and
50,000 dependencies, hours finite and within 10,000, dates 1900 to 2200, `resources` and `events` required). Events may carry `"percentDone"` (0 to 1) and `"workHours": 0` for a
milestone; the answer returns `percentDone` and `milestone`. 0.6 adds, by name: a dependency's
`"type"` and a negative `"lagHours"`; an event's `"constraint"` with `"constraintDate"`, `"deadline"`
and `"pinnedStart"`; the request's `"direction": "Backward"` with `"deadline"`. The answer gives each
event's `constraint`, `constraintViolated`, `deadline`, `missesDeadline` and `pinned`, every link with
its `type`, `lagHours` and `slipHours`, `firstStart` and `direction`. 0.6 part 2 adds: calendar `"hours"`
(stretches) and `"exceptions"`, an event's `"calendar"`, `"units"`, `"assignments"` (`resource`, `units`),
`"effortDriven"`, `"splits"` (`offsetHours`, `gapHours`), `"bufferBeforeHours"`, `"bufferAfterHours"`, `"priority"`,
and the request's `"levelOptions"` (`from`, `to`, `resources`, `events`, `respectPriority`, `allowSplits`,
`maxDelayHours`); the answer returns them with each assignment's `lane` and `conflict`, `durationHours`,
`segments`, `bufferStart`, `bufferEnd`, and `moves` (`id`, `from`, `to`, `delayHours`, `split`). Copy `Contracts.cs` and `ProjectScheduler.cs` for your own endpoint. The
request format is in the repository README, section "On a server".

0.7.0 part 2 adds an event feed for a timeline's `JsonFeedSource` (100,000 generated events, `FeedStore.cs`):
`GET /events?start=&end=&resources=r1,r2` answers `{ events: [{ id, name, resource, start, workHours, percentDone }],
total }` for the events that overlap the range (at most 400 days; 400 otherwise); `GET /resources` lists
`{ id, name }`; `POST /events/save` takes `{ added: [{ clientId, name, resource, start, workHours }], updated: [...],
removed: [ids] }` (what `SourceLoader.Changes().ToJson()` writes) and answers `{ ids, updated, removed, unknown }`,
`ids` mapping each client id to its new feed id (for `SourceLoader.MarkSaved`).

## Not supported yet (say so rather than work around it silently)

Levelling a backward project; levelling that splits an event with buffers or splits of its own; thread safety (one schedule per request or per UI).

## Performance notes

Native .NET schedules 20,000 events in about 11 ms, and levels them in about 170 ms. Avoid calling
`ScheduleAll()` after each edit; use `Move`/`SetWork`, which touch only what changed. Run the
engine tests after any change: `dotnet test tests/Scheduling.Engine.Tests`.
