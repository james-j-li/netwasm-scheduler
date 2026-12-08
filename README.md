# NetWasm Scheduler

A resource scheduler in C#, with one scheduling engine for the browser and the server. It started as
a spike to answer two questions: **is the engine fast enough**, and **can a NetWasm.UI timeline stay
smooth at tens of thousands of events**. Both answers were yes. It has since grown into a timeline
component with lanes, dependency lines, the critical path, levelling and undo.

**Live demo: https://james-j-li.github.io/netwasm-scheduler/** (20,000 events; try
`?resources=5000&events=20` for 100,000). Published by `.github/workflows/pages.yml` on every push.

![The timeline at Days zoom](docs/timeline-days.png)

## What it does

- **Drag** a bar in time or onto another resource, and **resize** it by either edge: the right edge
  changes its work, the left edge moves its start and keeps its end. The event and everything that
  depends on it are rescheduled on drop.
- **Create, delete and rename.** Drag across empty space to create an event there. Delete or
  Backspace removes the selected event and its dependencies; F2 or a double-click renames it in
  place. All of it is undoable, and an undone delete comes back with the same id.
- **Pan and jump:** drag with the middle button, hold Space and drag, or drag with a finger.
  `GoToToday()` and `GoTo(date)` scroll there; today's column is tinted.
- **Read-only and vetoes:** `ReadOnly` refuses every edit (dragging empty space then pans);
  `CanEdit` is asked before each edit the user makes, and a refused bar shakes.
- **Hooks, not widgets.** The component brings no menus or forms. Right-click, a long press, the
  Menu key or Shift+F10 call `OnContextMenu`; Shift+Enter (or a double-click, if you ask) calls
  `OnEditRequest` with the bar's rectangle. The host draws its own menu and editor; the demo has a
  small plain one of each.
- **Density:** Compact, Default and Comfortable rows.
- **Undo and redo** every edit, including levelling: Ctrl+Z, Ctrl+Shift+Z or Ctrl+Y.
- **Lanes:** events that overlap on a resource are stacked, and the row grows to fit them. The red
  edge still marks them as overlapping.
- **Level:** one button delays events until nothing overlaps on any resource, keeping every
  dependency and calendar. It is one undo.
- **Calendars per resource:** a crew can work its own hours and days. In the demo, Paint works
  06–14 and Logistics works six days a week, and their rows shade their own nights and days off.
- **Dependency lines** at Days and Hours zoom, as rounded elbows. Focus mode (the default) draws only
  the chains of the hovered and the selected event; All draws every line; Off none.
- **Critical path**, kept current through every edit.
- **Three zoom levels.** Weeks zoom is drawn on a canvas: about a thousand bars, too small to drag,
  but quick to scroll and still clickable. **Ctrl+wheel** (or a trackpad pinch) zooms about the
  pointer: the time under it stays under it.
- **The keyboard.** Click an event (or press an arrow key), then: ← → move it (an hour at Days zoom,
  Shift for a day), ↑ ↓ move it to the resource above or below, + and − change its work, [ and ] go
  to its neighbours on the resource, Enter brings it to the middle, Escape lets go. Every key edit
  is one undo. If it cannot start earlier, the status line says what it waits for.
- **Find:** type part of a name and press Enter. The next match is scrolled to, selected and pulsed.
- **A card on hover:** resource, times, work, what it waits for, slack or the critical path, overlaps.
  While dragging, a pill beside the pointer says when the bar would start and on which resource, the
  target row lights up, and a dashed outline stays where the bar started.
- **The selected event's neighbours** (what it waits for, what waits for it) are outlined, and its
  lines are drawn over the rest.
- **Markers:** a line where the project ends, sliding when an edit moves it; a "now" line when the
  app passes `TimelineOptions.Now`.
- **The look:** soft tinted bars with a coloured edge (or solid ones), a corner notch on overlapping
  bars and a conflict count beside each resource's name, a ring around the selected bar, optional
  zebra rows, weekend and today marks in the header, and eight colours. All of it is `--tl-*` tokens
  in plain colours, with a dark mode (`.dark`, `[data-theme="dark"]`, `tl-dark`, or the system's with
  `tl-system-theme`).
