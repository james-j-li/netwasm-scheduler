using System;
using System.Collections.Generic;

namespace Scheduling;

/// <summary>
/// 0.7.0 part 2: iCalendar (RFC 5545) in and out. <see cref="Import(string, IcsImportOptions?)"/> reads the VEVENTs of a
/// .ics file and never throws: what it cannot read becomes a warning. <see cref="Export(Schedule, IcsRange?, IcsExportOptions?)"/>
/// writes a schedule (or a stretch of it) as a .ics file. <see cref="AddTo"/> puts imported events in a schedule.
/// </summary>
public static partial class Ics
{
    /// <summary>The media type of a .ics file.</summary>
    public const string MediaType = "text/calendar";

    /// <summary>The property an export writes the resource (row) name into, and an import reads it back from.</summary>
    public const string ResourceProperty = "X-NWS-RESOURCE";

    /// <summary>For <see cref="IcsImportOptions.UtcOffset"/> and <see cref="IcsExportOptions.UtcOffset"/>: a zone's offset at a UTC time.</summary>
    public static Func<DateTime, TimeSpan> UtcOffsetIn(TimeZoneInfo zone)
    {
        if (zone is null)
        {
            throw new ArgumentNullException(nameof(zone));
        }

        return utc => zone.GetUtcOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
    }

    /// <summary>
    /// For <see cref="IcsImportOptions.FindZone"/>: a zone's offset at a wall-clock time in it (a time in the hour the clocks
    /// skip reads as an hour later).
    /// </summary>
    public static Func<DateTime, TimeSpan> LocalOffsetIn(TimeZoneInfo zone)
    {
        if (zone is null)
        {
            throw new ArgumentNullException(nameof(zone));
        }

        return local =>
        {
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            return zone.GetUtcOffset(zone.IsInvalidTime(local) ? local.AddHours(1) : local);
        };
    }

