---
name: scheduler-data
description: Get data into and out of the NetWasm Scheduler timeline (0.7.0 part 2) - lazy loading by the time on screen with SourceLoader and event sources (FunctionSource, JsonFeedSource, IcsFeedSource), retries, several sources, saving edits back (Changes, MarkSaved), dragging items from an HTML list onto a timeline (ExternalDrag, AcceptDrop, OnExternalDrop) and bars between timelines (AllowEventTransfer, OnEventLeave, OnEventReceive), iCalendar import and export (Ics.Import, Ics.AddTo, Ics.Export, VTIMEZONE; 0.7.0 part 3: RRULE, EXDATE, RDATE and RECURRENCE-ID into a SeriesSet and back), and exporting CSV, a PNG of the chart and a print or PDF layout (TimelineExport, OnExport). Use when a schedule comes from a server or a calendar, or must be saved, downloaded or printed.
---

# Data in and out

Three assemblies beside `Scheduling.Timeline` (see the `scheduler-timeline` skill); a timeline that uses none of them
carries none of their code. Every one has demos at https://james-j-li.github.io/netwasm-scheduler/demos/ with their
C# beside them (`src/Scheduling.Demos/Demos/SourceDemos.cs`, `ExternalDemos.cs`, `IcsDemos.cs`, `ExportDemos.cs`): read
the demo's snippet before writing the code.

| Assembly | Namespace | Demos |
|---|---|---|
| `Scheduling.Sources` | `Scheduling.Sources` | Sources: `function-source`, `lazy-loading`, `load-retry`, `several-sources`, `load-edit-save`; Drag in: `drag-from-list`, `accept-drop`, `two-timelines` |
| `Scheduling.Ics` (netstandard2.1, also on a server) | `Scheduling` | `import-ics`, `export-ics` |
| `Scheduling.Export` | `Scheduling.Export` | `export-csv`, `export-png`, `print-pdf` |

## Sources: load what is on screen

```csharp
var loader = new SourceLoader(schedule, new SourceLoaderOptions
{
    Margin = 1,                                  // screens of time either side, fetched too
    MaxEvents = 50_000,                          // past it the farthest time is unloaded (slots reused)
    OnLoading = busy => spinner.Value = busy,
    OnSourceFailed = a => failed.Value = a,      // a.SourceId, a.Range, a.Error, a.Retry()
    ResourceOf = key => rows.TryGetValue(key, out var id) ? id : null,   // or loader.MapResource(key, id)
});
loader.Add(new JsonFeedSource("jobs", "/events?start={start}&end={end}"));   // {resources}: reserved, always empty
loader.Add(new FunctionSource("plan", range => myStore.Between(range.Start, range.End)));   // IReadOnlyList<SourceEvent>
loader.Add(new IcsFeedSource("holidays", "/holidays.ics") { DefaultResource = "Site", OnWarnings = w => log(w) });
loader.Attach(timeline);                         // fetches the visible time now and whenever it changes
loader.SetEnabled("holidays", false); loader.Refetch("jobs"); loader.Remove("plan");
```

- A `SourceEvent(id, name, resourceKey, start, work)` has `PercentDone`, `Colour`, `EditFlags`, `Tag`. Ids are the
  source's own (strings); `loader.KeyOf(eventId)`, `SourceOf(eventId)`, `IdOf(sourceId, key)` map both ways. The
  loader sets `schedule.EventKeys`, so exports use the source's ids.
- Only time not already held is asked for; a request for time scrolled away from is cancelled; answers land a slice a
  frame (`FrameBudget` ms), with a shimmer (`--tl-loading`) over time still loading (`Shimmer = false` to hide it).
- Saving: `var changes = loader.Changes()` (`Added`, `Updated`, `Removed`, `ToJson()`, the server sample's
  `POST /events/save` shape); after the store answers, `loader.MarkSaved("jobs", clientId => newIds[clientId])`.
- The host draws: the list of sources and their checkboxes, a loading indicator, the retry button and any error.
- 0.9.2: when the page or timeline goes, `loader.Dispose()` stops it (no longer listens to the schedule, cancels its
  requests, gives `schedule.EventKeys` back); the events loaded stay. Disposing twice does nothing.

## Drag in from a list, or between timelines

```csharp
using var drag = ExternalDrag.Make(".backlog li", key => jobs[key], new ExternalDragOptions
{
    Target = timeline,                           // or Targets = [a, b]
    Work = TimeSpan.FromHours(2),                // the length of the preview bar
    AcceptDrop = a => a.ResourceId != lockedRow, // false: the row is drawn refused and the drop does nothing
    OnExternalDrop = a => a.Create = new ExternalCreate(a.Label, ((Job)a.Payload!).Work),   // one undo; a.CreatedId
});
```

Each item gives its key in `data-drag-key` (else its `id`) and its label in `data-drag-label` (else its text). Mouse: press and drag. Finger: a long press
(`LongPress`, 400 ms), then drag; a swipe still scrolls the list. Keyboard: focus an item, Enter picks it up, the arrows
move it, Enter places it, Escape puts it back. `ExternalDropArgs` has `ItemKey`, `Label`, `Payload`, `Time`, `SnappedTime`, `ResourceId`, `Touch`,
`Keyboard`. Between timelines: `AllowEventTransfer = true` on both and `ExternalDrag.Connect(a, b)`; a bar dragged
across is deleted on one and made on the other (one undo each side), with `OnEventLeave` / `OnEventReceive`
(`EventTransferArgs`: `From`, `To`, `OldEventId`, `NewEventId`, `Name`, `ResourceId`, `Start`, `Work`, `Touch`).
Tokens: `--tl-drop`, `--tl-drop-refused`.

