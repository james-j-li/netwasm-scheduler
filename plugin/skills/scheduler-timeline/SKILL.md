---
name: scheduler-timeline
description: Show a schedule on the NetWasm Scheduler timeline (TimelineModel and TimelineView, namespace Scheduling.Timeline) in a NetWasm.UI app - sizing, toolbar (zoom, undo, level, dependencies, critical path), colours and theming, selection, and keeping it fast at tens of thousands of events. Use when embedding or customising the resource timeline or Gantt view.
---

# The timeline component

`Scheduling.Timeline` (package id `NetWasmScheduler.Timeline`) is a virtualized resource timeline
for NetWasm.UI over a `Schedule` from the engine (see the `scheduler-engine` skill). Users drag
bars in time and between resources, resize by the right edge, undo/redo with Ctrl+Z /
Ctrl+Shift+Z / Ctrl+Y, and see lanes, conflicts, dependency lines and the critical path.

Working examples: `src/Scheduling.Web/App.cs` in https://github.com/james-j-li/netwasm-scheduler
(plain HTML toolbar), and `site/Pages/SchedulerPage.cs` in
https://github.com/james-j-li/blaizio-netwasm (BlaizioNw buttons, Blaizio theme).

## Reference it

Not on a NuGet feed yet. Add the repository as a git submodule and reference
`src/Scheduling.Timeline/Scheduling.Timeline.csproj` (it brings the engine). The app needs
`NetWasm.Sdk` 0.16.0 in `global.json`, .NET SDK 10.0.303+, and `NwUi.Browser` 0.20.x, as any
NetWasm.UI app. `timeline.mjs` and `scheduler-timeline.css` are linked automatically.
It needs no services: `new Services()` is enough, and it also works beside `AddBlaizio()`.

## Show it

```csharp
using NetWasm.UI;
using NetWasm.UI.Reactive;
using Scheduling;
using Scheduling.Timeline;
using static NetWasm.UI.Html;

public sealed class PlanPage : Component
{
    protected override Node Build()
    {
        var schedule = BuildSchedule();             // your data -> Schedule, then ScheduleAll()
        var m = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.ResourceId % 4 });

        // The view fills its parent: the parent needs a height and must be a flex column.
        return Div(Style("display:flex;flex-direction:column;height:34rem"),
            new TimelineView(m).Render());
    }
}
```

**The parent needs a height.** Without one the viewport collapses to nothing. With Tailwind
classes available, `Class("flex h-[34rem] flex-col")` is what the Blaizio site uses.

`ColourOf` maps an event to one of four colours (0-3, the `--tl-step-0..3` tokens): by status,
project, step or resource.

## A toolbar

Everything a toolbar needs is on the model:

| Control | Code |
|---|---|
| Zoom buttons | `TimelineModel.Zooms` (index 0 Hours, 1 Days (the default), 2 Weeks, drawn on a canvas); `m.ZoomTo(i)`; current: `m.ZoomIndex.Value` |
| Undo / Redo | `m.Undo()`, `m.Redo()`; enabled when `m.History.CanUndo` / `CanRedo`; tooltip `m.History.NextUndo` |
| Level | `m.Level()` (one undo step) |
| Dependency lines | `m.ShowDependencies.Value = !m.ShowDependencies.Peek()` (drawn at Days and Hours zoom only: `m.DependenciesDrawn`) |
| Critical path | `m.ToggleCritical()` (returns the ms the first computation took); state: `m.ShowCritical.Value` |
| Status line | `Text(() => m.LastAction.Value)` describes the last edit |
| Selection | `m.Selected.Value` is the selected event id or null: `schedule.Events[id]` |
| Find | `m.FindNext(text)`: the next event whose name contains it, scrolled to, selected and pulsed (wire it to Enter in a search box) |
| Version | `TimelineModel.Version` (the package version) |

The user also has, with nothing to wire: the keyboard (once the timeline has focus: arrows move the
selected event, Shift further, + and - its work, [ and ] its neighbours, Enter, Escape), Ctrl+wheel
zoom about the pointer, a hover card, the time beside a dragged bar, and a project-end marker.

