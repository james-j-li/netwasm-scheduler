using System;
using System.Collections.Generic;
using System.Text;

namespace Scheduling;

public static partial class Ics
{
    /// <summary>
    /// Writes the schedule's events (those that overlap <paramref name="range"/>, or all) as an iCalendar text: one VEVENT each
    /// with a UID that stays the same from export to export, DTSTART and DTEND in UTC, SUMMARY, and the resource as LOCATION
    /// and/or <see cref="ResourceProperty"/> (<see cref="IcsExportOptions.Resource"/>). Text is escaped and lines are folded at
    /// 75 octets, with CRLF line ends, as RFC 5545 asks.
    /// </summary>
    /// <summary>
    /// 0.9.0: one person's calendar file (My schedule's "add to my calendar"): the events of <paramref name="resourceId"/>, theirs
    /// and those they are assigned to, that overlap <paramref name="range"/> (or all), named after them unless
    /// <paramref name="options"/> names it. <paramref name="options"/>' own <see cref="IcsExportOptions.Include"/> filters further.
    /// </summary>
    public static string ExportPerson(Schedule schedule, int resourceId, IcsRange? range = null, IcsExportOptions? options = null)
    {
        if (schedule is null)
        {
            throw new ArgumentNullException(nameof(schedule));
        }

        var o = options ?? new IcsExportOptions();
        var include = o.Include;
        var name = resourceId >= 0 && resourceId < schedule.Resources.Count ? schedule.Resources[resourceId].Name : null;
        return Export(schedule, range, new IcsExportOptions
        {
            CalendarName = o.CalendarName ?? name,
            ProductId = o.ProductId,
            UtcOffset = o.UtcOffset,
            Resource = o.Resource,
            UidOf = o.UidOf,
            UidDomain = o.UidDomain,
            Include = e => e.IsAssignedTo(resourceId) && (include is null || include(e)),
            DescriptionOf = o.DescriptionOf,
            Stamp = o.Stamp,
        });
    }

    public static string Export(Schedule schedule, IcsRange? range = null, IcsExportOptions? options = null)
    {
        if (schedule is null)
        {
            throw new ArgumentNullException(nameof(schedule));
        }

        options ??= new IcsExportOptions();
        var list = new List<ScheduledEvent>();
        foreach (var e in schedule.Events)
        {
            if (e.IsRemoved)
            {
                continue;
            }

            if (range is { } r && !(e.Start < r.End && (e.End > r.Start || (e.End == e.Start && e.Start >= r.Start))))
            {
                continue;
            }

            if (options.Include is { } include && !include(e))
            {
                continue;
            }

            list.Add(e);
        }

        list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Id.CompareTo(b.Id));
        var stamp = Utc(options.Stamp ?? DateTime.UtcNow);
        var sb = new StringBuilder(256 + list.Count * 220);
        Line(sb, "BEGIN:VCALENDAR");
        Line(sb, "VERSION:2.0");
        Line(sb, "PRODID:" + options.ProductId);
        Line(sb, "CALSCALE:GREGORIAN");
        Line(sb, "METHOD:PUBLISH");
        if (options.CalendarName is { Length: > 0 } calendarName)
        {
            Line(sb, "X-WR-CALNAME:" + Escape(calendarName));
        }

        foreach (var e in list)
        {
            var uid = options.UidOf?.Invoke(e) ?? schedule.EventKeys?.KeyOf(e.Id) ?? "nws-" + e.Id.ToString() + "@" + options.UidDomain;
            Line(sb, "BEGIN:VEVENT");
            Line(sb, "UID:" + uid);
            Line(sb, "DTSTAMP:" + stamp);
            Line(sb, "DTSTART:" + Utc(ToUtc(e.Start, options)));
            Line(sb, "DTEND:" + Utc(ToUtc(e.End, options)));
            Line(sb, "SUMMARY:" + Escape(e.Name));
            var resource = e.ResourceId >= 0 && e.ResourceId < schedule.Resources.Count ? schedule.Resources[e.ResourceId].Name : "";
            if (resource.Length > 0 && options.Resource == IcsResourceField.Location)
            {
                Line(sb, "LOCATION:" + Escape(resource));
            }

            if (resource.Length > 0 && options.Resource != IcsResourceField.None)
            {
                Line(sb, ResourceProperty + ":" + Escape(resource));
            }

            if (options.DescriptionOf?.Invoke(e) is { Length: > 0 } description)
            {
                Line(sb, "DESCRIPTION:" + Escape(description));
            }

            Line(sb, "END:VEVENT");
        }

        Line(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    // A time on the schedule's wall clock as UTC.
    private static DateTime ToUtc(DateTime local, IcsExportOptions options) =>
        options.UtcOffset is { } offset ? local - offset(local - offset(local)) : local;

    // "20270315T080000Z".
    private static string Utc(DateTime t)
    {
        var c = new char[16];
        Digits(c, 0, t.Year, 4);
        Digits(c, 4, t.Month, 2);
        Digits(c, 6, t.Day, 2);
        c[8] = 'T';
        Digits(c, 9, t.Hour, 2);
        Digits(c, 11, t.Minute, 2);
        Digits(c, 13, t.Second, 2);
        c[15] = 'Z';
        return new string(c);
    }

    private static void Digits(char[] into, int at, int value, int width)
    {
        for (var i = width - 1; i >= 0; i--)
        {
            into[at + i] = (char)('0' + value % 10);
            value /= 10;
        }
    }

    /// <summary>TEXT escaping: backslash, semicolon, comma and line breaks.</summary>
    internal static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case ';': sb.Append("\\;"); break;
                case ',': sb.Append("\\,"); break;
                case '\r':
                    sb.Append("\\n");
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    break;
                case '\n': sb.Append("\\n"); break;
                default: sb.Append(c); break;
            }
        }

        return sb.ToString();
    }

    // One content line, folded so that no line passes 75 octets of UTF-8 (never inside a character), with CRLF.
    private static void Line(StringBuilder sb, string line)
    {
        var octets = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            var pair = char.IsHighSurrogate(c) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]);
            var size = pair ? 4 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            if (octets + size > 75)
            {
                sb.Append("\r\n ");
                octets = 1;
            }

            sb.Append(c);
            if (pair)
            {
                sb.Append(line[++i]);
            }

            octets += size;
        }

        sb.Append("\r\n");
    }
}