## iCalendar

```csharp
var r = Ics.Import(text, new IcsImportOptions { UtcOffset = TimelineModel.UtcOffsetAt });  // never throws
foreach (var w in r.Warnings) log(w.ToString());   // "Line 12: ..." for what was left out
var placed = Ics.AddTo(schedule, r.Events, e => e.Location is { } l && rowByName.TryGetValue(l, out var id) ? id : null, sourceId: "ics");
var file = Ics.Export(schedule, new IcsRange(from, to), new IcsExportOptions
{
    CalendarName = "Crew plan", UtcOffset = TimelineModel.UtcOffsetAt, Resource = IcsResourceField.Location,
});
TimelineExport.Save(timeline, ExportKind.Ics, "plan.ics", Ics.MediaType, file);   // OnExport, then the download
```

- `IcsEvent`: `Uid`, `Summary`, `Start`, `End`, `AllDay`, `Duration`, `Description`, `Location`, `Resource`, `Status`,
  `TimeZoneId`, `HasRecurrence` (the first instance only; `RecurrenceRule`, `RecurrenceDates`, `ExceptionDates` kept),
  `Line`.
- Times: a TZID is read from the file's own VTIMEZONE rules (no `TimeZoneInfo` in the browser, where it is not
  supported); `FindZone` can supply others; UTC and floating times go through `UtcOffset` to the schedule's wall clock.
  On a server, `Ics.SystemZone(id)` and `Ics.UtcOffsetIn(zone)` use the system's zones.
- Export: CRLF, lines folded at 75 octets, times in UTC, UIDs from `UidOf`, else `schedule.EventKeys`, else
  `nws-{id}@{UidDomain}`; the resource as LOCATION or `X-NWS-RESOURCE` (`Ics.ResourceProperty`).
- The host draws: the file picker, a paste box, the download button.
- 0.7.0 part 3, repeats: `Ics.AddTo(schedule, r, resourceOf, series)` (a `SeriesSet` from `Scheduling.Recurrence`)
  makes each RRULE/RDATE event a series (EXDATE as its exceptions) and each RECURRENCE-ID a changed occurrence;
  without a series only the first time is placed (and a warning says so). `Ics.Export(schedule, series, range, options)`
  writes the series back with their RRULE, EXDATE and RDATE, and a moved occurrence as a RECURRENCE-ID. Demo:
  `ics-repeats`. Series also come from a feed: `SeriesTimeline.Attach(series, timeline)` (in `Scheduling.Sources`)
  holds the occurrences near the screen as the user scrolls; 0.9.2: it returns an `IDisposable` that stops it, and
  `series.Dispose()` lets the set go of the schedule. An RRULE whose FREQ is not daily, weekly, monthly or yearly
  (HOURLY, MINUTELY) is imported once with a warning, and a date-only UNTIL keeps its last day.

## Export: CSV, a picture, print

```csharp
var csv = TimelineExport.EventsCsv(timeline, new CsvOptions { Separator = ';', Bom = true, From = a, To = b });
var rows = TimelineExport.RowsCsv(timeline);     // the grid's columns, rows as shown (groups, tree indents)
TimelineExport.SaveCsv(timeline, rows, "crews.csv");
TimelineExport.Png(timeline, new PngOptions { Scale = 2, VisibleOnly = false, FileName = "plan", PreviewInto = "#preview" });
var layout = TimelineExport.Print(timeline, new PrintOptions
{
    Paper = PaperSize.A4, Orientation = PageOrientation.Landscape, PagesWide = 2, Title = "Crew plan",
    PreviewInto = null,                          // null: the print dialog (print or save as PDF); a selector: preview there
});
```

- CSV: RFC 4180 quoting, CRLF, "yyyy-MM-dd HH:mm" dates and full-stop numbers in every locale, an apostrophe before
  text starting with = + - @ (`GuardFormulas`), `EventColumns` for more columns.
- PNG: drawn from the model (not a screenshot), every row and the whole plan (or `VisibleOnly`), in the theme's
  `--tl-*` colours; above `MaxTile` device pixels it is cut into tiles (`plan-1.png`, ...), and `MaxPixels` lowers the
  scale. `PictureSize` gives the size first.
- Print: `PrintPages` gives the pages (across, then down) without printing; each page repeats the header and the names
  column, with the title, the date and "Page n of m"; the rest of the page is hidden by `@media print`; light colours
  whatever the theme. No PDF writer: the browser's dialog saves the PDF.
- `TimelineOptions.OnExport` (`ExportArgs`: `Kind`, `FileName`, `MediaType`, `Text`, `DataUrl`) hears of every file
  first; `Handled = true` stops the download (upload it instead). For a print it is called before the dialog.
- The host draws: the export menu or buttons, the options, and a box for the preview.
