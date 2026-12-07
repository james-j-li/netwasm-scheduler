# NetWasm Scheduler

A resource scheduler in C#, with one scheduling engine for the browser and the server. It started as
a spike to answer two questions: **is the engine fast enough**, and **can a NetWasm.UI timeline stay
smooth at tens of thousands of events**. Both answers were yes. It has since grown into a timeline
component with lanes, dependency lines, the critical path, levelling and undo.

**Live demo: https://james-j-li.github.io/netwasm-scheduler/** (20,000 events; try
`?resources=5000&events=20` for 100,000). Published by `.github/workflows/pages.yml` on every push.

![The timeline at Days zoom](docs/timeline-days.png)

## What it does

- **Drag** a bar in time or onto another resource, and **resize** it by its right edge. The event
  and everything that depends on it are rescheduled on drop.
- **Undo and redo** every edit, including levelling: Ctrl+Z, Ctrl+Shift+Z or Ctrl+Y.
- **Lanes:** events that overlap on a resource are stacked, and the row grows to fit them. The red
  edge still marks them as overlapping.
- **Level:** one button delays events until nothing overlaps on any resource, keeping every
  dependency and calendar. It is one undo.
- **Calendars per resource:** a crew can work its own hours and days. In the demo, Paint works
  06–14 and Logistics works six days a week, and their rows shade their own nights and days off.
- **Dependency lines** at Days and Hours zoom. A selected event's lines are drawn on top.
- **Critical path**, kept current through every edit.
- **Three zoom levels.** Weeks zoom is drawn on a canvas: about a thousand bars, too small to drag,
  but quick to scroll and still clickable.

## What is in it

