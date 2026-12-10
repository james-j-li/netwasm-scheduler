---
name: scheduler-calendar
description: Show and edit a NetWasm Scheduler schedule as a calendar - week, day, month, days, weeks, agenda list and year views (CalendarModel, CalendarOptions and CalendarView, namespace Scheduling.Calendar, package NetWasmScheduler.Calendar) on the same TimelineModel as the timeline, so the selection, undo, hooks and edit rules are shared. Covers resource columns, CalendarModel.Sync with a timeline, dragging events between a calendar and a timeline (DragWithTimeline, OnDragAcross, ExternalDrag), CalendarPrint (Scheduling.Export), navigation (View, Date, Next, Previous, Today, GoTo, Title, VisibleRange, OnVisibleRangeChanged), the time grid (all-day strip and lanes, overlap columns, the now line, working-time shading, daylight saving days), the month (bars, lanes, dots, "+n more" and OnMoreClick, week numbers, day and week links and OnNavLink), drags, drawing, the keyboard, ARIA, phones (DaysOnPhone, swipes, long press, handles), per-resource calendars, a calendar beside the timeline, how work-based events map to blocks, the --cal-* tokens, the calendar's words in the eleven languages, and the bench page ?bench=calendar. Use when embedding a calendar view of a schedule in a NetWasm.UI app.
---

# The calendar views

`Scheduling.Calendar` (package `NetWasmScheduler.Calendar`, 0.8.0) draws a schedule as a week, a day or a month, and since
0.8.0 part 2 as a span of days, a span of weeks, an agenda list or a year, with a column per resource if asked. It
is not a second scheduler: a `CalendarModel` wraps a `TimelineModel` and edits through it, so there is one selection,
one undo history, one set of hooks and one set of edit rules. Put a `TimelineView` of the same model beside it and
the two stay in step. It depends on nothing but NetWasm.UI and the timeline; the performance demo does not reference
it. Read the `scheduler-timeline` skill for everything the timeline model does: it all applies here.

Working examples: the Calendar group of the feature demos (https://james-j-li.github.io/netwasm-scheduler/demos/,
`src/Scheduling.Demos/Demos/CalendarViewDemos.cs`), with the C# beside each.

| Demo id | Shows |
|---|---|
| `calendar-week` | A working week: hours, overlaps, today, the now line, shading, the title and the arrows |
| `calendar-day` | A week whose day numbers open that day (`SetView(Day)`, or `OnNavLink`): wider blocks, its own title, the 12-hour clock |
| `calendar-all-day` | The all-day strip: milestones and whole working days in lanes, "+n more" past three, drags between strip and hours |
| `calendar-overlap` | Six overlapping meetings in columns; the earlier and longer first |
| `calendar-create-move` | Draw to add, drag to move, drag an end to resize, all one undo each |
| `calendar-month` | Six weeks of bars and dots |
| `calendar-more` | A busy month: lanes, "+n more", `OnMoreClick` |
| `calendar-nav-links` | Week numbers (ISO) and day numbers as links, `OnNavLink` |
| `calendar-per-resource` | One calendar per person (`Resources`), side by side on one model |
| `calendar-and-timeline` | A day beside a timeline of the same model: select, move or undo in either and the other follows, one history |
| `calendar-list` | The agenda list: sticky day headings, whole-day events first, `ListSpan` Day, Week or Month, `ShowEmptyDays` |
| `calendar-year` | The year: twelve months tinted by hours or count (`YearScale`), a day or a month opens, a drag picks days |
| `calendar-resources` | Resource columns in the day and days views: a drop in another column reassigns, a drawn range is that resource's |
| `calendar-days` | `CalendarViewKind.Days` with `DayCount = 4` |
| `calendar-weeks` | `CalendarViewKind.Weeks` with `WeekCount = 2` |
| `calendar-sync` | `calendar.Sync(timeline)`: a week and a timeline on the same dates both ways |
| `calendar-print` | `CalendarPrint.Print` and `Pages`: month, week, day or list on paper, previewed |
| `calendar-timeline-drag` | `DragWithTimeline`: a bar into the calendar, a block onto a timeline row, refusals said, one undo each |

