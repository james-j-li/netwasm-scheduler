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
| `bench/timeline.mjs` | Playwright benchmark with 11 correctness checks. |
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
  work, NotBefore), not results.
- The existing tests check incremental results against a full `ScheduleAll()` after random edits,
  and undo of random edits back to the exact original. Add the new edit to those randomized tests
  rather than only writing an example test.
- Times are local wall-clock times; do not add time-zone conversion inside the engine.

## Timeline rules (from the benchmark's findings)

- Return the **same instance** for an unchanged bar, tick or row: `Each` rebuilds an item whose
  instance changed even under the same key. Cache by key.
- A value that changes for many items (a row's y) belongs in a `Signal` on a kept instance, never
  in the key.
- Quantize both edges of the virtual window from one index, or every chunk crossed costs two
  re-renders.
- There is no batching of signal writes: an edit that changes layout and data would draw twice.
  Have expensive readers read only the signal written last (`Revision`).
- No `color-mix()` in per-row CSS; integers in SVG path strings.
- Per-frame work (pointer moves, scrolling, the canvas) stays in `timeline.mjs`; C# hears about a
  gesture once, on drop.

## Known next steps (README "Next")

Time zones at the view edge; publishing packages (needs a licence first, the owner's decision);
SS/FF dependencies and "must finish by" constraints; levelling priorities and ranges; creating and
deleting events, editing dependencies, and keyboard moves. A public `TimelineModel` method for
programmatic edits (wrapping the private `AfterEdit`) would also help apps.

## Using it from blaizio-netwasm

The Blaizio site pins this repository as a submodule (`external/netwasm-scheduler`). After a
change lands here, that repository moves its pin in its own commit.
