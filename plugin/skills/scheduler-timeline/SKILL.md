---
name: scheduler-timeline
description: Show and edit a schedule on the NetWasm Scheduler timeline (TimelineModel and TimelineView, namespace Scheduling.Timeline) in a NetWasm.UI app - sizing, toolbar (continuous zoom, presets, Fit, minimap, summary row, histograms, Today, undo, level, dependencies, critical path), creating, deleting and renaming events, read-only mode and edit vetoes, context-menu, editor and dependency hooks, linking and unlinking events, time ranges and deadlines, progress, milestones, custom bar content, multi-select, copy and paste, date rules and pins, several resources per event, split events, buffers, levelling options, conflict prompts (OnConflict), phones and touch (long press, touch handles, selection mode, TouchActions, the compact grid), host callbacks (OnEventClick, OnDateClick, OnSelect with SelectMode.Report, OnDragStart/Move/End, OnResize*, OnSelectionChanged, OnVisibleRangeChanged, OnResource*), per-event edit flags, no-overlap, ConstrainTo areas, a valid range, hidden days and visible hours, 0.7.0 part 2's hooks for data in and out (OnEventLeave/OnEventReceive with AllowEventTransfer, OnExport, the --tl-loading and --tl-drop tokens; the data assemblies themselves are the scheduler-data skill), 0.7.0 part 3's repeating events on the timeline (SeriesTimeline, OnRecurringEdit, --tl-repeat), time zones (TimeKind.Utc, SetDisplayTimeZone, SetSecondaryTimeZone, daylight saving days, --tl-dst) and languages (TimelineLocale, TimelineText, Scheduling.Locales, SetLocale, first day, 12/24 h clock, right to left), density, colours, theming and dark mode, and keeping it fast at tens of thousands of events. Use when embedding or customising the resource timeline or Gantt view.
---

# The timeline component

`Scheduling.Timeline` (package id `NetWasmScheduler.Timeline`) is a virtualized resource timeline
for NetWasm.UI over a `Schedule` from the engine (see the `scheduler-engine` skill). Users drag
bars in time and between resources, resize by either edge (the left edge moves the start and keeps
the end), drag on empty space to create an event, rename with F2 or a double-click, delete with
Delete, pan with the middle button, Space+drag or a finger (0.6.1: the whole touch model, below), undo/redo with Ctrl+Z / Ctrl+Shift+Z /
Ctrl+Y, and see lanes, conflicts, dependency lines and the critical path. Since 0.4 they also link
events by dragging a handle (or L, then Enter), select and delete lines, drag progress, make
milestones (Alt+click), select several bars (Ctrl/Shift+click, Shift+drag, Ctrl+A) and move, delete,
copy, cut and paste them, and pinch to zoom; the host can draw time ranges and deadlines behind the
bars and choose what each bar shows.

The component depends on no UI library but NetWasm.UI. Menus and edit forms are the host's: the
timeline calls hooks (`OnContextMenu`, `OnEditRequest`) and the host draws them with whatever it uses.

