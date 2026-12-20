using Ssr;

/// <summary>
/// The bookings of every team, made up deterministically: 100 people in ten teams of ten, the store's bookings shared out
/// among them over a year around today (1,000 bookings: about one every five weeks each, so a page has a few; 100,000:
/// about three a day each, overlapping in lanes, so a page has about 1,900), each one to three working days. A request
/// reads one team's bookings near today (a database would answer the same query from an index).
/// </summary>
internal sealed class TeamStore : ITeamSource
{
    private const int TeamSize = 10;
    private const int People = 100;
    private static readonly string[] First = ["Ada", "Ben", "Cleo", "Dan", "Eva", "Finn", "Gus", "Hana", "Ivo", "Jun"];
    private static readonly string[] Work = ["Survey", "Framing", "Wiring", "Plumbing", "Drywall", "Painting", "Inspection", "Roofing", "Tiling", "Fit-out"];

    private readonly DateTime _today;
    private readonly string[] _people;
    private readonly Booking[][] _byPerson;

    public TeamStore(int events, DateTime today)
    {
        _today = today.Date;
        _people = new string[People];
        _byPerson = new Booking[People][];
        var start = _today.AddDays(-182);
        var left = events;
        for (var p = 0; p < People; p++)
        {
            // Names differ between teams (the smoke check tells pages apart by them).
            _people[p] = First[p % TeamSize] + " " + (char)('A' + p / TeamSize);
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

            _byPerson[p] = list;
        }
    }

    public int Teams => (_people.Length + TeamSize - 1) / TeamSize;

    public async Task<TeamSchedule> LoadAsync(string team, CancellationToken ct)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        var t = int.TryParse(team, out var n) ? Math.Clamp(n, 1, Teams) : 1;
        var from = _today.AddDays(-28);
        var to = _today.AddDays(42);
        var people = new List<string>();
        var bookings = new List<Booking>();
        for (var p = (t - 1) * TeamSize; p < Math.Min(_people.Length, t * TeamSize); p++)
        {
            people.Add(_people[p]);
            // Bookings are in start order: a binary search for the first that may reach the window, then a walk to its end.
            var list = _byPerson[p];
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

        return new TeamSchedule(t.ToString(), _today, people, bookings);
    }
}
