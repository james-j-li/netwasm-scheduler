using System;
using System.Collections.Generic;
using System.Text;
using Scheduling.Recurrence;

namespace Scheduling;

// 0.7.0 part 3: repeating events in and out (Scheduling.Recurrence): RRULE, EXDATE and RDATE make a series, RECURRENCE-ID instances
// its overrides; an export writes each series once, with its changed instances after it.
public static partial class Ics
{
    /// <summary>
    /// Puts imported events in a schedule as <see cref="AddTo(Schedule, IReadOnlyList{IcsEvent}, Func{IcsEvent, int?}, string)"/>
    /// does, except that a repeating one (RRULE, RDATE) becomes a series in <paramref name="series"/> (its EXDATEs as exceptions,
    /// its RECURRENCE-ID instances in <see cref="IcsImportResult.Changes"/> as overrides), whose occurrences the set holds for
    /// the time shown. Returns the plain events placed; the series are in the set, under their UIDs.
    /// </summary>
    public static IcsPlaced AddTo(Schedule schedule, IcsImportResult result, Func<IcsEvent, int?> resourceOf, SeriesSet series, string sourceId = "ics")
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (series is null)
        {
            throw new ArgumentNullException(nameof(series));
        }

        var plain = new List<IcsEvent>();
        var made = new List<RecurringSeries>();
        var warnings = new List<IcsWarning>();
        foreach (var made1 in SeriesOf(schedule, result, resourceOf, plain, warnings))
        {
            made.Add(made1);
        }

        var placed = AddTo(schedule, plain, resourceOf, sourceId);
        foreach (var w in warnings)
        {
            placed.Warn(w);
        }

        foreach (var s in made)
        {
            if (series.Find(s.Id) is null)
            {
                series.AddSeries(s);
            }
            else
            {
                placed.Warn(new IcsWarning(0, "A series “" + s.Id + "” is there already: left as it was."));
            }
        }