## Options

`TimelineOptions`: `ColourOf` (above); `Now` (a `Func<DateTime>` for a now line, none by default);
`Animate` (true by default: bars glide after edits, Level ripples, zoom eases in; a reader's
reduced-motion setting turns it off regardless).

Reading `m.Revision.Value` inside a lambda makes it update after every edit, for example a status
line that shows `schedule.ProjectEnd` or `schedule.ConflictCount`. Read the `History` properties in
a lambda that also reads `m.Revision.Value`, because `History` itself is not a signal:

```csharp
Button(Type("button"), OnClick(m.Undo),
    Attr("disabled", () => { _ = m.Revision.Value; return m.History.CanUndo ? null : ""; }),
    Attr("title", () => { _ = m.Revision.Value; return m.History.NextUndo is { } what ? $"Undo “{what}” (Ctrl+Z)" : "Nothing to undo"; }),
    "Undo")
```

With BlaizioNw, copy the toolbar from `SchedulerPage.Toolbar` (BzButton with `aria-pressed`).

## Theming

Colours are `--tl-*` tokens on `.tl-viewport`, defaulting to the theme's own variables:
`--tl-surface` (`--background`), `--tl-text` (`--foreground`), `--tl-muted`, `--tl-border`,
`--tl-grid`, `--tl-accent` (`--primary`), `--tl-conflict` (`--destructive`), `--tl-critical`
(amber), `--tl-step-0..3` (`--chart-1`, `--chart-4`, `--chart-5`, `--chart-3`), `--tl-bar-text`,
`--tl-night` and `--tl-weekend` (shading outside working time). On a Blaizio page it follows the
theme. For dark mode, set the two shades, as plain colours:

```css
.dark .tl-viewport { --tl-night: rgba(255,255,255,0.025); --tl-weekend: rgba(255,255,255,0.05); }
```
Do not use `color-mix()` in these tokens: computed per row, it cost up to a quarter of a second per
frame while dragging in Chromium without a GPU.

## Fixed layout

`TimelineModel.RowHeight` (36), `LaneHeight` (28), `HeaderHeight` (52), `LabelWidth` (220) and
`SnapMinutes` (15) are constants. Changing them means changing the component (and its CSS); say so
rather than overriding sizes from outside with CSS, which breaks hit-testing.

## Changing the schedule from code

`m.Move(eventId, notBefore, resourceId)` and `m.SetWork(eventId, work)` are edits like a drag: they
go through `History` (one undo each), grow the axis, lay rows out again and animate. `m.Reveal(id)`
scrolls to an event and selects it. Do not change the `Schedule` directly under a live timeline,
and do not poke `Revision` from outside: bumping it alone does not grow the axis or re-lay out rows
that gained lanes. For anything else (a new project), build a new `TimelineModel` and view.

## Keeping it fast

What the component does, and what to keep doing if you extend it:
- C# owns the data and renders only a window of rows and pixels, moved in chunks (16 rows, 600 px).
  JavaScript (`timeline.mjs`) does the per-frame work: scroll reports, the bar under the pointer,
  the Weeks-zoom canvas. C# hears about a drag once, on drop.
- NetWasm.UI's `Each` re-renders an item whose **instance** changed, even with the same key and
  equal values. Cache bars, ticks and rows by key and return the same instance while nothing
  changed. Keep positions that change in a `Signal` on a kept instance (as `Row.Top`) instead of in
  the key.
- Write whole pixels as integers in SVG path strings: formatting doubles was most of the cost of
  drawing the dependency lines.
- Motion is FLIP and stays that way: `flipBefore()` notes where the bars on screen are, C# renders
  the result, `flipAfter()` animates each bar from its old place with transforms (width only for a
  resized bar). Never delay or stage the C# render for an animation, and skip everything when
  `still()` (reduced motion or `Animate = false`).
- Measure with `bench/timeline.mjs` (Playwright; it also checks correctness) before and after.