## Setting it up

```csharp
using Scheduling.Calendar;

var timeline = new TimelineModel(schedule, new TimelineOptions { ColourOf = e => e.ResourceId });
var calendar = new CalendarModel(timeline, new CalendarOptions
{
    View = CalendarViewKind.Week,          // Day, Week, Month; part 2: Days, Weeks, List, Year
    Date = DateTime.Today,                 // any day of the period to show
    SlotMinutes = 30, SnapMinutes = 15, HourHeight = 48, ScrollToHour = 7,
    WeekNumbers = WeekNumbering.Iso,       // None, Iso, Locale (the locale's first day)
    OnMoreClick = a => ShowDayList(a.Date, a.Events, a.Left, a.Top, a.Width, a.Height, a.Touch),
    OnNavLink = a => calendar.GoTo(a.Date),            // a.View: Week for a week number, Day for a day
    OnVisibleRangeChanged = a => Log(a.Start, a.End, a.View),
});
// or, with no timeline of your own: new CalendarModel(schedule, calendarOptions, timelineOptions)

Div(
    Div(Button(OnClick(calendar.Previous), "‹"), Button(OnClick(calendar.Today), "Today"),
        Button(OnClick(calendar.Next), "›"), H2(Text(() => calendar.Title)),
        Button(OnClick(() => calendar.SetView(CalendarViewKind.Month)), "Month")),
    new CalendarView(calendar).Render());    // give its parent a height: the grid scrolls inside it
```