        return placed;
    }

    /// <summary>
    /// The repeating events of an import as series (without putting them anywhere); the events that do not repeat go to
    /// <paramref name="plain"/> when it is given.
    /// </summary>
    public static List<RecurringSeries> SeriesOf(Schedule schedule, IcsImportResult result, Func<IcsEvent, int?> resourceOf, List<IcsEvent>? plain = null, List<IcsWarning>? warnings = null)
    {
        var list = new List<RecurringSeries>();
        var changes = new Dictionary<string, List<IcsEvent>>(StringComparer.Ordinal);
        foreach (var c in result.Changes)
        {
            if (!changes.TryGetValue(c.Uid, out var l))
            {
                changes[c.Uid] = l = new List<IcsEvent>();
            }

            l.Add(c);
        }

        foreach (var e in result.Events)
        {
            var rule = e.RecurrenceRule is { } text && RecurrenceRule.TryParse(text, out var r, out _) ? r
                : e.RecurrenceTimes.Count > 0 ? new RecurrenceRule(Frequency.Daily, count: 1) : null;
            if (rule is null)
            {
                plain?.Add(e);
                continue;
            }

            if (resourceOf(e) is not int resource || resource < 0 || resource >= schedule.Resources.Count || schedule.Resources[resource].IsRemoved)
            {
                warnings?.Add(new IcsWarning(e.Line, "“" + e.Summary + "” has no resource: left out."));
                continue;
            }

            var calendar = schedule.Resources[resource].Calendar ?? schedule.Calendar;
            var s = new RecurringSeries(e.Uid, e.Summary, resource, e.Start, WorkOf(calendar, e.Start, e.End), rule)
                .WithExceptions(e.ExceptionTimes)
                .WithExtraDates(e.RecurrenceTimes);
            if (changes.TryGetValue(e.Uid, out var mine))
            {
                foreach (var c in mine)
                {
                    var to = resourceOf(c) is int rc && rc >= 0 && rc < schedule.Resources.Count ? rc : resource;
                    var cal = schedule.Resources[to].Calendar ?? schedule.Calendar;
                    s = s.WithOverride(c.RecurrenceId!.Value, new OccurrenceOverride
                    {
                        Start = c.Start != c.RecurrenceId ? c.Start : null,
                        Work = WorkOf(cal, c.Start, c.End) is var w && w != s.Work ? w : null,
                        Name = c.Summary != e.Summary ? c.Summary : null,
                        ResourceId = to != resource ? to : null,
                    });
                }

                changes.Remove(e.Uid);
            }

            list.Add(s);
        }

        foreach (var left in changes.Values)
        {
            foreach (var c in left)
            {
                warnings?.Add(new IcsWarning(c.Line, "“" + c.Summary + "” changes an instance of a repeating event that is not in the file: left out."));
            }
        }

        return list;
    }

    private static TimeSpan WorkOf(WorkCalendar calendar, DateTime start, DateTime end)
    {
        var work = calendar.WorkBetween(start, end);
        return work == TimeSpan.Zero && end > start ? end - start : work;
    }

    /// <summary>
    /// <see cref="Export(Schedule, IcsRange?, IcsExportOptions?)"/>, with each series of <paramref name="series"/> written once
    /// (DTSTART, DTEND, RRULE, EXDATE, RDATE; times in UTC), each of its overrides as a VEVENT with its RECURRENCE-ID, and the
    /// occurrences the set holds left out of the plain events.
    /// </summary>
    public static string Export(Schedule schedule, SeriesSet series, IcsRange? range = null, IcsExportOptions? options = null)
    {
        if (series is null)
        {
            throw new ArgumentNullException(nameof(series));
        }

        options ??= new IcsExportOptions();
        var include = options.Include;
        var plainOptions = new IcsExportOptions
        {
            CalendarName = options.CalendarName,
            ProductId = options.ProductId,
            UtcOffset = options.UtcOffset,
            Resource = options.Resource,
            UidOf = options.UidOf,
            UidDomain = options.UidDomain,
            DescriptionOf = options.DescriptionOf,
            Stamp = options.Stamp,
            Include = e => e.SeriesId is null && (include?.Invoke(e) ?? true),
        };
        var text = Export(schedule, range, plainOptions);
        var stamp = Utc(options.Stamp ?? DateTime.UtcNow);
        var sb = new StringBuilder();
        foreach (var s in series.Series)
        {
            var resource = s.ResourceId >= 0 && s.ResourceId < schedule.Resources.Count ? schedule.Resources[s.ResourceId].Name : "";
            var calendar = s.ResourceId >= 0 && s.ResourceId < schedule.Resources.Count ? schedule.Resources[s.ResourceId].Calendar ?? schedule.Calendar : schedule.Calendar;
            Vevent(sb, s.Id, stamp, null, s.Start, calendar.AddWork(calendar.NextWorkingInstant(s.Start), s.Work), s.Name, resource, options, s);
            var keys = new List<DateTime>(s.Overrides.Keys);
            keys.Sort();
            foreach (var at in keys)
            {
                var o = s.OccurrenceAt(at);
                var name = o.ResourceId >= 0 && o.ResourceId < schedule.Resources.Count ? schedule.Resources[o.ResourceId].Name : resource;
                var cal = o.ResourceId >= 0 && o.ResourceId < schedule.Resources.Count ? schedule.Resources[o.ResourceId].Calendar ?? schedule.Calendar : calendar;
                Vevent(sb, s.Id, stamp, at, o.Start, cal.AddWork(cal.NextWorkingInstant(o.Start), o.Work), o.Name, name, options, null);
            }
        }

        var end = text.LastIndexOf("END:VCALENDAR", StringComparison.Ordinal);
        return text.Substring(0, end) + sb + text.Substring(end);
    }

    private static void Vevent(StringBuilder sb, string uid, string stamp, DateTime? instance, DateTime start, DateTime end, string name, string resource, IcsExportOptions options, RecurringSeries? series)
    {
        Line(sb, "BEGIN:VEVENT");
        Line(sb, "UID:" + uid);
        Line(sb, "DTSTAMP:" + stamp);
        if (instance is DateTime id)
        {
            Line(sb, "RECURRENCE-ID:" + Utc(ToUtc(id, options)));
        }

        Line(sb, "DTSTART:" + Utc(ToUtc(start, options)));
        Line(sb, "DTEND:" + Utc(ToUtc(end, options)));
        if (series is not null)
        {
            var rule = series.Rule;
            if (rule.Until is DateTime u)
            {
                // UNTIL in UTC when DTSTART is.
                rule = rule.WithEnd(null, null);
                Line(sb, "RRULE:" + rule + ";UNTIL=" + Utc(ToUtc(u, options)));
            }
            else
            {
                Line(sb, "RRULE:" + rule);
            }

            var ex = new List<DateTime>(series.Exceptions);
            ex.Sort();
            foreach (var d in ex)
            {
                Line(sb, "EXDATE:" + Utc(ToUtc(d, options)));
            }

            foreach (var d in series.ExtraDates)
            {
                Line(sb, "RDATE:" + Utc(ToUtc(d, options)));
            }
        }

        Line(sb, "SUMMARY:" + Escape(name));
        if (resource.Length > 0 && options.Resource == IcsResourceField.Location)
        {
            Line(sb, "LOCATION:" + Escape(resource));
        }

        if (resource.Length > 0 && options.Resource != IcsResourceField.None)
        {
            Line(sb, ResourceProperty + ":" + Escape(resource));
        }

        Line(sb, "END:VEVENT");
    }
}
