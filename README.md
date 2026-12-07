# NetWasm Scheduler (spike)

Can a resource scheduler in the class of the commercial JavaScript schedulers be built in C#, with
the scheduling engine shared between the browser and the server? This spike answers the two
questions that decide it, with numbers: **is the engine fast enough**, and **can a NetWasm.UI
timeline stay smooth at tens of thousands of events**.

**Live demo: https://james-j-li.github.io/netwasm-scheduler/** (20,000 events; try
`?resources=5000&events=20` for 100,000). Published by `.github/workflows/pages.yml` on every push.

![The timeline at Days zoom](docs/timeline-days.png)

## Verdict

**Yes, at 20,000 events and at 100,000.** Generated, scheduled and on screen in about a fifth of a
second (a third at 100,000); scrolling holds 60 fps at the working zoom levels; a drag never drops a
frame and a drop is on screen within the next frame. The whole app is **525 KB of WebAssembly**.

Two things are not there yet, both known and both fixable (see [Next](#next)): the critical path is
recomputed in full after every drop (25 ms at 20,000 events, 160 ms at 100,000), and the zoomed-out
view, with about 1,300 bars on screen, drops a few frames while scrolling.

## What is in it

| | |
|---|---|
| `src/Scheduling.Engine` | The engine. netstandard2.1, no UI, no dependencies, so the same assembly runs in the browser and on any .NET server. A working-time calendar (days, hours, holidays), finish-to-start dependencies with lag, as-soon-as-possible scheduling, incremental rescheduling after a move or a resize, overlap detection per resource, and the critical path. |
| `src/Scheduling.Web` | The timeline, in NetWasm.UI: resources as rows, time across, three zoom levels, virtualized on both axes, bars you drag in time, across resources, or by their right edge. |
| `tests/Scheduling.Engine.Tests` | 22 tests: calendar arithmetic, propagation, conflicts, critical path, cycles, the window query against a full scan, an incremental move against a full reschedule, and a 20,000-event run. |
| `bench/timeline.mjs` | The browser benchmark (Playwright), with three correctness checks so it cannot measure a broken page. |

### How the timeline divides the work

- **C# owns the data and decides what is on screen.** It renders a window of rows and pixels that
  moves in chunks (16 rows, 600 px) with a chunk of margin, so most scroll events cost one comparison
  and no DOM work. Rows, nights and weekends are CSS gradients, not elements.
- **JavaScript (`timeline.mjs`, ~150 lines) does only what runs every frame:** it reports the scroll
  position, and while you drag it moves the bar with a CSS transform. C# hears about the gesture once,
  on drop, reschedules the event and everything after it, and re-renders only the bars that changed.

## Results

Headless Chromium on a 4-core 2.1 GHz Xeon container (no GPU), Release build. Raw output:
[`bench/results/`](bench/results). A laptop with a GPU will do better; compare runs on one machine.

| | 20,000 events, 1,000 resources | 100,000 events, 5,000 resources |
|---|---|---|
| WebAssembly download | 525 KB | 525 KB |
| Generate + schedule the project, in the browser | 38 ms | 147 ms |
| First bars on screen (from navigation) | 203 ms | 323 ms |
| Scroll, Days zoom: frames over 33 ms | 0 of 239 | 0 of 239 |
| Scroll, Hours zoom: frames over 33 ms | 0 of 239 | 0 of 239 |
| Scroll, Weeks zoom (~1,300 bars on screen) | 5 of 239 | 9 of 239 |
| Dragging: frames over 33 ms | 0 | 0 |
| A drop: engine + re-render | 0.5 + 1.3 ms | 1.9 + 1.6 ms |
| A drop, until the next frame is painted | 13 ms | 13 ms |
| Critical path, full pass | 30 ms | 121 ms |
| A drop with the critical path shown | 27 ms | 164 ms |

Native .NET, for comparison (the 20,000-event test): schedule all 9 ms, critical path 33 ms, a move
with its propagation about 0.3 ms. The WebAssembly build is within a small factor of native.

## What the spike found

1. **NetWasm.UI's `Each` re-renders an item whose instance changed, even under the same key and with
   equal values.** Building fresh `record`s on every recompute (the natural way to write it) rebuilt
   every bar on every scroll chunk: 1,100 elements per chunk, 49 janky frames out of 240. Handing back
   the same instance while nothing about it changed (`TimelineModel` caches bars and ticks by key)
   brought that to 5, and a drop's re-render from 8.5 ms to 1.3 ms. Worth raising with NetWasm.UI,
   or documenting in any component that renders lists.
2. **A sticky element cannot leave its grid cell.** The resource names were sticky items of a CSS grid
   and scrolled away as soon as you scrolled right; the layout is two flex rows now, and the benchmark
   checks for it.
3. **Quantize both edges of a virtual window from one index.** Computing each edge on its own made
   two re-renders per chunk crossed instead of one.

## Next

In the order I would do them:

1. **Incremental critical path:** recompute slack only upstream of what changed, instead of a full
   backward pass per drop (the one number above that you can feel).
2. **Stacking:** overlapping events on one resource are drawn on top of each other and marked with a
   red edge; give them lanes and let the row grow.
3. **Dependency lines** between visible bars (SVG, only for the rendered window), and undo/redo
   (the engine's `Move` and `SetWork` already return what changed).
4. **Resource calendars and levelling** (the engine flags overlaps; it does not move work to resolve
   them), and time zones (times are wall-clock times of the place the work happens).
5. **The zoomed-out view:** draw bars on a canvas when more than ~1,000 are on screen.
6. Package the engine on NuGet and the timeline as a component (it would sit well in
   [blaizio-netwasm](https://github.com/james-j-li/blaizio-netwasm)'s family), and a server sample
   that schedules with the same engine.

## Run it

Requires .NET SDK 10.0.303 or later (pinned in `global.json`).

```sh
dotnet test tests/Scheduling.Engine.Tests
dotnet publish src/Scheduling.Web -c Release -o artifacts/web
# serve artifacts/web with any static server, then open /?resources=1000&events=20
node bench/timeline.mjs artifacts/web 1000 20      # needs the playwright package
```

`?resources=` and `?events=` (per resource) size the generated project. Drag a bar to move it (up or
down changes the resource), drag its right edge to change its work, click it for its details.

## Special thanks

- **[NetWasm.UI](https://github.com/matengo/NetWasm.UI)**, by its creator
  [matengo](https://github.com/matengo). The timeline runs on it: the reactive model, the rendering
  and the C#-to-WebAssembly toolchain are theirs. This spike only measures how far it goes.
- **[Blaizio](https://github.com/blaizio/blaizio)** and its contributors, whose component library is
  ported to NetWasm.UI in [blaizio-netwasm](https://github.com/james-j-li/blaizio-netwasm), the
  family this timeline is meant to join. No Blaizio code is in this repository.

The scheduler's design is original: no code, API or styling is taken from any commercial scheduler.