The view has no toolbar. The host supplies the title (`calendar.Title`, reactive, in the locale: "8 to 14 December
2026", "December 2026", "Tuesday 8 December 2026"), the arrows and Today, the view switcher, a date picker
(`GoTo`), and if it wants its own, the "+n more" popover (`OnMoreClick`; without it the calendar opens its own list)
and the editor (`TimelineOptions.OnEditRequest`, as in the timeline).

- `View` and `Date` are signals; `SetView`, `GoTo`, `Next`, `Previous`, `Today` and `Shift(days)` move them (a month at a
  time in the month view). `VisibleRange` is the period shown (the month view's six weeks), `RangeChanged` counts its
  changes, and `OnVisibleRangeChanged` is called after each.
- `Resources` / `SetResources(ids)` limit the calendar to some resources (empty: all); `EventFilter` filters further.
  `DefaultResource` is where a drawn event goes (default: the first shown).
- `HiddenDays`, `VisibleHours`, `ValidRange`, `DisplayTimeZone`, `Locale`, `ReadOnly`, `CanEdit`, the edit flags and
  the colours are the timeline's options and apply as they do there.
- `Layout` is everything the view draws as plain data (columns, blocks, strip lanes, month weeks, bars, dots, more
  counts): read it in tests. `CalendarLayout.Columns` and `.Lanes` are the two layouts, public.

## The part 2 views and options

| Option | Default | What |
|---|---|---|
| `ListSpan` (`ListSpan.Day`, `.Week`, `.Month`, `.Days(n)`) | Week | The dates `CalendarViewKind.List` shows and steps by; `calendar.ListSpan` is the live signal. |
| `ShowEmptyDays`, `NoEventsText` | false, the locale's | The list's days with no events; what an empty list says. |
| `DayCount`, `WeekCount` | 4, 2 | `CalendarViewKind.Days` (2 to 14 day columns) and `Weeks` (2 to 8 weeks of cells). |
| `YearScale` (`YearScale.Hours()`, `.Count()`, `.Custom(day => v, full)`) | null | What tints `CalendarViewKind.Year` in five steps. Null: no year (it shows the month) and none of its code in the app. `SetYearScale` changes it; `YearLoadOf(year)` gives the hours and counts a day. |
| `ResourceColumns`, `ResourceColumnWidth` | false, 120 | A column per shown resource in the day and days views; `calendar.ResourceColumns` switches it live; `ColumnResourceIds()`. |
| `DragWithTimeline`, `OnDragAcross` | false | Events dragged between this calendar and a `TimelineView` of the same model (below). |

- **List**: rows under sticky day headings ("Today", "Tomorrow", the date), whole-day events first, an event over several
  days under each ("Day 2 of 3"). Virtualized: only rows near the screen are drawn (`Layout.ListRowHeight`, `ListDays`,
  `ListIds`). Click or tap selects, ↑↓ walk the rows, a swipe sideways changes the dates. No drags in a list.
- **Year**: a day's tooltip ("10 June: 18 events, 93 h") on hover and on the keyboard's day; a click opens the day
  (`OnNavLink` with `View = Day`), a month's name opens the month, a drag across days picks them (`OnSelect`). Phones: one
  month a row, 44 px days. Tokens `--cal-load-1`..`--cal-load-5`, `--cal-load-ink`.
- **Resource columns**: each day split into a column per resource under a sticky row of names. A drop in another column is
  the timeline's own move (its own row) or reassign (another assignment): flags, `CanEdit`, `OnConflict`, one undo. A
  drawn range is that column's resource's. A phone shows two columns; a swipe moves by resource, on into the next day.
- **In step with a timeline**: `var link = calendar.Sync(timeline, new CalendarSync { CalendarFollows = true, TimelineFollows = true });`
  keeps the time at the timeline's middle inside the calendar's dates, both ways, with no loop; `link.Dispose()` stops.
- **Dragged across**: `DragWithTimeline = true` on the calendar, `AllowEventTransfer = true` on the timeline's options, and
  `ExternalDrag.Connect(timeline)` (Scheduling.Sources carries the drag: mouse or pen at once, a finger after a long
  press, a card, edge scrolling). A block carried 12 px out of the calendar lands on a timeline row and time; a bar
  carried out of the timeline lands on a time slot, an all-day strip day (it becomes all day) or a month day (same time
  of day); a resource column says whose it becomes. A ghost shows where; a place the flags, `CanEdit`, `ConstrainTo`,
  the valid range or read-only refuse is drawn refused and `Status` says why. One move, one undo; `OnDragAcross`
  (`DragAcrossArgs`: `EventId`, `Name`, `ToTimeline`, `Start`, `ResourceId`, `Touch`, `Moved`, `Refused`). The list and
  the year take no drops. Under the hood `external.mjs` asks the surfaces in `globalThis.__tlSurfaces` (calendar.mjs adds
  one per calendar) and `globalThis.__tlCarry` starts a carry from one.
- **Printing** (`Scheduling.Export`): `CalendarPrint.Print(calendar, new CalendarPrintOptions { View, Date, Periods, Paper,
  Orientation, Title, PrintedOn, Legend, LegendName, FirstHour, LastHour, PreviewInto, FileName })` lays out the month,
  weeks, week, days, day or list (a list runs on over pages) with a title, the date, "Page n of m" and a key to the
  colours, calls `OnExport` and opens the print dialog (or previews into an element); `CalendarPrint.Pages` lays it out
  only.

## How work-based events become blocks

The engine schedules work on a working calendar; the calendar draws where that work falls.

- A block runs from the event's start to its end in `DisplayTimeZone`. Past midnight it is cut into a block a day,
  with square ends where it goes on, and the time outside its calendar's working hours is hatched inside the block.
- An event is all day when it is a milestone (`MilestonesAllDay`, default true) or covers whole working days, from the
  first working instant of its first day to the last of its last day. It sits in the strip, or in the month's bars.
- A move sets the event's "not before": the engine starts it at the next working instant (a drop at 07:00 on an
  08:00 calendar starts at 08:00; a drop on Saturday starts on Monday). Links, constraints and levelling apply.
- Dragging the end sets the work to the working time between start and drop; dragging the start keeps the end.
- Into the strip: a whole working day from the day's first working instant. Out of it: an hour of work where dropped.
- A drawn range becomes an event on `DefaultResource` with the work between its ends (at least the snap). With
  `TimelineOptions.SelectMode = SelectMode.Report` it calls `OnSelect` instead.

Every edit is one undo step, every veto (`CanEdit`, edit flags, `ConstrainTo`, `ValidRange`, no-overlap) refuses it
as in the timeline, and the drag callbacks (`OnDragStart/Move/End`, `OnResize*`, `OnEventClick`, `OnDateClick`) are
called with the calendar's gestures.

## The views

- **Week and day:** a sticky header of days (each day's number is a nav link), an hour gutter, the all-day strip in
  lanes ("+n more" past three; two on a phone), the days as columns of slots. Overlapping events share the day's width
  in columns and spread over free columns to their right; a short event keeps 22 px. Today is tinted with the now
  line across it. Non-working time is shaded, days off are shaded whole, time ranges are bands. A 23-hour day hatches
  the missing hour; a 25-hour day repeats the hour in every column of the view.
- **Month:** six weeks, other months' days quiet, today marked, bars across the days an event covers (cut at the end
  of a week or at "+n more"), a dot and a time for an event within a day. Lanes fill as many as fit in a cell; the
  rest are "+n more" (`MaxEventsPerDay` caps it). Day numbers and week numbers are links (`OnNavLink`, else that day or
  week opens). Drag to another day keeps the time of day; drag across empty days adds an event; a bar's ends resize.
- **Phone** (narrower than `NarrowBelow`, 640 px): the week shows `DaysOnPhone` days (3); a sideways swipe moves a day
  at a time, a long press lifts an event or draws a range, a tap selects, and a selected event has 44 px round
  handles at its ends. The month shows dots (three, then a count); a tap lists the day's events below it (or calls
  `OnMoreClick`); "+n more" opens a bottom sheet; a swipe changes month. No sideways page scroll at 360 px.
