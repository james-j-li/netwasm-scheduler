using Ssr;

/// <summary>
/// The bookings of every team, made up deterministically: 100 people in ten teams of ten, the store's bookings shared out
/// among them over a year around today (1,000 bookings: about one every five weeks each, so a page has a few; 100,000:
/// about three a day each, overlapping in lanes, so a page has about 1,900), each one to three working days. A request
/// reads one team's bookings near today (a database would answer the same query from an index).
/// <c>all-2000</c> and <c>all-20000</c> are a whole company on one page instead: that many bookings, one a working day for
/// each of 40 or 400 people over ten weeks. Only these two sizes, so that a visitor can't ask for a bigger page.
/// </summary>
internal sealed class TeamStore : ITeamSource
{
    private const int TeamSize = 10;
    private const int People = 100;
    private static readonly string[] First = ["Ada", "Ben", "Cleo", "Dan", "Eva", "Finn", "Gus", "Hana", "Ivo", "Jun"];
    private static readonly string[] Work = ["Survey", "Framing", "Wiring", "Plumbing", "Drywall", "Painting", "Inspection", "Roofing", "Tiling", "Fit-out"];

    private readonly int _events;
    private readonly string[] _people = new string[People];
    private volatile Year _year;

    public TeamStore(int events)
    {
        _events = events;
        for (var p = 0; p < People; p++)
        {
            // Names differ between teams (the smoke check tells pages apart by them).
            _people[p] = First[p % TeamSize] + " " + (char)('A' + p / TeamSize);
        }

        _year = Around(DateTime.Today);
    }

    /// <summary>The bookings of the year around a day, by person, and the companies of that day.</summary>
    private sealed record Year(DateTime Today, Booking[][] ByPerson)
    {
        public Lazy<TeamSchedule> Company2000 { get; } = new(() => Company("all-2000", 40, Today));
        public Lazy<TeamSchedule> Company20000 { get; } = new(() => Company("all-20000", 400, Today));
    }

    private static TeamSchedule Company(string name, int people, DateTime today)
    {
        const int Days = 50;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) - 21);
        var names = new string[people];
        var bookings = new Booking[people * Days];
        for (var p = 0; p < people; p++)
        {
            names[p] = First[p % First.Length] + " " + (p / First.Length + 1);
            var rng = (uint)(p * 2654435761u + 1);
            for (var i = 0; i < Days; i++)
            {
                rng = rng * 1664525u + 1013904223u;
                bookings[p * Days + i] = new Booking(Work[(p + i) % Work.Length] + " " + (p * Days + i + 1), p,
                    monday.AddDays(i / 5 * 7 + i % 5).AddHours(8 + (int)(rng >> 20 & 3)), 3 + (int)(rng >> 28) % 4);
            }
        }

        return new TeamSchedule(name, today, names, bookings);
    }

    // Made again when the day changes, so a server that runs for weeks still has bookings around today.
    private Year Current()
    {
        var year = _year;
        var today = DateTime.Today;
        return year.Today == today ? year : _year = Around(today);
    }

    private Year Around(DateTime today)
    {
        var byPerson = new Booking[People][];
        var start = today.AddDays(-182);
        var left = _events;
        for (var p = 0; p < People; p++)
        {
            var count = left / (People - p);
            left -= count;
            var list = new Booking[count];
            var rng = (uint)(p * 2654435761u + 1);
            for (var i = 0; i < count; i++)
            {
                rng = rng * 1664525u + 1013904223u;
                var days = 1 + (int)(rng >> 28) % 3;
                // Spread evenly over the year, at a whole hour between 08:00 and 15:00.
                var at = start.AddDays(Math.Floor(365.0 * i / count)).AddHours(8 + (int)(rng >> 20 & 7));
                list[i] = new Booking(Work[(p + i) % Work.Length] + " " + (i + 1), p % TeamSize, at, days * 8);
            }

            byPerson[p] = list;
        }

        return new Year(today, byPerson);
    }

    public int Teams => (_people.Length + TeamSize - 1) / TeamSize;

    public async Task<TeamSchedule> LoadAsync(string team, CancellationToken ct)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        if (team is "all-2000" or "all-20000")
        {
            var year = Current();
            return (team == "all-2000" ? year.Company2000 : year.Company20000).Value;
        }

        var t = int.TryParse(team, out var n) ? Math.Clamp(n, 1, Teams) : 1;
        var (today, byPerson) = Current();
        var from = today.AddDays(-28);
        var to = today.AddDays(42);
        var people = new List<string>();
        var bookings = new List<Booking>();
        for (var p = (t - 1) * TeamSize; p < Math.Min(_people.Length, t * TeamSize); p++)
        {
            people.Add(_people[p]);
            // Bookings are in start order: a binary search for the first that may reach the window, then a walk to its end.
            var list = byPerson[p];
            int lo = 0, hi = list.Length;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (list[mid].Start < from.AddDays(-5)) { lo = mid + 1; } else { hi = mid; }
            }

            for (var i = lo; i < list.Length && list[i].Start < to; i++)
            {
                bookings.Add(list[i] with { Person = people.Count - 1 });
            }
        }

        return new TeamSchedule(t.ToString(), today, people, bookings);
    }
}