    /// <summary>
    /// For <see cref="IcsImportOptions.FindZone"/>: the system's zone with this id (IANA or Windows), through
    /// <see cref="TimeZoneInfo.FindSystemTimeZoneById"/>, or null for one it does not know.
    /// </summary>
    public static Func<DateTime, TimeSpan>? SystemZone(string id)
    {
        try
        {
            return LocalOffsetIn(TimeZoneInfo.FindSystemTimeZoneById(id));
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>0.7.0 part 2: one VEVENT as <see cref="Ics.Import(string, IcsImportOptions?)"/> read it, its times in the schedule's wall clock.</summary>
public sealed class IcsEvent
{
    internal IcsEvent(string uid, string summary, DateTime start, DateTime end, bool allDay, int line)
    {
        Uid = uid;
        Summary = summary;
        Start = start;
        End = end;
        AllDay = allDay;
        Line = line;
    }

    /// <summary>The UID (one is made from the summary and the start when the file has none: see the warnings).</summary>
    public string Uid { get; }

    /// <summary>SUMMARY, unescaped.</summary>
    public string Summary { get; }

    /// <summary>DTSTART on the schedule's wall clock (<see cref="IcsImportOptions.UtcOffset"/>); midnight for an all-day event.</summary>
    public DateTime Start { get; }

    /// <summary>DTEND, or DTSTART plus DURATION (a day for an all-day event with neither; DTSTART for a timed one).</summary>
    public DateTime End { get; }

    /// <summary>Whether DTSTART is a date (VALUE=DATE): the event fills whole days, in no time zone.</summary>
    public bool AllDay { get; }

    /// <summary>The line of its BEGIN:VEVENT, for messages.</summary>
    public int Line { get; }

    public string? Description { get; internal set; }

    public string? Location { get; internal set; }

    /// <summary>The <see cref="Ics.ResourceProperty"/> an export of this library wrote, or null.</summary>
    public string? Resource { get; internal set; }

    /// <summary>STATUS (TENTATIVE, CONFIRMED, CANCELLED), or null.</summary>
    public string? Status { get; internal set; }

    /// <summary>The TZID of DTSTART, or null (UTC, floating or all-day).</summary>
    public string? TimeZoneId { get; internal set; }

    /// <summary>
    /// Whether the event repeats (RRULE or RDATE). 0.7.0 part 3: <see cref="Ics.AddTo(Schedule, IcsImportResult, Func{IcsEvent, int?}, Scheduling.Recurrence.SeriesSet, string)"/>
    /// makes it a series; the plain AddTo places its first instance only. The rule is kept as text in <see cref="RecurrenceRule"/>.
    /// </summary>
    public bool HasRecurrence => RecurrenceRule is not null || RecurrenceDates.Count > 0;

    /// <summary>0.7.0 part 3: for a changed instance of a repeating event (RECURRENCE-ID), which one; null otherwise.</summary>
    public DateTime? RecurrenceId { get; internal set; }

    /// <summary>0.7.0 part 3: the EXDATE values read as times (the schedule's wall clock).</summary>
    public IReadOnlyList<DateTime> ExceptionTimes { get; internal set; } = Array.Empty<DateTime>();

    /// <summary>0.7.0 part 3: the RDATE values read as times.</summary>
    public IReadOnlyList<DateTime> RecurrenceTimes { get; internal set; } = Array.Empty<DateTime>();

    /// <summary>RRULE as written ("FREQ=WEEKLY;BYDAY=MO"), or null.</summary>
    public string? RecurrenceRule { get; internal set; }

    /// <summary>Each RDATE value as written.</summary>
    public IReadOnlyList<string> RecurrenceDates { get; internal set; } = Array.Empty<string>();

    /// <summary>Each EXDATE value as written.</summary>
    public IReadOnlyList<string> ExceptionDates { get; internal set; } = Array.Empty<string>();

    /// <summary>How long it lasts on the clock.</summary>
    public TimeSpan Duration => End - Start;

    public override string ToString() => Summary;
}

/// <summary>0.7.0 part 2: something an import could not read, or read with a guess; by line.</summary>
public sealed class IcsWarning(int line, string message)
{
    /// <summary>The (unfolded) line it is about, counted from 1 in the file; 0 for the whole file.</summary>
    public int Line { get; } = line;

    public string Message { get; } = message;

    public override string ToString() => Line > 0 ? "Line " + Line.ToString() + ": " + Message : Message;
}

/// <summary>0.7.0 part 2: what <see cref="Ics.Import(string, IcsImportOptions?)"/> read.</summary>
public sealed class IcsImportResult(IReadOnlyList<IcsEvent> events, IReadOnlyList<IcsWarning> warnings, string? name)
{
    /// <summary>The events, in the order of the file.</summary>
    public IReadOnlyList<IcsEvent> Events { get; } = events;

    public IReadOnlyList<IcsWarning> Warnings { get; } = warnings;

    /// <summary>X-WR-CALNAME, or null.</summary>
    public string? CalendarName { get; } = name;

    /// <summary>0.7.0 part 3: changed instances of repeating events (RECURRENCE-ID), by their series' UID; <see cref="Ics.AddTo(Schedule, IcsImportResult, Func{IcsEvent, int?}, Scheduling.Recurrence.SeriesSet, string)"/> applies them.</summary>
    public IReadOnlyList<IcsEvent> Changes { get; init; } = Array.Empty<IcsEvent>();
}

/// <summary>0.7.0 part 2: how <see cref="Ics.Import(string, IcsImportOptions?)"/> reads.</summary>
public sealed class IcsImportOptions
{
    /// <summary>
    /// The schedule's offset from UTC at a UTC time: UTC and TZID times are turned into the schedule's wall clock with it;
    /// floating times are taken as they are. Null: UTC. In a browser pass <c>TimelineModel.UtcOffsetAt</c> (the page's own
    /// zone); on a server <see cref="Ics.UtcOffsetIn"/>(<see cref="TimeZoneInfo.Local"/>) or the zone the plan is kept in.
    /// A function rather than a <see cref="TimeZoneInfo"/>, so that a download that does not use one carries no zone code.
    /// </summary>
    public Func<DateTime, TimeSpan>? UtcOffset { get; init; }

    /// <summary>
    /// The zone of a TZID ("Europe/Berlin") as its offset from UTC at a wall-clock time in it, or null for one it does not
    /// know. Null, or an answer of null, falls back on the file's own VTIMEZONE (calendar apps write one for each TZID they
    /// use), then on taking the times as written (with a warning). On a server pass <see cref="Ics.SystemZone"/>, the
    /// system's zone database through <see cref="TimeZoneInfo"/>.
    /// </summary>
    public Func<string, Func<DateTime, TimeSpan>?>? FindZone { get; init; }

    /// <summary>Leave out CANCELLED events (with a warning). Default true.</summary>
    public bool SkipCancelled { get; init; } = true;

    /// <summary>At most this many events; the rest are left out with one warning. Default 50,000.</summary>
    public int MaxEvents { get; init; } = 50_000;
}

/// <summary>0.7.0 part 2: a stretch of time for <see cref="Ics.Export(Schedule, IcsRange?, IcsExportOptions?)"/>: events that overlap [Start, End).</summary>
public readonly struct IcsRange(DateTime start, DateTime end)
{
    public DateTime Start { get; } = start;

    public DateTime End { get; } = end < start ? start : end;
}

/// <summary>0.7.0 part 2: where an export puts the resource (row) name.</summary>
public enum IcsResourceField
{
    /// <summary>LOCATION and <see cref="Ics.ResourceProperty"/> (calendar apps show LOCATION).</summary>
    Location,

    /// <summary><see cref="Ics.ResourceProperty"/> only.</summary>
    Property,

    /// <summary>Neither.</summary>
    None,
}

/// <summary>0.7.0 part 2: how <see cref="Ics.Export(Schedule, IcsRange?, IcsExportOptions?)"/> writes.</summary>
public sealed class IcsExportOptions
{
    /// <summary>X-WR-CALNAME, or null for none.</summary>
    public string? CalendarName { get; init; }

    /// <summary>PRODID.</summary>
    public string ProductId { get; init; } = "-//NetWasmScheduler//Scheduling.Ics 0.7//EN";

    /// <summary>
    /// The schedule's offset from UTC at a UTC time, with which the export turns its times into UTC. Null: the times are UTC
    /// (see <see cref="IcsImportOptions.UtcOffset"/>).
    /// </summary>
    public Func<DateTime, TimeSpan>? UtcOffset { get; init; }

    /// <summary>Default <see cref="IcsResourceField.Location"/>.</summary>
    public IcsResourceField Resource { get; init; } = IcsResourceField.Location;

    /// <summary>
    /// An event's UID. Null: its outside id (<see cref="Schedule.EventKeys"/>, so an imported event keeps its UID), else
    /// "<c>nws-&lt;id&gt;@&lt;UidDomain&gt;</c>", the same at every export of the schedule.
    /// </summary>
    public Func<ScheduledEvent, string?>? UidOf { get; init; }

    /// <summary>The right-hand part of made UIDs.</summary>
    public string UidDomain { get; init; } = "netwasm-scheduler";

    /// <summary>Which events to write (after the range). Null: all.</summary>
    public Func<ScheduledEvent, bool>? Include { get; init; }

    /// <summary>A DESCRIPTION for an event, or null for none.</summary>
    public Func<ScheduledEvent, string?>? DescriptionOf { get; init; }

    /// <summary>DTSTAMP, in UTC. Null: now. Set it for output that is the same byte for byte.</summary>
    public DateTime? Stamp { get; init; }
}

/// <summary>0.7.0 part 2: what <see cref="Ics.AddTo"/> made: the events, each with its UID as its outside id.</summary>
public sealed class IcsPlaced : IEventKeys
{
    private readonly Dictionary<int, string> _uids = new();
    private readonly List<int> _ids = new();
    private readonly List<IcsWarning> _warnings = new();

    internal IcsPlaced(string sourceId) => SourceId = sourceId;

    /// <summary>The ids of the events made, in the order of the import.</summary>
    public IReadOnlyList<int> EventIds => _ids;

    /// <summary>Events that could not be placed as they were (outside working time, no resource).</summary>
    public IReadOnlyList<IcsWarning> Warnings => _warnings;

    /// <summary>What <see cref="SourceOf"/> answers.</summary>
    public string SourceId { get; }

    public string? KeyOf(int eventId) => _uids.TryGetValue(eventId, out var uid) ? uid : null;

    public string? SourceOf(int eventId) => _uids.ContainsKey(eventId) ? SourceId : null;

    internal void Add(int id, string uid)
    {
        _ids.Add(id);
        _uids[id] = uid;
    }

    internal void Warn(IcsWarning w) => _warnings.Add(w);
}