| | |
|---|---|
| `src/Scheduling.Engine` | The engine (package `NetWasmScheduler.Engine`). netstandard2.1 with no dependencies, so the same assembly runs in the browser and on any .NET server. It handles working-time calendars per resource (hours, days, holidays) and finish-to-start dependencies with lag. It reschedules incrementally after a move or a resize. It also finds lanes and overlaps per resource, keeps the critical path current, levels resources (`Level`), and provides undo and redo (`EditHistory`). |
| `src/Scheduling.Timeline` | The timeline component, for NetWasm.UI (package `NetWasmScheduler.Timeline`): `TimelineModel` and `TimelineView`, with `timeline.mjs` and `scheduler-timeline.css`. Its colours are `--tl-*` tokens that default to a Blaizio or shadcn-style theme (`--background`, `--border`, `--primary`, `--chart-1` and so on), so it takes the look of the page it is on. |
| `src/Scheduling.Web` | The demo: a generated project, plus a toolbar and a status bar around the component. |
| `samples/Scheduling.Server` | The engine on a server. You POST a project as JSON and get it back scheduled, or levelled if you ask. |
| `tests/` | 30 engine tests and 3 server tests (see [Tests](#tests)). |
| `bench/timeline.mjs` | The browser benchmark (Playwright). It has 11 correctness checks, so it cannot measure a broken page. |

### How the timeline divides the work

- **C# owns the data and decides what is on screen.** It renders a window of rows and pixels that
  moves in chunks (16 rows, 600 px), with a chunk of margin. Most scroll events cost one comparison
  and no DOM work.
- **Each row on screen is one element that keeps its identity.** Its position is a signal, so when a
  row above it gains a lane, it moves without rebuilding its bars.
- **JavaScript (`timeline.mjs`) does only what runs every frame.** It reports the scroll position,
  and moves a bar under the pointer while you drag it. At Weeks zoom it draws the canvas. C# hears
  about a gesture once, on drop.

## Results

Measured in headless Chromium on a 4-core 2.1 GHz Xeon container (no GPU), Release build. The raw
output is in [`bench/results/`](bench/results). A laptop with a GPU will do better; compare runs on
one machine.

| | 20,000 events, 1,000 resources | 100,000 events, 5,000 resources |
|---|---|---|
| WebAssembly download | 608 KB | 608 KB |
| Generate and schedule the project, in the browser | 44 ms | 225 ms |
| First bars on screen (from navigation) | 262 ms | 440 ms |
| Scroll at any zoom: frames over 33 ms | 0 of 239 | 0 to 2 of 239 |
| Dragging: frames over 33 ms | 0 | 0 to 1 |
| A drop: engine + re-render | 0.4 + 2.8 ms | 1.9 + 3.1 ms |
| A drop, until the next frame is painted | 14 ms | 14 ms |
| A drop with the critical path shown, until the next frame | 14 ms (was 27) | 14 ms (was 164) |
| Critical path, first computation | 43 ms | 156 ms |
| Level everything | 131 ms (10,285 overlaps) | 666 ms (51,443 overlaps) |

Native .NET, for comparison (the 20,000-event test):

| | Time |
|---|---|
| Schedule everything | 11 ms |
| Critical path, full pass | 48 ms |
| 200 moves and 200 resizes with the critical path kept current | 42 ms in total |
| Level | 169 ms |

## What it found

1. **NetWasm.UI's `Each` re-renders an item whose instance changed, even under the same key and
   with equal values.** Building fresh `record`s on every recompute, the natural way to write it,
   rebuilt every bar on every scroll chunk.
   - Handing back the same instance while nothing about it changed (bars, ticks and rows are cached
     by key) is what makes scrolling free.
   - The same rule shaped the rows. A bar's key once held its absolute y, so a row that grew a lane
     rebuilt every bar below it (3 to 12 ms per drop). Rows are now kept instances with their
     position in a signal (about 2 ms).
2. **`color-mix()` in the theme tokens behind every row cost up to a quarter of a second per frame
   while dragging** (Chromium without a GPU). The same colours written as plain values cost
   nothing. The defaults are plain colours; a dark theme sets the two shades itself.
3. **Formatting doubles was most of the cost of the dependency path** (3.4 ms for a few hundred
   lines). Whole pixels as integers made it negligible.
4. **There is no batching of signal writes.** An edit that changes both the layout and the data
   would draw the dependency lines twice. The lines read only the signal that changes last.
5. **A sticky element cannot leave its grid cell**, so the names column is a flex row. **Quantize
   both edges of a virtual window from one index**, or every chunk crossed costs two re-renders.
6. **The critical path can be kept current for almost nothing.**
   - A late start depends only on the project end, the event's own work and its successors' late
     starts.
   - So a move that leaves the project end alone changes no late start, only the slack of what
     moved.
   - A resize walks upstream and stops where a late start comes out unchanged.
   - Only a new project end costs the full pass.

## Use it

### In a NetWasm.UI app

```csharp
var schedule = new Schedule(WorkCalendar.Standard(), projectStart);
var crew = schedule.AddResource("Crew 1");
var early = schedule.AddResource("Paint", new WorkCalendar(TimeSpan.FromHours(6), TimeSpan.FromHours(14),
    DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday));
var cut = schedule.AddEvent("Cut", crew.Id, TimeSpan.FromHours(6));
var paint = schedule.AddEvent("Paint", early.Id, TimeSpan.FromHours(4));
schedule.AddDependency(cut.Id, paint.Id);
schedule.ScheduleAll();

var timeline = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.ResourceId % 4 });
// In a component: new TimelineView(timeline). For a toolbar: timeline.ZoomTo(0), timeline.Undo(),
// timeline.Level(), timeline.ShowDependencies.Value = false, timeline.Selected, timeline.LastAction...
```

The view fills its container: give it a parent with a height, as the demo's `.app` does.

### On a server

```sh
dotnet run --project samples/Scheduling.Server
curl -s localhost:5000/schedule -H 'content-type: application/json' -d '{
  "start": "2027-01-04T08:00:00",
  "resources": [{ "name": "Crew" }, { "name": "Paint", "calendar": { "dayStart": "06:00:00", "dayEnd": "14:00:00" } }],
  "events": [{ "name": "Cut", "resource": 0, "workHours": 6 }, { "name": "Paint", "resource": 1, "workHours": 4 }],
  "dependencies": [{ "from": 0, "to": 1 }],
  "level": true }'
```

The response gives each event's start, end, lane, overlap, slack and critical flag; the project end;
and which events levelling delayed. A dependency cycle is answered 422, naming its events.

## Next

1. **Time zones.** Times are wall-clock times of the place the work happens. A resource in another
   zone, and a viewer in a third, need conversion at the edges: the engine stays in local time, and
   the view converts.
2. **Publish the packages.** CI builds both as an artifact. A feed needs a licence first, and the
   repository has none yet: that is the owner's call.
3. **More dependency types** (start-to-start, finish-to-finish), and **constraints** other than
   "not before" (must finish by).
4. **Levelling options:** priorities, and levelling only a selection or a date range.
5. **Editing beyond drag and resize:** create and delete events, edit dependencies, and keyboard
   moves for accessibility.

## Build with AI

`plugin/` is a [Claude Code](https://claude.com/claude-code) plugin with three skills:
`scheduler-engine` (the engine and the server API), `scheduler-timeline` (embedding and customising
the timeline) and `scheduler-contributing` (changing this repository, with its performance rules).
It is listed in the BlaizioNw marketplace:

```sh
/plugin marketplace add james-j-li/blaizio-netwasm
/plugin install netwasm-scheduler@blaizio-netwasm
```

Opening this repository in Claude Code offers it, from `.claude/settings.json`. When an API or a
rule changes, change the skill in the same PR.

## Run it

Requires .NET SDK 10.0.303 or later (pinned in `global.json`).

```sh
dotnet test NetWasmScheduler.slnx
dotnet publish src/Scheduling.Web -c Release -o artifacts/web
# serve artifacts/web with any static server, then open /?resources=1000&events=20
node bench/timeline.mjs artifacts/web 1000 20      # needs the playwright package
dotnet pack src/Scheduling.Engine -c Release -o artifacts/packages
dotnet pack src/Scheduling.Timeline -c Release -o artifacts/packages
```

`?resources=` and `?events=` (per resource) size the generated project.

### Tests

The engine tests cover:
- calendar arithmetic, including a night-shift resource;
- propagation and conflicts;
- lanes, checked after random moves;
- the critical path;
- cycles;
- the window query, against a full scan;
- incremental moves, against a full reschedule;
- the tracked critical path, against a full pass after each of 300 random edits on mixed calendars;
- undo and redo of 150 random edits, back to the exact original;
- levelling: no overlap left, no dependency broken, one undo;
- a 20,000-event run.

## Special thanks

- **[NetWasm.UI](https://github.com/matengo/NetWasm.UI)**, by its creator
  [matengo](https://github.com/matengo). The timeline runs on it: the reactive model, the rendering
  and the C#-to-WebAssembly toolchain are theirs.

The scheduler's design is original: no code, API or styling is taken from any commercial scheduler.