- **Keyboard:** arrows move between slots or days, and move the selected event; Shift+Up/Down resize it; Enter adds
  an event at the focused slot (first it selects one there); F2 renames; Delete; Page Up/Down go back and on; Home
  goes to today; Ctrl+Z, Ctrl+Y, Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+A. Right to left swaps Left and Right. The grid is an
  ARIA grid with `aria-activedescendant`, and a polite live region says what each edit did.

## Words, zones, direction

The calendar's 36 words (`CalendarText`: "All day", "+{0} more", "Week {0}", "{0} to {1}" and so on) follow the
timeline's in the ten shipped languages (`TimelineLocales.German` etc. carry both). For your own language use
`CalendarWords.With(locale, lines)` after `TimelineLocale.With`. The first day of the week, the 12- or 24-hour
clock, the date order and right to left all come from the `TimelineLocale`; the hours and days come from
`DisplayTimeZone`. Week numbers: `Iso` (Monday, the week with the 4 January) or `Locale` (the locale's first day,
the week with 1 January).

## Theming

Uses the timeline's `--tl-*` tokens and adds `--cal-*`, each with a light and a dark value in
`scheduler-calendar.css` (the root has `tl-tokens`, so `data-theme="dark"` and `prefers-color-scheme` work the same):

| Token | For |
|---|---|
| `--cal-strip` | the all-day strip's background |
| `--cal-quiet`, `--cal-quiet-text` | another month's day, and its number |
| `--cal-today-disc`, `--cal-today-text` | today's number (default: the accent) |
| `--cal-skip` | the hatch of an hour a daylight saving day skips or lacks |
| `--cal-draft`, `--cal-draft-edge` | the range being drawn |
| `--cal-picked` | days being picked in the month or the strip |
| `--cal-half` | the half-hour line |
| `--cal-load-1` .. `--cal-load-5`, `--cal-load-ink` | the year's five steps of load, and a number on the two busiest |

## Performance

The month lays out only its six weeks, the week only its days; both read the timeline's per-day index, so 20,000
events cost what the visible ones cost. `bench/calendar.mjs` (in CI) opens the gallery's `?bench=calendar` page
(`&view=month|week|day|list|year&events=N&allday=N&locale=xx&weeks=iso|locale&resources=N&columns=resources`): a month of 20,000 events and a week with all-day
events, paged forward and back and dragged with 0 frames over 33 ms, by mouse and by touch on a Pixel 7. Part 2 adds the
list of 20,000 events scrolled top to bottom (about 50 rows drawn at a time), the year over 20,000 events paged four years
on and back (each navigation under 16 ms), and a day of 40 resource columns over 2,000 events scrolled both ways and
dragged into the next column, each by touch on a Pixel 7 too.
