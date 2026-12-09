using System;
using System.Collections.Generic;

namespace Scheduling.Recurrence;

/// <summary>0.7.0 part 3: what one occurrence of a series does differently (RFC 5545 RECURRENCE-ID); null keeps the series' value.</summary>
public sealed class OccurrenceOverride
{
    public DateTime? Start { get; init; }

    public TimeSpan? Work { get; init; }

    public string? Name { get; init; }

    public int? ResourceId { get; init; }

    internal OccurrenceOverride Merge(OccurrenceOverride? newer) => newer is null ? this : new OccurrenceOverride
    {
        Start = newer.Start ?? Start,
        Work = newer.Work ?? Work,
        Name = newer.Name ?? Name,
        ResourceId = newer.ResourceId ?? ResourceId,
    };
}

/// <summary>
/// 0.7.0 part 3: a repeating event: one definition (name, resource, first start with its time of day, work, rule) with its
/// exceptions: dates left out (EXDATE), dates added (RDATE) and occurrences that differ (<see cref="Overrides"/>, by the start
/// the rule gives them). Immutable: the <c>With</c> methods return a changed copy, so a <see cref="SeriesSet"/> can keep the one
/// before an edit for its undo.
/// </summary>
public sealed class RecurringSeries
{
    private static readonly Dictionary<DateTime, OccurrenceOverride> NoOverrides = new();