Working examples: the [feature demos](#feature-demos), `src/Scheduling.Web/App.cs` in
https://github.com/james-j-li/netwasm-scheduler (plain HTML toolbar), and `site/Pages/SchedulerPage.cs` in
https://github.com/james-j-li/blaizio-netwasm (BlaizioNw buttons, Blaizio theme).

## Feature demos

Every feature has a small working demo, live at
https://james-j-li.github.io/netwasm-scheduler/demos/ (one per page at `?demo=<id>`), with the C#
that sets it up beside it. Before writing timeline code for a feature, read its demo's code: the
snippet on the page, or the `// <snippet id>` block in `src/Scheduling.Demos/Demos/*.cs`.

| Group | Demo ids |
|---|---|
| Editing | `create-delete`, `rename`, `move-resize`, `keyboard`, `undo-redo`, `read-only-veto`, `hooks` |
| Look | `bar-styles`, `density`, `dependency-modes`, `theming`, `bar-content` |
| Links | `link-drag`, `link-types`, `link-select`, `loop-refusal`, `critical-path` |
| Rules | `constraints`, `deadlines`, `pinned`, `backward`, `alap`, `conflict-prompts` |
| Rich events | `time-ranges`, `progress`, `milestones`, `multi-select`, `clipboard` |
| Work | `assignments`, `effort-driven`, `split-events`, `buffers` |
| Engine | `calendars`, `work-hours`, `holidays`, `levelling`, `level-options`, `change-log`, `server`, `initial-viewport` (0.9.3) |
| Grid | `columns`, `filter`, `groups`, `tree`, `row-menu`, `layouts` |
| Navigation | `zoom`, `minimap`, `summary`, `histograms`, `find`, `big-data` |
| Touch | `touch-gestures`, `long-press-settings`, `compact-grid`, `multi-select-mode` |
| Callbacks (0.7.0) | `click-hover`, `date-click`, `range-select`, `drag-lifecycle`, `selection-range`, `resources` |
| Limits (0.7.0) | `edit-flags`, `no-overlap`, `constrain-to`, `valid-range`, `hidden-days`, `visible-hours` |
| Sources (0.7.0 part 2) | `function-source`, `lazy-loading`, `load-retry`, `several-sources`, `load-edit-save` |
| Drag in (0.7.0 part 2) | `drag-from-list`, `accept-drop`, `two-timelines` |
| Import and export (0.7.0 part 2) | `import-ics`, `export-ics`, `export-csv`, `export-png`, `print-pdf` |
| Repeating (0.7.0 part 3) | `weekly-pattern`, `rules-and-exclusions`, `edit-one-or-all`, `ics-repeats` |
| Time and language (0.7.0 part 3) | `display-time-zone`, `two-zones`, `dst-day`, `languages`, `first-day-and-clock`, `right-to-left` |

The last three groups use `Scheduling.Sources`, `Scheduling.Ics` and `Scheduling.Export`: see the `scheduler-data`
skill. A demo may also have `run.Preview` (`Action<string>`: call it, inside an effect, with the selector of a box you
draw, `DemoInstance.PreviewSelector` = `#demo-preview`, for a picture or printed pages), `DemoText` with `Lines` (a
paste box), `DemoFile` (a file picker: label, accept, `(name, text)` callback) and `DemoDownload` (a button whose
`DemoFileContent` the host downloads).

The catalog is a library of its own, `src/Scheduling.Demos` (`DemoCatalog.All`, `Groups`,
`Find(id)`, `InGroup(group)`, `Step(demo, +1)`), with no page or styles, so a site can show the
demos in its own chrome:

```csharp
var demo = DemoCatalog.Find("link-drag")!;
// Your options wrapper runs on each demo's TimelineOptions (add your own hooks, then the demo's run).
var run = demo.Start(new DemoContext(today, options => options));
// run.Model is the TimelineModel for a TimelineView; give its box the attribute data-demo-box
// (and the height of TimelineModel.HeaderHeight + run.Model.Height + 20, at most demo.Height).
// run.Controls: DemoToggle, DemoChoice, DemoAction, DemoText, DemoSlider, DemoLink - draw each
// with your own components. run.Notes, run.Log, run.Popup and run.Css are reactive (Func<...>).
// demo.Steps[i].Text with run.IsDone(i) is the checklist (demo.Steps[i].Touch, when set, is the same step for a
// finger: show it instead under (hover: none) and (pointer: coarse)); demo.Code is the snippet.
```

## Reference it

Not on a NuGet feed yet. Add the repository as a git submodule and reference
`src/Scheduling.Timeline/Scheduling.Timeline.csproj` (it brings the engine). The app needs
`NetWasm.Sdk` 0.17.0 in `global.json`, .NET SDK 10.0.303+, and `NwUi.Browser` 0.22.x, as any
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

`ColourOf` maps an event to one of eight colours (0-7, the `--tl-step-0..7` tokens; other values
are masked with `& 7`): by status, project, step or resource.

## A toolbar

Everything a toolbar needs is on the model:

| Control | Code |
|---|---|
| Zoom (0.5: continuous) | `m.Scale` (a `Signal<double>`, px an hour, `TimelineModel.MinScale` 0.055 to `MaxScale` 480; default 6, Days) and `m.SetScale(pph, anchorX?)` for a slider (log scale reads best). Presets: `TimelineModel.Presets` (Hours 40, Days 6, Weeks 1.25, Months 0.165, Quarters 0.055), `m.ZoomToPreset("Months")` or `(i)`, current `m.Preset.Value` (null between presets). `m.ZoomToFit()` (the project), `m.ZoomToSelection()`, `m.ZoomToRange(from, to)` glide there in 200 ms. Older API kept: `TimelineModel.Zooms` (Hours, Days, Weeks), `m.ZoomTo(i)`, `m.ZoomIndex.Value` (the nearest of the three), `m.Zoom`. Below `TimelineModel.CanvasBelow` (6 px/h) bars are drawn on a canvas. `TimelineModel.UnitsAt(pph)` gives the header's units; `m.SnapStepMinutes` the drag snap (5 / 15 / 60) |
| Minimap | `TimelineOptions.Minimap = true` or `m.SetMinimap(bool)`; state `m.ShowMinimap.Value`. Density, ranges, now and the end over the whole axis; the frame is a slider (drag, edge-drag zooms, click centres, ← → Home End + −). Tokens `--tl-minimap-bg`, `-fill`, `-over`, `-frame` |
| Summary row | `TimelineOptions.Summary = SummaryMode.Events / Hours` or `m.SetSummary(mode)`; state `m.SummaryMode.Value`. A number per header tick over the rows and events the filters leave. `m.SummaryCells(mode)` for your own use |
| Histograms | Per row: `m.ShowHistogram(resourceId, bool)`, `m.ToggleHistogram(id)`, `m.ShowAllHistograms(bool)`, `m.HasHistogram(id)`, `m.HistogramCount`; the user has the icon on the row's name and H on a focused grid row. Booked against capacity per tick, the excess in `--tl-conflict`; the row grows by `m.HistogramHeight` |
| Today / go to a date | `m.GoToToday()` (needs `Now`; otherwise the project start), `m.GoTo(DateTime)` (scrolls, keeps the zoom) |
| Undo / Redo | `m.Undo()`, `m.Redo()`; enabled when `m.History.CanUndo` / `CanRedo`; tooltip `m.History.NextUndo` |
| Level | `m.Level()` (one undo step) |
| Link types (0.6) | The user drags a bar's end dot or start dot (`.tl-link-handle.start`) to the left half (start) or right half (finish) of another bar; the pill names FS, SS, FF or SF. Code: `m.Link(from, to, lag, DependencyType.StartToStart)`, `m.SetDependencyType(from, to, type)`, `m.SelectedDependencyType`; `DependencyRequestArgs.Type`. A lead (negative lag) ends dashed |
| Rules (0.6) | `m.SetConstraint(id, ConstraintType.MustFinishOn, date)`, `m.SetDeadline(id, date)`, `m.Pin(id, start?, resourceId?)`, `m.Unpin(id)`: each one undo. Alt-drag pins a bar where it lands. Brackets, pins and flags are drawn on bar elements (Days and Hours zoom); the Weeks canvas marks a pinned bar with a dot, an unmet rule on its start edge and a missed deadline on its end edge. For a backward project call `m.Schedule.SetDirection(ScheduleDirection.Backward, deadline)`: the end marker becomes "Starts ..." |
| Calendars (0.6) | `m.SetCalendar(id, calendar)` (null: its resource's), one undo; after changing a calendar's exceptions call `m.RefreshCalendars()`. Breaks are shaded, days off hatched (`--tl-holiday`), a worked day cleared with a line on top (`--tl-worked-edge`) |
| Several resources (0.6) | `m.AddAssignment(id, resourceId, units)`, `m.RemoveAssignment(id, resourceId)`, `m.SetUnits(id, resourceId, units)`, `m.Reassign(id, from, to)`, `m.SetEffortDriven(id, bool)`: each one undo, false (and `LastAction` says why) when refused. The event has a `.bar.assist` on each other row (units as `.bar-units`); hovering outlines its siblings (`.bar.sibling`); dragging one along in time moves all; dropping one on another row reassigns only it. Read `e.Assignments`, `e.UnitsOn(r)`, `e.LaneOn(r)`, `e.ConflictOn(r)`, `e.Duration` |
| Splits and buffers (0.6) | `m.Split(id, at, gap)`, `m.Join(id)`, `m.SetBuffers(id, before, after)`, `m.SetPriority(id, 0..1000)`. A split bar (`.bar.split`) has parts (`.tl-seg[data-seg]`) on a thin line (`.tl-seg-line`): the user drags a part alone (the pill says "Part N starts ..."; on the part before, they join) or Shift-drags the whole. Buffers are hatched tails (`.tl-buf.before`, `.after`) |
| Level with options (0.6) | `LevelResult? m.Level(new LevelOptions { From, To, Resources, Events, RespectPriority, AllowSplits, MaxDelay })`: one undo; `result.Delayed`, `result.Moves` (`EventId`, `From`, `To`, `Delay`, `Split`) for a "what moved" list |
| Dependency lines | `m.DependencyMode.Value = DependencyMode.Off / Focus / All`. Focus (the default) draws only the chains of the hovered and the selected event, All draws every line. `m.ShowDependencies` (a `Signal<bool>`) stays as a master switch. Drawn at Days and Hours zoom only: `m.DependenciesDrawn` |
| Density | `m.SetDensity(TimelineDensity.Compact / Default / Comfortable)`; current: `m.Density.Value` |
| Bar style, zebra rows | `m.BarStyle.Value = BarStyle.Soft / Solid`, `m.Zebra.Value = true` |
| Read-only | `m.ReadOnly.Value = true` (every edit route refused, empty-space drag pans) |
| Critical path | `m.ToggleCritical()` (returns the ms the first computation took); state: `m.ShowCritical.Value` |
| Status line | `Text(() => m.LastAction.Value)` describes the last edit |
| Selection | `m.Selected.Value` is the primary selected event id or null: `schedule.Events[id]`; `m.Selection.Value` all selected ids (a `Computed`), `m.SelectionCount`; `m.SelectMany(ids)` (returns how many), `m.ClearSelection()` |
| Selected line | `m.SelectedDependency.Value` is `(From, To)` or null; `m.LinkingFrom.Value` while L-linking from the keyboard |
| Time ranges | `m.ShowRanges.Value = false` hides them all; `m.SetToneVisible(RangeTone.Warning, false)`, `m.IsToneVisible(tone)` |
| Clipboard | `m.Copy()`, `m.Cut()` (return how many), `m.Paste(resourceId, start)` (the new ids), `m.CanPaste`, `m.DeleteSelection()` |
| Find | `m.FindNext(text)`: the next event whose name contains it, scrolled to, selected and pulsed (wire it to Enter in a search box) |
| Version | `TimelineModel.Version` (the package version) |

The user also has, with nothing to wire: the keyboard (once the timeline has focus: arrows move the
selected event (or every selected one), Shift further, + and - its work, `,` and `.` its progress by
5%, [ and ] its neighbours, L then (arrows or [ ]) Enter links it to another event, F2 rename, Delete
or Backspace delete (the selected line, if one is), Enter twice or Shift+Enter asks the host's
editor (Enter on a selected line asks `OnDependencyRequest`), the Menu key or Shift+F10 the host's
menu, Ctrl+A selects every event on the primary's resource, Ctrl+C / Ctrl+X / Ctrl+V copy, cut and
paste (at the pointer's time and row), Escape cancels linking, lets go of a line, then of the
selection), Ctrl+wheel, Ctrl+= / Ctrl+- or a two-finger pinch zoom about the pointer (Ctrl+0 fits), panning, a hover card (with
"60% done"), the time beside a dragged bar, a today column and a project-end marker.

The pointer: Ctrl/Cmd+click toggles a bar in the selection, Shift+click selects the run between the
primary and the clicked bar on one resource, Shift+drag on empty space draws a selection band (a
plain drag still creates), dragging one selected bar moves them all (one undo; nothing moves if
`CanEdit` refuses any), Alt+click on empty space makes a milestone, the dot just past a hovered or
selected bar's right end drags a link onto another bar (a loop is refused, "Would loop"; with `OnConflict` set the host is asked instead), a click
within 5 px of a drawn line selects it (Focus or All mode), a double-click on one asks
`OnDependencyRequest`, and the grip at the edge of the selected bar's done part drags progress in 5%
steps. Coarse pointers get 24 px hit targets for the grips and the link dot.

## Editing hooks

```csharp
var m = new TimelineModel(schedule, new TimelineOptions
{
    ColourOf = e => e.ResourceId % 8,
    Now = () => DateTime.Now,
    // Asked before every edit made by the user (drag, resize, create, delete, rename, keys).
    // false refuses it: the bar shakes and LastAction says "Not allowed: ...".
    CanEdit = r => r.Kind != EditKind.Delete || r.EventId is not { } id || !IsLocked(id),
    // Right-click, long-press, the Menu key or Shift+F10. Set it and the browser menu is suppressed.
    OnContextMenu = a => menu.Value = a,          // a.EventId is null on empty space
    // Enter on a selected bar twice, Shift+Enter, m.RequestEdit(id), or a double-click when
    // EditOnDoubleClick is true (otherwise a double-click renames inline).
    OnEditRequest = a => editor.Value = a,
});
```

- `EditRequest(EditKind Kind, int? EventId, int ResourceId, DateTime Start, TimeSpan Work, string Name)`;
  `EditKind` is `Move`, `Resize`, `ResizeStart`, `Create`, `Delete`, `Rename`, `Link`, `Unlink`,
  `Progress`. `EventId` is null for `Create`; for `Link` and `Unlink` it is the event that waits and
  `DependencyFrom` the one it waits for. The values are what the edit would make. A group move asks
  once per selected event.
- `ContextMenuArgs(int? EventId, int ResourceId, DateTime Time, double ClientX, double ClientY)`:
  client coordinates for a fixed-position menu; `Time` is the snapped time under the pointer. Since 0.6.1 also
  `Touch` (a finger's long press), `Actions` (the `TouchActions` that apply there) and the bar's client rectangle
  (`Left`, `Top`, `Width`, `Height`; zero on empty space). Every hook's point (`ContextMenuArgs`, `RowContextMenuArgs`,
  `DependencyRequestArgs`, `ConflictArgs`) is kept where a 320 x 300 px popup fits in the window (8 px margin).
- `EditRequestArgs(int EventId, double Left, double Top, double Width, double Height)`: the bar's
  client rectangle, for placing a popover.
- `OnDependencyRequest`: `DependencyRequestArgs(int From, int To, double ClientX, double ClientY)` with
  `Type` (0.6, its `DependencyType`), on a double-click of a line or Enter while one is selected. Show a
  lag editor and call `m.SetLag(from, to, lag)`, `m.SetDependencyType(from, to, type)` or `m.Unlink(from, to)`.
- `OnConflict` (0.6): `ConflictArgs` when an edit on the timeline breaks a rule: `Kind` (`Constraint`: a date
  rule can no longer be met; `PinnedLink`: a pinned event's link is broken; `Loop`: the link would close a loop and
  is not made yet; `Overlap`: the edited event now overlaps another), `EventId`, `OtherEventId`, `Message` (a
  sentence), `Fixes` (each a `ConflictFix`: `Kind` (`RemoveConstraint`, `Pin`, `DropLink`, `LevelResource`,
  `Cancel`), `Label` for a button, `Consequence` for its description, `Apply()`), and `ClientX`, `ClientY` below the
  bar for a popover. The edit is already made: show a dialog and call one fix's `Apply()` (the edit and the fix are
  one undo; Cancel takes the edit back); calling none keeps it. A fix applies once, and not after another edit.
  Without the hook a loop is refused and the rest is just drawn; a host without it carries none of its code.
- `OnRowContextMenu` (0.6): `RowContextMenuArgs` with `ResourceId` (a grid row) or `Group` (a group
  header), `ClientX`, `ClientY`, on a right-click in the grid. Draw your row menu there.

`CanEdit` guards the user's routes only; calls from code (below) skip it, so check your own rules
there. `ReadOnly` refuses both. The hooks run inside the timeline's event handler: set signals in
them, and render the menu or editor elsewhere in your page.

## Phones and touch (0.6.1)

Each pointer event decides: a mouse behaves as before; a finger scrolls first (`touch-action: pan-x pan-y` on the
viewport, native momentum). A tap selects (card, resize handles and link dots, each with a 44 px hit area; the other
bars of the event outlined, as hover does). A tap on the selected bar calls `OnEditRequest` (or renames inline). A
long press (`LongPressDelay`, 450 ms; `EventLongPressDelay` on a bar, `SelectLongPressDelay` on empty space) lifts a
bar to drag it (shadow and a short vibration), or marks empty space to draw a new event; released without moving it
starts selection mode on a bar and calls `OnContextMenu` with `Touch = true`. A dragged bar, handle or dot scrolls the
timeline near an edge. Pinch zooms; a double tap on empty space zooms one preset closer. A long press on a grid row
calls `OnRowContextMenu`.

Modifier keys have stand-ins. `ContextMenuArgs.Actions` lists what applies (`SelectSeveral`, `PinHere`, `Unpin`,
`MoveWhole`, `Milestone`, `Paste`, `Rename`, `Edit`, `Delete`, `Copy`, `Cut`); offer one menu item for each and call
`m.RunTouchAction(action, args)` (the user's own edit: `CanEdit` is asked, one undo). `PinHere` and `MoveWhole` arm the
next drag of that bar (Alt-drag, Shift-drag). `m.TouchActionsFor(eventId)` gives the same set from code. Calling
`RunTouchAction` brings all of its cases into the download (about 5 KB); a host that wants less can call the plain
API instead (`SetSelectionMode(true)`, `Pin`, `Create(..., TimeSpan.Zero, ...)`, `Paste`).

`m.SelectionMode` (signal): while true, taps and clicks add or take away (Ctrl+click). Show "N selected · Done"
(`m.Selection.Value.Count`, `m.ClearSelection()`); `m.SetSelectionMode(bool)` from a button.

`CompactBelow` (640; 0 never): a narrower timeline keeps its first grid column, about a third of the width
(`m.Compact`), with a › handle that opens every column over the bars, squeezed to fit (`m.GridExpanded`,
`m.SetGridExpanded(bool)`). `m.LongPressDelays` and `m.SetLongPressDelays(eventDelay, selectDelay)` read and change the
delays while it runs. Hover-only styles sit in `@media (hover: hover)`.

`InitialViewport` (0.9.3; null by default): `new TimelineViewport(1280, 800)` makes the first render (a publish-time
prerender, and the browser's first render, the same markup) hold the rows, header ticks and bars of the axis's start,
before the page measures; the first report replaces it (`m.ShowsInitialViewport`). Pick a desktop size: the stylesheet
draws the compact grid on a screen under 640 px until the measure. The now line and today wait for the measure; Weeks
zoom's bars wait for the canvas. A wrapper that copies `TimelineOptions` must copy it. A per-request render on a .NET
server is not possible: the views target net10.0-netwasm only.

The host's part: `<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">`, padding
from `env(safe-area-inset-*)`, controls at least 44 px under `(pointer: coarse)`, no sideways scroll at 360 px (a
toolbar wraps or scrolls on its own), menus that fit the screen, and touch wording where the page tells the user
what to do. Check a page at `devices['iPhone 13']` and `devices['Pixel 7']` with CDP `Input.dispatchTouchEvent`.

## Callbacks (0.7.0)

Plain `TimelineOptions` properties; set only what you need (a timeline with none carries none of their code). Every
argument class is a plain class with internal constructors; the pointer ones carry `ClientX`, `ClientY` (clamped so a
320 x 300 popup fits) and `Touch`.

| Callback | Argument (members) | Fires |
|---|---|---|
| `OnEventClick` | `EventClickArgs` (`EventId`, `Event`, `ResourceId`, `Time`, `ClientX`, `ClientY`, `Touch`, `Shift`, `Ctrl`, `Alt`, `Handled`) | a click or tap on a bar, after it is selected |
| `OnEventDoubleClick` | `EventClickArgs` | a double-click, or a tap on the selected bar, before rename/`OnEditRequest`; `Handled = true` stops those |
| `OnEventHover` | `EventHoverArgs` (`EventId`, `Event`, `Entered`, `ClientX`, `ClientY`, `Touch`) | pointer onto / off a bar; a finger: selected / let go |
| `OnDateClick` | `DateClickArgs` (`Time`, `SnappedTime`, `ResourceId`, `IsWorkingTime`, `ClientX`, `ClientY`, `Touch`, `Shift`, `Ctrl`, `Alt`) | a click or tap on empty chart space |
| `SelectMode` | `SelectMode.Create` (default) or `Report` | Report: a drag on empty space draws a range and makes nothing; it stays drawn until Escape, a click elsewhere or `m.ClearSelectionRange()` (`m.SelectionRange` reads it) |
| `CanSelect` | `Func<SelectArgs, bool>` | while a range is drawn (either mode); false shows it refused and the release does nothing |
| `OnSelect`, `OnUnselect` | `SelectArgs` (`Start`, `End`, `ResourceId`, `Touch`, `Left`, `Top`, `Width`, `Height`) | Report mode: the range was let go; it was cleared |
| `OnDragStart`, `OnDragMove`, `OnDragEnd` | `DragArgs` (`EventId`, `Event`, `Edge`, `Touch`, `Keyboard`, `OldStart`, `OldWork`, `OldResourceId`, `Start`, `Work`, `ResourceId`, `Cancel`, `Committed`, `Revert()`) | first movement (cancellable; and before each arrow-key step), at most once a frame (never for keys), release or Escape |
| `OnResizeStart`, `OnResizeMove`, `OnResizeEnd` | `DragArgs` with `Edge` `Start` or `End` | the same for an edge (+ and - are the keyboard's) |
| `OnSelectionChanged` | `SelectionChangedArgs` (`EventIds`, `PrimaryId`, `SelectedLink`, `SelectionMode`, `Touch`) | once per change, any source |
| `OnVisibleRangeChanged` | `VisibleRangeArgs` (`Start`, `End`, `Scale`, `Preset`, `Touch`) | 120 ms after a scroll or zoom rests, and once after the first render |
| `OnResourceAdded`, `OnResourceChanged`, `OnResourceRemoved` | `ResourceArgs` (`ResourceId`, `Resource`, `OldName`) | `m.AddResource(name, calendar)` (returns `int?`), `m.RenameResource(id, name)`, `m.RemoveResource(id, moveEventsTo)` (both `bool`) and their undo |
| `OnEventLeave`, `OnEventReceive` (0.7.0 part 2; `AllowEventTransfer = true` on both timelines, `ExternalDrag.Connect(a, b)`) | `EventTransferArgs` (`From`, `To`, `OldEventId`, `NewEventId`, `Name`, `ResourceId`, `Start`, `Work`, `Touch`) | a bar dragged onto another timeline: deleted here / made there, one undo on each side |
| `OnExport` (0.7.0 part 2) | `ExportArgs` (`Timeline`, `Kind` `Csv`/`Png`/`Print`/`Ics`, `FileName`, `MediaType`, `Text`, `DataUrl`, `Handled`) | before `TimelineExport` saves a file (each PNG tile; a print before the dialog); `Handled = true` stops the download |

Order: a mouse drag is Start (first movement) -> Move (per frame) -> the drop (one undo) -> End (`Committed`). An arrow
key on a selected bar is Start (`Keyboard`) -> the step -> End, no Move. A finger's long press and drag is the mouse's
order with `Touch`. `DragArgs` is one object per drag, so a host may keep it and call `Revert()` later (one undo step,
only while it is the latest edit). See the demos `drag-lifecycle` and `range-select`.

## Edit rules and the time axis (0.7.0)

- Defaults: `TimelineOptions.Editable`, `StartEditable`, `DurationEditable`, `ResourceEditable`, `AllowOverlap` (all
  true). Per event: `ScheduledEvent.Editable` ... `AllowOverlap` (`bool?`, null = the default), set with
  `m.SetEditFlags(id, new EventEditFlags { ... })` (one undo). A locked bar gets `.bar.locked`, `.lock-x` (no time
  move), `.lock-y` (no row move), `.lock-s` / `.lock-e` (no handle there); a refused drop says why in the status.
- `m.SetConstrainTo(id, new EventArea { From, To, ResourceIds, Calendar })`: while the bar is dragged the allowed area
  is drawn (`.tl-area-in`, `--tl-allowed`) and the rest dimmed (`.tl-area-out`, `--tl-disallowed`); a drop outside is
  refused.
- `ValidRange = new TimeWindow { Start, End }` (`m.SetValidRange`): outside is hatched (`.tl-out-of-range`,
  `--tl-out-of-range`), scroll, zoom, Fit and Today stop at it (Today says when today is outside).
- `HiddenDays = [DayOfWeek.Saturday, DayOfWeek.Sunday]` (`m.SetHiddenDays`; all seven throws): those days take no
  width; an event on them is a 6 px `.bar.seam`; drops and new events skip them.
- `VisibleHours = new HourRange(8, 18)` (`m.SetVisibleHours`; 0 <= from < to <= 24): at Days and closer each day
  shows only those hours, stretched over the day's width (density does not jump between presets).
- All three are read back from `m.ValidRange`, `m.HiddenDays`, `m.VisibleHours`; changing them keeps the time at the
  centre. The plain axis does not carry any of this code until one is set.

## Repeating events, time zones and languages (0.7.0 part 3)

Three optional assemblies; a timeline that uses none of them carries none of their code, and with no locale, zone or
direction set nothing changes.

- Repeating (`Scheduling.Recurrence`, see the `scheduler-engine` skill for the API): `var series = new SeriesSet(schedule,
  m.History, new SeriesSetOptions { OnRecurringEdit = a => asking.Value = a }); SeriesTimeline.Attach(series, m);`
  (`SeriesTimeline` is in `Scheduling.Sources`). Occurrences are normal bars with `.bar.repeat` and a dotted foot
  (`--tl-repeat`), and the card says "Repeats: <name>". The host draws the chooser for `OnRecurringEdit` (This one,
  This and following, All, Cancel); not set, an edit applies to that one.
- Time zones: `schedule.TimeKind = TimeKind.Utc`, `schedule.DisplayTimeZone = TimeZones.Find("Europe/Stockholm")`
  (`Scheduling.TimeZones`); calendars with `TimeZone`. `m.SetDisplayTimeZone(zone)` changes the zone live (the bars
  stay, the header, cards, pill and exports relabel, the time in the middle stays); `m.SetSecondaryTimeZone(zone)`
  adds a header row (`.tl-tick.zone2`, `m.HeadHeight` 74 instead of 52; null removes it); `m.ZoneNames`,
  `m.DisplayZone`, `m.Shown(t)`, `m.When(t)`. A daylight saving day is drawn 23 or 25 hours wide and its day tick
  gets `.dst` with a "23 h" tag (`--tl-dst`, `--tl-dst-text`). Use `Now = () => DateTime.UtcNow` with a UTC schedule.
- Languages: `TimelineOptions.Locale = TimelineLocales.German` (`Scheduling.Locales`: German, French, Spanish, Italian,
  Portuguese, Dutch, Swedish, ChineseSimplified, Japanese, Arabic; `All`, `RegisterAll()`), or `m.SetLocale(locale)`
  live. `TimelineLocale.English.Copy(firstDay: DayOfWeek.Sunday, clock24: false, direction: TimelineDirection.Rtl)`;
  one word: `locale.With(TimelineText.Now, "Right now")` (every word the timeline draws is a `TimelineText`: status
  lines, the card, tooltips, aria labels, conflicts and fixes, refusals, link and constraint names, touch actions, the
  drag pill, link handles, rename, minimap, CSV headers, print title and footer). Placeholders `{0}`..`{3}`.
- Right to left (`Direction = Rtl`, Arabic): the viewport is mirrored (time runs right to left, the names on the
  right), text is turned back to read normally, a drag or swipe to the left is later, ← and → swap; nothing to do in
  the host (no `dir="rtl"` needed around it). `m.IsRtl`.

## Options

`TimelineOptions`: `ColourOf` (above); `Now` (a `Func<DateTime>` for the now line and the today
column, none by default; pass `TimelineModel.LocalNow`, which reads the page's clock: `DateTime.Now`
works but brings time zone code into the download); `Minimap`, `Summary` (above, off by default); `Animate` (true by default: bars glide after edits, Level ripples, zoom
eases in; a reader's reduced-motion setting turns it off regardless); `ReadOnly`; `CanEdit`,
`OnContextMenu`, `OnEditRequest`, `EditOnDoubleClick`, `OnDependencyRequest`, `OnRowContextMenu` (above);
`LongPressDelay`, `EventLongPressDelay`, `SelectLongPressDelay`, `CompactBelow`, `InitialViewport` (Phones and touch, above); `BarContent`
(below); `Density` (`Default`); `BarStyle`
(`Soft`: a tinted fill with a coloured edge, or `Solid`); `Zebra` (false); `DependencyMode`
(`Focus`). The last five set the starting value of the model's signals of the same names.

### Bar content

`BarContent = e => new BarContent(Label, Detail, Badge, CssClass)` (a `readonly record struct`;
only `Label` is required) chooses what a bar shows instead of its name: `Detail` is a second line,
shown only at Comfortable density; `Badge` a short pill at the bar's right end when the bar is at
least 90 px wide; `CssClass` is added to the bar's classes (style it in your own CSS, plain colours
only). It is called for every bar on screen on every render, so keep it cheap; equal content keeps
the bar's element.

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

Colours are `--tl-*` tokens on `.tl-viewport`, defaulting to the theme's own variables where it
has them:

| Token | Default |
|---|---|
| `--tl-surface`, `--tl-text`, `--tl-muted`, `--tl-border`, `--tl-grid` | `--background`, `--foreground`, `--muted-foreground`, `--border` |
| `--tl-accent`, `--tl-accent-text` | `--primary`, `--primary-foreground` |
| `--tl-ring` | `--ring`, else the accent (the selected bar's ring) |
| `--tl-conflict`, `--tl-conflict-chip`, `--tl-conflict-chip-text` | `--destructive`; the row-label conflict count |
| `--tl-critical` | amber |
| `--tl-link-broken` | a link a pinned event breaks, dashed (default: `--tl-conflict`) |
| `--tl-constraint`, `--tl-constraint-violated` | constraint brackets and "must" pins; one that is not met (default: `--tl-conflict`) |
| `--tl-deadline`, `--tl-deadline-missed` | the deadline flag; a missed one and the late part of its bar (default: `--tl-conflict`) |
| `--tl-pin` | the pin at a pinned bar's top left corner |
| `--tl-holiday`, `--tl-holiday-hatch` | a calendar's days off (holidays, a shutdown), hatched; light `rgba(90,85,140,.05)` / `.2`, dark `rgba(255,255,255,.03)` / `.14` |
| `--tl-worked-edge` | the line on top of a day worked out of the week; light `rgba(124,58,237,.45)`, dark `rgba(167,139,250,.55)` |
| `--tl-buffer` | the hatch of an event's buffers; light `rgba(90,85,140,.38)`, dark `rgba(255,255,255,.3)` |
| `--tl-sibling` | the dashed outline on an event's other bars while one is hovered; light `rgba(124,58,237,.7)`, dark `rgba(196,181,253,.8)` |
| `--tl-lock` | the lock on a bar that may not move, the edges of the valid range and of a seam; light `#6b6a80`, dark `#c9c8d8` (0.7.0) |
| `--tl-allowed`, `--tl-disallowed` | while a `ConstrainTo` bar is dragged: where it may go, the rest; light `rgba(16,185,129,.1)` / `rgba(60,55,90,.09)`, dark `rgba(52,211,153,.12)` / `rgba(0,0,0,.3)` (0.7.0) |
| `--tl-out-of-range` | the hatch outside `ValidRange`; light `rgba(90,85,140,.14)`, dark `rgba(255,255,255,.09)` (0.7.0) |
| `--tl-loading` | the shimmer over time a `SourceLoader` is still loading; light `rgba(110,100,170,.18)`, dark `rgba(255,255,255,.12)` (0.7.0 part 2) |
| `--tl-repeat` | the dotted foot of an occurrence of a repeating series; light `rgba(50,40,100,.55)`, dark `rgba(225,220,255,.6)` (0.7.0 part 3) |
| `--tl-dst`, `--tl-dst-text` | the tag on a daylight saving day in the header; light `#fde7c2` / `#7a4a00`, dark `#5a3d0c` / `#ffd89a` (0.7.0 part 3) |
| `--tl-drop`, `--tl-drop-refused` | the row an item dragged in from outside would land on, and the same when `AcceptDrop` refuses it; light `rgba(124,58,237,.10)` / `rgba(220,38,38,.10)`, dark `rgba(167,139,250,.16)` / `rgba(248,113,113,.16)` (0.7.0 part 2) |
| `--tl-step-0..7` | `--chart-1`, `--chart-4`, `--chart-5`, `--chart-3`, `--chart-2`, then plain colours |
| `--tl-step-0-soft` .. `--tl-step-7-soft` | the Soft bars' tinted fills, plain colours (set them if your `--chart-*` differ) |
| `--tl-step-0-done` .. `--tl-step-7-done` | the done part of a Soft bar: a mid tone of its colour (the label keeps 4.5:1 or more over it) |
| `--tl-solid-done` | the done part of a Solid bar: a darker stripe along its bottom, under the label |
| `--tl-range-<tone>`, `--tl-range-<tone>-text`, `--tl-range-<tone>-hatch` | time ranges, for each tone `neutral`, `accent`, `warning`, `danger`: the band's tint, its label, and its edges and the hatch of a resource's range |
| `--tl-bar-text` | Solid bars' labels |
| `--tl-card`, `--tl-card-text` | the hover card and the time beside a dragged bar |
| `--tl-shadow` | a colour (an `rgba()` value, not a `box-shadow`) for the shadows of a hovered or dragged bar, the hover card and the drag pill |
| `--tl-now` | the now line |
| `--tl-night`, `--tl-weekend`, `--tl-hover`, `--tl-zebra`, `--tl-today` | row and column shading |
| `--tl-line`, `--tl-line-focus` | dependency lines, idle and focused |
| `--tl-bar-radius` | `calc(var(--radius, 0.625rem) * 0.5)` |
| `--tl-row-height`, `--tl-bar-height` | set by the component from the density: read them, do not set them |

CSS classes you can style (plain values only): `.bar.milestone` with its `.tl-diamond`, `.bar-done`,
`.bar-grip`, `.bar-detail`, `.bar-badge`, `.bar.selected` (every selected bar) and `.bar.primary`,
`.bar.link-ok` / `.bar.link-bad` (link targets while dragging), `.tl-link-handle`, `.tl-link-guide`,
`.tl-dep.picked` and `.tl-dep-chip` (the selected line and its lag), `.tl-dep.lead` (a lead's last
stretch) and `.tl-dep.broken` (0.6), `.bar.marked` with `.bar-pin`, `.bar-cons` (`.ne`, `.nl`, `.must`,
`.violated`), `.bar-deadline` (`.missed`) and `.bar-late` (0.6), `.bar.assist`, `.bar.multi`, `.bar.sibling`, `.bar-units`,
`.bar.split`, `.tl-seg`, `.tl-seg-line`, `.bar.buffered`, `.tl-buf` (0.6 part 2), `.tl-link-handle.start` (the start dot), `.tl-band` (the selection band),
`.bar.locked`, `.lock-x`, `.lock-y`, `.lock-s`, `.lock-e`, `.bar.seam`, `.tl-area-in`, `.tl-area-out`, `.tl-out-of-range`,
`.tl-range-label.in-head` and `.tl-grid-wide` (0.7.0), `.tl-loading-band`, `.tl-drop-row` (`.refused`), `.tl-drop-bar`, `.tl-drag-source` (`.carried`), and for exports `.tl-export-image`, `.tl-print-page`, `.tl-print-preview` (0.7.0 part 2), `.tl-range`, `.tl-deadline`, `.tl-range-label`, `.tl-row-range`, `.tl-row-range-label` and the tone
classes `.tone-neutral`, `.tone-accent`, `.tone-warning`, `.tone-danger`.

**Dark mode** is in the stylesheet and switched by a class: `.dark` or `[data-theme="dark"]` on any
ancestor, or `tl-dark` on the viewport. To follow the operating system instead, put
`tl-system-theme` on an ancestor (a `.light` ancestor opts back out). A page with none of these
stays light. Override tokens in the same selectors for your own palette.

Do not use `color-mix()`, filters or large shadows in these tokens or on per-row or per-bar
elements: computed per row, `color-mix()` cost up to a quarter of a second per frame while dragging
in Chromium without a GPU. Use plain colours.

## The resource grid, filters, groups and layouts (0.5)

```csharp
var m = new TimelineModel(schedule, new TimelineOptions
{
    Columns =                                    // null: 0.4's one Name column, "Resource", 220 px
    [
        TimelineColumn.Name("Crew", 190),        // name, calendar, conflicts, lanes; a chevron in a tree
        new() { Id = "role", Header = "Role", Width = 110, Kind = ColumnKind.Text, Value = r => ((Crew)r.Tag!).Role },
        new() { Id = "hours", Header = "Hours", Kind = ColumnKind.Number, Value = r => ... },   // right, tabular
        new() { Id = "status", Header = "Status", Kind = ColumnKind.Badge, Value = ..., Tone = r => RangeTone.Warning },
        new() { Id = "who", Header = "Lead", Kind = ColumnKind.Avatar, Value = ..., Detail = ..., Colour = r => 3 },
        new() { Id = "load", Header = "Load", Kind = ColumnKind.Load, Sortable = false },
    ],
    GroupBy = r => ((Crew)r.Tag!).Department,    // header rows: chevron, name, count, load strip
    ParentOf = r => ...,                         // a tree (wins over GroupBy); null at the top
    Layout = EventLayout.Stack,                  // Pack: thinner lanes in one row; Overlap: offset 4 px
});
```

- `TimelineColumn`: `Id`, `Header`, `Width`, `MinWidth`, `Kind`, `Value` (a cheap read; cells are
  rebuilt only when the text changes; call `m.RefreshGrid()` after the data behind it changes),
  `Sortable`, `Compare` (a `Comparison<Resource>`), `Align`. Up to 12 columns get width variables.
- Sort: `m.Sort(id, SortDirection.Ascending|Descending|None)`; `m.SortColumn`, `m.SortDirection`
  signals; a header click cycles asc, desc, off (`aria-sort`, an arrow).
- Widths: `m.SetColumnWidth(id, px)`, `m.ColumnWidth(id)`, `m.GridWidth` (signal), `m.SetGridWidth(px)`
  (120 px to 60% of the viewport). Dragging a header's edge or the pane's edge does it per frame in
  JS (`--tl-col-N`, `--tl-grid-width`) and tells C# once.
- Filters: `m.ResourceFilter.Value = r => ...`, `m.FilterResources("text")` (name and Text, Badge,
  Avatar values), `m.EventFilter.Value = e => ...` with `m.FilterMode.Value = FilterMode.Hide|Dim`
  (Dim: 25%, not picked by the rubber band). `m.CountText` is "120 of 1,000 rows". Hidden events are
  left out of Find, the rubber band and [ ]; engine results are unaffected.
- Groups and tree: `m.SetGroupBy(f)`, `m.ParentOf.Value = f`, `Collapse(name|resourceId)`,
  `Expand`, `CollapseAll`, `ExpandAll`, `IsCollapsed`. Groups sort by name; sorting sorts members or
  siblings. A header is 28 px at Default density, scaled with it.
- Mapping: rows are a view. `RowTop(resourceId)` is -1 for a hidden resource; `RowAt(y)` is a view
  row; `ResourceAt(y)` is null on a header; `RowOf`, `HasRow`, `ResourceOfRow`, `RowCount`. Never
  compute a resource from `y / RowHeight`.
- `m.SetLayout(EventLayout.Pack)`; `m.EventLayout` signal. `Bar.Height` is set in Pack and Overlap.
- Tokens: `--tl-group`, `--tl-badge-{neutral,accent,warning,danger}[-text]`, `--tl-load-track`,
  `--tl-load-fill`, `--tl-load-1`..`--tl-load-4`, `--tl-load-over`, `--tl-dim-alpha`,
  `--tl-layer-alpha`. Classes: `.tl-col-head`, `.tl-cell`, `.tl-badge`, `.tl-avatar`, `.tl-load-*`,
  `.tl-group-label`, `.tl-group-row`, `.tl-chevron`, `.bar.filtered`, `.bar.packed(.thin)`,
  `.bar.layered.l1/.l2`.

## Fixed layout

Row sizes come from the density: `m.Metrics` (`RowMetrics(Row, Lane, Bar, Padding)`) and
`TimelineModel.MetricsOf(density)`: Compact 28/23/20/4, Default 36/28/24/6, Comfortable 44/35/30/7.
The constants `RowHeight` (36) and `LaneHeight` (28) are the Default density's. `HeaderHeight`
(52) and `SnapMinutes` (15) are fixed; `LabelWidth` (220) is only the default grid width now (read
`m.GridWidth`). Change sizes with `SetDensity`, never
with CSS from outside, which breaks hit-testing.

## Changing the schedule from code

These are edits like a drag: they go through `History` (one undo each), grow the axis, lay rows out
again and animate. They do nothing while read-only (the `bool` ones return false):

| Edit | Code |
|---|---|
| Move | `m.Move(eventId, notBefore, resourceId)` |
| Change the work | `m.SetWork(eventId, work)` |
| Move the start, keep the end | `bool m.SetStart(eventId, start)` |
| Create | `int? m.Create(resourceId, start, work, name = "New event")`: the new id, selected |
| Delete | `bool m.Delete(eventId)` (its dependencies go too; undo brings all back, same id) |
| Rename | `bool m.Rename(eventId, name)`; `m.StartRename(eventId)` opens the inline box |
| Ask the host's editor | `bool m.RequestEdit(eventId)` (calls `OnEditRequest`) |
| Several fields, one undo (a host editor's Save) | `bool m.Edit(eventId, name: null, notBefore: null, resourceId: null, work: null, percentDone: null, asSoonAsPossible: false)`: null leaves a field; `asSoonAsPossible: true` clears "not before" |
| Link | `bool m.Link(from, to, lag = default)`: `to` waits for `from`; false on a loop or a duplicate, and `LastAction` says why |
| Unlink, change the lag | `bool m.Unlink(from, to)`, `bool m.SetLag(from, to, lag)`; `TimelineModel.Lag(lag)` formats "+2 h" |
| Ask the host about a link | `bool m.RequestDependencyEdit(from, to, clientX, clientY)` |
| Progress | `bool m.SetPercentDone(eventId, 0.6)` (0 to 1; not for milestones) |
| A milestone | `m.Create(resourceId, at, TimeSpan.Zero, name)` (a diamond; zero work) |
| Several at once | `m.SelectMany(ids)`, `m.Copy()`, `m.Cut()`, `m.Paste(resourceId, start)` (earliest copy at `start`, rows kept, links among them kept, one undo, pasted events selected), `m.DeleteSelection()` |

Time ranges are shown, not scheduled, and not undoable:

```csharp
m.AddRange(new TimeRange("stop", "Maintenance", from, to, Tone: RangeTone.Warning));   // every row
m.AddRange(new TimeRange("ship", "Ship by", due, due, Tone: RangeTone.Danger));         // no length: a deadline
m.AddRange(new TimeRange("away", "Training", from, to, ResourceId: crew.Id, Tone: RangeTone.Accent)); // one row
m.RemoveRange("stop");
m.SetRanges(list);            // replace all; m.Ranges.Value is the list
```
`AddRange` replaces a range with the same `Id`. Global ranges are a band behind the bars with a pill
under the header (also at Weeks zoom); a resource's range is a hatched band inside its row.

`m.Reveal(id)` scrolls to an event and selects it. Deleted events stay in `Schedule.Events` with
`IsRemoved` set: skip them, and count with `Schedule.EventCount`. Do not change the `Schedule` directly under a live timeline,
and do not poke `Revision` from outside: bumping it alone does not grow the axis or re-lay out rows
that gained lanes. For anything else (a new project), build a new `TimelineModel` and view.

## Accessibility

The viewport is `role="application"` with an `aria-label`, `aria-keyshortcuts` and
`aria-activedescendant` (the selected bar). Bars are `role="button"` with their name, times and
state; rows are labelled groups; decorative layers are `aria-hidden`. The grid is a `treegrid` with
one tab stop: rows (`aria-rowindex`, `aria-level`, `aria-expanded`) take a roving focus; ↑ ↓ move,
← folds, → unfolds, Enter or Space toggles, Home goes to the top. Put your toolbar's own
labels on your buttons, and give your menu `role="menu"` / `menuitem`.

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
- Ranges, progress and bar content are drawn with the rows and kept by key like the bars; the bench
  scrolls and drags with 200 ranges, a 500-event selection and `BarContent` at 0 frames over 33 ms.
- The row list is rebuilt only when a filter, the sort, the groups, a fold or the resource set
  changes (arrays, one sort over precomputed keys: 3 ms for 5,000 rows). Rows stay cached by key and
  glide to their new places with `flipRows`. Load cells and group load strips compute only for rows
  on screen, again per chunk or edit; a strip is one gradient element, not one per cell.
- Measure with `bench/timeline.mjs` (Playwright; it also checks correctness) before and after.
