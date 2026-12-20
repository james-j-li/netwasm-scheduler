using System.Text;

namespace Ssr;

/// <summary>One crew member's booking: a name, whose it is (an index into the page's people), when and how many working hours.</summary>
public sealed record Booking(string Name, int Person, DateTime Start, int Hours);

/// <summary>
/// What one page shows: a team's people and their bookings around <see cref="Today"/>. The server reads it from its store
/// for each request; the page carries it to the browser as text (a keyed resource), so the browser's first render builds
/// the same schedule and hydrates the server's HTML.
/// </summary>
public sealed record TeamSchedule(string Team, DateTime Today, IReadOnlyList<string> People, IReadOnlyList<Booking> Bookings)
{
    /// <summary>Lines: the team, today (yyyy-MM-dd), the people (tab-separated), then one booking a line.</summary>
    public static string Write(TeamSchedule s)
    {
        var sb = new StringBuilder();
        sb.Append(s.Team).Append('\n').Append(Day(s.Today)).Append('\n').Append(string.Join('\t', s.People)).Append('\n');
        foreach (var b in s.Bookings)
        {
            sb.Append(b.Name).Append('\t').Append(Int(b.Person)).Append('\t').Append(Day(b.Start)).Append('\t')
              .Append(Int(b.Start.Hour)).Append('\t').Append(Int(b.Hours)).Append('\n');
        }

        return sb.ToString();
    }

    public static TeamSchedule Read(string text)
    {
        var lines = text.Split('\n');
        var people = lines[2].Split('\t');
        var bookings = new List<Booking>();
        for (var i = 3; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }

            var f = lines[i].Split('\t');
            bookings.Add(new Booking(f[0], ToInt(f[1]), ToDay(f[2]).AddHours(ToInt(f[3])), ToInt(f[4])));
        }

        return new TeamSchedule(lines[0], ToDay(lines[1]), people, bookings);
    }

    // Plain digits, no culture: the browser app carries no culture data.
    private static string Int(int v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static int ToInt(string s)
    {
        var v = 0;
        foreach (var c in s)
        {
            v = v * 10 + (c - '0');
        }

        return v;
    }

    private static string Day(DateTime d) => Int(d.Year) + "-" + (d.Month < 10 ? "0" : "") + Int(d.Month) + "-" + (d.Day < 10 ? "0" : "") + Int(d.Day);

    private static DateTime ToDay(string s) => new(ToInt(s[..4]), ToInt(s.Substring(5, 2)), ToInt(s.Substring(8, 2)));
}

/// <summary>Where the page reads its team's schedule: the server from its store, the browser over HTTP (a later load).</summary>
public interface ITeamSource
{
    Task<TeamSchedule> LoadAsync(string team, CancellationToken ct);
}
