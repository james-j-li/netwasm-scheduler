---
name: scheduler-contributing
description: Change the netwasm-scheduler repository itself - the engine, the timeline component, the demo or the server sample - with the tests, benchmark and performance rules it depends on. Use when working inside netwasm-scheduler rather than in an app that uses it.
---

# Contributing to netwasm-scheduler

## Layout

| Path | What |
|---|---|
| `src/Scheduling.Engine` | The engine: `Schedule`, `WorkCalendar`, `EditHistory`, `Model.cs`, `DemoProject` (deterministic generated projects). netstandard2.1, no dependencies: keep it that way, it also runs on servers. |
| `src/Scheduling.Timeline` | `TimelineModel` (C#: window, geometry, edits), `TimelineView` (rendering), `timeline.mjs` (per-frame JS), `wwwroot/scheduler-timeline.css`. |
| `src/Scheduling.Web` | The live demo around the component (`?resources=` and `?events=` size it). |
| `samples/Scheduling.Server` | Minimal API: `POST /schedule`. |
| `tests/Scheduling.Engine.Tests`, `tests/Scheduling.Server.Tests` | xunit. |
| `bench/timeline.mjs` | Playwright benchmark with 30 correctness checks (drops, undo, Level, keyboard, find, hover card, wheel zoom, reduced motion, Focus and All dependency lines, create by drag, F2 rename, Delete and undo to the same id, left-edge resize, read-only, the `CanEdit` veto, the context-menu hook, the editor hook, density). It waits for animations to finish before reading positions (`settle()`). |
| `plugin/` | This Claude Code plugin. |

## Verify

```sh
dotnet build NetWasmScheduler.slnx
dotnet test tests/Scheduling.Engine.Tests
dotnet test tests/Scheduling.Server.Tests
dotnet publish src/Scheduling.Web -c Release -o artifacts/web
node bench/timeline.mjs artifacts/web 1000 20     # needs playwright; run before and after UI changes
```
CI runs the build, both test projects and the publish on every push. It does not run the
benchmark (frame times on a shared runner measure the runner), so run it locally for any change
to the timeline and paste the before/after numbers in the PR. Compare runs on one machine only.

## Engine rules

- Edits are incremental. A new edit type must reschedule only the event and what depends on it,
  keep `ConflictCount`, lanes, `LayoutVersion` and (while `TrackCriticalPath` is on) the critical
  flags current, and return the ids it changed.
- Every edit a user can make goes through `EditHistory` too, which records **inputs** (resource,
  work, NotBefore, name, the dependencies of a removed event), not results.
- Ids are slot indexes and never change: a removed event keeps its slot with `IsRemoved` set, and
  every pass over `Events` (scheduling, lanes, conflicts, levelling, the critical path, project end)
  skips removed slots. Removing a predecessor must seed the critical path's late-start walk
  (`Propagate(..., lateSeeds)`), because a predecessor's slack depends on its successors.
- The existing tests check incremental results against a full `ScheduleAll()` after random edits,
  and undo of random edits back to the exact original. Add the new edit to those randomized tests
  rather than only writing an example test.
- Times are local wall-clock times; do not add time-zone conversion inside the engine.

## Timeline rules (from the benchmark's findings)

- The timeline depends on NetWasm.UI and nothing else. Menus, forms and dialogs belong to the
  host, reached through hooks (`OnContextMenu`, `OnEditRequest`, `CanEdit`). The demo may have its
  own small plain menu and editor.
- Every user edit route goes through `Allowed(request, fromUi: true)` (read-only, then `CanEdit`).
- The visual design is the project's own: do not copy any commercial scheduler's look.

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
- Per-frame work (pointer moves, scrolling, the canvas, the hover card) stays in `timeline.mjs`; C#
  hears about a gesture once, on drop.
- Motion never delays the result: C# renders it, then `timeline.mjs` animates from the old places
  (FLIP), with transforms and opacity. An edit made in C# calls `BeginEdit()` before the engine and
  goes through `AfterEdit` after it, which is what animates it. Honour `still()`.

## Known next steps (README "Next")

Time zones at the view edge; publishing packages (needs a licence first, the owner's decision);
SS/FF dependencies and "must finish by" constraints; levelling priorities and ranges; editing
dependencies in the timeline (the engine has `RemoveDependency`, without undo yet).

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