    public RecurringSeries(string id, string name, int resourceId, DateTime start, TimeSpan work, RecurrenceRule rule)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? "";
        ResourceId = resourceId;
        Start = start;
        Work = work;
        Rule = rule ?? throw new ArgumentNullException(nameof(rule));
    }

    /// <summary>Stable id (an iCalendar UID, a database key).</summary>
    public string Id { get; }

    public string Name { get; private set; }

    public int ResourceId { get; private set; }

    /// <summary>The first occurrence's start (DTSTART): its date starts the rule, its time of day is every occurrence's.</summary>
    public DateTime Start { get; private set; }

    public TimeSpan Work { get; private set; }

    public RecurrenceRule Rule { get; private set; }

    /// <summary>Occurrence starts left out (EXDATE).</summary>
    public IReadOnlyCollection<DateTime> Exceptions { get; private set; } = Array.Empty<DateTime>();

    /// <summary>Starts added beside the rule's (RDATE).</summary>
    public IReadOnlyList<DateTime> ExtraDates { get; private set; } = Array.Empty<DateTime>();

    /// <summary>Occurrences that differ from the series, by the start the rule gives them.</summary>
    public IReadOnlyDictionary<DateTime, OccurrenceOverride> Overrides { get; private set; } = NoOverrides;

    /// <summary>
    /// What an occurrence that starts in time off on its row's calendar does: false (the default) moves it to the next working
    /// time, as any event; true leaves it out.
    /// </summary>
    public bool SkipNonWorking { get; private set; }

    /// <summary>Anything the host keeps with the series.</summary>
    public object? Tag { get; private set; }

    private RecurringSeries Copy() => (RecurringSeries)MemberwiseClone();

    public RecurringSeries WithName(string name) { var c = Copy(); c.Name = name ?? ""; return c; }

    public RecurringSeries WithResource(int resourceId) { var c = Copy(); c.ResourceId = resourceId; return c; }

    public RecurringSeries WithStart(DateTime start) { var c = Copy(); c.Start = start; return c; }

    public RecurringSeries WithWork(TimeSpan work) { var c = Copy(); c.Work = work; return c; }

    public RecurringSeries WithRule(RecurrenceRule rule) { var c = Copy(); c.Rule = rule ?? throw new ArgumentNullException(nameof(rule)); return c; }

    public RecurringSeries WithSkipNonWorking(bool skip) { var c = Copy(); c.SkipNonWorking = skip; return c; }

    public RecurringSeries WithTag(object? tag) { var c = Copy(); c.Tag = tag; return c; }

    public RecurringSeries WithId(string id) => new RecurringSeries(id, Name, ResourceId, Start, Work, Rule)
    {
        Exceptions = Exceptions,
        ExtraDates = ExtraDates,
        Overrides = Overrides,
        SkipNonWorking = SkipNonWorking,
        Tag = Tag,
    };

    /// <summary>A copy without the occurrence that the rule starts at <paramref name="date"/> (EXDATE).</summary>
    public RecurringSeries WithException(DateTime date)
    {
        var c = Copy();
        var set = new HashSet<DateTime>(Exceptions) { date };
        c.Exceptions = set;
        if (Overrides.ContainsKey(date))
        {
            var o = new Dictionary<DateTime, OccurrenceOverride>(Overrides.Count);
            foreach (var p in Overrides)
            {
                if (p.Key != date)
                {
                    o[p.Key] = p.Value;
                }
            }

            c.Overrides = o;
        }

        return c;
    }

    /// <summary>A copy with these exceptions (EXDATE) in place of its own.</summary>
    public RecurringSeries WithExceptions(IEnumerable<DateTime> dates) { var c = Copy(); c.Exceptions = new HashSet<DateTime>(dates); return c; }

    /// <summary>A copy with these extra dates (RDATE) in place of its own.</summary>
    public RecurringSeries WithExtraDates(IEnumerable<DateTime> dates) { var c = Copy(); c.ExtraDates = new List<DateTime>(dates); return c; }

    /// <summary>A copy where the occurrence the rule starts at <paramref name="date"/> differs (null takes its override away).</summary>
    public RecurringSeries WithOverride(DateTime date, OccurrenceOverride? change)
    {
        var c = Copy();
        var o = new Dictionary<DateTime, OccurrenceOverride>(Overrides.Count + 1);
        foreach (var p in Overrides)
        {
            o[p.Key] = p.Value;
        }

        if (change is null)
        {
            o.Remove(date);
        }
        else
        {
            o[date] = o.TryGetValue(date, out var was) ? was.Merge(change) : change;
        }

        c.Overrides = o;
        return c;
    }

    /// <summary>A copy with these overrides in place of its own.</summary>
    public RecurringSeries WithOverrides(IReadOnlyDictionary<DateTime, OccurrenceOverride> overrides)
    {
        var c = Copy();
        c.Overrides = new Dictionary<DateTime, OccurrenceOverride>(overrides is IDictionary<DateTime, OccurrenceOverride> d ? d : ToDictionary(overrides));
        return c;
    }

    private static Dictionary<DateTime, OccurrenceOverride> ToDictionary(IReadOnlyDictionary<DateTime, OccurrenceOverride> o)
    {
        var d = new Dictionary<DateTime, OccurrenceOverride>();
        foreach (var p in o)
        {
            d[p.Key] = p.Value;
        }

        return d;
    }

    /// <summary>
    /// The occurrences whose rule start falls in [<paramref name="from"/>, <paramref name="to"/>): rule dates and extra dates, less
    /// the exceptions, with their overrides applied. Only the range is expanded.
    /// </summary>
    public List<Occurrence> OccurrencesIn(DateTime from, DateTime to)
    {
        var dates = Rule.Expand(Start, from, to);
        foreach (var d in ExtraDates)
        {
            if (d >= from && d < to && !dates.Contains(d))
            {
                dates.Add(d);
            }
        }

        // An override that moved an occurrence into the range from outside it: the date is looked for a little wider.
        foreach (var p in Overrides)
        {
            if (p.Value.Start is DateTime s && s >= from && s < to && (p.Key < from || p.Key >= to) && !dates.Contains(p.Key) && Exists(p.Key))
            {
                dates.Add(p.Key);
            }
        }

        dates.Sort();
        var list = new List<Occurrence>(dates.Count);
        foreach (var d in dates)
        {
            if (IsException(d))
            {
                continue;
            }

            list.Add(OccurrenceAt(d));
        }

        return list;
    }

    /// <summary>Whether the rule (or an extra date) gives an occurrence at <paramref name="date"/>, exceptions aside.</summary>
    public bool Exists(DateTime date)
    {
        foreach (var d in ExtraDates)
        {
            if (d == date)
            {
                return true;
            }
        }

        return Rule.Occurs(Start, date);
    }

    /// <summary>Whether the two describe the same series: id, name, row, start, work, rule, exceptions, extra dates, overrides, skip (the tags are not compared).</summary>
    public bool SameAs(RecurringSeries? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (Id != other.Id || Name != other.Name || ResourceId != other.ResourceId || Start != other.Start || Work != other.Work
            || SkipNonWorking != other.SkipNonWorking || Rule.ToString() != other.Rule.ToString()
            || Exceptions.Count != other.Exceptions.Count || ExtraDates.Count != other.ExtraDates.Count || Overrides.Count != other.Overrides.Count)
        {
            return false;
        }

        foreach (var d in Exceptions)
        {
            if (!other.IsException(d))
            {
                return false;
            }
        }

        for (var i = 0; i < ExtraDates.Count; i++)
        {
            if (!Contains(other.ExtraDates, ExtraDates[i]))
            {
                return false;
            }
        }

        foreach (var p in Overrides)
        {
            if (!other.Overrides.TryGetValue(p.Key, out var o) || o.Start != p.Value.Start || o.Work != p.Value.Work || o.Name != p.Value.Name || o.ResourceId != p.Value.ResourceId)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Contains(IReadOnlyList<DateTime> list, DateTime d)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == d)
            {
                return true;
            }
        }

        return false;
    }

    internal bool IsException(DateTime date)
    {
        foreach (var e in Exceptions)
        {
            if (e == date)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The occurrence the rule starts at <paramref name="date"/>, with its override (whether or not the date is in the rule).</summary>
    public Occurrence OccurrenceAt(DateTime date)
    {
        Overrides.TryGetValue(date, out var o);
        return new Occurrence(this, date, o?.Start ?? date, o?.Work ?? Work, o?.Name ?? Name, o?.ResourceId ?? ResourceId, o is not null);
    }
}

/// <summary>0.7.0 part 3: one occurrence of a series, as it is placed: its rule date and what it does (overrides applied).</summary>
public sealed class Occurrence
{
    internal Occurrence(RecurringSeries series, DateTime date, DateTime start, TimeSpan work, string name, int resourceId, bool changed)
    {
        Series = series;
        Date = date;
        Start = start;
        Work = work;
        Name = name;
        ResourceId = resourceId;
        IsChanged = changed;
    }

    public RecurringSeries Series { get; }

    /// <summary>The start the rule gives it (its RECURRENCE-ID).</summary>
    public DateTime Date { get; }

    public DateTime Start { get; }

    public TimeSpan Work { get; }

    public string Name { get; }

    public int ResourceId { get; }

    /// <summary>Whether it has an override.</summary>
    public bool IsChanged { get; }
}
