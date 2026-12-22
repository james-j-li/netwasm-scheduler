# NetWasm Scheduler

A resource scheduler in C#, with one scheduling engine for the browser and the server. It started as
a spike to answer two questions: **is the engine fast enough**, and **can a NetWasm.UI timeline stay
smooth at tens of thousands of events**. Both answers were yes. It has since grown into a timeline
component with lanes, dependency lines, the critical path, levelling and undo.

**Website: https://james-j-li.github.io/netwasm-scheduler/**, with the
**[performance demo](https://james-j-li.github.io/netwasm-scheduler/performance/)** (20,000 events; try
`?resources=5000&events=20` for 100,000), the **[feature demos](#feature-demos)**, one feature at a
time, at **https://james-j-li.github.io/netwasm-scheduler/demos/** (`?demo=<id>` for one), and the
**[documentation](https://james-j-li.github.io/netwasm-scheduler/docs/)**, made from this file. Published by
`.github/workflows/pages.yml` on every push; an old `/?demo=<id>` or `/?resources=` link is sent on.

![The timeline at Days zoom](docs/timeline-days.png)

![Crews grouped by department, with role, status and load columns](docs/timeline-grid.png)

![Months zoom with the minimap, the summary row and a resource histogram](docs/timeline-months.png)

## What it does

- **Drag** a bar in time or onto another resource, and **resize** it by either edge: the right edge
  changes its work, the left edge moves its start and keeps its end. The event and everything that
  depends on it are rescheduled on drop.
- **Create, delete and rename.** Drag across empty space to create an event there. Delete or
  Backspace removes the selected event and its dependencies; F2 or a double-click renames it in
  place. All of it is undoable, and an undone delete comes back with the same id.
- **Link by dragging.** Hover or select a bar and a small dot appears just past its right end: drag
  it onto another bar to make that one wait for it (finish to start). A target that would close a
  loop is outlined dashed with "Would loop" by the pointer, and the drop is refused. From the
  keyboard: L, go to the other event, Enter. Click a drawn line to select it (a chip shows its lag);
  Delete removes it, Enter or a double-click calls the host's `OnDependencyRequest` (the demo asks
  for the lag). Every link edit is one undo.
- **Four link types** (0.6): finish to start, start to start, finish to finish and start to finish,
  with lag or a lead (negative lag). A second dot sits before a bar's start; drop on the left half of
  the other bar to tie its start, on the right half to tie its finish, and the pill names the type
  (FS, SS, FF, SF). Lines leave and reach the sides their type names, and a lead's last stretch is
  dashed. `Link(from, to, lag, type)`, `SetDependencyType`; `OnDependencyRequest` and the selected line
  carry the type. The critical path, slack and the loop check follow every type.
- **Constraints** (0.6, `Schedule.SetConstraint`, `TimelineModel.SetConstraint`): start or finish no
  earlier than, no later than, or must start or finish on a date. On the bar: an opening bracket at a
  "no earlier" date, a closing one at a "no later" date, a filled pin for a "must" date, in the
  conflict colour (`ConstraintViolated`) when the links do not let the event meet it. "Start no earlier
  than" is what a drag sets (`NotBefore` still reads and writes it) and is not marked.
- **Deadlines** (0.6, `SetDeadline`): a flag on the bar, not a rule the engine schedules by. Past it,
  the flag and the late part of the bar turn to the conflict colour (`MissesDeadline`), and the card
  says by how much.
- **Pinned events** (0.6, `Pin`, `Unpin`, `IsPinned`): never moved by the engine. Alt-drag a bar to pin
  it where it lands (one undo). A link it breaks is drawn dashed in the conflict colour, and its card
  gives the amount (`Schedule.LinkSlip`).
- **Backward scheduling and "as late as possible"** (0.6): `Schedule.SetDirection(Backward, deadline)`
  places every event as late as what waits for it allows; the end marker becomes a start marker. In a
  forward project, `ConstraintType.AsLateAsPossible` places one event as late as its successors allow,
  without delaying anything.
- **Richer calendars** (0.6): several working stretches a day (`new WorkCalendar(new[] { new WorkInterval(8h, 12h),
  new WorkInterval(13h, 17h) }, days...)`: lunch is not working time), exceptions by date range
  (`AddException(new CalendarException("Shutdown", first, last))`, or a worked Saturday with its own hours), and a
  calendar per event (`SetCalendar(id, calendar)`: a night job on a day crew's row). Breaks are shaded, days off
  hatched, worked days cleared; `RefreshCalendars()` after an exception changes.
- **Several resources on one event** (0.6, `AddAssignment(id, resourceId, units)`, `RemoveAssignment`,
  `SetUnits`, `Reassign`): the event has a bar on every row it is on (the others lighter, with their units), and
  overlaps add up units, so two half-time jobs side by side do not conflict. Hovering one bar outlines its
  siblings; dragging one along in time moves them all; dropping one on another row moves only that assignment.
- **Effort-driven work** (0.6, `SetEffortDriven`): its duration is its work over its total units, so a second
  person full time halves it. Off by default: work then is the duration on every row.
- **Split events** (0.6, `Split(id, at, gap)`, `SetSplits`, `Join`): an event that stops and goes on later,
  drawn as parts joined by a thin line; another job can sit in the pause. Drag a part to move it alone (its pause
  grows or shrinks; dropped on the part before it, they join); Shift-drag moves the whole event.
- **Buffers** (0.6, `SetBuffers(id, before, after)`): set-up and clean-up kept free on the event's rows, drawn
  as hatched tails, counted for overlaps and levelling, not for links.
- **Levelling options and priorities** (0.6, `Level(new LevelOptions { ... })`, `SetPriority(id, 0..1000)`):
  level only a date range, some resources or some events; book higher priority first; allow splits around what is
  in the way; cap the delay. The result lists every move (`LevelResult.Moves`: from, to, delay, split). One undo.
- **Conflict prompts** (0.6, `TimelineOptions.OnConflict`): an edit that breaks a date rule, breaks a pinned
  event's link, would close a loop, or makes a new overlap calls the host with what happened in a sentence and the
  ways out (remove the constraint, pin it, drop the link, level the resource, cancel), each with its consequence.
  The fix and the edit are one undo. A host that does not set it carries none of its code.
- **Time ranges:** named stretches of time behind the bars. Across every row they are a faint band
  with a pill under the header (a range with no length is a deadline: a line with a flag); on one
  resource they are a hatched band inside its row. Four tones, each a set of `--tl-range-*` tokens.
- **Progress:** the done part of a bar is filled with a mid tone of its colour. On the selected bar a
  grip at the edge of the done part drags it in 5% steps; `,` and `.` change it by 5%.
- **Milestones:** zero-work events, drawn as a diamond at their instant with the name beside it.
  Alt+click on empty space makes one; they move like bars, and lines attach to them.
- **Bar content** from the host (`BarContent`): a label, a second line at Comfortable density, a
  badge at the bar's right end and extra classes.
- **Several at once.** Ctrl/Cmd+click adds or removes a bar, Shift+click selects a run on one
  resource, Shift+drag on empty space draws a band, Ctrl+A selects the resource's events. Dragging
  one moves them all, the arrow keys move them all, Delete deletes them all: each is one undo.
  Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste them (with the links among them) at the pointer.
- **Pan and jump:** drag with the middle button, hold Space and drag, or drag with a finger; pinch
  with two fingers to zoom.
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
- **A resource grid** on the left (0.5). `TimelineOptions.Columns` lists its columns: the resource's
  name (with its calendar, conflict count and lanes, as before), text, numbers (right-aligned, tabular
  figures), a badge in one of four tones, an avatar (initials on a category colour, a second line at
  the larger densities), and a load track (the work booked against the working time on screen, the
  over-booked part in the conflict colour; it sorts by that ratio). Click a header to sort (ascending, descending, off); drag
  a header's edge to resize its column, the pane's edge (anywhere down the grid) to resize the pane. Without `Columns` it is
  0.4's one Name column of 220 px.
- **Rows are a view** of the resources: a resource filter, a text filter (`FilterResources`, matched
  against the name and the text columns; the corner says "120 of 1,000 rows"), a sort, **groups**
  (`GroupBy`: a header row with a chevron, a count and a load strip across the time) or a **tree**
  (`ParentOf`: children indented under their parent). Folding glides the rows to their new places.
  Dragging, the keyboard, paste, the rubber band and Find all follow the rows as shown; a group header
  is not a drop target, and a dependency line to a hidden row is left out.
- **An event filter** (`EventFilter`) hides events or, with `FilterMode.Dim`, draws them at 25% and
  leaves them out of the rubber band.
- **Three layouts** for overlapping events: Stack (a lane each; the row grows), Pack (thinner lanes in
  one row height) and Overlap (drawn over each other, 4 px apart).
- **Continuous zoom** (0.5), from 480 px an hour (5-minute ticks) out to Quarters (a year across a
  screen). **Ctrl+wheel**, a trackpad or touch pinch, a double tap on empty space (one preset closer), Ctrl+= and Ctrl+- zoom about the pointer (the
  time under it stays under it), Ctrl+0 fits the project. Five presets (Hours, Days, Weeks, Months,
  Quarters), **Fit** (the project, or `ZoomToSelection`) and `ZoomToRange` glide there in 200 ms.
  The header picks its units by width (5 min, 15 min, hours, 3 h, 6 h, days, weeks, months, quarters,
  years); dragging snaps to 5 minutes from 120 px an hour, 15 minutes from 6. Under 6 px an hour the
  bars are drawn on a canvas: too small to drag, but quick to scroll and still clickable. A zoom moves
  the bars it keeps instead of rebuilding them.
- **A minimap** (`TimelineOptions.Minimap`): a strip under the timeline with the whole axis, how many
  events run at each moment (overlaps in the conflict colour), the ranges, now and the end. The visible
  window is a frame: drag it to pan, drag its edges to zoom, click elsewhere to centre there, or focus
  it (a slider) and use ← → (Shift for half a screen), Home, End, + and −.
- **A summary row** (`TimelineOptions.Summary`): pinned at the foot, a number per header tick of the
  events running there (`SummaryMode.Events`) or the working hours booked (`SummaryMode.Hours`), over
  the rows and events the filters leave; a small bar where a tick is too narrow for a number.
- **Resource histograms:** under a row, booked time against its capacity per tick (a hairline at
  capacity, the part above it in the conflict colour). Toggle one by the icon on the row's name or H
  on a focused row; `ShowHistogram`, `ShowAllHistograms`.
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
  named buttons and the selected one is the active descendant. The grid is a tree grid with one tab
  stop: ↑ ↓ move between rows, ← folds, → unfolds, Enter toggles; sortable headers carry `aria-sort`.
- **Motion.** After every edit each bar on screen glides from where it was to where the engine put
  it; the edited bar lands with a spring, and shakes if it now overlaps something. After Level the
  bars move as a wave across the screen. Zooming eases the bars in; showing the critical path fades
  the rest back. A system setting for reduced motion (or `Animate = false`) turns all of it off.
- **Callbacks** (0.7.0) for clicks, hovers, date clicks, drawn ranges, each drag's start, move and end, the
  selection, the time on screen and resources; see [Callbacks](#callbacks).
- **Edit rules and the time axis** (0.7.0): per-event and default edit flags, no-overlap events, an area an event
  must stay in, a valid range, hidden days and visible hours; see [Edit rules and the time axis](#edit-rules-and-the-time-axis).
- **Data in and out** (0.7.0 part 2, in their own assemblies, so a timeline that uses none of them carries none of
  their code); see [Data in and out](#data-in-and-out):
  - **Sources** (`Scheduling.Sources`): `SourceLoader` fetches only the time on screen (and a margin) from one or more
    `IEventSource`s (`FunctionSource`, `JsonFeedSource`, `IcsFeedSource`), as the user scrolls and zooms, a slice a
    frame, with a shimmer over time still loading, retries, enable and disable per source, and the edits sent back
    (`Changes()`, `MarkSaved`). 100,000 events in time load without a frame over 33 ms.
  - **Drag in** (`ExternalDrag`, in `Scheduling.Sources`): any HTML list's items dragged onto a timeline by mouse,
    finger (a long press) or keyboard, the row tinted and the bar it would make outlined; `AcceptDrop` refuses,
    `OnExternalDrop` makes it. `AllowEventTransfer` moves a bar from one timeline to another (`OnEventLeave`,
    `OnEventReceive`), each side one undo.
  - **iCalendar** (`Scheduling.Ics`): `Ics.Import` reads the .ics files Google, Outlook and Apple write (time zones
    from their VTIMEZONE rules, all-day events, folded lines, escapes) into events and warnings by line, and never
    throws; `Ics.AddTo` puts them on rows; `Ics.Export` writes a schedule any calendar app opens (UTC times, stable
    UIDs, lines folded at 75 octets).
  - **Export** (`Scheduling.Export`): CSV of the events or of the grid's rows as shown (quoting, a byte order mark,
    the same dates in every locale), a PNG of the chart drawn from the model (1x or 2x, in the theme's colours,
    tiled past a size), and a print layout (paper, orientation, N pages wide, the header and names on every page,
    title, date and page numbers) for the print dialog and so for a PDF. `OnExport` hears of every file first.
- **Repeating events** (0.7.0 part 3, `Scheduling.Recurrence`): series by RRULE (daily, weekly, monthly, yearly,
  ordinals, month days, counts and ends; `RecurrenceRule.Parse` never throws; 0.9.2: `TryParse` refuses a FREQ it does not
  support, such as HOURLY, rather than reading it as daily, and a date-only UNTIL keeps that whole day as RFC 5545 asks), exceptions and extra dates, series that
  never end, held only near the screen (`SeriesSet`); an edit of one occurrence asks `OnRecurringEdit` (this one, this
  and following, or all), each answer one undo; .ics files with RRULE, EXDATE, RDATE and RECURRENCE-ID in and out. See
  [Repeating, time zones and languages](#repeating-time-zones-and-languages).
- **Time zones** (0.7.0 part 3, `TimeKind.Utc` in the engine, zones from `Scheduling.TimeZones`): a schedule kept in
  UTC instants and shown in any IANA zone, live (`SetDisplayTimeZone`); a second zone's row in the header; a daylight
  saving day drawn 23 or 25 hours wide and marked; calendars that work their own zone's hours (`WorkCalendar.TimeZone`),
  counting real hours; nothing placed in the hour the clocks skip.
- **Languages** (0.7.0 part 3, `TimelineLocale`, ten languages in `Scheduling.Locales`): every word the timeline draws,
  names of days and months, the first day of the week and a 12 or 24 hour clock; any word overridden by the host;
  right to left (Arabic) everywhere, by mouse, finger and keyboard; `SetLocale` while it runs.

## Phones and touch

Since 0.6.1 every feature works on a phone, with a finger, on a small screen. Each pointer decides for
itself: a mouse does what it always did, a finger (`pointerType` touch or pen) does this:

| Gesture | What it does |
|---|---|
| Swipe, anywhere (a bar too) | Scrolls the timeline, with the browser's momentum. Nothing moves and nothing is created. |
| Tap a bar | Selects it: its card, its resize handles and its link dots appear (each 44 px to aim at), and its other bars are outlined, as hover does with a mouse. |
| Tap the selected bar | `OnEditRequest`, or rename in place when the host has no editor. |
| Long press a bar, then drag | The bar lifts (a shadow and a short vibration where the phone allows it) and moves; near an edge the timeline scrolls itself. |
| Long press a bar, then let go | Selection mode (taps add or take away, as Ctrl+click) and `OnContextMenu` with `Touch = true`. |
| Long press empty space, then drag | Draws a new event, as a mouse drag does; in selection mode, the selection box. |
| Long press empty space, then let go | `OnContextMenu` for that time and row (a milestone, paste). |
| Drag a handle or a dot | Resizes, moves the start or links, as with the mouse; the dots go above the bar (below on the top row). |
| Pinch; double tap empty space | Zooms about the fingers; one preset closer. |
| Long press a row's name | `OnRowContextMenu`. |

What a mouse does with a modifier key, a finger does through the menu: `ContextMenuArgs.Actions` says which of
`TouchActions` apply there (`SelectSeveral`, `PinHere`, `Unpin`, `MoveWhole`, `Milestone`, `Paste`, `Rename`, `Edit`,
`Delete`, `Copy`, `Cut`), and `timeline.RunTouchAction(action, args)` does it, as the user's own edit (one undo, through
`CanEdit`). `PinHere` and `MoveWhole` arm the next drag of that bar (Alt-drag and Shift-drag). `SelectionMode` is a
signal: show "3 selected · Done" while it is true and leave it with `ClearSelection()` or `SetSelectionMode(false)`.
`ContextMenuArgs` also carries `Touch` and the bar's rectangle (`Left`, `Top`, `Width`, `Height`); every hook's point is
moved where a 320 × 300 px popup fits in the window.

```csharp
var timeline = new TimelineModel(schedule, new TimelineOptions
{
    LongPressDelay = 450,          // ms, both long presses (the default)
    EventLongPressDelay = 500,     // on a bar; null: LongPressDelay
    SelectLongPressDelay = 350,    // on empty space; null: LongPressDelay
    CompactBelow = 640,            // narrower than this, the grid keeps its first column (0: never)
    OnContextMenu = a => menu.Value = a,   // a.Touch, a.Actions: offer RunTouchAction(...) for each
});
timeline.SetLongPressDelays(eventDelay: 800);   // while it runs (a settings page)
timeline.SetGridExpanded(true);                 // open the compact grid, as its › handle does
```

Below `CompactBelow` the grid shows its first column, narrow, and a › handle at its edge opens every column over the
bars (squeezed to fit) and ‹ folds them again (`Compact`, `GridExpanded`). The viewport takes `touch-action: pan-x
pan-y`, hover styles only apply where the device can hover, and the demos' pages keep inside the safe areas
(`viewport-fit=cover`). A host page should do the same: controls 44 px tall under `(pointer: coarse)`, no sideways
scroll at 360 px, and its own menus inside the screen. The audit before and after is
[docs/phone-audit.md](docs/phone-audit.md).

**The rule:** a demo is not done until it passes at phone size by touch (`PHONE=1 node bench/demos.mjs`, in CI).

## Callbacks

Since 0.7.0 a host can hear what the user does, as it happens. Each is a `TimelineOptions` property; set only the ones
you need, since a timeline with none carries none of their code. Every argument says whether a finger did it (`Touch`),
and the pointer ones carry `ClientX`/`ClientY` (moved where a 320 × 300 px popup fits).

| Callback | Argument | When it fires | Touch |
|---|---|---|---|
| `OnEventClick` | `EventClickArgs` | A click on a bar, after it is selected. | A tap on a bar. |
| `OnEventDoubleClick` | `EventClickArgs` | A double-click on a bar, before rename in place; `Handled = true` stops the rename. | A tap on the selected bar. |
| `OnEventHover` | `EventHoverArgs` | The pointer comes onto a bar or leaves it (`Entered`). | A bar is selected or let go. |
| `OnDateClick` | `DateClickArgs` | A click on empty chart space: `Time`, `SnappedTime`, `ResourceId`, `IsWorkingTime`. | A tap on empty space. |
| `CanSelect` | `SelectArgs` → `bool` | While a range is drawn on empty space (either mode): false shows it refused, and letting go does nothing. | While a long press and drag draws it. |
| `OnSelect` | `SelectArgs` | A range drawn on empty space was let go, with `SelectMode = SelectMode.Report`: `Start`, `End`, `ResourceId` and its rectangle. Nothing is made, and the range stays drawn. | A long press, a drag, let go. |
| `OnUnselect` | `SelectArgs` | The drawn range was cleared: Escape, a click elsewhere, `ClearSelectionRange()`. | A tap elsewhere. |
| `OnDragStart` | `DragArgs` | A bar's first movement (not the press), and before each arrow-key step (`Keyboard`). `Cancel = true` stops it. | The long press lifts the bar and it moves. |
| `OnDragMove` | `DragArgs` | While it moves, at most once a frame, with the snapped `Start`, `Work` and `ResourceId` it would drop at. Never for the keyboard. | The same. |
| `OnDragEnd` | `DragArgs` | It was let go (`Committed`), or Escape put it back (not committed). `Revert()` undoes a committed one. | The same. |
| `OnResizeStart`, `OnResizeMove`, `OnResizeEnd` | `DragArgs` | The same for an edge (`Edge` is `Start` or `End`; + and − are the keyboard's). | Dragging a handle. |
| `OnSelectionChanged` | `SelectionChangedArgs` | Once per change of what is selected, by any source: `EventIds`, `PrimaryId`, `SelectedLink`, `SelectionMode`. | `Touch`: the last pointer was a finger. |
| `OnVisibleRangeChanged` | `VisibleRangeArgs` | Once a scroll or zoom has rested 120 ms, and once after the first render: `Start`, `End`, `Scale`, `Preset`. | `Touch`: a swipe or pinch. |
| `OnResourceAdded`, `OnResourceChanged`, `OnResourceRemoved` | `ResourceArgs` | `AddResource`, `RenameResource` (`OldName`), `RemoveResource`, and their undo. | From code, not a gesture. |
| `OnEventLeave`, `OnEventReceive` (0.7.0 part 2, with `AllowEventTransfer` on both timelines) | `EventTransferArgs` | A bar was dragged from one timeline onto another: deleted on the one it left, made on the one it came to (each one undo); `From`, `To`, `OldEventId`, `NewEventId`, `Name`, `ResourceId`, `Start`, `Work`. | A long press and drag, `Touch`. |
| `SeriesSetOptions.OnRecurringEdit` (0.7.0 part 3, `Scheduling.Recurrence`) | `RecurringEditArgs` | An occurrence of a series was moved, resized, renamed or deleted (`Kind`); the edit shows already. `Series`, `OccurrenceDate`, `EventId`, `Choices`; answer `Apply(ThisOne \| ThisAndFollowing \| All)` now or later (a dialog), or `Cancel()` to put it back. Each answer is one undo step with the edit. Not set: this one. | A long press and drag on an occurrence. |
| `OnExport` (0.7.0 part 2) | `ExportArgs` | Before a file from `TimelineExport` (or a host's `.ics` through `TimelineExport.Save`) is saved: `Kind` (`Csv`, `Png`, `Print`, `Ics`), `FileName`, `MediaType`, `Text` or `DataUrl`. `Handled = true` keeps the browser from downloading it (to upload it instead). For a print, before the dialog. | From a button. |

The order, for a mouse drag: `OnDragStart` on the first movement, `OnDragMove` up to once a frame, the drop (one undo),
`OnDragEnd` with `Committed`. For an arrow key on a selected bar: `OnDragStart` (`Keyboard`), the step, `OnDragEnd`,
and no move. For a long press and drag with a finger: the same as the mouse, with `Touch`. A click selects first
(`OnSelectionChanged`), then `OnEventClick`.

```csharp
var timeline = new TimelineModel(schedule, new TimelineOptions
{
    OnEventClick = a => panel.Show(a.EventId, a.ClientX, a.ClientY),
    OnDateClick = a => status.Value = $"{a.SnappedTime:g} on {a.ResourceId}{(a.IsWorkingTime ? "" : " (off)")}",
    SelectMode = SelectMode.Report,                 // a drag on empty space draws a range; nothing is made
    CanSelect = a => a.End - a.Start <= TimeSpan.FromDays(5),
    OnSelect = a => form.OpenAt(a.Start, a.End, a.ResourceId, a.Left, a.Top),
    OnDragStart = a => a.Cancel = a.Event.Name == "Fixed",
    OnDragEnd = a => { if (a.Committed && !server.Accepts(a)) a.Revert(); },
    OnVisibleRangeChanged = a => LoadMore(a.Start, a.End),
});
timeline.AddResource("Night crew");              // and RenameResource, RemoveResource(id, moveEventsTo)
```

## Edit rules and the time axis

Also since 0.7.0, the timeline can say what may be edited and which time is shown.

| Option or method | What it does |
|---|---|
| `Editable`, `StartEditable`, `DurationEditable`, `ResourceEditable`, `AllowOverlap` (`TimelineOptions`, all true by default) | The defaults for every event. A bar that may not move shows a lock and refuses with a reason; `AllowOverlap = false` refuses a drop onto another event. |
| `ScheduledEvent.Editable` … `AllowOverlap` (`bool?`), set with `Schedule.SetEditFlags(id, EventEditFlags)` or `timeline.SetEditFlags` | One event's own choice; null takes the default. One undo. |
| `ScheduledEvent.ConstrainTo` (`EventArea`: `From`, `To`, `ResourceIds`, `Calendar`), set with `SetConstrainTo(id, area)` | Where it may go. While it is dragged the allowed area is lit and the rest dimmed; a drop outside is refused with what it broke. |
| `Schedule.EditableByDefault` | The engine's default for `Editable` (the timeline's `Editable = false` sets it). |
| `ValidRange` (`TimeWindow`: `Start`, `End`), `SetValidRange` | Time outside is hatched; the scroll, zoom and Today stop at it. |
| `HiddenDays` (`DayOfWeek[]`), `SetHiddenDays` | Those days take no width (an event on them shows as a thin seam); drags and new events skip them. |
| `VisibleHours` (`HourRange(from, to)`), `SetVisibleHours` | At Days and closer, each day shows only those hours, stretched over its width (a drag past the last hour lands the next morning); further out every hour shows. |

New tokens (both themes; a host may set them):

| Token | Light | Dark | For |
|---|---|---|---|
| `--tl-lock` | `#6b6a80` | `#c9c8d8` | The lock on a bar that may not move; the edges of the valid range and of a hidden-day seam. |
| `--tl-allowed` | `rgba(16, 185, 129, 0.1)` | `rgba(52, 211, 153, 0.12)` | The area an event may go to, while it is dragged. |
| `--tl-disallowed` | `rgba(60, 55, 90, 0.09)` | `rgba(0, 0, 0, 0.3)` | The rest, while it is dragged. |
| `--tl-out-of-range` | `rgba(90, 85, 140, 0.14)` | `rgba(255, 255, 255, 0.09)` | The hatch over time outside `ValidRange`. |

## Data in and out

0.7.0 part 2 brings data into a timeline and takes it out, in three assemblies beside `Scheduling.Timeline` (the
timeline itself gained only small hooks). Each is a project reference for now; the performance demo uses none of them.

| Assembly | What | The main API |
|---|---|---|
| `Scheduling.Sources` | Events from elsewhere, fetched by the time on screen; items dragged in from a list | `SourceLoader(schedule, SourceLoaderOptions)` with `Add(source)`, `Attach(timeline)`, `Remove`, `SetEnabled`, `Refetch`, `Changes()`, `MarkSaved` and (0.9.2) `Dispose()` (stops listening, cancels its requests, gives `EventKeys` back); `FunctionSource`, `JsonFeedSource(id, "/events?start={start}&end={end}")` (`{resources}` is reserved and always empty: the loader asks by time only), `IcsFeedSource(id, url)` (one download shared by the ranges asked together; 0.9.2: aborted only when every caller has cancelled); `ExternalDrag.Make(selector, payloadOf, ExternalDragOptions)` and `ExternalDrag.Connect(a, b)` |
| `Scheduling.Ics` | iCalendar files in and out (netstandard2.1: also on a server) | `Ics.Import(text, IcsImportOptions)` → `IcsImportResult` (`Events`, `Warnings`, `CalendarName`); `Ics.AddTo(schedule, events, resourceOf)` → `IcsPlaced`; `Ics.Export(schedule, IcsRange?, IcsExportOptions)` |
| `Scheduling.Export` | Files out of a timeline | `TimelineExport.EventsCsv`, `RowsCsv` (`CsvOptions`), `SaveCsv`, `Save`; `Png(timeline, PngOptions)`, `PictureSize`; `Print(timeline, PrintOptions)` → `PrintLayout`, `PrintPages` |

Their callbacks, besides the timeline's `OnEventLeave`, `OnEventReceive` and `OnExport` (see [Callbacks](#callbacks)):

| Callback | Argument | When it fires |
|---|---|---|
| `SourceLoaderOptions.OnLoading` | `bool` | Loading started (true) or everything asked for has come (false): for a host's spinner. |
| `SourceLoaderOptions.OnSourceLoaded` | `SourceLoadedArgs` | A source answered for a range: `SourceId`, `Range`, `Count`. |
| `SourceLoaderOptions.OnSourceFailed` | `SourceFailedArgs` | A fetch failed: `SourceId`, `Range`, `Error`, and `Retry()` for a host's retry button (0.9.2: for a failed resource list, `Range` is empty and `Retry()` asks for the resources again). |
| `ExternalDragOptions.AcceptDrop` | `ExternalDropArgs` → `bool` | While an item is over a row: false draws it refused, and letting go does nothing. |
| `ExternalDragOptions.OnExternalDragEnter`, `OnExternalDragLeave` | `ExternalDropArgs` | The item came onto a timeline or left it. |
| `ExternalDragOptions.OnExternalDrop` | `ExternalDropArgs` | It was let go on a row: `ItemKey`, `Label`, `Payload`, `Time`, `SnappedTime`, `ResourceId`, `Touch`, `Keyboard`. Set `Create = new ExternalCreate(name, work)` to make the event (one undo; `CreatedId`). |
| `IcsFeedSource.OnWarnings` | the warnings | A fetched calendar had lines it left out. |

```csharp
var loader = new SourceLoader(schedule, new SourceLoaderOptions { OnSourceFailed = a => retry.Value = a.Retry });
loader.Add(new JsonFeedSource("jobs", "/events?start={start}&end={end}"));
loader.Add(new IcsFeedSource("holidays", "/holidays.ics") { DefaultResource = "Site" });
loader.Attach(timeline);                                   // fetches the time on screen, then as it changes

using var drag = ExternalDrag.Make(".backlog li", key => backlog[key], new ExternalDragOptions
{
    Target = timeline,
    AcceptDrop = a => a.ResourceId != lockedCrew,
    OnExternalDrop = a => a.Create = new ExternalCreate(a.Label, TimeSpan.FromHours(4)),
});

var import = Ics.Import(text, new IcsImportOptions { UtcOffset = TimelineModel.UtcOffsetAt });
Ics.AddTo(schedule, import.Events, e => rows.IndexOf(e.Location));
var ics = Ics.Export(schedule, new IcsRange(from, to), new IcsExportOptions { CalendarName = "Crew plan" });

TimelineExport.SaveCsv(timeline, TimelineExport.RowsCsv(timeline, new CsvOptions { Separator = ';' }), "crews.csv");
TimelineExport.Png(timeline, new PngOptions { Scale = 2, FileName = "plan" });
TimelineExport.Print(timeline, new PrintOptions { Paper = PaperSize.A3, PagesWide = 2, Title = "Crew plan" });
```

What a host brings: the UI around them. The gallery's demos show plain versions of each: a source list with
checkboxes and a loading line, a retry button, the list items to drag (any element with `data-drag-key`), a file
picker and a text box for a calendar, the download buttons, and a box (`PreviewInto`) for the picture or the pages.

New tokens (both themes; a host may set them):

| Token | Light | Dark | For |
|---|---|---|---|
| `--tl-loading` | `rgba(110, 100, 170, 0.18)` | `rgba(255, 255, 255, 0.12)` | The shimmer over time still loading. |
| `--tl-drop` | `rgba(124, 58, 237, 0.10)` | `rgba(167, 139, 250, 0.16)` | The row an item from outside would land on. |
| `--tl-drop-refused` | `rgba(220, 38, 38, 0.10)` | `rgba(248, 113, 113, 0.16)` | The same row when `AcceptDrop` refuses it. |

The picture and the print read the theme's own `--tl-*` colours (`--tl-surface`, `--tl-text`, `--tl-grid`, the
`--tl-step-*` bar colours and so on) when they are drawn; a print always uses the light ones.

### Event ids

An event's id is its slot in `Schedule.Events`, a plain `int`. The rules (decided 2026-12-19; no API change):

- `AddEvent` always takes a new slot at the end, so ids grow and are never handed out twice by it.
- `RemoveEvent` keeps the slot: the event stays in `Events[id]` with `IsRemoved = true`, so an undo can bring it back
  under the same id. A deleted id is never reused. Skip removed events when you walk `Events`.
- `Unload` gives slots up for good, and `AddLoaded` (what `SourceLoader` uses) puts new events in them, so that a
  loader that keeps loading and dropping data keeps its memory bounded. After an unload, the same id can name a
  different event.
- To hold on to an event across loads (in a URL, a database, a selection you keep), use its outside id:
  `schedule.EventKeys?.KeyOf(id)` (and `SourceOf(id)`), which sources and imports fill in. Use the `int` id for
  everything inside one session: it is what every API, callback and change set takes.

### Prerendering and server rendering

The views draw their markup without a page, so a NetWasm.UI **publish-time prerender** (the app run in Node against an
in-memory DOM when the site is published) can include the timeline, the calendar and My schedule in a page's first HTML.
With no page, the scripts' exports do nothing and the views attach nothing (`TimelineView.HasPage` is false); the page
attaches them when the app starts there and hydrates. Hosts with their own `OnMount` code that takes DOM handles can check
`TimelineView.HasPage` too.

**0.10.0: per request on a .NET server.** `NetWasmScheduler.Timeline`, `.Calendar` and `.Locales` now carry two builds of
the same assembly: `net10.0-netwasm` (the browser's, unchanged: the performance demo's download is byte-identical) and
`net10.0`, which an ASP.NET Core app loads to render the views per request with NwUi.Server (`MapNetWasmUI<AppRoot>()`);
the browser app then hydrates the page. A browser-only app changes nothing. The design, what a host does and which
assemblies stay browser-only (Sources, Export, Assistant, My schedule, TimeZones) are in
[docs/server-rendering.md](docs/server-rendering.md); [samples/Scheduling.Ssr](samples/Scheduling.Ssr) renders a timeline
and a week calendar of the request's team from the server's store, and its smoke check runs in CI. Measured on the
4-core container (`bench/results/2026-12-19-ssr-0.10.0.md`; another build was running beside them, so read the
concurrent figures as upper bounds):

| | 1,000 bookings in the store (about 20 on a page) | 100,000 (about 2,050 on a page) |
|---|---:|---:|
| Server render, p50 / p95, one at a time | 6.0 / 9.4 ms | 34.7 / 46.2 ms |
| Server render, p50 / p95, 10 at once | 28.3 / 32.8 ms | 122.0 / 133.0 ms |

| 4G (9 Mbps, 85 ms), median of 5 | server-rendered | the same app, client only |
|---|---:|---:|
| Desktop: first paint; schedule on screen; interactive | 292; **268**; 1,324 ms | 1,280; 1,427; 1,427 ms |
| Phone (412 px, CPU slowed 4x): first paint; schedule on screen; interactive | 364; **329**; 1,600 ms | 1,420; 1,769; 1,769 ms |
| HTML on the wire (store of 20,000, about 410 bookings) | 36 KB | 1 KB |

The schedule is on screen about 1.1 s sooner on 4G, opened on today, and the page is interactive a little sooner too
(the client-only page still has to ask the API after it starts). The render's cost follows the bookings on the page, not
the size of the store.

**0.9.3: `TimelineOptions.InitialViewport`.** Without it, a timeline renders no rows and no bars until `timeline.mjs` has
measured its scroll box, so a prerendered page has the timeline's frame and header but an empty schedule, and the first
bars wait for the whole WebAssembly download (about 5 s on 4G rather than 0.5 s). Give it the size to assume:

```csharp
var model = new TimelineModel(schedule, new TimelineOptions
{
    InitialViewport = new TimelineViewport(1280, 800), // the timeline's whole box, CSS pixels: a desktop's
});
```

The model then starts as if the page had reported its scroll box at the top left (where a page's scroll box is before
its scripts run) with that size: the rows, header ticks and bars of the start of the axis are in the very first render,
in the prerender and in the browser's own first render, which is the same markup, so hydration keeps the prerendered
elements. The page's first real report replaces it (`ShowsInitialViewport` turns false); with the same size nothing is
rebuilt, with another size only what differs. Null (the default) keeps the old behaviour exactly.

- **A phone gets the same HTML as a desktop.** Pick a desktop size: wider or taller than the screen only renders a few more
  bars. Until the page measures the timeline the viewport carries `data-initial`, and the stylesheet draws the compact grid
  (its first column, a third of the timeline's box) on a screen under 640 px, the default `CompactBelow`, so a phone does
  not show the wide grid first. A size under `CompactBelow` would draw the compact grid on every screen. (0.10.1: a third
  of the box in whole pixels, the width the model measures, so the names column does not move as the app starts in a page
  with margins; 0.10.0 took a third of the screen.)
- **Now.** The now line, today's column and today's header mark wait for the measure: a publish-time prerender's "now" is
  the time it was made.
- **Weeks zoom** (under 6 px an hour) draws its bars on a canvas, so the first HTML has the rows and the header there, and
  the bars come with the scripts.
- **Open on a time (0.10.0).** `new TimelineViewport(1280, 800) { Start = today.AddHours(8) }` (or `Today = true`, and `At`,
  how far across: a third by default, as `GoTo`) makes the first render the window around that time, so the HTML shows the
  bars that matter before any script runs. A page's scroll box is at 0 then, so the header and the body are drawn offset
  (`data-opening` on the viewport; the stylesheet works the offset out from the box's own width, so a phone's narrower
  time area opens on the same time). `timeline.mjs` turns it into the real `scrollLeft` as it attaches, in the same frame:
  no smooth scroll, no jump, no blank frame, and hydration keeps every prerendered node. A host's own `GoTo` to the same
  time right after mount (or `GoToToday` after `Today`) then does nothing while the view has not moved. A publish-time
  prerender's "today" is the day it was made: give `Start` the date the host's own `GoTo` uses, and rebuild daily; on
  another day the browser's first render opens on its own date and the offset changes before the first frame.
  0.10.1: a zoom before the view mounts (`SetScale`, a preset, in the host's setup) keeps it opened on that time at the
  new scale, the window and the offset alike; 0.10.0 kept the first scale's offset, so the HTML showed another day.
- **A scroll on mount** (a `GoTo(today)` right after mount) without `Start` works from the initial size: it aims as it would
  with that size measured, and the prerendered bars stay until the scroll moves the window on; nothing goes blank.
- A host that copies `TimelineOptions` member by member (a wrapper that adds its own hooks) must copy `InitialViewport` too.

## Repeating, time zones and languages

0.7.0 part 3 adds three optional assemblies beside the timeline. A timeline that uses none of them carries none of
their code: the performance demo references none, and with no locale, zone or direction set nothing changes.

| Assembly | Public API |
|---|---|
| `Scheduling.Recurrence` (netstandard2.1, needs only the engine) | `RecurrenceRule` (`Frequency`, `Interval`, `ByDay` of `WeekdayRule(day, ordinal)`, `ByMonthDay`, `ByMonth`, `Count`, `Until`, `WeekStart`, `Ends`; `Weekly(days)`, `EveryNDays(n)`, `MonthlyOn(day)`, `EndingBefore`, `WithEnd`, `Parse(text, warnings)`, `TryParse`, `Expand(start, from, to)`, `FirstOnOrAfter`, `Occurs`, and `ToString()` as RRULE text). `RecurringSeries(id, name, resourceId, start, work, rule)`, immutable, with `WithName`, `WithResource`, `WithStart`, `WithWork`, `WithRule`, `WithException(s)`, `WithExtraDates`, `WithOverride(date, OccurrenceOverride)`, `WithSkipNonWorking`, `WithTag`, `OccurrencesIn`, `Exists`, `OccurrenceAt`. `SeriesSet(schedule, history, SeriesSetOptions { Margin, OnRecurringEdit })`: `AddSeries`, `UpdateSeries`, `RemoveSeries`, `Detach(eventId)`, `Find`, `SeriesOf`, `OccurrenceOf`, `EventOf`, `ShowRange`, `Held`, `LoadSeries`, `Changes()`, `MarkSaved()`, `SeriesChanged`, 0.9.2 `Dispose()` (stops listening to the schedule and history, gives `EventKeys` back; idempotent); `RecurringEditArgs`, `RecurringEditChoice`, `RecurringEditKind`, `Occurrence`. |
| `Scheduling.Sources` (part 2) | `SeriesTimeline.Attach(series, timeline)` (0.9.2: returns an `IDisposable` that stops it): holds the occurrences near the screen as the user scrolls, a piece a frame, and marks them on the bars and the card. 0.9.2: after the first range, the occurrences of a range the screen moved to are expanded in the next animation frame (not on top of the scroll handler's redraw), and a frame whose scroll work already spent more than `SeriesTimeline.BusyFrame` ms (8) waits, at most `MaxSkipped` (3) frames in a row. |
| `Scheduling.Ics` (part 2) | `Ics.AddTo(schedule, result, resourceOf, series)` reads RRULE, EXDATE and RDATE into a series and RECURRENCE-ID into a changed occurrence; `Ics.Export(schedule, series, range, options)` writes them back. |
| `Scheduling.TimeZones` | `TimeZones.Find(id)` (the runtime's `TimeZoneInfo` where it has zone data, else the browser's `Intl`, kept once found), `SourceOf(zone)`, `RuntimeHasZoneData`, `Common`, `LocalId()`, `Register(zone)`, `OffsetOfLocal(id)` (for `Ics`). |
| `Scheduling.Engine` | `TimeKind` (`Local`, the default, or `Utc`), `Schedule.TimeKind`, `Schedule.DisplayTimeZone`, `ToDisplay`, `FromDisplay`; `TimeZoneRules` (`Id`, `OffsetAt`, `ToLocal`, `ToUtc`, `IsSkipped`, `DayLength`, `Fixed(offset)`, `Utc`); `WorkCalendar.TimeZone`. |
| `Scheduling.Timeline` | `TimelineOptions.Locale`; `SetLocale`, `Locale`, `LocaleRevision`, `IsRtl`; `SetDisplayTimeZone`, `SetSecondaryTimeZone`, `DisplayZone`, `SecondaryTimeZone`, `ZoneNames`, `Shown(t)`, `When(t)`. `TimelineLocale` (`Name`, `NativeName`, `Days`, `ShortDays`, `Months`, `ShortMonths`, `FirstDayOfWeek`, `Clock24`, `AmPm`, `Direction`, the three date patterns, `Words` and `this[TimelineText]`, `With(text, word)`, `Copy(firstDay, clock24, direction)`, `English`, `Register`, `Find`, `All`; 0.9.1: `Plurals` and `Plural(count, forms)`, a word's form for a number, the forms separated by `|` in the rule's order, and `PluralForm(rule, count)`), `PluralRule` (0.9.1: `OneOther`, `OneUpToTwo`, `Single`, `Arabic`, `OneFewMany`; CLDR's rules, no ICU), `TimelineText` (260 words), `TimelineDirection`. |
| `Scheduling.Locales` | `TimelineLocales.German`, `French`, `Spanish`, `Italian`, `Portuguese`, `Dutch`, `Swedish`, `ChineseSimplified`, `Japanese`, `Arabic` (right to left), `All`, `RegisterAll()`. Each language is its own class, so an app that names one carries only that one. |

Repeating events are normal events: a series holds the occurrences near the screen (the screen and a margin each
side) as events with a dotted foot, so a series that never ends costs only what is shown, and every rule, link and
drag works on them. An edit of one asks `OnRecurringEdit`; with no handler it applies to that one. Each answer is one
undo step with the edit, and Cancel takes the edit back.

A schedule with `TimeKind = TimeKind.Utc` keeps UTC instants: the timeline draws real elapsed time and shows it in
`DisplayTimeZone` (the header, the cards, the drag pill, the exports). A calendar with a `TimeZone` works that zone's
wall-clock hours (08:00 in Stockholm all year round) and counts the work in them in real time, so a round-the-clock
day of 23 hours holds 23 hours of work. A time the clocks skip is read as after the change. The browser download has
no zone data in `TimeZoneInfo`, so `TimeZones.Find` asks `Intl.DateTimeFormat` there (one year of offsets at a time,
kept); on a server it uses `TimeZoneInfo`.

Every word the timeline draws is a `TimelineText` entry: the header, the status line, the hover card, tooltips and
aria labels, conflict messages and their fixes, refusals, link types and constraint names, touch action names, the
drag pill, link handles, the rename box, the minimap, CSV headers, the print title and page footer, and the picture's
text. A host changes one with `locale.With(TimelineText.Now, "Right now")`. In right to left the whole timeline is
mirrored: time runs right to left, the names stand on the right, a drag to the left is later, ← and → swap, and the
text reads the right way round. `SetLocale` changes all of it while the timeline runs, keeping the time in the
middle of the screen.

```csharp
var series = new SeriesSet(schedule, timeline.History, new SeriesSetOptions { OnRecurringEdit = a => asking.Value = a });
SeriesTimeline.Attach(series, timeline);
series.AddSeries(new RecurringSeries("walk", "Site walk", crew, start, TimeSpan.FromHours(2),
    RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO,WE,FR")));

var stockholm = TimeZones.Find("Europe/Stockholm")!;
var calendar = WorkCalendar.Standard();
calendar.TimeZone = stockholm;
var schedule = new Schedule(calendar, stockholm.ToUtc(monday)) { TimeKind = TimeKind.Utc, DisplayTimeZone = stockholm };
timeline.SetDisplayTimeZone(TimeZones.Find("America/New_York"));     // live: nothing moves
timeline.SetSecondaryTimeZone(TimeZones.Find("Asia/Tokyo"));         // a third header row

var timeline = new TimelineModel(schedule, new TimelineOptions { Locale = TimelineLocales.German });
timeline.SetLocale(TimelineLocales.Arabic);                          // right to left, live
timeline.SetLocale(TimelineLocale.English.Copy(firstDay: DayOfWeek.Sunday, clock24: false).With(TimelineText.Now, "Right now"));
```

What a host brings: the chooser for `OnRecurringEdit` (the gallery shows three buttons and Cancel), a zone and a
language picker, and its own page direction (`dir="rtl"` around the timeline is not needed: the locale mirrors it).

New tokens (both themes; a host may set them):

| Token | Light | Dark | For |
|---|---|---|---|
| `--tl-repeat` | `rgba(50, 40, 100, 0.55)` | `rgba(225, 220, 255, 0.6)` | The dotted foot of an occurrence of a repeating series. |
| `--tl-dst` | `#fde7c2` | `#5a3d0c` | The tag on a daylight saving day in the header. |
| `--tl-dst-text` | `#7a4a00` | `#ffd89a` | Its text. |

## Calendar

0.8.0 adds `Scheduling.Calendar` (package `NetWasmScheduler.Calendar`): calendar views on the timeline's own model. Part 1
brought the week, the day and the month; part 2 adds the agenda list, the year overview, resource columns, a span of days
and a span of weeks, a calendar kept in step with a timeline, events dragged between the two, and printing. A
`CalendarModel` wraps a `TimelineModel` (yours, shown beside it, or one it keeps out of sight), so the selection, the undo
history, the hooks (`OnEventClick`, `OnDateClick`, `OnSelect`, the drag callbacks, `OnSelectionChanged`, `OnEditRequest`,
`OnContextMenu`), `CanEdit`, the per-event flags, `ConstrainTo`, `ValidRange`, `HiddenDays`, `VisibleHours`, the colours,
the event sources and the repeating series are the timeline's, unchanged. It is its own assembly: the performance demo
does not reference it, and the timeline did not grow for it (its edit routes were made `internal` and shared through
`InternalsVisibleTo`; its words live after the timeline's in the shipped languages).

| View (`CalendarViewKind`) | What it shows |
|---|---|
| `Week`, `Day` | A time grid: a sticky header of days, an hour gutter, the all-day strip, the days as columns (three days on a phone). |
| `Days` (part 2) | `DayCount` days (2 to 14) as columns of hours from the date; `Next` and `Previous` move by as many. |
| `Month` | Six weeks of day cells: bars, dots and times, "+n more". |
| `Weeks` (part 2) | `WeekCount` weeks (2 to 8) of day cells as the month draws them, every day in the range (a sprint on one screen). |
| `List` (part 2) | An agenda: the events of `ListSpan` as rows under sticky day headings, the whole-day ones first; only the rows near the screen are drawn. |
| `Year` (part 2) | Twelve small months, each day tinted in five steps by `YearScale` (hours, count or a value of yours); needs `CalendarOptions.YearScale`. |

| Type | Public API |
|---|---|
| `CalendarModel` | `new CalendarModel(timeline, options)` or `new CalendarModel(schedule, options, timelineOptions)`. `Timeline`, `Schedule`, `History`, `Options`; `View`, `Date` (signals), `SetView(view)`, `GoTo(date)`, `Next()`, `Previous()`, `Today()`, `Shift(days)` (a month in the month view); `Title` ("8 to 14 December 2026" in the locale), `VisibleRange`, `RangeChanged`; `Days()`, `WeekStart(d)`, `WeekNumber(d)`, `WeekNumbers` (a signal); `Resources`, `SetResources(ids)`, `DefaultResource`; `MoveTo(id, start)`, `ResizeTo(id, end)`, `MakeAllDay(id, day)`, `Create(start, end, resourceId, name)`, `RequestEdit(id)`, `StartRename(id)`, `SelectionRange`, `ClearRange()`; `EventsOn(day)`, `TimeOf(e)`, `IsAllDay(e)`, `Passes(e)`; `Narrow`, `PhoneDay`, `MoreDay`, `Status`, `FocusDay`, `FocusMinute`, `Rtl`, `Word(text)`, `Layout` (everything the view draws, as plain lists). Part 2: `ListSpan`, `ShowEmptyDays`, `ListFocus` (signals), `ListRowsIn(day)`; `SetYearScale(scale)`, `YearScaleShown`, `YearLoadOf(year)` (hours and counts a day); `ResourceColumns` (a signal), `ColumnResourceIds()`; `DayCount`, `WeekCount`; `Sync(timeline, CalendarSync?)` (an `IDisposable`). |
| `CalendarOptions` | See the table below. |
| `CalendarView` | `new CalendarView(calendar).Render()`: the view, with `calendar.mjs` and `scheduler-calendar.css`. No toolbar: the title, the arrows, Today and the view switcher are the host's. |
| `CalendarLayout` | `Columns(...)` (events side by side in a day), `Lanes(...)` (bars across days), `VisibleLanes(count, capacity)`: the two layouts as plain arrays, public so a host or a test can check them. |
| `CalendarText`, `CalendarWords` | The calendar's 36 words (`Of(locale, text)`, `With(locale, lines)` for a host's own language, `Complete(locale)`); the ten shipped languages carry them. |
| `ListSpan` (part 2) | `Day`, `Week`, `Month`, `Days(n)` (1 to 62): the dates the list shows and steps by. |
| `YearScale` (part 2) | `Hours(full)`, `Count(full)`, `Custom(day => value, full)`: what tints a day of the year and the value that fills the fifth step (0: the busiest day's). |
| `CalendarSync` (part 2) | `CalendarFollows`, `TimelineFollows` (both true): which way `Sync` keeps the dates in step. |
| `DragAcrossArgs` (part 2) | `OnDragAcross`: `EventId`, `Name`, `ToTimeline`, `Start`, `ResourceId`, `Touch`, `Moved`, `Refused` (why not). |
| `CalendarPrint` (part 2, in `Scheduling.Export`) | `Print(calendar, CalendarPrintOptions?)` (through `OnExport` first, then the print dialog, or a preview) and `Pages(calendar, options)` (the layout only: `CalendarPrintLayout` with its `Pages`). `CalendarPrintOptions`: `View`, `Date`, `Periods`, `Paper`, `Orientation`, `Title`, `PrintedOn`, `Legend`, `LegendName`, `FirstHour`, `LastHour`, `PreviewInto`, `FileName`. |

| `CalendarOptions` | Default | |
|---|---|---|
| `View`, `Date` | `Week`, today | The view and the date it opens on. |
| `Resources`, `DefaultResource`, `EventFilter` | all, the first shown, none | Whose events show, whose a drawn event is, and a filter on top. |
| `SlotMinutes`, `SnapMinutes`, `HourHeight`, `ScrollToHour` | 30, 15, 48 px, 7 | The time grid's lines, the drag's step, an hour's height, the hour it opens at. |
| `WeekNumbers` | `None` | `Iso` or `Locale` week numbers in the month and on the week's corner. |
| `MaxEventsPerDay`, `OnMoreClick` | as fits, the calendar's own list | "+n more", and the host's own list for it. |
| `OnNavLink`, `OnVisibleRangeChanged` | open the day or week | A day's or week's number clicked; the dates shown changed. |
| `DaysOnPhone`, `NarrowBelow`, `MilestonesAllDay` | 3, 640 px, true | The phone layout and the all-day strip's milestones. |
| `ListSpan`, `ShowEmptyDays`, `NoEventsText` (part 2) | a week, false, the locale's | The list's dates, its empty days, what an empty list says. |
| `DayCount`, `WeekCount` (part 2) | 4, 2 | The spans of `Days` and `Weeks`. |
| `YearScale` (part 2) | null | What tints the year; null leaves the year's code out of the app (`Year` shows the month). |
| `ResourceColumns`, `ResourceColumnWidth` (part 2) | false, 120 px | A column per shown resource in the day and days views. |
| `DragWithTimeline`, `OnDragAcross` (part 2) | false, none | Events carried between this calendar and a `TimelineView` of its model. |

**The week and the day** are a time grid: a sticky header of days (each day's number a link), a gutter of hours, an
all-day strip in lanes ("+n more" past three, two on a phone) and the days as columns. Events that overlap share a
day's width, the earlier and longer first, and each spreads over the free columns to its right; a short event keeps
22 px. Today's column is tinted and the now line has a dot in the gutter. Outside the working hours of the calendars
shown is shaded, a day off is shaded whole, time ranges are bands, and a daylight saving day is drawn as it is: a
23-hour day hatches the hour that does not happen, and a 25-hour day repeats its hour in every column of the view (the
others hatch it). Drag a block to move it, drag either end to resize it, drag on empty time to add an event (or, with
`SelectMode.Report`, to report the range), drag a block up into the strip to make it all day or a bar down into the
hours to give it a time; Escape cancels. Every edit is one undo step, and every rule and hook applies.

**The month** is six weeks: other months' days quiet, today marked, bars across the days an event covers (cut where a
week or a "+n more" ends them, with square ends where they go on) and a dot and a time for an event within a day.
"+n more" calls `OnMoreClick` or opens the calendar's own list. A drag to another day keeps the time of day; a drag
across empty days adds an event over them; a bar's ends resize it. Week numbers (`Iso` or `Locale`) and day numbers
are links: `OnNavLink`, or by default that week or day opens.

**On a phone** (narrower than `NarrowBelow`) the week shows `DaysOnPhone` days: a swipe sideways moves a day at a time
and snaps, a swipe up and down scrolls, a tap selects, a long press lifts an event or draws a range, and a selected
event has round handles (44 px targets) at its ends. The month shows dots (three, then a count) for bars, a tap lists
the day's events under it (or calls `OnMoreClick`), "+n more" opens a panel at the bottom, and a swipe changes month.

**The keyboard**: arrows move between slots (or days, in the month) and, with an event selected, move it; Shift+↑↓
resize it; Enter adds an event at the focused slot (twice: first it selects what is there); F2 renames; Delete; Page Up
and Page Down go back and on; Home goes to today; Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A. The grid is an ARIA
grid (rows of slots, a cell a day, `aria-activedescendant`), and a live region says what happened.

**The list** (part 2) groups the events of its span under sticky day headings ("Today", "Tomorrow", then the date),
the whole-day ones first, an event over several days under each of them ("Day 2 of 3"); `ShowEmptyDays` keeps the days
with none. Only the rows near the screen are drawn, so 20,000 events scroll as 50 do. A click or a tap selects, ↑↓ walk
the rows, a swipe sideways changes the dates; nothing is dragged in a list.

**The year** (part 2) is twelve small months. Each day is tinted in five steps (`--cal-load-1` to `--cal-load-5`) by its
`YearScale`: `Hours()` (the work that day), `Count()` (its events) or `Custom(day => value, full)`; hovering or the
keyboard's day shows "10 June: 18 events, 93 h". A click on a day opens it, a click on a month's name opens the month, a
drag across days picks them (`OnSelect`, or a range drawn as an event's would be). A phone shows one month a row with
44 px days. An app that never makes a `YearScale` carries none of the year's code.

**Resource columns** (part 2, `ResourceColumns`) split each day of the day and days views into a column per shown
resource under a sticky row of names. A drop in another column moves the event to that resource through the timeline's
own routes (its own row: a move; another of its assignments: a reassign), with the flags, `CanEdit` and `OnConflict`,
one undo; a range drawn in a column is that resource's. Past `ResourceColumnWidth` a column the grid scrolls sideways
with the gutter and the names held; a phone shows two columns and a swipe moves by resource, on into the next day.

**In step with a timeline** (part 2): `calendar.Sync(timeline, options)` keeps one rule both ways: the time at the
middle of the timeline is inside the dates the calendar shows. Scroll or zoom the timeline past them and the calendar
goes to the dates that hold its middle; go to other dates in the calendar and the timeline scrolls to put their middle
there. Either move keeps the rule, so there is no loop. `CalendarSync { TimelineFollows = false }` (or
`CalendarFollows = false`) makes it one way; dispose the result to stop.

**Dragged between a calendar and a timeline** (part 2): with `DragWithTimeline` a block lifted in the calendar and carried
out of it lands on a row and a time of a `TimelineView` of the same model, and a bar lifted in that timeline and carried
out of it lands on a time slot, a day of the all-day strip or a day of the month. The drag is Scheduling.Sources' own
(`ExternalDrag.Connect(timeline)`, with `TimelineOptions.AllowEventTransfer`): a mouse or a pen at once, a finger after a
long press, a card that follows it, the timeline scrolling near its edges. Over the calendar a ghost block shows where it
would land; over the timeline the row is tinted and the bar it would make is outlined. A place the event's flags,
`CanEdit`, its `ConstrainTo` or the valid range refuse is drawn refused and the status line says why; a drop there does
nothing. Each drop is one move (one undo), through the timeline's routes, and `OnDragAcross` hears it. The list and the
year take no drops.

**On paper** (part 2): `CalendarPrint.Print(calendar, options)` in `Scheduling.Export` draws the month, the weeks, a week, the
days, a day or the list onto pages (A4, A3, Letter or Legal, either way up) with a title, the date, "Page n of m" and a key
to the colours, and prints through the timeline's print path (`OnExport` first, then the browser's print dialog, which
also saves a PDF), or previews into an element. A long list runs on over as many pages as it needs.

### How work-based scheduling maps to blocks

The engine schedules by work on a working calendar; the calendar draws where that work falls.

- An event's block runs from its start to its end, both shown in `DisplayTimeZone`. When it goes past a day it is cut
  into a block a day (square ends where it goes on), and the stretches outside its calendar's working time are hatched
  inside the block, so a 3-hour job started at 16:30 on an 08:00 to 18:00 calendar shows 16:30 to 18:00 worked, the
  night hatched, and 08:00 to 09:30 worked the next morning.
- An event is **all day** when it is a milestone (with `MilestonesAllDay`) or when it covers its calendar's whole
  working time from the first working instant of its first day to the last of its last day; it then sits in the strip
  (or the month's bars) for those days.
- **Move**: the drop is the event's "not before"; the engine starts it at the next working instant (a drop at 07:00 on
  an 08:00 calendar starts at 08:00; on a weekend, on Monday). Links, constraints and levelling apply as they do in the
  timeline.
- **Resize the end**: the work becomes the working time between the start and the drop, snapped; where that lands past
  the working day, the end is where the work ends and the status line says so.
- **Resize the start**: the start moves and the end stays (`TimelineModel.SetStart`).
- **Into the strip**: the event starts at the day's first working instant with a whole working day of work; **out of
  it**: it starts where dropped with an hour of work. Each is one edit, one undo.
- **Draw**: an event on `DefaultResource` with the work between the two ends on its calendar (at least the snap).

```csharp
var timeline = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
var calendar = new CalendarModel(timeline, new CalendarOptions
{
    View = CalendarViewKind.Week,
    WeekNumbers = WeekNumbering.Iso,
    OnMoreClick = a => ShowDayList(a.Date, a.Events, a.Left, a.Top),
});
Div(
    Div(Button(OnClick(calendar.Previous), "‹"), Button(OnClick(calendar.Today), "Today"), Button(OnClick(calendar.Next), "›"),
        H2(Text(() => calendar.Title)), Button(OnClick(() => calendar.SetView(CalendarViewKind.Month)), "Month")),
    new CalendarView(calendar).Render(),
    new TimelineView(timeline).Render());                          // the same events, selection and undo
```

What a host brings: the title bar (`calendar.Title`), the arrows and Today, the view switcher, a date picker
(`GoTo`), and, if it wants its own, the "+n more" popover (`OnMoreClick`) and the editor (`OnEditRequest`).

New tokens (both themes; a host may set them; the calendar also uses the timeline's `--tl-*`):

| Token | Light | Dark | For |
|---|---|---|---|
| `--cal-strip` | `rgba(90, 85, 140, 0.035)` | `rgba(200, 196, 255, 0.04)` | The all-day strip's background. |
| `--cal-quiet` | `rgba(90, 85, 140, 0.035)` | `rgba(0, 0, 0, 0.18)` | Another month's day in the month. |
| `--cal-quiet-text` | `#9a99ad` | `#6f6e86` | Its number. |
| `--cal-today-disc` | `var(--tl-accent)` | the same | Today's number. |
| `--cal-today-text` | `var(--tl-accent-text)` | the same | Its text. |
| `--cal-skip` | `rgba(90, 85, 140, 0.16)` | `rgba(200, 196, 255, 0.14)` | The hatch of an hour a daylight saving day skips or lacks. |
| `--cal-draft` | `rgba(124, 58, 237, 0.14)` | `rgba(167, 139, 250, 0.2)` | The range being drawn. |
| `--cal-draft-edge` | `rgba(124, 58, 237, 0.7)` | `rgba(167, 139, 250, 0.85)` | Its edge. |
| `--cal-picked` | `rgba(124, 58, 237, 0.1)` | `rgba(167, 139, 250, 0.14)` | Days being picked in the month or the strip. |
| `--cal-half` | `rgba(90, 85, 140, 0.06)` | `rgba(200, 196, 255, 0.05)` | The half-hour line. |
| `--cal-load-1` … `--cal-load-5` (part 2) | `#ece8fb`, `#d3c8f6`, `#b29ef0`, `#8b6ce6`, `#6539d6` | `#2b2744`, `#3d3373`, `#5443a3`, `#7259d2`, `#9a7ef6` | The year's five steps of load, lightest to busiest. |
| `--cal-load-ink` (part 2) | `#ffffff` | `#120f22` | A day's number on the two busiest steps. |

## Assistant

0.9.0 adds `Scheduling.Assistant` (package `NetWasmScheduler.Assistant`): questions and proposals over a schedule, with
**no model, no network call and no key inside**. It answers in plain words and in data, proposes a change worked out on a
copy of the schedule, previews it as ghosts on the timeline or the calendar, and applies it as one undo step only when a
person accepts. `ScheduleTools` describes every question and proposal as a tool with a JSON Schema and runs a call from
JSON, so a host can hand the tools to whatever model it uses; `QuickAsk` reads short English questions by rule, for a
page with no model at all. It is its own assembly: the performance demo does not reference it, and the timeline did not
grow for it (it edits through the timeline's internal routes, shared through `InternalsVisibleTo`; its 76 words live after
the calendar's in the shipped languages).

| Type | Public API |
|---|---|
| `ScheduleAssistant` | `new ScheduleAssistant(timeline, AssistantOptions?)` or `new ScheduleAssistant(schedule, AssistantOptions?)`. `Schedule`, `Model`, `History`, `Options`, `Locale`, `Now`, `Revision`. Questions: `FindEvents(EventQuery)` → `EventResult`, `FindFreeTime(FreeTimeQuery)` → `FreeTimeResult`, `LoadSummary(from, to, resources?)` → `LoadResult`, `Conflicts(from?, to?)` → `ConflictResult`, `CriticalPath()` → `CriticalPathResult`, `WhatChanged(sinceRevision)` and `WhatChanged(sinceTime)` → `ChangesResult`, `Explain(eventId)` → `Explanation`; `StatusOf(eventId)`, `StatusWord(status)`, `Span(start, end)`, `ChangeText(change)`. Proposals (each a `Proposal`, nothing changes): `ProposeMove(eventId, newStart, resourceId?)`, `ProposeReassign(eventId, resourceId)`, `ProposeResize(eventId, work)`, `ProposeCreate(name, resourceId, start, work)`, `ProposeRemove(eventId)`, `ProposeLevel(from?, to?, resources?)`, `ProposeResolve(conflict)` or `ProposeResolve(conflictKey)`, `ProposeFit(eventId, FreeTimeQuery)`; 0.9.1, the same worked out a slice a frame (about 8 ms each, the page drawing between; the same result as the one-piece form): `ProposeLevelAsync(from?, to?, resources?, IProgress<double>?, CancellationToken)`, `ProposeResolveAsync(conflict or conflictKey, IProgress<double>?, CancellationToken)`, `ProposeFitAsync(eventId, FreeTimeQuery, IProgress<double>?, CancellationToken)`; `FindProposal(id)`, `Accept(proposal, touch)` (one undo step, labelled with the proposal; 0.9.1: a levelling accepted on the revision it was made sets the delays it found in one propagation rather than levelling again), `Reject(proposal, touch)`. 0.9.2: `Dispose()` stops recording changes for `WhatChanged`. |
| `AssistantOptions` | `Now`, `Locale`, `NotesOf` (text `explain_event` and the search read), `CanEdit` (asked of every change a proposal makes), `ValidRange`, `AtRiskMargin` (1 day), `MaxResults` (50); hooks `OnProposalPreview`, `OnProposalAccepted`, `OnProposalRejected` (`ProposalArgs`: `Proposal`, `Touch`). |
| `EventQuery` | `Text`, `ResourceIds`, `From`, `To`, `Status` (`EventStatus`: `Late`, `AtRisk`, `InProgress`, `Done`, `NotStarted`, flags), `HasConflict`, `IsCritical`, `IsMilestone`, `Repeating`, `MinDuration`, `MaxDuration`, `Where`, `Sort` (`EventSort`), `Descending`, `Limit`, `Offset`. |
| `FreeTimeQuery` | `ResourceIds` (all of them free at once), `Duration` (1 h), `From`, `To`, `WorkingTimeOnly` (true: each person's working calendar), `Hours`, `Limit`. |
| Results | All `AssistantResult`: `Summary` (a sentence in the locale), `EventIds`, `ResourceIds`. `EventResult.Events` (`EventMatch`) and `Total`; `FreeTimeResult.Slots` (`FreeSlot`: `Start`, `End`, `Length`, `ResourceIds`); `LoadResult` (`Resources` of `ResourceLoadLine`: `Booked`, `Capacity`, `Percent`, `OverloadedDays`; `TotalBooked`, `TotalCapacity`, `Busiest`, `Quietest`); `ConflictResult` (`ScheduleConflict`: overlaps, broken links, missed deadlines, each with a `Key`); `CriticalPathResult` (`CriticalStep`s); `ChangesResult` (`EventChange`s); `Explanation` (`ExplainFact`s: what it waits for, what waits for it, its calendar, its constraint, its deadline, its lane, with the event each points to). |
| `Proposal` | `Id`, `Kind` (`ProposalKind`), `Label`, `Summary`, `Changes` (`ProposalChange`: `EventId`, `Name`, `Kind`, `KnockOn`, `Before`, `After`), `Removes` and `Creates` (conflicts), `EndBefore`, `EndAfter`, `BaseRevision`, `IsStale`, `Refused`, `Reason`. |
| `ProposalPreview` | `timeline.Preview(proposal)` or `calendar.Preview(proposal)` (extension methods in `ProposalPreviews`): ghosts where each change would land (`--tl-proposal`), the bars it moves outlined (0.9.1: on a timeline, only those near the rendered window, drawn again as it scrolls, so a preview of thousands costs what is on screen). `Current`, `Changed` (a signal), `Proposal`, `IsOpen`, `Accept(touch)`, `Reject(touch)`. Any edit, or another preview, drops it. |
| `ScheduleTools` | `new ScheduleTools(assistant, ScheduleToolsOptions?)`. `Describe()` (`ToolDefinition`: `Name`, `Description`, `InputSchema`, `SampleInput`), `DescribeJson()`, `Invoke(name, jsonArguments)` → compact JSON; 0.9.1: `InvokeAsync(name, jsonArguments, CancellationToken)` runs `propose_level`, `propose_resolve` and `propose_fit` a slice a frame (the others as `Invoke`), a cancel answering `{"error":{"code":"cancelled"}}`; (paged, at most `MaxItems` items and `MaxChars` characters), `LastResult`, `FindResource(text)`. Bad input answers `{"error":{"code":"bad_input","message":…,"field":…}}` (also `unknown_tool`, `bad_json`, `not_found`, `failed`); it never throws. |
| `ScheduleToolsOptions` | `RequireHumanAccept` (true: `accept_proposal` answers `waiting_for_person` and calls `OnAcceptRequested`), `OnAcceptRequested`, `MaxItems` (20), `MaxChars` (8,000), `Calendar` (previews and `go_to_date` there too), `OnSelect`, `OnGoToDate`. |
| `QuickAsk` | `Parse(text, assistant, words?)` → `QuickAskResult` (`Understood`, `Tool`, `Arguments`, `Message`, `Suggestions`), `Run(text, tools, words?)`, `Suggestions(assistant or timeline, words?)` (questions built from the schedule's own names). `QuickAskWords` (`English`, `Register`, `Find`) for a host's own phrasings. |
| `AssistantText`, `AssistantWords` | The 76 words (`Of(locale, text)`, `With(locale, lines)`, `Complete(locale)`); the ten shipped languages carry them. |

**The 19 tools**: `find_events`, `find_free_time`, `load_summary`, `list_conflicts`, `critical_path`, `what_changed`,
`explain_event` (questions); `propose_move`, `propose_reassign`, `propose_resize`, `propose_create`, `propose_remove`,
`propose_level`, `propose_resolve`, `propose_fit` (proposals, previewed, nothing changed); `select_events`, `go_to_date`
(the view); `accept_proposal`, `reject_proposal`. Each schema is plain JSON Schema (types, `required`, `enum`, `minimum`,
`maximum`, descriptions), and each validates its own sample. Times go in and out as ISO 8601 in the schedule's zone.

**A proposal is the same edit on a copy.** `Schedule.Copy()` (the engine's, new in 0.9.0) takes the schedule as it is,
the proposal makes its edit there with the same rules, and the difference is the list of changes: the event asked for
and everything that moves with it (knock-on), the conflicts it removes and makes, and where the plan ends. Accept applies
the same edits through the timeline's own routes (flags, `CanEdit`, the valid range) as one undo step, labelled with the
proposal; Undo puts everything back exactly. A proposal made before another edit (`IsStale`) is applied as its inputs say
(the event's new place, the levelling's options), so it still does what it said, from where things are now.

**Wiring a model.** Hand `tools.Describe()` to the model as its tool list; when it calls one, pass the name and the JSON to
`tools.InvokeAsync` (or `tools.Invoke`) and give it the answer. Leave `RequireHumanAccept` on: the model can propose and preview, but the change waits
for a person's Accept (`OnAcceptRequested` shows the card). The gallery's `assistant-tools` demo plays the model's part by hand.

**Large proposals without a stutter (0.9.1).** A levelling of a whole plan copies the schedule, levels it and finds the
conflicts before and after: hundreds of milliseconds at 20,000 events. `ProposeLevelAsync` (and `ProposeResolveAsync`,
`ProposeFitAsync`, `ScheduleTools.InvokeAsync`) does the same work in slices of about 8 ms with a short pause between them (so a frame is painted), on the
page's one thread (no worker, no thread), reporting 0 to 1 to an `IProgress<double>` and stopping at a `CancellationToken`;
an edit while it works starts it again on the new schedule. Its result equals the one-piece form's.

```csharp
sealed class Report(Action<double> set) : IProgress<double> { public void Report(double f) => set(f); }  // called on the page's thread

var cancel = new CancellationTokenSource();       // a Cancel button calls cancel.Cancel()
var proposal = await assistant.ProposeLevelAsync(progress: new Report(f => done.Value = f), cancel: cancel.Token);
timeline.Preview(proposal);                    // the ghosts near the screen; Accept is one undo step, every frame in time
```

| Demo | `?demo=` | What to try |
|---|---|---|
| Find events by a question | `assistant-ask` | Ask "late tasks" or tap a suggestion; a move question previews a ghost |
| Load and conflict summary | `assistant-load` | Pick a range; a conflict selects its events |
| Find free time | `assistant-free` | Add people and a length; a slot shows as a band |
| Explain an event | `assistant-explain` | Explain Testing; a fact's link jumps to the event |
| Preview a proposal | `assistant-preview` | Propose a fix, Accept, then one Undo; 0.9.1: Add a year of work, Level the whole plan (a progress line, Cancel), Accept |
| Tools for a model | `assistant-tools` | Run a tool's sample; `propose_move` then `accept_proposal` waits for the person |

## My schedule

0.9.0 adds `Scheduling.MySchedule` (package `NetWasmScheduler.MySchedule`): one person's own schedule, made for a phone.
**Today** is a next-up card (a minute timer, "Starts in 20 min", a bar while it runs) and an agenda: whole-day items on
top, the free time between events, a now marker, and a few of tomorrow's. **Week** is a strip of seven days with a load
of one to three dots (swipe it by a week, tap a day) over the day's agenda, or the calendar's day or three-day grid.
**Month** is a grid of days with a dot per event. What the planner changed since the person last looked is marked (New,
Moved with where it was, Removed) until they tap "Got it" or "Mark all seen". Actions go to the host through hooks:
progress, notes, a swap request, time off. It is its own assembly on the timeline and the calendar: the performance demo
does not reference it, and its 59 words live after the assistant's in the shipped languages.

| Type | Public API |
|---|---|
| `MyScheduleModel` | `new MyScheduleModel(timeline, MyScheduleOptions)` or `new MyScheduleModel(schedule, options, timelineOptions?)`. `Timeline`, `Schedule`, `Calendar` (its day and three-day grid), `Options`, `ResourceId`, `Name`, `Locale`, `Rtl`, `Now`, `Today`, `LastLooked`, `Count`; signals `Tab`, `DayView`, `Day`, `Month`, `Minute`, `Open`, `TimeOffOpen`, `Status`. Reading: `IsMine(e)`, `EventsOn(day)`, `NextUp()` → `MyNext`, `Agenda(day)` and `Tomorrow()` → `MyItem`s (`Kind`: `TimeOff`, `AllDay`, `Event`, `Free`, `Now`, `Empty`), `Week(anyDay)` and `MonthDays()` → `MyDay`s (`Load` 0 to 3, `Over`, `Dots`, `Off`, `Pending`), `WeekdayNames()`, `DayTitle(day)`, `WeekTitle(day)`, `MonthTitle`, `Detail(e)`, `Duration(span)`, `Word(text)`. Moving: `SetTab(tab)`, `GoTo(day)`, `SetDayView(view)`, `ShiftWeek(n)`, `ShiftMonth(n)`, `WeekStart(day)`. Changes: `Changes()` → `MyChange`s (`Kind`, `EventId`, `Key`, `Name`, `OldStart`, `OldEnd`), `MarkOf(eventId)`, `ChangesText()`, `MarkSeen()`, `Acknowledge(eventId, touch)`, `Forget(key)`. Actions: `CanProgress(eventId)`, `Start(eventId, touch)`, `Finish(eventId, touch)`, `SetProgress(eventId, percentDone, touch)`, `NoteOf(eventId)`, `SaveNote(eventId, text, touch)`, `SwapState(eventId)`, `AskSwap(eventId, note, touch)`, `TimeOff()`, `AskTimeOff(first, last, reason, touch)`, `Tap(eventId, touch)`, `Close()`, `Tick()`, `Refresh()`; 0.9.2: `Dispose()` stops listening to the schedule and stops its effects. |
| `MyScheduleOptions` | `ResourceId`, `Now`, `StartView` (`Today`), `DayView` (`Agenda`; `Day`, `ThreeDays`), `Days` (14: the days the index holds around the shown one), `UpcomingMinutes` (10) and `OnUpcoming(args, minutes)`, `OnRangeNeeded(from, to)` (for `SourceLoader.Show`), `Cache` and `CacheKey`, `EventKey` (a key that survives reloads, such as `SourceLoader.KeyOf`), `DetailOf`, `OnEventTap`, `Progress` (true) and `OnProgress`, `OnNote` and `NoteOf`, `OnAcknowledge`, `OnSwapRequest` and `SwapStateOf`, `OnTimeOffRequest` and `TimeOff` (`MyTimeOff`: `Start`, `End`, `State`, `Reason`), `ShowFree` (true), `MinFree` (30 min), `TomorrowCount` (3). |
| `MyScheduleView` | `new MyScheduleView(model).Render()`: the screen, with `myschedule.mjs` and `scheduler-my.css` (`--my-*` tokens over the timeline's `--tl-*`, light and dark). Tabs at the bottom under 560 px, an event's sheet from the bottom, 44 px targets, right to left in Arabic. |
| `IMyScheduleCache`, `MyScheduleCache` | `Get(key)`, `Set(key, value)`: what the person last saw, kept between visits. `MyScheduleCache.LocalStorage(prefix)` (the browser's) and `Memory()`. |
| `MyText`, `MyWords` | The 59 words (`Of(locale, text)`, `With(locale, lines)`, `Complete(locale)`). |
| Related, outside the assembly | `SourceLoader.Show(from, to)` (Scheduling.Sources: load a range with no timeline on screen) and `Ics.ExportPerson(schedule, resourceId, range?, options?)` (Scheduling.Ics: a person's own and assigned events as one `.ics`, named after them). |

**Progress goes through the timeline's own edit path.** Start sets 10 %, the chips 25, 50 and 75 %, Done 100 %; each is
asked of the event's flags, `CanEdit` and read-only, is one undo step, and calls `OnProgress`. A refusal says "Not
allowed" in the status line and changes nothing. A note, a swap and time off change nothing in the schedule: they go to
the host (`OnNote`, `OnSwapRequest`, `OnTimeOffRequest`), and the host's answer comes back through `NoteOf`, `SwapStateOf`
and `TimeOff` (waiting, approved, declined); approved time off is a day off on the person's row, a waiting one is hatched.

**Changed since I looked.** With a `Cache`, the model keeps what the person saw (each event's key, start and end, and the
range they had loaded). On the next visit an event they had not seen in that range is New, one with another start or end
is Moved ("Was Thu 13:30"), and one gone from it is Removed; the first visit sees everything. "Got it" (`Acknowledge`,
`OnAcknowledge`) clears one mark, "Mark all seen" (`MarkSeen`) all of them.

**The clock.** The next-up card ticks at each whole minute (`myschedule.mjs`), pauses while the page is hidden and catches
up when it is shown again; `OnUpcoming` is called once per event when it comes within `UpcomingMinutes`.

| Demo | `?demo=` | What to try |
|---|---|---|
| My day | `my-day` | Tap next up, Start it, open the week; switch to العربية or 日本語 |
| Week strip | `my-week` | Swipe the strip a week (loaded from a source as it goes), tap a day, the 3-day grid, the week as a `.ics` |
| Mark progress | `my-progress` | Start, 50 %, Done, Undo; the locked audit and Training refuse |
| Ask to swap | `my-swap` | Ask to swap; the planner approves or declines in the controls |
| Time off request | `my-time-off` | Ask for days off; the planner approves: the days turn off |
| What changed since I looked | `my-changes` | Got it on a moved event; the planner moves another; Mark all seen |

## Feature demos

**https://james-j-li.github.io/netwasm-scheduler/demos/** is a gallery of 121 small demos, one feature
each: a schedule of a few rows where the feature is in plain sight, two or three things to try that
tick themselves off as you do them (worded for a finger on a touch screen), the switches that matter, and the C# that sets it up (cut from
the demo's own source when it is built, so it cannot drift). Each page is the component itself in
plain HTML, with no UI library around it, in light or dark.

| Group | Demo | `?demo=` |
|---|---|---|
| Editing | [Create and delete](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=create-delete) | `create-delete` |
|  | [Rename in place](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=rename) | `rename` |
|  | [Move and resize](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=move-resize) | `move-resize` |
|  | [The keyboard](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=keyboard) | `keyboard` |
|  | [Undo and redo](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=undo-redo) | `undo-redo` |
|  | [Read-only and vetoes](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=read-only-veto) | `read-only-veto` |
|  | [Menu and editor hooks](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=hooks) | `hooks` |
| Look | [Bar styles and colours](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=bar-styles) | `bar-styles` |
|  | [Density and zebra rows](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=density) | `density` |
|  | [Dependency lines](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=dependency-modes) | `dependency-modes` |
|  | [Theming and dark mode](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=theming) | `theming` |
|  | [Bar content](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=bar-content) | `bar-content` |
| Links | [Link by dragging](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=link-drag) | `link-drag` |
|  | [Link types](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=link-types) | `link-types` |
|  | [Select a link](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=link-select) | `link-select` |
|  | [Loops are refused](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=loop-refusal) | `loop-refusal` |
|  | [The critical path](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=critical-path) | `critical-path` |
| Rules | [Constraints](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=constraints) | `constraints` |
|  | [Deadlines](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=deadlines) | `deadlines` |
|  | [Pinned events](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=pinned) | `pinned` |
|  | [Backward scheduling](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=backward) | `backward` |
|  | [As late as possible](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=alap) | `alap` |
|  | [Conflict prompts](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=conflict-prompts) | `conflict-prompts` |
| Rich events | [Time ranges and deadlines](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=time-ranges) | `time-ranges` |
|  | [Progress](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=progress) | `progress` |
|  | [Milestones](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=milestones) | `milestones` |
|  | [Several at once](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=multi-select) | `multi-select` |
|  | [Copy, cut and paste](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=clipboard) | `clipboard` |
| Work | [Several resources on one event](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assignments) | `assignments` |
|  | [Effort-driven work](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=effort-driven) | `effort-driven` |
|  | [Split events](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=split-events) | `split-events` |
|  | [Buffers](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=buffers) | `buffers` |
| Engine | [Working calendars](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendars) | `calendars` |
|  | [Working hours and breaks](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=work-hours) | `work-hours` |
|  | [Holidays and exceptions](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=holidays) | `holidays` |
|  | [Levelling](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=levelling) | `levelling` |
|  | [Levelling options](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=level-options) | `level-options` |
|  | [The change log](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=change-log) | `change-log` |
|  | [The same engine on a server](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=server) | `server` |
|  | [The first render, before the page measures](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=initial-viewport) (0.9.3) | `initial-viewport` |
| Grid | [Grid columns](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=columns) | `columns` |
|  | [Filters](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=filter) | `filter` |
|  | [Groups](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=groups) | `groups` |
|  | [A tree of resources](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=tree) | `tree` |
|  | [Row menu](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=row-menu) | `row-menu` |
|  | [Layouts for overlaps](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=layouts) | `layouts` |
| Navigation | [Continuous zoom](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=zoom) | `zoom` |
|  | [The minimap](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=minimap) | `minimap` |
|  | [The summary row](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=summary) | `summary` |
|  | [Resource histograms](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=histograms) | `histograms` |
|  | [Find and reveal](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=find) | `find` |
|  | [20,000 and 100,000 events](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=big-data) | `big-data` |
| Touch | [Touch gestures](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=touch-gestures) | `touch-gestures` |
|  | [Long press settings](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=long-press-settings) | `long-press-settings` |
|  | [Compact grid on small screens](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=compact-grid) | `compact-grid` |
|  | [Multi-select mode](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=multi-select-mode) | `multi-select-mode` |
| Callbacks | [Click and hover callbacks](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=click-hover) | `click-hover` |
|  | [Date click](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=date-click) | `date-click` |
|  | [Range select](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=range-select) | `range-select` |
|  | [Drag lifecycle](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=drag-lifecycle) | `drag-lifecycle` |
|  | [Selection and visible range callbacks](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=selection-range) | `selection-range` |
|  | [Add and remove resources](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=resources) | `resources` |
| Limits | [Per-event edit flags](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=edit-flags) | `edit-flags` |
|  | [No-overlap events](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=no-overlap) | `no-overlap` |
|  | [Constrain to a window](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=constrain-to) | `constrain-to` |
|  | [Valid range](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=valid-range) | `valid-range` |
|  | [Hidden days](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=hidden-days) | `hidden-days` |
|  | [Visible hours](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=visible-hours) | `visible-hours` |
| Sources | [Function source](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=function-source) | `function-source` |
|  | [Lazy loading](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=lazy-loading) | `lazy-loading` |
|  | [Failed load and retry](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=load-retry) | `load-retry` |
|  | [Several sources](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=several-sources) | `several-sources` |
|  | [Load, edit, save](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=load-edit-save) | `load-edit-save` |
| Drag in | [Drag in from a list](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=drag-from-list) | `drag-from-list` |
|  | [Accept or refuse a drop](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=accept-drop) | `accept-drop` |
|  | [Two timelines](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=two-timelines) | `two-timelines` |
| Import and export | [Import a calendar file](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=import-ics) | `import-ics` |
|  | [Export to a calendar file](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=export-ics) | `export-ics` |
|  | [Export to CSV](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=export-csv) | `export-csv` |
|  | [Export to an image](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=export-png) | `export-png` |
|  | [Print and PDF](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=print-pdf) | `print-pdf` |
| Repeating | [Weekly pattern](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=weekly-pattern) | `weekly-pattern` |
|  | [Rules and exclusions](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=rules-and-exclusions) | `rules-and-exclusions` |
|  | [Edit one or all](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=edit-one-or-all) | `edit-one-or-all` |
|  | [A calendar file with repeats](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=ics-repeats) | `ics-repeats` |
| Time and language | [Display time zone](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=display-time-zone) | `display-time-zone` |
|  | [Two zones in the header](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=two-zones) | `two-zones` |
|  | [Daylight saving day](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=dst-day) | `dst-day` |
|  | [Languages](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=languages) | `languages` |
|  | [First day and clock](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=first-day-and-clock) | `first-day-and-clock` |
|  | [Plural forms](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=plural-forms) | `plural-forms` |
|  | [Right to left](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=right-to-left) | `right-to-left` |
| Calendar | [Week view](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-week) | `calendar-week` |
|  | [Day view](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-day) | `calendar-day` |
|  | [All-day strip](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-all-day) | `calendar-all-day` |
|  | [Overlapping events](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-overlap) | `calendar-overlap` |
|  | [Create and move in the week](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-create-move) | `calendar-create-move` |
|  | [Month view](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-month) | `calendar-month` |
|  | [More events in a day](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-more) | `calendar-more` |
|  | [Day links and week numbers](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-nav-links) | `calendar-nav-links` |
|  | [One calendar per resource](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-per-resource) | `calendar-per-resource` |
|  | [Calendar and timeline on one model](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-and-timeline) | `calendar-and-timeline` |
|  | [Agenda list](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-list) | `calendar-list` |
|  | [Year overview](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-year) | `calendar-year` |
|  | [Resource day view](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-resources) | `calendar-resources` |
|  | [Four-day view](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-days) | `calendar-days` |
|  | [Two-week grid](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-weeks) | `calendar-weeks` |
|  | [Calendar follows the timeline](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-sync) | `calendar-sync` |
|  | [Print a calendar](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-print) | `calendar-print` |
|  | [Drag between calendar and timeline](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=calendar-timeline-drag) | `calendar-timeline-drag` |
| Assistant | [Find events by a question](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-ask) | `assistant-ask` |
|  | [Load and conflict summary](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-load) | `assistant-load` |
|  | [Find free time](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-free) | `assistant-free` |
|  | [Explain an event](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-explain) | `assistant-explain` |
|  | [Preview a proposal](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-preview) | `assistant-preview` |
|  | [Tools for a model](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=assistant-tools) | `assistant-tools` |
| My schedule | [My day](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-day) | `my-day` |
|  | [Week strip](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-week) | `my-week` |
|  | [Mark progress](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-progress) | `my-progress` |
|  | [Ask to swap](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-swap) | `my-swap` |
|  | [Time off request](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-time-off) | `my-time-off` |
|  | [What changed since I looked](https://james-j-li.github.io/netwasm-scheduler/demos/?demo=my-changes) | `my-changes` |

The demos live in `src/Scheduling.Demos` (`DemoCatalog.All`), apart from any page, so another site,
such as the BlaizioNw website, can show them in its own chrome. `bench/demos.mjs` opens every one of
them in Chromium on each CI run, on a desktop and on two phones by touch (see [Run it](#run-it)).

## What is in it

| | |
|---|---|
| `src/Scheduling.Engine` | The engine (package `NetWasmScheduler.Engine`). netstandard2.1 with no dependencies, so the same assembly runs in the browser and on any .NET server. It handles working-time calendars per resource (hours, days, holidays); the four dependency types with lag or lead; date constraints, deadlines and pinned events; and forward or backward scheduling. It reschedules incrementally after a move, a resize, an added or removed event. It also finds lanes and overlaps per resource, keeps the critical path current, levels resources (`Level`), and provides undo and redo (`EditHistory`). |
| `src/Scheduling.Timeline` | The timeline component, for NetWasm.UI (package `NetWasmScheduler.Timeline`): `TimelineModel` and `TimelineView`, with `timeline.mjs` and `scheduler-timeline.css`. Its colours are `--tl-*` tokens that default to a Blaizio or shadcn-style theme (`--background`, `--border`, `--primary`, `--chart-1` and so on), so it takes the look of the page it is on. |
| `src/Scheduling.Sources` | 0.7.0 part 2: `SourceLoader` and the sources (`FunctionSource`, `JsonFeedSource`, `IcsFeedSource`), with `sources.mjs`; `ExternalDrag`, with `external.mjs`. |
| `src/Scheduling.Ics` | 0.7.0 part 2: iCalendar import and export (`Ics`), netstandard2.1 needing only the engine (and, since part 3, `Scheduling.Recurrence` for repeats), its own VTIMEZONE rules (no `TimeZoneInfo` in a browser download). |
| `src/Scheduling.Export` | 0.7.0 part 2: `TimelineExport` (CSV, PNG, print), with `export.mjs`. |
| `src/Scheduling.Recurrence` | 0.7.0 part 3: repeating events (`RecurrenceRule`, `RecurringSeries`, `SeriesSet`, `OnRecurringEdit`), netstandard2.1 with no dependencies but the engine. |
| `src/Scheduling.TimeZones` | 0.7.0 part 3: `TimeZones.Find`, IANA zones from `TimeZoneInfo` or, in a browser with no zone data, from `Intl` (`zones.mjs`). |
| `src/Scheduling.Locales` | 0.7.0 part 3: `TimelineLocales`, ten languages for the timeline (de, fr, es, it, pt, nl, sv, zh-Hans, ja, ar), and since 0.8.0 the calendar's words in each. |
| `src/Scheduling.Calendar` | 0.8.0: the calendar (package `NetWasmScheduler.Calendar`): `CalendarModel` and `CalendarView` on a `TimelineModel` (week, day and month; since part 2 the list, the year, resource columns, days and weeks, `Sync` with a timeline and drags between them), with `calendar.mjs` and `scheduler-calendar.css`. `CalendarPrint` is in `Scheduling.Export`. |
| `src/Scheduling.Assistant` | 0.9.0: questions, proposals and tools over a schedule (package `NetWasmScheduler.Assistant`): `ScheduleAssistant`, `ProposalPreview`, `ScheduleTools` (19 tools, JSON Schemas, its own small JSON reader and writer), `QuickAsk`, with `assistant.mjs` and `scheduler-assistant.css`. No model, no network. |
| `src/Scheduling.MySchedule` | 0.9.0: one person's own schedule on a phone (package `NetWasmScheduler.MySchedule`): `MyScheduleModel` and `MyScheduleView` (today, week, month, changes since, actions through hooks), with `myschedule.mjs` and `scheduler-my.css`. |
| `src/Scheduling.Demos` | The feature demos (`DemoCatalog`): 121 small demos in twenty groups, each a schedule, a model, controls, steps that tick themselves and its own code. Host-neutral: no page, no styles. |
| `src/Scheduling.Web` | The performance demo at `/performance/` (a generated project, plus a toolbar and a status bar around the component). It does not carry the feature demos, so its download stays the timeline's own. |
| `src/Scheduling.Gallery` | The feature demo gallery at `/demos/` (`?demo=<id>`), its own app (`Gallery.cs`, `wwwroot/app.css`): every demo in `Scheduling.Demos`, in plain HTML. |
| `site/` | The website: the home page (`index.html`), the documentation at `/docs/`, made from this file and `docs/server-rendering.md` (`build.mjs`; a new `## ` heading here needs a place in its `pages`), and the home page's pictures (`screenshots.mjs`). |
| `samples/Scheduling.Server` | The engine on a server. You POST a project as JSON and get it back scheduled, or levelled if you ask; since 0.7.0 part 2 it also serves an event feed of 100,000 events by range and takes the edits back. |
| `tests/` | 128 engine tests, 15 server tests and 350 demo tests (see [Tests](#tests)). |
| `bench/timeline.mjs` | The browser benchmark (Playwright). It has 150 correctness checks, so it cannot measure a broken page: drops, undo, Level, the keyboard, find, the hover card, Ctrl+wheel zoom, the end marker, that reduced motion animates nothing, Focus and All lines, create, rename, delete and undo, the left edge, read-only, the veto, both hooks, density; and since 0.4: linking by dragging the handle, the loop refusal, selecting a line and Delete and undo, the progress grip and keys, milestone create and move, the rubber band, a group move as one undo, copy and paste with links, `Edit` as one undo, ranges (global, deadline, resource) and their toggle, pinch zoom, `SelectMany` and `BarContent`; and since 0.5: sorting (and `aria-sort`), column and pane resize, the row filter and its count, Dim and the rubber band, Hide, Pack and Overlap row heights, Load values, folding a group in one frame, the grid's keyboard, a drag while grouped, sorted and filtered, the tree, and the download's size budget; and since 0.5's navigation: the header's units at ten scales, the five presets, Fit, the snap step, a drag between presets, a zoom sweep, the minimap's frame (drag, edge, click, keys), the summary row against an independent count, a histogram's toggle, H and over-capacity part, the Load sort and the pane's edge half way down; and since 0.6: the four link types by the half of the target, an Alt-drag pin and its undo, bars on second resources, split events in parts and buffers, dragging a part and a second resource's bar, and a drop at 100,000 events with every rule in play (assignments, effort, splits and buffers included) under 16 ms; and since 0.6.1, on a Pixel 7 by touch: the page fits, a swipe on a bar scrolls and changes nothing, a long press moves a bar, the end handle resizes, a dot links, a pinch zooms, a long press held still opens the menu in selection mode, and swiping at 20,000 events keeps every frame under 33 ms; and since 0.7.0, on the gallery's bench page (`?bench=callbacks`, every callback set and logged): each callback's order and arguments for a mouse drag, a resize, Escape, `Revert()`, a click, an arrow key and a scroll, no frame over 33 ms while `OnDragMove` runs, and by touch on a Pixel 7 the tap, empty-space tap, long-press range, long-press drag and swipe, each with `Touch`; and on a folded axis (`?bench=timeline&hidden=1`: no weekends, 7–19, a valid range): no weekend or night ticks, flings, Ctrl+wheel zooms and drags under 33 ms, drops that land on shown time, a bar dragged one day from a Friday that starts on the Monday at the same time of day, and the scroll stopping at the valid range; and since 0.7.0 part 2, on `?bench=sources` and `?bench=drag`: scrolling through a year of 100,000 lazily loaded events with every frame under 33 ms, the events held never past the cap and no request for time already held, five list items carried over 20,000 events under 33 ms, and on a Pixel 7 a swipe on the list that scrolls it and a long press that drops an item on a row; and since 0.7.0 part 3, on `?bench=repeats`, `?bench=timeline&zone=Europe/Stockholm` and `?bench=timeline&locale=ar`: five years of a never-ending daily series on each of 200 rows scrolled with every frame under 33 ms and the occurrences held bounded, the recurring chooser by touch on a Pixel 7, a scroll across Stockholm's 23-hour day (drawn 23/24 as wide and marked) and drags aimed at 02:30 of it that land after the change, and in Arabic the names on the right, a scroll, drags to the left that move bars later, and on a Pixel 7 a long-press drag to the left and a swipe. `bench/screenshots.mjs` retakes the pictures in `docs/`. `bench/demos.mjs` checks the feature demos (it runs in CI; the benchmark does not). |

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

Measured in headless Chromium on a 4-core 2.1–2.3 GHz Xeon container (no GPU), Release build (the 2026-12-08 runs of 0.5.0: the navigation runs, `*-0.5.0-navigation.txt`, for the download, scrolling, the zoom sweep, the minimap and the summary row; the earlier 0.5.0 runs, or the run a row names, for the rest). The raw
output is in [`bench/results/`](bench/results). A laptop with a GPU will do better; compare runs on
one machine.

| | 20,000 events, 1,000 resources | 100,000 events, 5,000 resources |
|---|---|---|
| WebAssembly download | 889 KB (280 KB gzipped); 1,061 KB before the size work, 1,006 KB in 0.4, 777 KB in 0.3, 652 KB in 0.2 | the same |
| Generate and schedule the project, in the browser | 43 ms | 122 ms |
| First bars on screen (from navigation) | 259 ms | 291 ms |
| Scroll at any zoom: frames over 33 ms | 0 of 239 | 0 of 239 |
| A continuous zoom sweep, Hours to Quarters and back, a wheel step every frame: frames over 33 ms | 0 of 179 | 0 of 179 |
| Scroll with the minimap, the summary row and 50 histograms: frames over 33 ms | 0 of 239 | 0 of 239 |
| The minimap's density (C#, one column a pixel); the summary row and 50 histograms (C#) | 0.5 ms; 3.1 ms | 2.0 ms; 5.0 ms |
| Dragging: frames over 33 ms | 0 (0.4.0) | 0 to 1 |
| With 200 time ranges, a 500-event selection and `BarContent`: scroll and drag, frames over 33 ms | 0 (0.4.0) | - |
| 0.7.0 part 3 (`*-0.7.0-part3.txt`): five years of 200 never-ending daily series; a scroll and drags across a 23-hour day in a UTC schedule; right to left, scroll and drags (and by touch on a Pixel 7): frames over 33 ms | 0 of 3,346; 0 of 170 and 0 of 478; 0 of 599, 0 of 239 (0 of 189) | - |
| Dragging the whole 500-event selection: frames over 33 ms; the drop (one undo) | 0 of 156; 11 ms | 0 of 160; 14 ms |
| Grouped, filtered, four columns: scroll, frames over 33 ms | 0 to 1 of 239 | 0 of 239 |
| Sorting every row (C#) | 1.9 ms | 3.3 ms |
| Folding a group (125 rows; 625 at 5,000): rows rebuilt; frames over 33 ms | 0.8 ms; 0 | 1.1 ms; 0 |
| A drop: engine + re-render | 0.5 + 1.4 ms (0.4.0) | 1.4 + 2.1 ms |
| A drop, until the next frame is painted (bars start gliding in that frame) | 13 ms | 14 ms |
| A drop with the critical path shown, until the next frame | 14 ms (was 27) | 14 ms (was 164) |
| Critical path, first computation | 21 ms | 112 ms |
| Level everything (engine; until the glide starts) | 68 ms; 189 ms (10,285 overlaps) | 440 ms; 596 ms (51,443 overlaps) |
| 0.8.0 part 1, the calendar (`*-calendar-0.8.0-part1.txt`, `bench/calendar.mjs`): a month of 20,000 events, twelve months on and back and a drag; a week of 2,000 (1,824 blocks), a scroll, a drag, a resize and a drawn event; on a Pixel 7 by touch, a swipe, a long press that draws, a handle, a long press that moves and "+n more": frames over 33 ms | 0 of 241; 0 of 564; 0 of 324 | - |
| 0.8.0 part 2, the calendar's new views (`*-calendar-0.8.0-part2.txt`): a list of 20,000 events in a month scrolled top to bottom (at most 51 rows drawn); a year of 20,000 events over five years, four years on and back and a drag across five days; a resource day of 40 columns over 2,000 events scrolled both ways and a drag to the next column; on a Pixel 7 the list, a day of the year and a long press into the next column: frames over 33 ms; the year's navigation (C# + patch) | 0 of 504; 0 of 31, 10.5 ms at most; 0 of 504; 0 of 222 | - |
| 0.9.0, the assistant and My schedule (`*-assistant-0.9.0*.txt`, `bench/assistant.mjs`): each of eight questions on 20,000 events, best of three after the first (find, late, free time, load, conflicts, critical path, what changed, explain); a levelling proposal over 530 events previewed (530 ghosts) and accepted, then one Undo; on a Pixel 7 by touch the same, then My schedule with 5,000 events for one person: the agenda scrolled and the week strip swiped eight weeks on and four back: frames over 33 ms | 2.6, 2.6, 0.2, 8.3, 1.5, 10.5, 0.0 and 6.4 ms; 1 of 46 (the proposal: a copy, a level and two conflict passes, 295 ms in one frame) and 1 of 44 (Accept, 76 ms); 1 of 49 and 1 of 47; 0 of 218 and 0 of 340 | - |
| 0.9.1, large proposals without a stutter (`*-assistant-0.9.1.txt`): the levelling proposal over 530 events through `ProposeLevelAsync`, a slice a frame (465 ms from the click to the answer, 47 ghosts drawn, those near the screen), then Accept (8.8 ms: the delays found set in one propagation); the same by touch on a Pixel 7 (630 ms; Accept 9 ms); the eight questions and My schedule as in 0.9.0. On the timeline's sections run alone three times each (`SECTION=`): lazy loading through a year, five years of 200 daily series, right to left: frames over 33 ms | 0 of 70 and 0 of 44 (0.9.0: 1 and 1); 0 of 84 and 0 of 45; lazy loading 0 to 3 of 1,329 (each at 33.4 to 33.5 ms: one missed vsync); the series 15 to 60 of 3,346 before `Unload` placed what is left once, 0 to 28 after (its share of a CPU profile from 1.3 s to 0.4 s); right to left 0 to 4 of 599, varying with the shared machine's load | - |
| 0.9.2, five years of 200 daily series (`bench/sections.mjs … 10 repeats`): frames over 20 ms in 0 of 10 runs, 0 late frames (0.9.1: 2 of 10 runs each with one 33 ms frame, both in a C# re-render: the occurrences were expanded inside the scroll handler that redraws a chunk); `SECTION=repeats` 0 of 3,346 over 33 ms, max 16.8 ms | - |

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
7. **One long event made every query on its row slow** (0.9.4). A window query searched by start from the window's
   start less the row's longest event, so a 646-day booking beside 50,000 short jobs made each query read everything
   after it: 890 µs a query near the end of the row, against 10 µs without it (native .NET). The few events far longer
   than the rest (up to 16, when they are more than twice as long as the next) are now kept apart and read first:
   11.6 µs, the same hits in the same order.
8. **A re-render's garbage was mostly strings for bars that had not changed** (0.9.4). Each pass rebuilt every bar's
   class string and shape and sent the bench a JSON string from every row. Comparing the inputs as bits and
   reporting once after paint took a scroll's re-render of 100,000 events from 42.4 KB allocated to 15.7 KB, and the
   same window again from 33.9 KB to 5.7 KB (native .NET); in the browser at a quarter of the CPU, a re-render while
   scrolling down or diagonally takes about 12% less C# time, and none less sideways, where most bars are new.

## Use it

### Install

Both packages are on nuget.org. Releases are prereleases for now, so add `--prerelease`:

```sh
dotnet add package NetWasmScheduler.Timeline --prerelease   # the timeline, in a NetWasm.UI app
dotnet add package NetWasmScheduler.Engine --prerelease     # the engine alone, e.g. on a server
```

[NetWasmScheduler.Timeline](https://www.nuget.org/packages/NetWasmScheduler.Timeline) brings the
engine and NetWasm.UI, and links its stylesheet and script for you. It needs the .NET SDK 10.0.303 or
later and `NetWasm.Sdk` in `global.json`:

```json
{
  "sdk": { "version": "10.0.303", "rollForward": "latestFeature" },
  "msbuild-sdks": { "NetWasm.Sdk": "0.17.0" }
}
```

[NetWasmScheduler.Engine](https://www.nuget.org/packages/NetWasmScheduler.Engine) is
netstandard2.1 with no dependencies, so any .NET app can use it.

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
var link = new Signal<DependencyRequestArgs?>(null);
var timeline = new TimelineModel(schedule, new TimelineOptions
{
    ColourOf = e => e.ResourceId % 8,          // eight colours, --tl-step-0..7
    Now = TimelineModel.LocalNow,              // optional: a "now" line (DateTime.Now works, but is bigger)
    Density = TimelineDensity.Default,         // Compact, Default, Comfortable
    DependencyMode = DependencyMode.Focus,     // Off, Focus, All
    CanEdit = r => r.Kind != EditKind.Delete,  // asked before each edit the user makes
    OnContextMenu = a => menu.Value = a,       // draw your own menu at a.ClientX, a.ClientY
    OnEditRequest = a => editing.Value = a,    // and your own editor beside the bar
    OnDependencyRequest = a => link.Value = a, // a line double-clicked, or Enter on a selected line
    BarContent = e => new BarContent(e.Name, Detail: "Crew A", Badge: e.PercentDone > 0 ? $"{e.PercentDone:P0}" : null),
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

// 0.5: the resource grid, filters, groups, a tree and layouts.
var grid = new TimelineModel(schedule, new TimelineOptions
{
    Columns =
    [
        TimelineColumn.Name("Crew", 190),
        new() { Id = "role", Header = "Role", Width = 110, Kind = ColumnKind.Text, Value = r => ((Crew)r.Tag!).Role },
        new() { Id = "status", Header = "Status", Kind = ColumnKind.Badge, Value = r => ((Crew)r.Tag!).Status, Tone = r => RangeTone.Accent },
        new() { Id = "load", Header = "Load", Kind = ColumnKind.Load, Sortable = false },
    ],
    GroupBy = r => ((Crew)r.Tag!).Department,     // or ParentOf = r => ... for a tree
    Layout = EventLayout.Stack,                    // Pack, Overlap
    Minimap = true, Summary = SummaryMode.Events,  // 0.5: the strip and the row at the foot
});
grid.Sort("role", SortDirection.Ascending);        // SortColumn, SortDirection are signals
grid.SetColumnWidth("role", 140); grid.GridWidth.Value; grid.SetGridWidth(480);
grid.FilterResources("weld");                      // name and text columns; null clears it
grid.ResourceFilter.Value = r => r.Id % 2 == 0;
grid.EventFilter.Value = e => e.PercentDone < 1; grid.FilterMode.Value = FilterMode.Dim;
grid.SetGroupBy(null); grid.Collapse("Paint"); grid.ExpandAll(); grid.IsCollapsed("Paint");
grid.SetLayout(EventLayout.Pack);
var load = schedule.LoadOf(crew.Id, from, to);    // Booked, Available, Ratio
grid.RefreshGrid();                                // after the data behind a column changed

// 0.5: navigation.
timeline.SetScale(2.5);                            // px an hour, 0.055 to 480; Scale is a signal
timeline.ZoomToPreset("Months");                   // Hours, Days, Weeks, Months, Quarters; ZoomTo(0..2) as before
timeline.ZoomToFit(); timeline.ZoomToSelection(); timeline.ZoomToRange(from, to);
timeline.SetMinimap(true); timeline.SetSummary(SummaryMode.Hours);
timeline.ShowHistogram(crew.Id, true); timeline.ShowAllHistograms(false);
schedule.LoadSeries(crew.Id, from, TimeSpan.FromDays(1), 7, booked, available);   // per bucket

// 0.4: links, progress, milestones, ranges, several at once (each edit one undo).
timeline.Link(cut.Id, paint.Id, lag: TimeSpan.FromHours(2));   // false, and LastAction says why, on a loop
timeline.SetLag(cut.Id, paint.Id, TimeSpan.Zero);
timeline.Unlink(cut.Id, paint.Id);
timeline.SetPercentDone(cut.Id, 0.6);
timeline.Create(early.Id, projectStart.AddDays(5), TimeSpan.Zero, "Handover");   // a milestone
timeline.Edit(paint.Id, name: "Paint", work: TimeSpan.FromHours(6), percentDone: 0.25);   // one undo for all
timeline.Edit(paint.Id, asSoonAsPossible: true);              // clears its "not before"
timeline.AddRange(new TimeRange("stop", "Maintenance", projectStart.AddDays(7), projectStart.AddDays(8), Tone: RangeTone.Warning));
timeline.AddRange(new TimeRange("ship", "Ship by", projectStart.AddDays(30), projectStart.AddDays(30), Tone: RangeTone.Danger));
timeline.AddRange(new TimeRange("away", "Training", projectStart.AddDays(2), projectStart.AddDays(4), ResourceId: crew.Id));
timeline.SelectMany([cut.Id, paint.Id]); timeline.Copy(); timeline.Paste(crew.Id, projectStart.AddDays(10));
timeline.DeleteSelection();

// 0.6: rules, calendars, assignments, splits, buffers, levelling options (each edit one undo).
timeline.SetConstraint(paint.Id, ConstraintType.MustFinishOn, projectStart.AddDays(3).AddHours(9));
timeline.SetDeadline(cut.Id, projectStart.AddDays(2)); timeline.Pin(cut.Id); timeline.Unpin(cut.Id);
var evenings = new WorkCalendar([new WorkInterval(TimeSpan.FromHours(17), TimeSpan.FromHours(22))], DayOfWeek.Monday, DayOfWeek.Tuesday);
evenings.AddException(new CalendarException("Shutdown", projectStart.AddDays(14), projectStart.AddDays(18)));
timeline.SetCalendar(paint.Id, evenings);                 // its own calendar; null: its resource's again
timeline.AddAssignment(paint.Id, crew.Id, units: 0.5);    // also on Crew 1, half time; SetUnits, Reassign, RemoveAssignment
timeline.SetEffortDriven(paint.Id, true);                 // duration = work / total units
timeline.Split(cut.Id, projectStart.AddHours(3), TimeSpan.FromHours(4));   // stops at 11:00 for 4 working hours; Join(id)
timeline.SetBuffers(cut.Id, TimeSpan.FromHours(1), TimeSpan.FromHours(2)); // set-up and clean-up
timeline.SetPriority(cut.Id, 900);                        // 0 to 1000 (500 by default): booked first by Level
LevelResult? levelled = timeline.Level(new LevelOptions
{
    From = projectStart, To = projectStart.AddDays(14), Resources = [crew.Id], // null: everything may move
    RespectPriority = true, AllowSplits = true, MaxDelay = TimeSpan.FromDays(5),
});
var conflict = new Signal<ConflictArgs?>(null);
var asking = new TimelineModel(schedule, new TimelineOptions
{
    // An edit that breaks a rule asks first: a.Kind, a.Message, a.Fixes (Label, Consequence, Apply()), a.ClientX/Y.
    OnConflict = a => conflict.Value = a,
});
```

The view fills its container: give it a parent with a height, as the demo's `.app` does.

**Several timelines on one page.** Each timeline reports its own scroll and size from mount to unmount (0.9.3), so a
`GoTo`, `ScrollTo`, `CentreOn` or a calendar sync on one that the pointer is not over renders there at once, and a
resize (a phone turned) reaches every timeline. Every call from C# to `timeline.mjs` names its timeline: a summary row,
histograms, the minimap, a zoom, a glide, the edit and sort animations, a pulse, a shake, a rename box and a bar's place
land on the timeline they are for, attached or not (before 0.9.3 several of them landed on whichever timeline the
pointer was last over: a timeline with its summary off cleared the other one's).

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

Events may also carry `"percentDone"` (0 to 1, returned as given) and `"workHours": 0` for a milestone
(returned with `"milestone": true`, its start equal to its end).
A dependency may carry `"type"` (`"FinishToStart"`, the default, `"StartToStart"`, `"FinishToFinish"` or
`"StartToFinish"`) and a negative `"lagHours"` (a lead). An event may carry `"constraint"` (`"StartNoEarlierThan"`,
`"StartNoLaterThan"`, `"FinishNoEarlierThan"`, `"FinishNoLaterThan"`, `"MustStartOn"`, `"MustFinishOn"` with a
`"constraintDate"`, or `"AsLateAsPossible"`), a `"deadline"` and a `"pinnedStart"`. `"direction": "Backward"`
with a `"deadline"` schedules the project back from that date.
The response gives each event's start, end, lane, overlap, slack and critical flag, its constraint and
whether it is violated, its deadline and whether it is missed, and whether it is pinned; every link with
its type, lag and `"slipHours"` (how far a pinned event breaks it); the project's first start and end;
and which events levelling delayed. A dependency cycle is answered 422, naming its events.

0.6 adds, by name: a calendar's `"hours"` (several `{ "start", "end" }` stretches a day) and `"exceptions"`
(`{ "name", "first", "last", "working", "hours" }`), and an event's own `"calendar"`; an event's `"units"` on its
resource, `"assignments"` (`{ "resource", "units" }` for each other resource), `"effortDriven"`, `"splits"`
(`{ "offsetHours", "gapHours" }`), `"bufferBeforeHours"`, `"bufferAfterHours"` and `"priority"` (0 to 1000); the
request's `"levelOptions"` (`from`, `to`, `resources`, `events`, `respectPriority`, `allowSplits`, `maxDelayHours`,
with `"level": true`). The answer gives each event these back, with each assignment's `lane` and `conflict`, its
`durationHours`, its `segments` (start and end of each part), `bufferStart` and `bufferEnd`; and `moves`, every event
levelling moved (`id`, `from`, `to`, `delayHours`, `split`).

0.7.0 part 2 adds an event feed (100,000 generated events on 500 resources through 2027) for `JsonFeedSource`:

```sh
curl -s 'localhost:5000/events?start=2027-03-01T00:00:00&end=2027-03-08T00:00:00&resources=r1,r2'
curl -s localhost:5000/resources
curl -s localhost:5000/events/save -H 'content-type: application/json' -d '{
  "added": [{ "clientId": 7, "name": "Survey", "resource": "r1", "start": "2027-03-02T08:00:00", "workHours": 3 }],
  "updated": [], "removed": ["e12"] }'
```

0.9.3: bad input is a 400 with a `{ "error" }` saying why, never a 500. A request holds at most 2,000 resources, 20,000
events and 50,000 dependencies (and 1,000 splits, assignments, stretches, holidays or exceptions in one event or calendar);
`resources` and `events` are required lists without null entries; every number of hours (work, lags and leads, splits,
buffers, `maxDelayHours`) is finite and within 10,000 (leads down to -10,000); units run above 0 to 100, priorities 0 to
1000, times of day 00:00 to 24:00, and every date from 1900-01-01 to 2200-01-01, `GET /events` ranges and saved feed
events and series included (`RequestLimits` in `ProjectScheduler.cs`).

`GET /events` answers `{ "events": [{ "id", "name", "resource", "start", "workHours", "percentDone" }], "total" }`: the
events that overlap `[start, end)` (at most 400 days), on the listed resources if `resources` is given. `GET
/resources` lists `{ "id", "name" }`. `POST /events/save` takes what `SourceLoader.Changes().ToJson()` writes (made
events by the client's id, changed ones by the feed's id, removed ids) and answers `{ "ids", "updated", "removed",
"unknown" }`, `ids` giving each made event its feed id for `SourceLoader.MarkSaved`.

## Next

1. **A stable release.** The packages are published as prereleases (Actions > Publish > Run
   workflow, see [Releasing](#releasing)).
2. **More rules:** editing a constraint or a deadline by dragging its mark. (The Weeks canvas marks a pin
   with a dot, an unmet date rule on the bar's start edge and a missed deadline on its end edge, without the
   brackets and flags of Days and Hours zoom.)
3. **More levelling:** levelling a backward project, and splitting events that have buffers or splits already.
4. **Ranges from the user:** drawing, moving and resizing time ranges in the timeline (they are set
   from code now), and ranges the engine schedules around.
5. **Roll-ups:** a group's bars summarised into one bar on its header row, and a histogram per group.
6. **The minimap's detail:** the critical path and the selection marked on it.
   **Plural forms for more words:** the count words take their forms (0.9.1); a host's own words with a number still
   go through `Plural` by hand.
7. **Size.** 919 KB after 0.10.1 (940,761 bytes against 927 KB: 97 bytes for a zoom before mount keeping the opening); 919 KB after 0.10.0 (940,664 bytes against a 927 KB budget: 815 bytes for opening on a time, nothing for
   the server build); 918 KB after 0.9.4 (939,849 bytes; 938 KB, 960,834 bytes, in 0.9.3; 301 KB
   gzipped and 233 KB with brotli, from 306 KB and 236 KB): the English words are UTF-8 bytes decoded once (a string
   literal is two bytes a character; 8.2 KB), no interpolated string, `string.Create` with a culture or `string.Join`
   over numbers is left in the timeline or the demo (the formatting handler and culture lookups, 11.7 KB), and a
   calendar's zone arithmetic is reached through `TimeZoneRules`, so an app that makes no zone carries none of it
   (4.2 KB); the window queries and re-render work of 0.9.4 cost about 3 KB of that back. What is left, biggest first:
   the timeline's model and view (about 289 KB of code), the engine (128 KB), the .NET library (132 KB: generic
   collections about 47 KB), the demo page (76 KB), NetWasm.UI (65 KB), the lambdas' delegate dispatch (49 KB), the
   virtual `Equals`, `GetHashCode` and `ToString` of every record and type that overrides them (31 KB, kept because
   NetWasm.UI's keyed lists call them through `object`), and 89 KB of data (strings and tables). `TimelineModel.Scale`
   is a `Signal<double>`, whose `ToString` keeps the double formatting (about 14 KB of code and its tables); changing
   it would change the API. The gallery is 4,474,306 bytes.
   986 KB after 0.9.1 (1,009,987 bytes against a 992 KB budget, 124 bytes more than 0.9.0: the count words'
   plural forms, with the other languages' rules left out of an app in English and `data-loc` no longer carrying the
   export's words). The gallery is 4,491,512 bytes (4,386 KB) against 4,430 KB with the 121 demos: the slicing of the
   assistant's proposals and of the engine's copy, scheduling and levelling (iterators, about 78 KB), the plural forms in
   eleven languages and the new demo added about 119 KB; the performance demo carries none of the slicing.
   986 KB after 0.9.0 (1,009,863 bytes against a 992 KB budget, the same as 0.8.0 part 2: neither the
   assistant nor My schedule is in the performance demo). The gallery is 4,369,483 bytes (4,267 KB) against 4,310 KB with
   the 120 demos: the assistant, My schedule, their words in ten languages, the twelve demos and two bench pages added
   about 1,008 KB of WebAssembly. 986 KB after 0.8.0 part 2 (1,009,863 bytes against a 992 KB budget: the calendar is not in the performance
   demo; the timeline's hooks for it, a scroll report and a shared reassign, cost 32 bytes). The gallery is 3,336,896
   bytes (3,259 KB) against 3,292 KB with the 108 demos. 986 KB after 0.7.0 part 3 (1,009,831 bytes against a 992 KB budget, 1,015,808 bytes: the three new
   assemblies are not in the performance demo, and putting every word in `TimelineLocale.Words`, with English as one
   string split at runtime and no interpolation, made it 13 KB smaller than with the words as properties). The
   gallery is 2,722,090 bytes (2,658 KB) against 2,680 KB, with the ten part-3 demos, the ten languages and the
   recurrence and zone code. Before that: 997 KB in 0.7.0 (1,021,609 bytes after part 2, against a 998 KB budget: the data assemblies are not in
   the performance demo, and the timeline's own hooks for them cost it under 1 KB). The gallery, its own app, is
   2,098 KB against 2,117 KB (1,715 KB after part 1); of what part 2 added, the code of `Scheduling.Sources` is about
   78 KB, `Scheduling.Ics` about 44 KB (its own VTIMEZONE rules: `TimeZoneInfo` would have cost about 30 KB more),
   `Scheduling.Export` about 23 KB and the thirteen new demos about 61 KB. In 0.7.0 part 1 the callbacks, the edit rules and the axis limits are each built only from their own options' setters,
   so the performance demo, which sets none of them, grew by 6 KB, mostly the selection range, the wide compact grid
   and the batched conflict prompt. 991 KB in 0.6.1 (978 KB in 0.6.0, 889 KB in 0.5.0; the 0.6 rules added about 34 KB, the richer calendars,
   assignments, effort, splits, buffers and levelling options about 47 KB more, the touch model about 13 KB; the conflict
   prompts are left out of an app that does not set `OnConflict`; the gallery is its own app of 1,529 KB). The biggest parts left are the delegates behind lambdas (about 60 KB) and
   generic collections (about 40 KB); fewer closures in the view would take some of that.

## Build with AI

`plugin/` is a [Claude Code](https://claude.com/claude-code) plugin with five skills:
`scheduler-engine` (the engine and the server API), `scheduler-timeline` (embedding and customising
the timeline), `scheduler-calendar` (the calendar views on the same model), `scheduler-data` (sources, drag in,
iCalendar and export) and `scheduler-contributing` (changing this repository, with its performance rules).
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
dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
# serve artifacts/web with any static server, then open /?resources=1000&events=20
node bench/timeline.mjs artifacts/web 1000 20      # needs the playwright package
node bench/demos.mjs artifacts/gallery [screenshot-dir]                 # every feature demo, as CI runs it
PHONE=1 node bench/demos.mjs artifacts/gallery [screenshot-dir]          # the same on an iPhone 13 and a Pixel 7, by touch
npm ci --prefix site && node site/build.mjs artifacts/site               # the whole website: serve artifacts/site
node bench/site.mjs artifacts/site [screenshot-dir]                      # its links, old addresses and phone layout, as CI runs it
node bench/calendar.mjs artifacts/gallery [results.txt]                 # the calendar: a month of 20,000 events, a week of 2,000, a Pixel 7
dotnet pack src/Scheduling.Engine -c Release -o artifacts/packages
dotnet pack src/Scheduling.Timeline -c Release -o artifacts/packages
```

The gallery (`artifacts/gallery`, served from any folder) opens one demo at `?demo=<id>`. `?resources=` and `?events=` (per
resource) size the generated project. The demo's grid: `?grid=0` for
0.4's one column, `?group=1` (by department), `?tree=1`, `?filter=paint`, `?sort=role` (and `&desc=1`),
`?layout=pack` or `overlap`, `?finished=dim` or `hide`. Navigation: `?zoom=Months` (a preset) or
`?scale=2.5` (px an hour), `?minimap=1`, `?summary=events` or `hours`, `?hist=50` (histograms on the
first 50 rows). `?rules=1` puts every 0.6 rule in the generated project: all four link types, leads,
constraints, deadlines, pins and "as late as possible".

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
- batches (one undo, nested ones joined), links and lags with undo, `TryAddDependency` against the
  cycle exception on random graphs, progress, milestones against a full pass, group moves (`MoveMany`)
  against moving one at a time;
- undo of random edits with links, lags, progress, milestones and batches, back to the exact original;
- replaying the change log (`Schedule.Changed`) on a copy, to identical starts and ends;
- the load of a resource over a range (`LoadOf`), against a minute-by-minute count, overlaps included;
- load series (`LoadSeries`) per bucket against `LoadOf`, with uneven edges against a minute-by-minute
  count, for a group, and after random edits;
- 0.6: each link type, each constraint, deadlines, pins, backward and "as late as possible" by example;
  then for each rule (link types, the six dated constraints, pins, backward, ALAP) 300 random edits
  against a full reschedule after every one, and 150 random edits undone back to the exact original
  (`RULES_RUNS=200` soaks 200 projects per rule);
- 0.6 part 2: richer calendars (stretches, exceptions, a calendar per event) against a minute-by-minute count;
  units, effort-driven durations, splits, buffers and levelling options by example; the same 300 edits against a
  full reschedule and 150 undone for calendars, assignments, splits, buffers and levelling; the generated rules
  project (`DemoProject.Create(rules: true)`) moved incrementally against a full pass; an edit and its fix joined
  into one undo step at the history's limit (`JoinLast`);
- 0.7.0: edit flags and areas (one undo each, no dates changed), an area's window, resources and calendar, levelling
  around locked events and a locking default, and adding, renaming and removing resources (one undo each, an event on
  two resources losing only the removed one, 150 random edits with resources undone back to the exact original);
- a 20,000-event run.

The demo catalog tests (`tests/Scheduling.Demos.Tests`) build every demo outside a browser: ids are
unique and kebab-case, each group has three or more, each demo's code was cut from its source and
reads as plain C# (`new TimelineModel(`, no `ctx.`), its schedule reproduces itself on a full pass,
its rows fit its box, no step is done before anything is tried, and the steps of `create-delete`, a
refused drop and a link tick through the probe. Since 0.6.1 they also cover the touch model without a browser: a
long press starting selection mode and adding to it, the long press delays, each touch action (and what read-only
leaves), and the compact grid folding, opening and coming back, with popup points kept on a 360 px screen. Since
0.7.0: each callback's arguments and order (clicks, double-click `Handled`, hovers, date clicks, both select modes and
the veto, drags, resizes, keyboard steps, Escape, `Revert()`, the visible range, resources and their undo), that a
timeline with no callback builds none of their code, the edit flags and `AllowOverlap` refusing before `CanEdit`,
areas, levelling leaving a locked event, the valid range, hidden days and visible hours (a drop across the fold, the
setters keeping the middle of the screen, nothing set keeping the plain axis), a conflict inside a batch raised once,
and the time-range labels and wide compact grid. The server tests round-trip the new event fields (edit flags,
`AllowOverlap`, `ConstrainTo`).

Since 0.7.0 part 2 they also cover the data assemblies: the loader asking only for time it does not hold, cancelling
time scrolled away from, the cap, a failed fetch and its retry, several sources off and on, the slot reuse of loaded
events and the change set (`Changes()`); the JSON feed's parsing; external drops (one undo, a refused place, the
default length) and moves between timelines; iCalendar files as Google, Outlook and Apple
write them (zones from their VTIMEZONE rules, all-day events, recurrence kept, escapes and folds), a broken file read
with its warnings by line, `AddTo` and an export read back; CSV quoting, the formula guard, separators, the byte order
mark and the rows as shown; the picture's drawing in whole pixels and its tiles; the print's pages across and down; and
`OnExport` before every file, `Handled` stopping the download. The server tests cover the feed's ranges and saving.

Since 0.7.0 part 3: recurrence rules (ordinals, month ends and leap years, counts, ends and the week start, RRULE text
round trips and warnings for bad parts, a windowed expansion against a full one), a `SeriesSet` holding only the range
shown and a piece at a time the same as all at once, an edit of one occurrence for each choice (this one, this and
following, all, none) and deleting one, each with its undo, Cancel and Detach, random edits of series undone back to
the exact original, and loaded series counting as saved; .ics series with exclusions, extra dates and changed
instances round-tripped; daylight saving days at their true length in Stockholm, New York and Sydney, skipped and
repeated times, calendars in a zone across the change (a round-the-clock day of 23 or 25 hours holding that much
work), nothing starting in the missing hour, random moves, resizes and links across each change in the three zones
with every event on its calendar after each edit, the header's 23- and 25-hour days, another display zone keeping the
middle and a second zone's row, and a local schedule untouched; and every shipped language complete with its
placeholders, no English left in another language, a host's word used in the messages, the header and texts in the
language, the first day and the 12-hour clock, and `SetLocale` keeping the middle.

Since 0.9.0: each assistant question against a brute-force answer on random schedules (events by every filter, free
time that never overlaps work and keeps to each person's calendar, load, conflicts, the critical path, what changed);
300 random proposals each equal to the same edit made on a copy, with Accept then Undo back to the exact original;
every tool's schema validating its own sample input and bad input answering structured errors; `QuickAsk` on a table
of 46 phrasings; and for My schedule, the agenda, the free time, the week's load and next up against a brute force on
random rotas with the clock on a Saturday, a Sunday and a Monday, the changed-since marks through a cache, progress
refused by the flags, `CanEdit` and read-only, each hook's arguments, `SourceLoader.Show` and `Ics.ExportPerson`; and
every shipped language carrying the assistant's 76 words and My schedule's 59, with no English left.

Since 0.9.3: `InitialViewport` (the first rows, ticks and bars without a report, equal to what a report of that size gives,
at a desktop's and a phone's size; the first report keeping every bar instance and bringing the now line; a smaller screen
reported first; a `GoTo` right after mount aiming as with the size measured; Weeks leaving the bars to the canvas; nothing
rendered without it); and in the server tests, sixteen kinds of bad input answered 400 with a reason (hours of 1e300, 1e9
and 1e15, a split's gap of 1e12 and a negative offset, missing lists, null entries, year 1 and 9999, too many events, feed
ranges out of the years, a saved event's work), and the largest numbers allowed still scheduled.

Since 0.9.1: the stepped copy, scheduling, critical path and levelling equal their one-piece forms; each async proposal
equal to its sync form on 30 random schedules, a 20,000-event levelling worked over several frames with its progress
only rising, accepted as its result (one undo step, Undo and Redo exact) and accepted again after an edit (levelled
again), a cancel, a restart after an edit, `InvokeAsync` equal to `Invoke`, and ghosts kept to the rendered window;
`Unload` of many events leaving what removing them one by one leaves; the loader's end flag and axis coming back after
far events go; each language's count words on 0, 1, 2, 5, 11, 21 and 101 and every plural word with the number of forms
its rule names; the picture and print pages taking right to left and their words from the model at once; and two
resource columns on a phone from 300 px.

Since 0.9.4: the window queries (`EventsInWindow`, `LoadOf`, `LoadSeries`) on rows where a few events are far longer than
the rest, against a full scan after 250 random edits (adds, removes, moves, resizes, assignments, buffers, splits, group
moves, undo and redo) and after random loads and unloads, in the same order; a row of 50,000 short events beside one of
646 days timed (printed, not asserted); and a re-render of 100,000 events while scrolling, its bars kept as the same
instances, with its time and the bytes it allocates printed (`RerenderCostTests`).

## Releasing

A maintainer releases from GitHub: **Actions > Publish > Run workflow** on the default branch.
**version** is `X.Y.Z`, or empty for the `<Version>` in `Directory.Build.props`; **prerelease**
(ticked by default) publishes `X.Y.Z-preview.N`, numbered on from the last preview of that version,
and unticked publishes the stable `X.Y.Z`. The run commits the version when it changed, packs both
packages, pushes them to nuget.org through Trusted Publishing (no API key is stored), then creates
the tag and a GitHub release, marked as a prerelease for a preview, with the packages attached. A
version that is already tagged is refused.

## Special thanks

- **[NetWasm.UI](https://github.com/matengo/NetWasm.UI)**, by its creator
  [matengo](https://github.com/matengo). The timeline runs on it: the reactive model, the rendering
  and the C#-to-WebAssembly toolchain are theirs.

The scheduler's design is original: no code, API or styling is taken from any commercial scheduler.

## Licence

[MIT](LICENSE).
