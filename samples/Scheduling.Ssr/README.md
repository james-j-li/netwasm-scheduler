# Server rendering sample (0.10.0)

The timeline and the week calendar rendered per request on ASP.NET Core with NwUi.Server, then hydrated in the browser.
See [docs/server-rendering.md](../../docs/server-rendering.md) for how the scheduler's assemblies make it possible.

```
Ssr.Shared/   net10.0: AppRoot, SchedulePage/TeamView (a TimelineView opened on today and a CalendarView, one model),
              TeamSchedule (the page's data, as text), ITeamSource
Ssr.Client/   net10.0-netwasm: starts the app (it hydrates #app); HttpTeamSource for /csr and later loads
Ssr.Server/   net10.0 ASP.NET Core: TeamStore (bookings of every team), /api/team, /csr (the client-only shell),
              then MapNetWasmUI<AppRoot>() for every other path
```

```sh
dotnet run -c Release --project samples/Scheduling.Ssr/Ssr.Server -- --urls http://127.0.0.1:5190 [--events 100000]
node samples/Scheduling.Ssr/smoke.mjs http://127.0.0.1:5190     # the CI check
node bench/ssr.mjs http://127.0.0.1:5190                         # server render time
node bench/firstpaint.mjs http://127.0.0.1:5190                  # first paint, schedule visible, interactive: server vs client
```

`/?team=N` is rendered on the server: the page's `team` resource (`Resource.Create("team", ...)`) is loaded from the
store for that request and written into the page, so the browser's first render reads it back, builds the same schedule
and hydrates the server's HTML without a request. `/csr?team=N` is the same app with the server sending only the shell:
the browser loads the data from `/api/team` and renders it, as a client-only app does. The store holds `--events`
bookings in all (20,000 by default), shared by 100 people in ten teams, over a year around today; a page shows one team's bookings
from four weeks before today to six weeks after.
