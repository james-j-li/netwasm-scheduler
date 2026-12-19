using Ssr;

/// <summary>
/// The bookings of every team, made up deterministically: people in teams of ten, each with bookings of one to three
/// working days and gaps between, over a year around today. A request reads one team's bookings near today (a database
/// would answer the same query from an index); the store's size is the number of bookings in all.
/// </summary>
internal sealed class TeamStore : ITeamSource
{
    private const int TeamSize = 10;
    private static readonly string[] First = ["Ada", "Ben", "Cleo", "Dan", "Eva", "Finn", "Gus", "Hana", "Ivo", "Jun", "Kai", "Lea", "Mo", "Nia", "Oskar", "Pia"];
    private static readonly string[] Work = ["Survey", "Framing", "Wiring", "Plumbing", "Drywall", "Painting", "Inspection", "Roofing", "Tiling", "Fit-out"];

    private readonly DateTime _today;
    private readonly string[] _people;
    private readonly Booking[][] _byPerson;

    public TeamStore(int events, DateTime today)
    {
        _today = today.Date;
        var people = Math.Max(TeamSize, events / 40);
        _people = new string[people];
        _byPerson = new Booking[people][];
        var start = _today.AddDays(-182);
        var left = events;
        for (var p = 0; p < people; p++)
        {
            _people[p] = First[p % First.Length] + " " + (char)('A' + p / First.Length % 26) + (p >= First.Length * 26 ? (p / (First.Length * 26)).ToString() : "");
            var count = left / (people - p);
            left -= count;
            var list = new Booking[count];
            var day = start.AddDays(p % 3);
            var rng = (uint)(p * 2654435761u + 1);
            for (var i = 0; i < count; i++)
            {
                rng = rng * 1664525u + 1013904223u;
                var days = 1 + (int)(rng >> 28) % 3;
                var at = day.AddHours(8);
                list[i] = new Booking(Work[(p + i) % Work.Length] + " " + (i + 1), p % TeamSize, at, days * 8);
                day = day.AddDays(days + 1 + (int)(rng >> 24 & 3) % 2 + (count < 120 ? 4 : 0));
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
                if (list[mid].Start < from.AddDays(-5)) lo = mid + 1; else hi = mid;
            }

            for (var i = lo; i < list.Length && list[i].Start < to; i++)
            {
                bookings.Add(list[i] with { Person = people.Count - 1 });
            }
        }

        return new TeamSchedule(t.ToString(), _today, people, bookings);
    }
}
