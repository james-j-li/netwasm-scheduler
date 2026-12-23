# Server rendering: the timeline and the calendar per request (0.10.0)

Until 0.9.x the views could be rendered without a page only by a publish-time prerender (the browser app run in Node at
publish time), because `Scheduling.Timeline` and `Scheduling.Calendar` targeted `net10.0-netwasm` alone: they declare
`[JSImport]`s and take DOM handles from `NetWasm.UI.Browser`, so an ASP.NET Core app (net10.0) could not load them. 0.10.0
lets a .NET server render a page with a `TimelineView` and a `CalendarView` for each request, with that request's data,
and the browser app hydrate it.

**See it live:** [the same schedule with and without server rendering](https://ssr.jamesli.app/compare), side by side and
timed in your own browser.

## The layering: one assembly, two builds

BlaizioNw splits each component library in two: a portable assembly (`BlaizioNw.Grid`, netstandard2.1, on `NwUi`) that
never touches the page, and a browser assembly (`BlaizioNw.Grid.Browser`) that hooks the page in through interfaces set
by a module initializer. The scheduler does not copy that split, for one reason: the timeline's page calls are on its hot
paths (each scroll report, each re-window, the canvases, the hover card). Behind an interface each would be a virtual
call through an object the size report and the "C# re-renders" lines can see, and the performance demo is held to 927
KB. NetWasm.UI itself shows the other way: the `NwUi` package carries a `net10.0-netwasm` build and a `net10.0` build of
the same assembly, with the same public API.

So the scheduler's view assemblies are built twice, from the same sources:

| Package (id unchanged) | `net10.0-netwasm` (the browser's, as before) | `net10.0` (new: a server's) |
|---|---|---|
| `NetWasmScheduler.Timeline` | `TimelineJs.cs` (`[JSImport]`s of `timeline.mjs`), `NwUi.Browser`, the view's `OnMount` attach | `Server/TimelineJs.cs`: the same members, each doing nothing (`PageAvailable` false; the clock from the server's), on `NwUi` |
| `NetWasmScheduler.Calendar` | `CalendarJs.cs`, `NwUi.Browser` | `Server/CalendarJs.cs`, on `NwUi` |
| `NetWasmScheduler.Locales` | the same code | the same code |
| `NetWasmScheduler.Engine`, `.Recurrence`, `.Ics` | netstandard2.1 (unchanged: they always ran on servers) | |

`TimelineJs` and `CalendarJs` are internal static classes: the browser build calls the `[JSImport]`s directly, exactly as
before (no interface, no delegate, nothing new in the download), and the server build calls static no-ops. The few lines
that differ are under `#if NETWASM` (a constant NetWasm.Sdk defines for `net10.0-netwasm`): the `OnMount` blocks that take
`BrowserDom` handles and attach `timeline.mjs` and `calendar.mjs`, and the instance counters below. The public API of the
two builds is the same, which is what lets an app's shared code be compiled against one and run on the other.

### Nothing static shared between requests

A server renders many requests at once, each with its own NetWasm.UI state (`RenderState`). In the server build:

- `TimelineModel.InstanceKey` (the viewport's `data-tl`), `TimelineView`'s element ids (`tl1-...`) and
  `CalendarModel.InstanceKey` (`data-cal`) count in a `RenderLocal<int[]>`: one count per render, starting at 1 as the
  browser's first render does, so two concurrent renders never see each other's numbers and the ids match on hydration.
  The browser build keeps its plain static counters (one app per page), so its code is unchanged.
- `TimelineView.HasPage` is a static answer, but the same in every request (false).
- `TimelineLocale.Register` and its lookups take a lock (copy-on-read) in the server build; registering a language is
  process configuration, done once, and the browser build has one thread and no lock.
- Every other static in the two assemblies is read-only data (day and month names, the zoom ladder, English's words).

### What a host does

A browser-only host changes nothing: its `net10.0-netwasm` project gets the browser build as before, and the performance
demo's download is the same.

A server-rendered app is laid out as NetWasm.UI's hosted template and BlaizioNw's `samples/Ssr` are:

```
App.Shared  net10.0          the root component and pages: TimelineView, CalendarView, models made from the request's data
App.Client  net10.0-netwasm  references App.Shared and the same scheduler packages; starts the app (it hydrates #app)
App.Server  net10.0 Web      references App.Shared; NwUi.AspNetCore: AddNetWasmUI(), MapNetWasmUI<AppRoot>()
```

`App.Shared` references `NetWasmScheduler.Timeline` and `.Calendar` and gets their `net10.0` build. `App.Client`
references them too, so its download gets the browser build of the same assembly (same name, same API): in the browser,
the shared pages run on the real `timeline.mjs`. The page's data comes through a keyed `Resource.Create(key, load,
serialize, deserialize)`: the server loads it from its store for that request and writes it into the page, and the
browser's first render reads it back instead of calling the API, so the first render is the same markup and hydration
keeps every node.

For the timeline's HTML to have bars, give it `TimelineOptions.InitialViewport` (0.9.3) and, to open where the user
will look, `Start` (also new in 0.10.0): `new TimelineViewport(1280, 640) { Start = today.AddHours(8) }`.
The server's "today" is the server's clock: pass the date the page's own `GoTo` uses (from the request, or the
transferred data) so that the browser's first render computes the same window.

## Which assemblies stay browser-only, and why

| Assembly | Why it stays `net10.0-netwasm` |
|---|---|
| `Scheduling.Sources` | Lazy loading by the time on screen, a slice an animation frame, and external drags: all of it follows the user's scroll and pointer, which a server does not have. A server render gets its events from its own store directly. |
| `Scheduling.Export` | Canvas pictures, tiles and printing in the page (`export.mjs`). CSV is plain C#, but it is reached through the same assembly; a server that wants CSV calls its own code on the engine. |
| `Scheduling.Assistant` | Proposals are previewed as ghosts drawn by `assistant.mjs` and worked out a slice a frame. Its queries run on the engine and could move later. |
| `Scheduling.MySchedule` | Its minute timer, swipes and `localStorage` are its point; its first screen depends on the device (tabs at the bottom under 560 px). It could follow the timeline's pattern next (its `MyJs` is small). |
| `Scheduling.TimeZones` | In the browser it asks `Intl` (`zones.mjs`); a server has `TimeZoneInfo` and can pass zone rules itself. |

An app that server-renders a page with any of these keeps that part in the client (render it only after mount, e.g.
behind a signal set in `OnMount`), and the server renders the rest.

## Measuring it

`samples/Scheduling.Ssr` (Server + Client + Shared) renders a timeline and a week calendar whose events come from the
server's store for each request; `samples/Scheduling.Ssr/smoke.mjs` checks the HTML, hydration, a drag after start and
two concurrent requests with different data; its `/compare` page loads the server-rendered page and the browser-only
one side by side and times both in your own browser; `bench/ssr.mjs` measures the server render time and
`bench/firstpaint.mjs` first paint, schedule visible and interactive on throttled 4G against the same app rendered in the
browser only. Results: `bench/results/2026-12-19-ssr-0.10.0.md` and the README.