- **Accessible:** the timeline is a labelled application region with its shortcuts listed; bars are
  named buttons and the selected one is the active descendant.
- **Motion.** After every edit each bar on screen glides from where it was to where the engine put
  it; the edited bar lands with a spring, and shakes if it now overlaps something. After Level the
  bars move as a wave across the screen. Zooming eases the bars in; showing the critical path fades
  the rest back. A system setting for reduced motion (or `Animate = false`) turns all of it off.

## What is in it

| | |
|---|---|
| `src/Scheduling.Engine` | The engine (package `NetWasmScheduler.Engine`). netstandard2.1 with no dependencies, so the same assembly runs in the browser and on any .NET server. It handles working-time calendars per resource (hours, days, holidays) and finish-to-start dependencies with lag. It reschedules incrementally after a move, a resize, an added or removed event. It also finds lanes and overlaps per resource, keeps the critical path current, levels resources (`Level`), and provides undo and redo (`EditHistory`). |
| `src/Scheduling.Timeline` | The timeline component, for NetWasm.UI (package `NetWasmScheduler.Timeline`): `TimelineModel` and `TimelineView`, with `timeline.mjs` and `scheduler-timeline.css`. Its colours are `--tl-*` tokens that default to a Blaizio or shadcn-style theme (`--background`, `--border`, `--primary`, `--chart-1` and so on), so it takes the look of the page it is on. |
| `src/Scheduling.Web` | The demo: a generated project, plus a toolbar and a status bar around the component. |
| `samples/Scheduling.Server` | The engine on a server. You POST a project as JSON and get it back scheduled, or levelled if you ask. |
| `tests/` | 33 engine tests and 3 server tests (see [Tests](#tests)). |
| `bench/timeline.mjs` | The browser benchmark (Playwright). It has 30 correctness checks, so it cannot measure a broken page: drops, undo, Level, the keyboard, find, the hover card, Ctrl+wheel zoom, the end marker, that reduced motion animates nothing, Focus and All lines, create, rename, delete and undo, the left edge, read-only, the veto, both hooks and density. |

### How the timeline divides the work

- **C# owns the data and decides what is on screen.** It renders a window of rows and pixels that
  moves in chunks (16 rows, 600 px), with a chunk of margin. Most scroll events cost one comparison
  and no DOM work.
- **Each row on screen is one element that keeps its identity.** Its position is a signal, so when a
  row above it gains a lane, it moves without rebuilding its bars.
- **JavaScript (`timeline.mjs`) does only what runs every frame.** It reports the scroll position,
  and moves a bar under the pointer while you drag it. At Weeks zoom it draws the canvas. C# hears
  about a gesture once, on drop.
- **Motion is drawn over a result that is already right (FLIP).** Before an edit, `timeline.mjs`
  notes where the bars on screen are; C# reschedules and renders the result; in the next frame each
  bar is animated from where it was, with transforms only. Nothing waits for an animation, and a
  bar that scrolls in mid-glide is simply where it belongs.

## Results

Measured in headless Chromium on a 4-core 2.1–2.3 GHz Xeon container (no GPU), Release build (the 2026-12-08 runs; 0.3.0 changed the 20,000-event numbers only as noted). The raw
output is in [`bench/results/`](bench/results). A laptop with a GPU will do better; compare runs on
one machine.

| | 20,000 events, 1,000 resources | 100,000 events, 5,000 resources |
|---|---|---|
| WebAssembly download | 777 KB (652 KB in 0.2) | 652 KB (0.2) |
| Generate and schedule the project, in the browser | 43 ms | 122 ms |
| First bars on screen (from navigation) | 259 ms | 291 ms |
| Scroll at any zoom: frames over 33 ms | 0 of 239 (0.3.0) | 0 of 239 |
| Dragging: frames over 33 ms | 0 | 0 to 1 |
| A drop: engine + re-render | 0.3 + 2.0 ms | 1.4 + 2.1 ms |
| A drop, until the next frame is painted (bars start gliding in that frame) | 13 ms | 14 ms |
| A drop with the critical path shown, until the next frame | 14 ms (was 27) | 14 ms (was 164) |
| Critical path, first computation | 21 ms | 112 ms |
| Level everything (engine; until the glide starts) | 68 ms; 189 ms (10,285 overlaps) | 440 ms; 596 ms (51,443 overlaps) |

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

var menu = new Signal<ContextMenuArgs?>(null);
var editing = new Signal<EditRequestArgs?>(null);
var timeline = new TimelineModel(schedule, new TimelineOptions
{
    ColourOf = e => e.ResourceId % 8,          // eight colours, --tl-step-0..7
    Now = () => DateTime.Now,                  // optional: a "now" line and today's column
    Density = TimelineDensity.Default,         // Compact, Default, Comfortable
    DependencyMode = DependencyMode.Focus,     // Off, Focus, All
    CanEdit = r => r.Kind != EditKind.Delete,  // asked before each edit the user makes
    OnContextMenu = a => menu.Value = a,       // draw your own menu at a.ClientX, a.ClientY
    OnEditRequest = a => editing.Value = a,    // and your own editor beside the bar
});
// In a component: new TimelineView(timeline).Render(). For a toolbar: timeline.ZoomTo(0),
// timeline.GoToToday(), timeline.Undo(), timeline.Level(), timeline.DependencyMode.Value,
// timeline.SetDensity(...), timeline.ReadOnly.Value, timeline.Selected, timeline.LastAction...

// Edits from your own code (a menu, a form) are undoable and animated like a drag:
timeline.Move(paint.Id, notBefore: projectStart.AddDays(2), resourceId: early.Id);
timeline.SetWork(cut.Id, TimeSpan.FromHours(8));
timeline.SetStart(cut.Id, projectStart.AddHours(2));   // keeps the end
int? id = timeline.Create(crew.Id, projectStart.AddDays(3), TimeSpan.FromHours(4), "Inspect");
timeline.Rename(paint.Id, "Paint, first coat");
timeline.Delete(id!.Value);       // undo brings it back with the same id
timeline.GoTo(projectStart.AddDays(7));
timeline.FindNext("Paint");      // scroll to, select and pulse the next match
timeline.Reveal(cut.Id);         // the same for an id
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
2. **Publish the packages.** `NetWasmScheduler.Engine` and `NetWasmScheduler.Timeline` are ready for
   nuget.org: pushing a tag that matches `<Version>` in `Directory.Build.props` (`v` and the version, such as `v1.2.0`) runs
   `.github/workflows/publish.yml`. The first release is the owner's call.
3. **More dependency types** (start-to-start, finish-to-finish), and **constraints** other than
   "not before" (must finish by).
4. **Levelling options:** priorities, and levelling only a selection or a date range.
5. **Editing dependencies** in the timeline (drawing and removing links). The engine has
   `RemoveDependency`; it needs undo and a gesture.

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

## In the family

The [BlaizioNw website](https://james-j-li.github.io/blaizio-netwasm/scheduler) shows this timeline
live in its theme, from a submodule that always points at this repository's latest commit. CI here
builds that site against every change (`family` in `.github/workflows/ci.yml`), so a change that
would break it fails here first; after a push, blaizio-netwasm moves its submodule and redeploys
(`.github/workflows/scheduler-sync.yml` there). Both must use the same .NET SDK, NetWasm.Sdk and
NetWasm.UI versions: upgrade them in both repositories together.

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
- adding, removing and renaming events, with undo and redo back to the exact schedule;
- lanes, conflicts and the tracked critical path after 300 random adds and removes, against a full pass;
- moving a start while keeping the end;
- the tracked critical path, against a full pass after each of 300 random edits on mixed calendars;
- undo and redo of 150 random edits (moves, resizes, adds, removes, renames), back to the exact original;
- levelling: no overlap left, no dependency broken, one undo;
- a 20,000-event run.

## Special thanks

- **[NetWasm.UI](https://github.com/matengo/NetWasm.UI)**, by its creator
  [matengo](https://github.com/matengo). The timeline runs on it: the reactive model, the rendering
  and the C#-to-WebAssembly toolchain are theirs.

The scheduler's design is original: no code, API or styling is taken from any commercial scheduler.

## Licence

[MIT](LICENSE).
