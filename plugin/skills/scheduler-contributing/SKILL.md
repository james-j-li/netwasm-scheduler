---
name: scheduler-contributing
description: Change the netwasm-scheduler repository itself - the engine, the timeline component, the feature demos, the site or the server sample - with the tests, benchmark and performance rules it depends on. Use when working inside netwasm-scheduler rather than in an app that uses it.
---

# Contributing to netwasm-scheduler

## Layout

| Path | What |
|---|---|
| `src/Scheduling.Engine` | The engine: `Schedule`, `WorkCalendar`, `EditHistory` (with `Batch`), `ChangeSet` (the change log raised by `Schedule.Changed`), `Model.cs`, `DemoProject` (deterministic generated projects). netstandard2.1, no dependencies: keep it that way, it also runs on servers. |
| `src/Scheduling.Timeline` | `TimelineModel` (C#: window, geometry, edits) split in partial files: `TimelineModel.cs`, `.Links.cs` (link handle, keyboard linking, line hit-testing), `.Ranges.cs` (time ranges), `.Selection.cs` (multi-select, group moves, clipboard, progress, milestones, `Edit`), `.Rows.cs` (the row view), `.Grid.cs`, `.Zoom.cs` (the continuous scale, presets, header units, snap), `.Minimap.cs` (density, the strip), `.Summary.cs` (the summary row, histograms); `TimeText.cs` (every number and date the timeline writes or reads: use it, never format strings or `double.Parse`); `TimelineTypes.cs` (`TimeRange`, `RangeTone`, `RangeBand`, `BarContent`, `DependencyRequestArgs`); `TimelineView` (rendering), `timeline.mjs` (per-frame JS: drags, the link guide, the selection band, the progress grip, pinch), `wwwroot/scheduler-timeline.css`. |
| `src/Scheduling.Sources` | 0.7.0 part 2: `SourceLoader` (lazy loading by the time on screen, a slice a frame), `EventSource`/`FunctionSource`/`JsonFeedSource`/`IcsFeedSource`, `ExternalDrag` (items from a list, bars between timelines) with `sources.mjs` and `external.mjs`. |
| `src/Scheduling.Ics` | 0.7.0 part 2: `Ics` (namespace `Scheduling`: inside a `Scheduling.*` namespace `Ics` would be a namespace) with `IcsReader.cs` (its own VTIMEZONE rules: `TimeZoneInfo.CreateCustomTimeZone` throws in NetWasm and any `TimeZoneInfo` use costs about 30 KB) and `IcsWriter.cs`. netstandard2.1, no dependencies. ASCII-only string helpers: culture-aware ones pull in Unicode tables. |
| `src/Scheduling.Export` | 0.7.0 part 2: `TimelineExport` (`Csv.cs`, `Chart.cs`: the chart as drawing operations in integer CSS pixels with token colour names, `Print.cs`, `TimelineExport.cs`), `ExportJs.cs` and `export.mjs` (canvas, tiles, the print root and `@media print`). The picture's header uses `TimelineModel.TicksBetween`, not a second set of tick rules. |
| `src/Scheduling.Recurrence` | 0.7.0 part 3: `RecurrenceRule`, `RecurringSeries`, `SeriesSet` (occurrences held near the screen, `OnRecurringEdit`). netstandard2.1, needs only the engine. `Scheduling.Ics` references it for repeats; `SeriesTimeline` lives in `Scheduling.Sources`. |
| `src/Scheduling.TimeZones` | 0.7.0 part 3: `TimeZones.Find` (`TimeZoneInfo` where the runtime has zone data; the browser download has none, so `zones.mjs` asks `Intl.DateTimeFormat` for a year of offsets at a time). The engine has only `TimeZoneRules`; never use `TimeZoneInfo` in the engine or the timeline (about 30 KB). |
| `src/Scheduling.Locales` | 0.7.0 part 3: `TimelineLocales`, one internal class per language (so an app carries only the ones it names), each a raw-string block of words split at runtime (cheaper than an array initializer). |
| `src/Scheduling.Calendar` | 0.8.0: the calendar on a `TimelineModel` (`CalendarModel` in partial files: `.Layout.cs` week and day, `.Month.cs`, `.Edit.cs` the commands and edits through the timeline's internal routes, `.Keys.cs`, part 2 `.List.cs`, `.Year.cs` (built only from a `YearScale`, so an app without a year carries none of it), `.Resources.cs`, `.Sync.cs`, `.Across.cs` (drags to and from a timeline)), `CalendarView*.cs`, `calendar.mjs` (per-frame work; a surface for `external.mjs`), `wwwroot/scheduler-calendar.css`. Its words are `CalendarText`, appended after the timeline's in each language. `CalendarPrint` lives in `Scheduling.Export`. |
| `bench/calendar.mjs` | 0.8.0: the calendar's benchmark on the gallery's `?bench=calendar` page: a month of 20,000 events, a week of 2,000, part 2's list of 20,000, year of 20,000 and day of 40 resource columns over 2,000, each gesture's frames (0 over 33 ms locally; CI runs it with `FRAMES=warn`, which still asserts every gesture's outcome) and on a Pixel 7 by touch. |
| `src/Scheduling.Assistant` | 0.9.0: `ScheduleAssistant` in partial files (`.Queries.cs` the seven questions, `.Propose.cs` proposals worked out on `Schedule.Copy()` and applied through the timeline's internal edit routes as one undo, `.Explain.cs`), `Queries.cs` (query and result types), `Proposal.cs`, `ProposalPreview.cs` (ghosts on a timeline or a calendar, `assistant.mjs` draws them), `ChangeJournal.cs` (what changed, from `Schedule.Changed`), `ScheduleTools.cs` and `.Run.cs` (19 tools: each a name, a description, parameters and a sample; the schema is generated from the parameters, so a tool cannot drift from its schema), `Json.cs` and `ToolJson.cs` (its own small JSON reader and writer: `System.Text.Json` cost too much download), `QuickAsk.cs` (a rule-based reader of short English questions), `AssistantText.cs` (76 words after the calendar's). 0.9.1: the async proposals are iterators of progress (`FitSteps`, `ResolveSteps`, `WorkSteps`, over the engine's internal `Schedule.Steps.cs`: `CopySteps`, `ScheduleAllSteps`, `LevelSteps`, which keep in step with the one-piece passes, tests compare them), drained in one go by the sync forms and a slice of about 8 ms an animation frame by `Sliced` (`assistant.mjs`'s `nextFrame`); no threads. No model, no network, no key: keep it so. |
| `src/Scheduling.MySchedule` | 0.9.0: `MyScheduleModel` (a sorted index of one person's events rebuilt on `Schedule.Changed`, with the longest span so `FirstFrom` is a binary search; today, week, month, changed-since through `IMyScheduleCache`, actions through hooks; progress through the timeline's internal `SetPercentDoneByUser`, so flags and `CanEdit` apply), `MyScheduleView` (tabs, cards, sheets; a `CalendarView` of its own `CalendarModel` for the day and three-day grids), `MyJs.cs` and `myschedule.mjs` (the minute timer that pauses while the page is hidden, swipes on `[data-my-swipe]`, `localStorage`), `wwwroot/scheduler-my.css` (`--my-*` tokens over `--tl-*`; tabs at the bottom under 560 px), `MyText.cs` (59 words after the assistant's). |
| `bench/assistant.mjs` | 0.9.0: on the gallery's `?bench=assistant` page, the eight questions on 20,000 events (best of several runs, under 16 ms each), a levelling proposal over about 450 events previewed, accepted and undone (frames over 33 ms, exact counts; 0.9.1: through `ProposeLevelAsync`, with `#propose-level-sync` for the one-piece form), the same by touch on a Pixel 7; and on `?bench=my&events=5000` My schedule by touch on a Pixel 7: the agenda scrolled with swipes, the week strip swiped eight weeks on and four back with its load dots. `FRAMES=warn` (CI) reports the frame counts without failing; outcomes are always asserted. |
| `src/Scheduling.Demos` | The feature demos: `DemoCatalog` (`All`, `Groups`, `Find`), `FeatureDemo`, `DemoStep`, `DemoContext`, `DemoInstance`, the host-neutral controls (`DemoControls.cs`), `DemoProbe` (counts what the user did, for the steps), and `Demos/*.cs`, one file per group. `DemoSnippets.targets` cuts each demo's code from its `// <snippet id>` block at build time. No page and no styles: the site and BlaizioNw each draw them. |
| `src/Scheduling.Web` | The performance demo at `/` (`?resources=` and `?events=` size it). It does not reference `Scheduling.Demos`; its `index.html` sends an old `?demo=<id>` link on to `demos/`. |
| `src/Scheduling.Gallery` | The feature demo gallery, its own app, published at `/demos/` of the Pages site (`?demo=<id>`): `Gallery.cs`, `GalleryJs.cs`/`gallery.interop.mjs`, `wwwroot/app.css`. `<base href="./" />`, so it works from any folder. |
| `samples/Scheduling.Server` | Minimal API: `POST /schedule`; 0.7.0 part 2: `GET /events`, `GET /resources`, `POST /events/save` (`FeedStore.cs`). 0.9.3: `RequestLimits` (in `ProjectScheduler.cs`, which the gallery compiles too: loops, no LINQ) checks a request before anything is built; bad input is a 400 with its reason, never a 500 (`BadInputTests`). |
| `samples/Scheduling.Ssr` | 0.10.0: the timeline and a week calendar rendered per request on ASP.NET Core (NwUi.Server, `MapNetWasmUI<AppRoot>()`) and hydrated: `Ssr.Shared` (net10.0: the page, `TeamSchedule` as text through a keyed `Resource`), `Ssr.Client` (net10.0-netwasm), `Ssr.Server` (`TeamStore`, `/api/team`, `/csr` the client-only shell). `smoke.mjs` runs in CI; `bench/ssr.mjs` (render time) and `bench/firstpaint.mjs` (server against client) measure it. See `docs/server-rendering.md`. |
| `tests/Scheduling.Engine.Tests`, `tests/Scheduling.Server.Tests`, `tests/Scheduling.Demos.Tests` | xunit. The demo tests compile the timeline, sources, export and demo sources for plain net10.0 with stubs for their `[JSImport]` classes (`TimelineJsStub.cs`, `SourcesJsStub.cs`, `ExportJsStub.cs`: keep each in step with the real one), and build every demo. |
| `bench/timeline.mjs` | Playwright benchmark with 150 correctness checks (0.7.0 part 3: `?bench=repeats` five years of 200 never-ending series and the recurring chooser by touch, `?bench=timeline&zone=Europe/Stockholm` a scroll and drags across the 23-hour day, `?bench=timeline&locale=ar` right to left by mouse and on a Pixel 7; 0.7.0: the callbacks and the folded axis on the gallery's bench pages; part 2: lazy loading through a year of 100,000 events (cap, no overlapping request, 0 frames over 33 ms) and external drags over 20,000 events, by mouse and on a Pixel 7 by touch; navigation since 0.5: header units at ten scales, presets, Fit, snap, a drag between presets, a zoom sweep with 0 frames over 33 ms, the minimap frame (drag, edge, click, keys), the summary row against a count of bars, histogram toggle/H/over-capacity, the Load sort, the pane edge half way down, the download budget (992 KB); 0.6: a right-click straight after load, the canvases repainting on a theme change, `OnRowContextMenu`, links dragged to each half of a bar (SS, FS, FF, SF), an Alt-drag pin and its undo, a drop at 100,000 events with every rule in play (`?rules=1`: link types, constraints, deadlines, pins, ALAP, and since 0.6 part 2 second resources, effort-driven events, splits and buffers) under 16 ms to the next frame; bars on second resources, split parts and buffer tails drawn, a part dragged alone and a second resource's bar dragged, 0 frames over 33 ms; drops, undo, Level, keyboard, find, hover card, wheel zoom, reduced motion, Focus and All dependency lines, create by drag, F2 rename, Delete and undo to the same id, left-edge resize, read-only, the `CanEdit` veto, the context-menu hook, the editor hook, density; link by dragging the handle, the loop refusal, line select + Delete + undo, the progress grip and `.`, milestone create and move, the rubber band, group move = one undo, copy/paste keeping links, `Edit` = one undo, ranges and their toggle, pinch, `SelectMany`, `BarContent`), and a "rich" run (`?ranges=200&select=500&content=1`) that scrolls and drags with 200 time ranges, a 500-event selection and `BarContent`, and drags the whole selection. It waits for animations to finish before reading positions (`settle()`), and for Find's smooth scroll to end (`arm()` before Enter, `scrolled()` after). Save each release's run in `bench/results/`. |
| `bench/demos.mjs` | The feature demo check (Playwright, not timed, runs in CI) against the gallery app, served at `/demos/` beside the performance demo: a card and a rail entry per demo, each page without errors and with its bars, controls and code, one step per group (and one per newer demo) played until it ticks, Reset, Next/rail/Back without a reload, the gallery's size budget, the links between the two apps and the old `/?demo=` redirect. `node bench/demos.mjs artifacts/gallery [screenshot-dir] [artifacts/web]` (`DARK=1` for dark screenshots). `PHONE=1` runs the phone pass instead (0.6.1, in CI too): an iPhone 13 and a Pixel 7 from Playwright's `devices`, touch only through CDP `Input.dispatchTouchEvent`: every demo without errors, without sideways scroll and with its timeline on screen, then one step per group played with a finger (`PHONE=steps`: the steps only). |
| `bench/screenshots.mjs` | Retakes `docs/*.png` (1440x860, deviceScaleFactor 2): `OUT=docs node bench/screenshots.mjs artifacts/web`. |
| `plugin/` | This Claude Code plugin. |

## Verify

```sh
dotnet build NetWasmScheduler.slnx
dotnet test tests/Scheduling.Engine.Tests
dotnet test tests/Scheduling.Server.Tests
dotnet test tests/Scheduling.Demos.Tests
dotnet publish src/Scheduling.Web -c Release -o artifacts/web
dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
node bench/timeline.mjs artifacts/web 1000 20     # needs playwright; run before and after UI changes
SECTION=repeats node bench/timeline.mjs artifacts/web   # 0.9.1: one section alone: main, callbacks, hidden, sources, drag, repeats, zones, rtl
TRACE=1 node bench/sections.mjs artifacts/web artifacts/gallery 3 repeats   # a section repeated, with a trace of what its late frames did
# (0.7.0: it also opens the gallery, artifacts/gallery by default, at ?bench=callbacks and ?bench=timeline&hidden=1;
#  part 2 ?bench=sources and ?bench=drag; part 3 ?bench=repeats, ?bench=timeline&zone=Europe/Stockholm and &locale=ar)
node bench/demos.mjs artifacts/gallery /tmp/shots artifacts/web   # every feature demo; look at the screenshots
node bench/assistant.mjs artifacts/gallery                         # 0.9.0: the assistant's queries and proposals, My schedule by touch
PHONE=1 node bench/demos.mjs artifacts/gallery /tmp/shots-phone    # the same at phone size, by touch
```
CI runs the build, the three test projects, the publish, `bench/demos.mjs` (desktop, then `PHONE=1`) and, since 0.9.0,
`bench/assistant.mjs` with `FRAMES=warn` (outcomes asserted, frame counts only reported) on every push. It
does not run the benchmark (frame times on a shared runner measure the runner), so run it locally for any change
to the timeline and paste the before/after numbers in the PR. Compare runs on one machine only.

## A feature is not done until it has a demo

A feature is not done until it has a demo in `Scheduling.Demos`, a card in the gallery and a line in
`bench/demos.mjs`, and a demo is not done until it passes at phone size by touch (`PHONE=1 node bench/demos.mjs`):
no sideways scroll at 360 px, its timeline on screen, and each step doable with a finger. To add one:

1. In the group's file in `src/Scheduling.Demos/Demos/` (or a new group: a constant and a file in
   `DemoCatalog`), add `new("my-feature", DemoCatalog.Group, "Title", "One-sentence summary.", Build,
   new DemoStep("Do this", (m, p) => ...) { Touch = "Do this with a finger" }, ...)`: a kebab-case id, at most
   three steps. `Touch` is the step's wording on a touch screen (tap, hold, drag a handle); set it whenever the
   desktop text names a mouse gesture, a hover or a key. Where a key is truly needed, add a button
   (`Kit.Key(m, "Delete selected", "Delete")` sends the key's command, so the edit and its undo are the same);
   where a modifier is needed, `Kit.Touch(m, label, TouchActions.X)` or a long-press menu from `Kit.ActionsMenu`. A step reads
   the model (`m`) or the probe (`p`: `EventsAdded`, `LinksAdded`, `Moved`, `Undos`, `Refused`,
   `Tried(kind)`, `Mark(name)`/`Count(name)` for a control of your own...) and must be false when
   the demo starts.
2. `Build(DemoContext ctx)` makes a small schedule with realistic names (one to eight rows, bars of
   ten working hours or more so their names show at 6 px an hour), starts at `ctx.Now` (next Monday
   08:00), and makes the model with `ctx.Model(schedule, options)` (never `new TimelineModel`: the
   host's options and the probe go in there). Return a `DemoInstance` with `Controls`
   (`DemoToggle`, `DemoChoice`, `DemoAction`, `DemoText`, `DemoSlider`, `DemoLink`, and since 0.7.0 part 2 `DemoFile`
   and `DemoDownload`), `Notes`, and if needed `Log`, `Popup`, `Css` (selectors start with `[data-demo-box]`),
   `Preview` (draws into the host's `#demo-preview` box), a second timeline (`Second`, `Titles`) or a drag list (`Items`, `ItemsTitle`).
3. Put the code a reader should copy between `// <snippet my-feature>` and `// </snippet>`; end a
   line with `// snippet-hide` to leave it out, or write `// snippet-show: code` to show code that
   does not run. `ctx.Now` reads as `start`, `ctx.Model(` as `new TimelineModel(`.
4. Run `dotnet test tests/Scheduling.Demos.Tests` (it builds every demo and checks its snippet,
   its steps and that its rows fit), add a line to `bench/demos.mjs` when the feature has a gesture
   or a control worth playing (and to its phone pass, played by touch, when it is a new group or a new gesture),
   add it to the README's demo table, publish, and look at its screenshot from `bench/demos.mjs`, in light and dark,
   and from the phone pass.

**Any weekday, any hour.** The demos open around `ctx.Today`, so a check that looks an event up by a name that exists on
one weekday only, or assumes a column is a working day or has free room, passes on some days and fails on others (two
0.8.0 part 1 checks passed only on a Wednesday). Derive what a check plays from the page (the first open bar or block on
screen, a row found by its name, a free cell measured), and prove a new check by running it with the browser's clock fixed
(`page.clock.setFixedTime(...)` before the page loads) to a Saturday, a Sunday and a Monday.

Only a Timeline or Engine API that a demo proves necessary should be added for it, and small.

The benchmark's own pages for features the performance demo must not carry live in the gallery
(`src/Scheduling.Gallery/BenchPage.cs`): `?bench=callbacks` sets every callback and logs each call to
`window.__hooks` (Touch marked " touch"); `?bench=timeline` is the plain timeline, `&hidden=1` folds it (weekends
hidden, 7-19, a valid range); `?bench=sources` lazy-loads 100,000 events over a year; `?bench=drag` has a list of 60
items beside a 1,000-row timeline for external drags. Add a page there rather than options to `src/Scheduling.Web`, whose download must not
grow for them. Every new callback argument says whether a finger did it (`Touch`).

New features that a timeline may not use go in their own assembly (`Scheduling.Sources`, `Scheduling.Ics`,
`Scheduling.Export`), with only small hooks in the timeline, so the performance demo does not grow. Check a size change
by type: publish with `-p:NetWasmDebugInfo=true` before and after and compare the function sizes by name; look for a cut
(a second copy of something the timeline has, a generic instantiation, a culture-aware string call, a floating-point
parser where integers do) before raising a budget, and raise it only to the measured size plus 1%.

## Engine rules

- Edits are incremental. A new edit type must reschedule only the event and what depends on it,
  keep `ConflictCount`, lanes, `LayoutVersion` and (while `TrackCriticalPath` is on) the critical
  flags current, and return the ids it changed.
- Every edit a user can make goes through `EditHistory` too, which records **inputs** (resource,
  work, NotBefore, name, progress, lags, the dependencies of a removed event), not results. Several
  edits that are one user action go in `history.Batch(label)` (one undo step, one `ChangeSet`).
- Every edit opens and closes a change (`BeginChanges`/`EndChanges`) and reports what it touched to
  the `ChangeTracker` (`TouchEvent`, dependencies), so `Schedule.Changed` stays exact; the replay
  test checks it. Keep it free while nobody listens.
- Milestones (zero work) take no lane time, never conflict and are skipped by levelling: a new pass
  over events must keep that.
- Ids are slot indexes and never change: a removed event keeps its slot with `IsRemoved` set, and
  every pass over `Events` (scheduling, lanes, conflicts, levelling, the critical path, project end)
  skips removed slots. Removing a predecessor must seed the critical path's late-start walk
  (`Propagate(..., lateSeeds)`), because a predecessor's slack depends on its successors.
- The existing tests check incremental results against a full `ScheduleAll()` after random edits,
  and undo of random edits back to the exact original. Add the new edit to those randomized tests
  rather than only writing an example test.
- Times are local wall-clock times; do not add time-zone conversion inside the engine.
- Window queries (`EventsInWindow`, `LoadOf`, `LoadSeries`) search a row by start from the window's start less the longest
  span outside the row's few far longer events (`Resource.Apart`, read first). `SortResource` is the one place both are
  set (0.9.4): a new path that changes a row's events must end in it. `WindowQueryTests` compare them with a full scan.

## Timeline rules (from the benchmark's findings)

- The timeline depends on NetWasm.UI and nothing else. Menus, forms and dialogs belong to the
  host, reached through hooks (`OnContextMenu`, `OnEditRequest`, `CanEdit`). The demo may have its
  own small plain menu and editor.
- Every user edit route goes through `Allowed(request, fromUi: true)` (read-only, then `CanEdit`),
  with its `EditKind` (`Link`, `Unlink`, `Progress` too). A group edit asks for each event and does
  nothing if any is refused.
- The visual design is the project's own: do not copy any commercial scheduler's look.
- Touch (0.6.1) is decided per pointer event (`e.pointerType !== "mouse"`), never per device: a laptop with a touch
  screen keeps its mouse behaviour. A finger scrolls first (`touch-action: pan-x pan-y`; once a long press holds,
  a non-passive `touchmove` handler calls `preventDefault`), a tap selects, a long press lifts or draws. A new
  gesture needs a touch route too (a handle with a 44 px hit area, a long-press menu item through `TouchActions`,
  or a button in the demo), and hover-only styles go in `@media (hover: hover)`. Hook points go through
  `ClampX`/`ClampY`. Check a change with `PHONE=1 node bench/demos.mjs` and the touch section of `bench/timeline.mjs`.

- Return the **same instance** for an unchanged bar, tick or row: `Each` rebuilds an item whose
  instance changed even under the same key. Cache by key.
- A value that changes for many items (a row's y) belongs in a `Signal` on a kept instance, never
  in the key.
- Quantize both edges of the virtual window from one index, or every chunk crossed costs two
  re-renders.
- There is no batching of signal writes: an edit that changes layout and data would draw twice.
  Have expensive readers read only the signal written last (`Revision`).
- No `color-mix()`, filters or large shadows on per-row or per-bar elements; new colours are plain
  values in tokens, with a dark value in the dark block. Integers in SVG path strings.
- Per-frame work (pointer moves, scrolling, the canvas, the hover card, the link guide, the selection
  band, the progress grip, pinch) stays in `timeline.mjs`; C# hears about a gesture once, on drop (a
  link drag asks C# once at its start for the events it may not reach).
- The scale is continuous (`Scale`, px an hour; `_pph` inside the model for geometry). Cheap readers
  read `Scale`; expensive ones read `Rendered`, whose `RenderWindow.Scale` makes them re-render once
  per zoom step. A zoom keeps bars whose only change is x or width: their `X`/`Width` are set and
  `Bar.Moved` bumped, so only the style changes. New per-bar state that depends on the scale must
  follow that path or be in the key.
- Calendar shading is a gradient in a 1 px-high tile with `background-size`; never a
  `repeating-linear-gradient` over the body (hundreds of ms a frame while zooming). While
  `.tl-zooming` is on, the shading is not drawn at all.
- Work after a change that is not needed in the same frame (the minimap's density, the summary row,
  histograms) is queued with `TimelineJs.AfterPaint(cmd)` and done once; the canvases are drawn in
  `timeline.mjs`, again on each scroll.
- Several timelines on a page (0.9.3): every timeline reports its own scroll and size from `attach` to `detach(key)`
  (`watch` in `timeline.mjs`), attached or not. A `TimelineJs` call that a model can make while another timeline is
  attached takes the model's `JsKey` first and lands on that timeline (`stateOf(key)`: the module's state when it is the
  attached one, else its own entry); only calls made inside a command from the attached timeline's own gesture
  (`AreaShow`, `LinkTargets`, `ClientPoint`) are unkeyed, each saying so. A new call follows the same rule; keep
  `TimelineJsStub.cs` in step. `bench/demos.mjs`'s `?bench=two` checks it.
- Two builds (0.10.0, `docs/server-rendering.md`): `Scheduling.Timeline`, `Scheduling.Calendar` and `Scheduling.Locales` target
  `net10.0-netwasm;net10.0`. The browser build is the one that matters for size and speed and must stay as it is: page calls
  go straight to the `[JSImport]`s, never through an interface or a delegate. The net10.0 build (a server render) compiles
  `Server/TimelineJs.cs` and `Server/CalendarJs.cs` instead, where every call does nothing: a new `[JSImport]` gets its
  twin there (and in the tests' stub). Code that takes DOM handles (`BrowserDom`, `JSObject`) goes under `#if NETWASM`. No
  mutable static in these assemblies: a per-page counter is a `RenderLocal<int[]>` in the server build (`#if !NETWASM`), a
  process-wide registry takes a lock there. Check the browser build is unchanged by comparing `Scheduling.Web.wasm` bytes.
- `TimelineViewport.Start`/`Today`/`At` (0.10.0): the first render opens on a time. The view writes `data-opening` and
  `--tl-open*`; the stylesheet translates the header and body by an offset from `100cqw`; `timeline.mjs`'s `opened()` turns
  it into `scrollLeft` in `attach` before the first report. `GoTo` to the opened time (and `GoToToday` after `Today`) is a
  no-op while the view has not moved (`_opened`). 0.10.1: `_opening` is the time, not its x: a zoom while the first render
  shows (`ApplyScale`) re-centres the window on it and `OpeningStyle` writes its x at the current scale. On a phone the
  stylesheet's first compact grid is `round(down, 34cqw, 1px)` of the box (its own container under `data-initial`), the
  model's `NarrowGridWidth`; keep the two the same. Read no signal while the model is made (a host may make one inside a
  computation: the demo's Log did, and a tracked read became an update cycle).
- `TimelineOptions.InitialViewport` (0.9.3) starts the model with a size as if reported (prerendered rows and bars). The
  model's own re-windows go through `Rewindow`; only a real report (`OnScroll`, `OnScrollMessage`) ends the initial state,
  and nothing on the clock (now line, today) is drawn before it.
- Every engine rule keeps the incremental reschedule: `tests/Scheduling.Engine.Tests/RulesTests.cs`
  replays 300 random edits per rule against a full reschedule and undoes 150 back to the exact
  original (`RULES_RUNS=200` soaks 200 projects per rule). A new rule gets its own entry there (0.6
  part 2: calendars, assignments, splits, buffers, levelling).
- Placement uses an event's span (its duration plus its pauses), not its work; `IsMilestone` is still
  `Work == 0`. An event is on every row it is assigned to (`_byResource`), with a lane and a conflict per row
  (`LaneOn`, `ConflictOn`); overlaps add up units over busy pieces (parts, buffers on the ends).
- Optional features that a host may not use are pay-for-play: the conflict prompts are a nested class built only
  from `TimelineOptions.OnConflict`'s setter, so an app that never sets it carries none of their code (about
  30 KB). Do the same for a big optional feature. 0.7.0 uses three such seams, each a factory field on
  `TimelineOptions` set only by the setters that need it: `Hooks` (`TimelineModel.NewHooks`, the callbacks; the
  model calls `IHostHooks` with plain numbers), `Rules` (`NewRules`: a base `EditRules` whose virtuals answer "open",
  overridden by `RuleChecks`; the engine can also ask for it through `IRulesWatcher` when code calls
  `SetEditFlags`/`SetConstrainTo`), and `Limits` (`NewLimits`: abstract `AxisLimits`, sealed `RangeLimits`; `_limits`
  is null when nothing is set, `_fold` only when the axis folds). The compiler drops a virtual's override when its
  type is never made, so put whole behaviours behind a virtual on such a class, not `if (feature)` branches in the
  model: a branch keeps its code in every app. Undo steps that apply themselves go through a virtual
  `Edit.ApplyTo` for the same reason.
- A folded axis (hidden days, visible hours) maps time to x only through `X(t)` and `TimeAt(x)` (O(1), week
  tables, no allocation); `timeline.mjs` mirrors it in `msAt(x, pph)` from `data-fold` ("dow,mask,from,to") and
  clamps the scroll to `data-valid`. Never compute `origin + x / pph` directly, in C# or JS.
- An edit and the host's fix for it are one undo step: `EditHistory.JoinLast(2, label)` after checking
  `History.Recorded` rose (it keeps counting at the undo limit, where `UndoCount` does not).
- Size: no string interpolation with a number in it, no `string.Create` with a culture, no `ToString(CultureInfo)` and no
  `string.Join` over numbers (each brings the formatting handler and culture lookups: 0.9.4 took 11.7 KB out); concatenate
  with `TimeText.Int`. No format strings (`ToString("0.##")`, `{x:N0}`, `"yyyy-MM-dd"`), no `double.Parse`, no
  `DateTime.Now` (`TimelineModel.LocalNow`), no `Math.Clamp` on doubles, no `Math.Round(x, digits)` (about
  13 KB), no `Array.Sort` with a lambda in a hot path (write an insertion sort): each brings tens of KB of
  BCL code into the download. Use `TimeText`. Check the size with
  `dotnet publish ... -p:NetWasmDebugInfo=true` and a look at the name section.
- Bars are found again by id in their row (`Row.Bars`) and reused while x, y, width, classes, name,
  progress, label room, `BarContent`, marks (`Bar.Marks`, 0.6: pin, constraint, deadline) and the shape
  (`Bar.Shape`: parts, buffers, units; its style strings are made in the model) are equal;
  a mark's place is a percentage of the bar so that a zoom does not rebuild it; build the key only for a changed bar. Anything new
  a bar shows must be compared there and be in its key. 0.9.4: the classes and the shape are taken from the kept bar while
  their inputs are equal (`Bar.Look`, a bit for each class; the rules' and `BarContent`'s classes; buffers, parts, units): a new
  class needs its bit there, or a kept bar keeps its old classes.
- Animations that replay when an element is rebuilt (`.bar.selected.primary`) must not apply to
  groups of hundreds.
- The viewport has `overflow-anchor: none`: the timeline sets its own scroll.
- Motion never delays the result: C# renders it, then `timeline.mjs` animates from the old places
  (FLIP), with transforms and opacity. An edit made in C# calls `BeginEdit()` before the engine and
  goes through `AfterEdit` after it, which is what animates it. Honour `still()`.

## Words, zones and direction (0.7.0 part 3)

- No English literal in the timeline: every word goes through `TimelineText` and the model's `T(text)`, `F(text, a, b,
  c, d)` (placeholders `{0}`..`{3}`, a hand-written filler: no `string.Format`, no interpolation in the performance
  demo) or `Word(text)` in the view (reactive). A new word is appended at the end of `TimelineText` (the JS words
  `DragNotBefore`..`MinimapLabel` keep their order: `timeline.mjs` reads them by index from `data-loc`), added to
  English and to all ten languages; `LocaleTests` fail on a missing word, a placeholder that does not match, or English
  left in another language.
- A word with a number has its forms separated by `|` in its language's `PluralRule` order ("{0} row|{0} rows") and goes
  through `P(text, count, a, b)` (the model) or `locale.Plural(count, word)`; `F` and `Fill` take the last form. Only a
  locale whose rule is not one-and-other makes a `Chooser`, so an app in English carries none of the other rules.
  `LocaleTests` check each language's count words on 0, 1, 2, 5, 11, 21 and 101 and the number of forms (0.9.1).
- `data-loc` on the viewport carries `zone|head|dir|lang|clock|` and the JS words; `timeline.mjs` and the CSS read it.
  `export.mjs` reads nothing there since 0.9.1: `TimelineExport` passes the direction and words from the model, which a
  `SetLocale` changes at once (the page's attribute catches up only when the view next runs).
  Right to left mirrors the viewport (`scaleX(-1)`) and turns text back; pointer handlers go through `W()` in
  `timeline.mjs`, which mirrors coordinates and boxes back, and arrow keys through `sideKey`. A new element with text
  in the viewport must be added to the CSS's un-mirror list.
- With no locale, zone or direction set nothing may change: the default `TimeKind.Local` path converts nothing.
- A calendar with a zone counts work in real time inside its wall-clock stretches (`WorkCalendar.Zoned*`); the
  zone tests make random edits across the changes in Stockholm, New York and Sydney.

## Known next steps (README "Next")

Publishing packages (the owner's decision); dragging constraint and
deadline marks (the Weeks canvas draws only a dot, a start edge and an end edge for them); levelling a backward
project; ranges drawn by the user and ranges
the engine schedules around; group roll-ups (a summary bar and a histogram per group); the critical
path and the selection on the minimap; server rendering of My schedule, the assistant's queries and zones (they stay
browser-only in 0.10.0); size (919 KB after 0.10.1, 940,761 bytes against 927 KB: 97 bytes for a zoom before mount keeping the opening; 919 KB after 0.10.0, 940,664 bytes against 927 KB: 815 bytes for opening on a time, none for the server build; 918 KB after 0.9.4, 939,849 bytes against 927 KB: the English words as UTF-8, no interpolation handler, a calendar's zone code reached through `TimeZoneRules`; 986 KB after 0.9.1, 1,009,987 bytes against 992 KB, 124 bytes over 0.9.0 for the count words' plural forms; the gallery 4,491,512 bytes against 4,430 KB with 121 demos, the slicing iterators about 78 KB of the 119 KB added; 986 KB after 0.9.0, 1,009,863 bytes against 992 KB, unchanged: the assistant and My schedule are separate assemblies; the gallery 4,369,483 bytes against 4,310 KB with 120 demos; 986 KB after 0.8.0 part 2, 1,009,863 bytes against 992 KB, the gallery 3,336,896 bytes against 3,292 KB; 986 KB after 0.7.0 part 3, 1,009,831 bytes; the gallery 2,722,090 bytes against 2,680 KB; 997 KB after 0.7.0 part 2 (1,021,609 bytes, budget 1,021,952: the data
assemblies are separate and the timeline keeps only tiny hooks for them); the gallery is 2,098 KB after 0.7.0 part 2,
budget 2,117 KB; 991 KB in 0.6.1, 978 KB in 0.6.0, 889 KB in 0.5.0; the feature demos are a
separate app, `src/Scheduling.Gallery`, 1,715 KB, with its own budget in `bench/demos.mjs` (1,727 KB; raise a budget
only to the measured size plus about 1%); delegates behind
lambdas are about 60 KB and generic collections about 40 KB; `bench/timeline.mjs` fails above 998 KB, and the
performance demo must stay under 1,000 KB: `RunTouchAction` alone is about 5 KB, so the demo calls the plain API).

Rows are a view (0.5): every y <-> resource mapping goes through the row list in
`TimelineModel.Rows.cs` (`RowOf`, `ResourceAt`, `ResourceSteps`, `PositionOf`). A new feature that
turns a position into a resource, or moves "one row down", must use them, never resource ids as
row numbers. The demo's default view has four columns; the bench's main runs use `?grid=0`.

## Using it from blaizio-netwasm

The Blaizio site has this repository as a submodule (`external/netwasm-scheduler`) and the two
are kept in step:
- CI's `family` job builds the Blaizio site against every change here, so a change that breaks it
  fails in this repository's CI.
- After a push to the default branch, blaizio-netwasm's `scheduler-sync` workflow moves its
  submodule to it and redeploys the site (at once if `FAMILY_SYNC_TOKEN` is set here, else within
  six hours).
- The .NET SDK (`global.json`), NetWasm.Sdk and the `NwUi.Browser` range must be the same in both;
  `node tools/scheduler-sync.mjs check` in blaizio-netwasm says which differ. Upgrade them in both
  repositories together.
