using System;
using System.Collections.Generic;
using System.Text;

namespace Scheduling;

public static partial class Ics
{
    /// <summary>
    /// Reads the VEVENTs of an iCalendar text: UID, SUMMARY, DESCRIPTION, LOCATION, DTSTART, DTEND or DURATION, all-day dates,
    /// TZID (through <see cref="IcsImportOptions.FindZone"/>, or the file's own VTIMEZONE), folded lines and escaped text. A repeating event
    /// comes in once, at its first instance, with its RRULE and EXDATEs kept as text (<see cref="IcsEvent.HasRecurrence"/>).
    /// Never throws: whatever it cannot read is left out with a warning.
    /// </summary>
    public static IcsImportResult Import(string text, IcsImportOptions? options = null)
    {
        var reader = new Reader(options ?? new IcsImportOptions());
        try
        {
            reader.Read(text ?? "");
        }
        catch (Exception ex)
        {
            reader.Warnings.Add(new IcsWarning(0, "Stopped reading: " + ex.Message));
        }

        return new IcsImportResult(reader.Events, reader.Warnings, reader.Name) { Changes = reader.Changes };
    }

    /// <summary>
    /// Puts imported events in a schedule: each on the resource <paramref name="resourceOf"/> gives (null leaves it out), from its
    /// start (each is placed at once), with the working time its span covers on that resource's calendar as its work. Each event's UID becomes its outside
    /// id: the result is set as the schedule's <see cref="Schedule.EventKeys"/> (0.9.2: chained before the holder already there), so an export writes the same UIDs.
    /// </summary>
    public static IcsPlaced AddTo(Schedule schedule, IReadOnlyList<IcsEvent> events, Func<IcsEvent, int?> resourceOf, string sourceId = "ics")
    {
        if (schedule is null)
        {
            throw new ArgumentNullException(nameof(schedule));
        }

        if (events is null)
        {
            throw new ArgumentNullException(nameof(events));
        }

        if (resourceOf is null)
        {
            throw new ArgumentNullException(nameof(resourceOf));
        }

        var placed = new IcsPlaced(sourceId);
        foreach (var e in events)
        {
            if (resourceOf(e) is not int resource || resource < 0 || resource >= schedule.Resources.Count || schedule.Resources[resource].IsRemoved)
            {
                placed.Warn(new IcsWarning(e.Line, "“" + e.Summary + "” has no resource: left out."));
                continue;
            }

            var calendar = schedule.Resources[resource].Calendar ?? schedule.Calendar;
            var work = calendar.WorkBetween(e.Start, e.End);
            if (work == TimeSpan.Zero && e.End > e.Start)
            {
                work = e.End - e.Start;
                placed.Warn(new IcsWarning(e.Line, "“" + e.Summary + "” is outside working time: it starts at the next working time."));
            }

            var made = schedule.AddEvent(e.Summary, resource, work, e.Start);
            placed.Add(made.Id, e.Uid);
        }

        if (placed.EventIds.Count > 0)
        {
            schedule.Reschedule(placed.EventIds);
        }

        // 0.9.2: after the holder already there (a loader, a series set), not instead of it.
        schedule.EventKeys = EventKeys.Chain(placed, schedule.EventKeys);
        return placed;
    }

    private sealed class Reader(IcsImportOptions options)
    {
        public readonly List<IcsEvent> Events = new();
        public readonly List<IcsEvent> Changes = new();
        public readonly List<IcsWarning> Warnings = new();
        public string? Name;

        private readonly List<(int Line, string Text)> _lines = new();
        private readonly Dictionary<string, Func<DateTime, TimeSpan>?> _zones = new();
        private readonly Dictionary<string, int> _uids = new();
        private readonly Dictionary<string, List<Prop>> _vtimezones = new();

        public void Read(string text)
        {
            Unfold(text);
            if (_lines.Count == 0 || !Is(_lines[0].Text, "BEGIN:VCALENDAR"))
            {
                Warnings.Add(new IcsWarning(0, "The text does not start with BEGIN:VCALENDAR; reading it anyway."));
            }

            // VTIMEZONEs first: a file may define them after the events that use them.
            for (var i = 0; i < _lines.Count; i++)
            {
                if (Is(_lines[i].Text, "BEGIN:VTIMEZONE"))
                {
                    i = ReadZone(i);
                }
            }

            var skipped = 0;
            var cut = false;
            for (var i = 0; i < _lines.Count; i++)
            {
                var line = _lines[i].Text;
                if (Is(line, "BEGIN:VEVENT"))
                {
                    var props = new List<Prop>();
                    var start = _lines[i].Line;
                    i = Collect(i, "VEVENT", props);
                    if (Events.Count >= options.MaxEvents)
                    {
                        cut = true;
                        continue;
                    }

                    try
                    {
                        Event(start, props);
                    }
                    catch (Exception ex)
                    {
                        Warnings.Add(new IcsWarning(start, "Event left out: " + ex.Message));
                    }
                }
                else if (Is(line, "BEGIN:VTODO") || Is(line, "BEGIN:VJOURNAL") || Is(line, "BEGIN:VFREEBUSY"))
                {
                    skipped++;
                    i = Collect(i, Upper(line.Substring(6)), null);
                }
                else if (Is(line, "BEGIN:VTIMEZONE"))
                {
                    i = Collect(i, "VTIMEZONE", null);
                }
                else if (!Prop.TryParse(line, _lines[i].Line, out var p))
                {
                    Warnings.Add(new IcsWarning(_lines[i].Line, "Not a property: left out."));
                }
                else if (p.Name == "X-WR-CALNAME")
                {
                    Name = Unescape(p.Value);
                }
            }

            if (skipped > 0)
            {
                Warnings.Add(new IcsWarning(0, skipped.ToString() + (skipped == 1 ? " to-do, journal or free/busy entry" : " to-dos, journals or free/busy entries") + " left out: only events are read."));
            }

            if (cut)
            {
                Warnings.Add(new IcsWarning(0, "Only the first " + options.MaxEvents.ToString() + " events were read."));
            }
        }

        // Joins folded lines (a line that starts with a space or a tab goes on the one before), keeping each one's first line number.
        private void Unfold(string text)
        {
            var sb = new StringBuilder();
            var at = 0;
            var lineNo = 0;
            var startLine = 0;
            var open = false;
            if (text.Length > 0 && text[0] == '﻿')
            {
                at = 1;
            }

            while (at <= text.Length)
            {
                var nl = text.IndexOf('\n', at);
                var end = nl < 0 ? text.Length : nl;
                var len = end - at;
                if (len > 0 && text[end - 1] == '\r')
                {
                    len--;
                }

                lineNo++;
                if (len > 0 && (text[at] == ' ' || text[at] == '\t') && open)
                {
                    sb.Append(text, at + 1, len - 1);
                }
                else
                {
                    if (open && sb.Length > 0)
                    {
                        _lines.Add((startLine, sb.ToString()));
                    }

                    sb.Clear();
                    sb.Append(text, at, len);
                    startLine = lineNo;
                    open = true;
                }

                if (nl < 0)
                {
                    break;
                }

                at = nl + 1;
            }

            if (open && sb.Length > 0)
            {
                _lines.Add((startLine, sb.ToString()));
            }
        }

        // From a BEGIN line to its END: the component's own properties into props (nested components skipped). Returns the END's index.
        private int Collect(int i, string kind, List<Prop>? props)
        {
            var depth = 0;
            var begin = _lines[i].Line;
            for (i++; i < _lines.Count; i++)
            {
                var line = _lines[i].Text;
                if (StartsWith(line, "BEGIN:"))
                {
                    depth++;
                    continue;
                }

                if (StartsWith(line, "END:"))
                {
                    if (depth == 0)
                    {
                        if (!Is(line, "END:" + kind))
                        {
                            Warnings.Add(new IcsWarning(_lines[i].Line, "Expected END:" + kind + "."));
                        }

                        return i;
                    }

                    depth--;
                    continue;
                }

                if (depth == 0 && props is not null)
                {
                    if (Prop.TryParse(line, _lines[i].Line, out var p))
                    {
                        props.Add(p);
                    }
                    else
                    {
                        Warnings.Add(new IcsWarning(_lines[i].Line, "Not a property: left out."));
                    }
                }
            }

            Warnings.Add(new IcsWarning(begin, "BEGIN:" + kind + " has no END:" + kind + "."));
            return i;
        }

        private void Event(int line, List<Prop> props)
        {
            Prop? start = null, end = null, duration = null;
            string? uid = null, summary = null;
            Prop? recurrenceId = null;
            List<string>? exdates = null, rdates = null;
            List<Prop>? exProps = null, rProps = null;
            foreach (var p in props)
            {
                switch (p.Name)
                {
                    case "UID": uid = p.Value.Trim(); break;
                    case "SUMMARY": summary = Unescape(p.Value); break;
                    case "DTSTART": start = p; break;
                    case "DTEND": end = p; break;
                    case "DURATION": duration = p; break;
                    case "RECURRENCE-ID": recurrenceId = p; break;
                    case "EXDATE": (exdates ??= new List<string>()).Add(p.Value); (exProps ??= new List<Prop>()).Add(p); break;
                    case "RDATE": (rdates ??= new List<string>()).Add(p.Value); (rProps ??= new List<Prop>()).Add(p); break;
                }
            }

            summary = string.IsNullOrEmpty(summary) ? "Untitled" : summary!;
            if (start is null)
            {
                Warnings.Add(new IcsWarning(line, "“" + summary + "” has no DTSTART: left out."));
                return;
            }

            // 0.7.0 part 3: one changed instance of a repeating event (RECURRENCE-ID): kept, for its series (Ics.AddTo with a SeriesSet).
            DateTime? instance = null;
            if (recurrenceId is { } rid)
            {
                if (!When(rid, out var at, out _, out _))
                {
                    Warnings.Add(new IcsWarning(line, "“" + summary + "”: RECURRENCE-ID “" + rid.Value + "” is not a date: left out."));
                    return;
                }

                instance = at;
            }

            if (!When(start.Value, out var from, out var allDay, out var zone))
            {
                Warnings.Add(new IcsWarning(start.Value.Line, "“" + summary + "”: DTSTART “" + start.Value.Value + "” is not a date: left out."));
                return;
            }

            DateTime to;
            if (end is not null)
            {
                if (!When(end.Value, out to, out _, out _))
                {
                    Warnings.Add(new IcsWarning(end.Value.Line, "“" + summary + "”: DTEND “" + end.Value.Value + "” is not a date: taken as the start."));
                    to = from;
                }
            }
            else if (duration is not null)
            {
                if (TryDuration(duration.Value.Value, out var span))
                {
                    to = from + span;
                }
                else
                {
                    Warnings.Add(new IcsWarning(duration.Value.Line, "“" + summary + "”: DURATION “" + duration.Value.Value + "” is not a duration: taken as none."));
                    to = from;
                }
            }
            else
            {
                to = allDay ? from.AddDays(1) : from;
            }

            if (to < from)
            {
                Warnings.Add(new IcsWarning(line, "“" + summary + "” ends before it starts: taken as no length."));
                to = from;
            }

            if (string.IsNullOrEmpty(uid))
            {
                uid = "nws-" + Hash(summary + "|" + from.Ticks.ToString()) + "@import";
                Warnings.Add(new IcsWarning(line, "“" + summary + "” has no UID: given " + uid + "."));
            }

            if (instance is not null)
            {
                // An instance shares its series' UID.
            }
            else if (_uids.TryGetValue(uid!, out var seen))
            {
                _uids[uid!] = seen + 1;
                Warnings.Add(new IcsWarning(line, "“" + summary + "” has the UID of an event before it: taken as " + uid + "#" + (seen + 1).ToString() + "."));
                uid = uid + "#" + (seen + 1).ToString();
            }
            else
            {
                _uids[uid!] = 1;
            }

            var ev = new IcsEvent(uid!, summary, from, to, allDay, line) { TimeZoneId = zone, RecurrenceId = instance };
            foreach (var p in props)
            {
                switch (p.Name)
                {
                    case "DESCRIPTION": ev.Description = Unescape(p.Value); break;
                    case "LOCATION": ev.Location = Unescape(p.Value); break;
                    case ResourceProperty: ev.Resource = Unescape(p.Value); break;
                    case "STATUS": ev.Status = Upper(p.Value.Trim()); break;
                    case "RRULE": ev.RecurrenceRule = LocalUntil(p.Value.Trim()); break;
                }
            }

            if (exdates is not null)
            {
                ev.ExceptionDates = exdates;
                ev.ExceptionTimes = Times(exProps!, summary);
            }

            if (rdates is not null)
            {
                ev.RecurrenceDates = rdates;
                ev.RecurrenceTimes = Times(rProps!, summary);
            }

            if (ev.RecurrenceRule is { } rrule)
            {
                if (!Scheduling.Recurrence.RecurrenceRule.TryParse(rrule, out _, out var said))
                {
                    // 0.9.2: an unsupported FREQ (HOURLY, MINUTELY, SECONDLY) as well as none: not read as daily.
                    Warnings.Add(new IcsWarning(line, "“" + summary + "”: RRULE “" + rrule + "” has no FREQ that is supported (daily, weekly, monthly or yearly): imported once."));
                }
                else
                {
                    foreach (var w in said)
                    {
                        Warnings.Add(new IcsWarning(line, "“" + summary + "”: RRULE: " + w));
                    }
                }
            }

            if (ev.Status == "CANCELLED" && options.SkipCancelled)
            {
                Warnings.Add(new IcsWarning(line, "“" + summary + "” is cancelled: left out."));
                return;
            }

            if (instance is not null)
            {
                Warnings.Add(new IcsWarning(line, "“" + summary + "” changes one instance of a repeating event (RECURRENCE-ID): kept for its series (Ics.AddTo with a SeriesSet), left out otherwise."));
                Changes.Add(ev);
                return;
            }

            if (ev.HasRecurrence)
            {
                Warnings.Add(new IcsWarning(line, "“" + summary + "” repeats: every time with a SeriesSet (Ics.AddTo with a SeriesSet), only its first time otherwise."));
            }

            Events.Add(ev);
        }

        // An RRULE's UNTIL in UTC ("...Z") on the schedule's wall clock, as the event's times are.
        private string LocalUntil(string rule)
        {
            var at = Upper(rule).IndexOf("UNTIL=", StringComparison.Ordinal);
            if (at < 0)
            {
                return rule;
            }

            var end = rule.IndexOf(';', at);
            var value = end < 0 ? rule.Substring(at + 6) : rule.Substring(at + 6, end - at - 6);
            if (!value.EndsWith("Z", StringComparison.OrdinalIgnoreCase) || Scheduling.Recurrence.RecurrenceRule.Parse("FREQ=DAILY;UNTIL=" + value).Until is not DateTime utc)
            {
                return rule;
            }

            var local = Scheduling.Recurrence.RecurrenceRule.Parse("FREQ=DAILY;UNTIL=" + value).WithEnd(null, FromUtc(utc)).ToString();
            var text = local.Substring(local.IndexOf("UNTIL=", StringComparison.Ordinal) + 6);
            return rule.Substring(0, at + 6) + text + (end < 0 ? "" : rule.Substring(end));
        }

        // EXDATE or RDATE values (each property may hold several, comma-separated), in the schedule's wall clock.
        private List<DateTime> Times(List<Prop> props, string summary)
        {
            var list = new List<DateTime>();
            foreach (var p in props)
            {
                foreach (var v in p.Value.Split(','))
                {
                    if (v.Trim().Length == 0)
                    {
                        continue;
                    }

                    if (When(p.With(v), out var t, out _, out _))
                    {
                        list.Add(t);
                    }
                    else
                    {
                        Warnings.Add(new IcsWarning(p.Line, "“" + summary + "”: " + p.Name + " “" + v + "” is not a date: left out."));
                    }
                }
            }

            return list;
        }

        // A DTSTART or DTEND: in the schedule's wall clock, whether it is a date, and its TZID.
        private bool When(Prop p, out DateTime t, out bool dateOnly, out string? zoneId)
        {
            zoneId = null;
            var value = p.Value.Trim();
            var comma = value.IndexOf(',');
            if (comma > 0)
            {
                value = value.Substring(0, comma);
            }

            if (!TryDate(value, out t, out dateOnly, out var utc))
            {
                return false;
            }

            dateOnly |= (p.Param("VALUE") is { } v && Upper(v) == "DATE");
            if (dateOnly)
            {
                t = t.Date;
                return true;
            }

            if (utc)
            {
                t = FromUtc(t);
                return true;
            }

            if (p.Param("TZID") is { Length: > 0 } tzid)
            {
                zoneId = tzid.TrimStart('/');
                if (Find(zoneId, p.Line) is { } zone)
                {
                    t = FromUtc(t - zone(t));
                }
            }

            return true;
        }

        // A UTC time on the schedule's wall clock.
        private DateTime FromUtc(DateTime utc) =>
            utc + (options.UtcOffset?.Invoke(utc) ?? TimeSpan.Zero);

        private Func<DateTime, TimeSpan>? Find(string id, int line)
        {
            if (_zones.TryGetValue(id, out var known))
            {
                return known;
            }

            Func<DateTime, TimeSpan>? zone = null;
            try
            {
                zone = options.FindZone?.Invoke(id);
            }
            catch (Exception)
            {
                zone = null;
            }

            if (zone is null && _vtimezones.TryGetValue(id, out var parts))
            {
                zone = FromVTimeZone(id, parts, line);
            }

            if (zone is null)
            {
                Warnings.Add(new IcsWarning(line, "Unknown time zone “" + id + "”: its times are taken as they are written."));
            }

            _zones[id] = zone;
            return zone;
        }

        // Keeps a VTIMEZONE's STANDARD and DAYLIGHT parts (each as its DTSTART, TZOFFSETTO and RRULE, as props named
        // "STANDARD:DTSTART" and so on), for a zone the system does not know.
        private int ReadZone(int i)
        {
            string? id = null;
            var parts = new List<Prop>();
            var kind = "";
            var begin = i;
            for (i++; i < _lines.Count; i++)
            {
                var line = _lines[i].Text;
                if (Is(line, "END:VTIMEZONE"))
                {
                    break;
                }

                if (Is(line, "BEGIN:STANDARD") || Is(line, "BEGIN:DAYLIGHT"))
                {
                    kind = Upper(line.Substring(6));
                    parts.Add(new Prop(kind, null, "", _lines[i].Line));
                    continue;
                }

                if (StartsWith(line, "END:"))
                {
                    kind = "";
                    continue;
                }

                if (Prop.TryParse(line, _lines[i].Line, out var p))
                {
                    if (kind.Length == 0 && p.Name == "TZID")
                    {
                        id = p.Value.Trim().TrimStart('/');
                    }
                    else if (kind.Length > 0)
                    {
                        parts.Add(new Prop(kind + ":" + p.Name, null, p.Value, p.Line));
                    }
                }
            }

            if (id is not null)
            {
                _vtimezones[id] = parts;
            }
            else
            {
                Warnings.Add(new IcsWarning(_lines[begin].Line, "A VTIMEZONE without a TZID: left out."));
            }

            return i;
        }

        // A zone from the file's VTIMEZONE: the last STANDARD and DAYLIGHT parts, a yearly rule between them. Worked out here,
        // not as a custom TimeZoneInfo: a browser build of .NET may not make those.
        private Func<DateTime, TimeSpan>? FromVTimeZone(string id, List<Prop> parts, int line)
        {
            (string? Start, string? Offset, string? Rule) std = default, day = default;
            var current = "";
            (string? Start, string? Offset, string? Rule) part = default;
            for (var i = 0; i <= parts.Count; i++)
            {
                if (i == parts.Count || parts[i].Value.Length == 0 && (parts[i].Name == "STANDARD" || parts[i].Name == "DAYLIGHT"))
                {
                    if (current == "STANDARD" && part.Offset is not null && string.CompareOrdinal(part.Start ?? "", std.Start ?? "") >= 0)
                    {
                        std = part;
                    }
                    else if (current == "DAYLIGHT" && part.Offset is not null && string.CompareOrdinal(part.Start ?? "", day.Start ?? "") >= 0)
                    {
                        day = part;
                    }

                    if (i < parts.Count)
                    {
                        current = parts[i].Name;
                        part = default;
                    }

                    continue;
                }

                var name = parts[i].Name;
                var colon = name.IndexOf(':');
                switch (name.Substring(colon + 1))
                {
                    case "DTSTART": part.Start = parts[i].Value.Trim(); break;
                    case "TZOFFSETTO": part.Offset = parts[i].Value.Trim(); break;
                    case "RRULE": part.Rule = parts[i].Value.Trim(); break;
                }
            }

            if (std.Offset is null && day.Offset is null || !TryOffset(std.Offset ?? day.Offset!, out var standard))
            {
                return null;
            }

            if (day.Offset is null || std.Offset is null || !TryOffset(day.Offset, out var daylight) || daylight == standard)
            {
                return new RuleZone(standard, standard, null, null).OffsetAtLocal;
            }

            if (Transition(day.Start, day.Rule) is { } on && Transition(std.Start, std.Rule) is { } off)
            {
                return new RuleZone(standard, daylight, on, off).OffsetAtLocal;
            }

            Warnings.Add(new IcsWarning(line, "The daylight saving rule of “" + id + "” was not understood: its standard offset is used all year."));
            return new RuleZone(standard, standard, null, null).OffsetAtLocal;
        }

        // "FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU" (or BYMONTHDAY=8,...,14;BYDAY=SU) at the DTSTART's time of day.
        private static Rule? Transition(string? start, string? rule)
        {
            if (start is null || rule is null || !TryDate(start, out var at, out _, out _))
            {
                return null;
            }

            int month = 0, week = 0, monthDay = 0;
            DayOfWeek? weekday = null;
            foreach (var part in rule.Split(';'))
            {
                var eq = part.IndexOf('=');
                if (eq < 0)
                {
                    continue;
                }

                var key = Upper(part.Substring(0, eq).Trim());
                var value = Upper(part.Substring(eq + 1).Trim());
                if (key == "FREQ" && value != "YEARLY")
                {
                    return null;
                }

                if (key == "BYMONTH")
                {
                    month = Int(value, 0, value.Length);
                }
                else if (key == "BYMONTHDAY")
                {
                    var comma = value.IndexOf(',');
                    monthDay = Int(value, 0, comma < 0 ? value.Length : comma);
                }
                else if (key == "BYDAY" && value.Length >= 2)
                {
                    weekday = Day(value.Substring(value.Length - 2));
                    var n = value.Substring(0, value.Length - 2).TrimStart('+');
                    week = n.Length == 0 ? 0 : n == "-1" ? 5 : Int(n, 0, n.Length);
                }
            }

            if (month is < 1 or > 12)
            {
                return null;
            }

            var time = at.TimeOfDay;
            if (weekday is { } d)
            {
                if (week == 0 && monthDay > 0)
                {
                    week = (monthDay - 1) / 7 + 1;
                }

                return week is >= 1 and <= 5 ? new Rule(month, week, d, 0, time) : null;
            }

            return monthDay is >= 1 and <= 31 ? new Rule(month, 0, DayOfWeek.Sunday, monthDay, time) : null;
        }

        private static DayOfWeek? Day(string two) => two switch
        {
            "SU" => DayOfWeek.Sunday,
            "MO" => DayOfWeek.Monday,
            "TU" => DayOfWeek.Tuesday,
            "WE" => DayOfWeek.Wednesday,
            "TH" => DayOfWeek.Thursday,
            "FR" => DayOfWeek.Friday,
            "SA" => DayOfWeek.Saturday,
            _ => null,
        };

        // "+0100", "-0530", "+013000".
        private static bool TryOffset(string s, out TimeSpan offset)
        {
            offset = TimeSpan.Zero;
            s = s.Trim();
            if (s.Length is not (5 or 7) || (s[0] != '+' && s[0] != '-'))
            {
                return false;
            }

            var h = Int(s, 1, 3);
            var m = Int(s, 3, 5);
            var sec = s.Length == 7 ? Int(s, 5, 7) : 0;
            if (h < 0 || m < 0 || sec < 0)
            {
                return false;
            }

            offset = new TimeSpan(h, m, sec);
            if (s[0] == '-')
            {
                offset = -offset;
            }

            return true;
        }
    }

    // "20270315", "20270315T090000", "20270315T090000Z" (dashes and colons, as some writers add them, are skipped).
    internal static bool TryDate(string value, out DateTime t, out bool dateOnly, out bool utc)
    {
        t = default;
        dateOnly = false;
        utc = false;
        var s = value.Trim().Replace("-", "").Replace(":", "");
        if (s.Length > 0 && (s[s.Length - 1] == 'Z' || s[s.Length - 1] == 'z'))
        {
            utc = true;
            s = s.Substring(0, s.Length - 1);
        }

        if (s.Length == 8)
        {
            dateOnly = !utc;
        }
        else if (s.Length is not (13 or 15) || (s[8] != 'T' && s[8] != 't'))
        {
            return false;
        }

        int y = Int(s, 0, 4), mo = Int(s, 4, 6), d = Int(s, 6, 8);
        int h = 0, mi = 0, sec = 0;
        if (s.Length > 8)
        {
            h = Int(s, 9, 11);
            mi = Int(s, 11, 13);
            sec = s.Length == 15 ? Int(s, 13, 15) : 0;
        }

        if (y < 1 || mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo) || h is < 0 or > 23 || mi is < 0 or > 59 || sec is < 0 or > 60)
        {
            return false;
        }

        t = new DateTime(y, mo, d, h, mi, Math.Min(sec, 59));
        return true;
    }

    // "PT1H30M", "P2D", "P1W", "-PT15M", "P1DT12H".
    internal static bool TryDuration(string value, out TimeSpan span)
    {
        span = TimeSpan.Zero;
        var s = Upper(value.Trim());
        var i = 0;
        var negative = false;
        if (i < s.Length && (s[i] == '+' || s[i] == '-'))
        {
            negative = s[i] == '-';
            i++;
        }

        if (i >= s.Length || s[i] != 'P')
        {
            return false;
        }

        i++;
        var time = false;
        var any = false;
        while (i < s.Length)
        {
            if (s[i] == 'T')
            {
                time = true;
                i++;
                continue;
            }

            var digits = i;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9')
            {
                i++;
            }

            if (i == digits || i >= s.Length)
            {
                return false;
            }

            var n = Int(s, digits, i);
            if (n < 0)
            {
                return false;
            }

            switch (s[i])
            {
                case 'W' when !time: span += TimeSpan.FromDays(7.0 * n); break;
                case 'D' when !time: span += TimeSpan.FromDays(n); break;
                case 'H' when time: span += TimeSpan.FromHours(n); break;
                case 'M' when time: span += TimeSpan.FromMinutes(n); break;
                case 'S' when time: span += TimeSpan.FromSeconds(n); break;
                default: return false;
            }

            any = true;
            i++;
        }

        if (negative)
        {
            span = -span;
        }

        return any;
    }

    // TEXT values: \\ \; \, and \n (or \N).
    internal static string Unescape(string value)
    {
        if (value.IndexOf('\\') < 0)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '\\' && i + 1 < value.Length)
            {
                var n = value[++i];
                sb.Append(n is 'n' or 'N' ? '\n' : n);
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    // Digits in [from, to) as a number, or -1.
    private static int Int(string s, int from, int to)
    {
        if (to <= from || to > s.Length || to - from > 9)
        {
            return -1;
        }

        var v = 0;
        for (var i = from; i < to; i++)
        {
            var c = s[i];
            if (c < '0' || c > '9')
            {
                return -1;
            }

            v = v * 10 + (c - '0');
        }

        return v;
    }

    private static bool StartsWith(string line, string what)
    {
        if (line.Length < what.Length)
        {
            return false;
        }

        for (var i = 0; i < what.Length; i++)
        {
            if (Up(line[i]) != what[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool Is(string line, string what) => line.Trim() is var t && t.Length == what.Length && StartsWith(t, what);

    private static char Up(char c) => c is >= 'a' and <= 'z' ? (char)(c - 32) : c;

    // ASCII upper case: names, parameters and values of the format are ASCII (no culture tables in the download).
    private static string Upper(string s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] is >= 'a' and <= 'z')
            {
                var chars = s.ToCharArray();
                for (var k = i; k < chars.Length; k++)
                {
                    chars[k] = Up(chars[k]);
                }

                return new string(chars);
            }
        }

        return s;
    }

    // FNV-1a, as 8 hex digits: the same text always gives the same UID.
    private static string Hash(string text)
    {
        var h = 2166136261u;
        foreach (var c in text)
        {
            h = (h ^ c) * 16777619u;
        }

        const string hex = "0123456789abcdef";
        var chars = new char[8];
        for (var i = 7; i >= 0; i--)
        {
            chars[i] = hex[(int)(h & 15)];
            h >>= 4;
        }

        return new string(chars);
    }

    // A yearly change on a day of a month ("the last Sunday of March", or "the 1st") at a time of day.
    private readonly struct Rule(int month, int week, DayOfWeek day, int monthDay, TimeSpan time)
    {
        public DateTime In(int year)
        {
            var days = DateTime.DaysInMonth(year, month);
            if (week == 0)
            {
                return new DateTime(year, month, Math.Min(monthDay, days)) + time;
            }

            var first = new DateTime(year, month, 1);
            var date = first.AddDays(((int)day - (int)first.DayOfWeek + 7) % 7 + 7 * (week - 1));
            if (week == 5 || date.Month != month)
            {
                var last = new DateTime(year, month, days);
                date = last.AddDays(-(((int)last.DayOfWeek - (int)day + 7) % 7));
            }

            return date + time;
        }
    }

    // A VTIMEZONE: standard time, and daylight time between two yearly changes (either way round, for the south).
    private sealed class RuleZone(TimeSpan standard, TimeSpan daylight, Rule? on, Rule? off)
    {
        public TimeSpan OffsetAtLocal(DateTime local)
        {
            if (on is not { } start || off is not { } end || local.Year < 2 || local.Year > 9998)
            {
                return standard;
            }

            var from = start.In(local.Year);  // on the standard clock; a time in the skipped hour counts as daylight
            var to = end.In(local.Year);      // on the daylight clock; a time in the repeated hour counts as daylight
            var inDaylight = from < to ? local >= from && local < to : local >= from || local < to;
            return inDaylight ? daylight : standard;
        }
    }

    // One content line: NAME;PARAM=value;PARAM="quoted":value.
    private readonly struct Prop(string name, List<(string Key, string Value)>? parameters, string value, int line)
    {
        public string Name { get; } = name;

        public string Value { get; } = value;

        public int Line { get; } = line;

        public Prop With(string value) => new(Name, parameters, value, Line);

        public string? Param(string key)
        {
            if (parameters is null)
            {
                return null;
            }

            foreach (var (k, v) in parameters)
            {
                if (k == key)
                {
                    return v;
                }
            }

            return null;
        }

        public static bool TryParse(string line, int lineNo, out Prop prop)
        {
            prop = default;
            var i = 0;
            while (i < line.Length && line[i] != ';' && line[i] != ':')
            {
                i++;
            }

            if (i == 0 || i >= line.Length)
            {
                return false;
            }

            var name = Upper(line.Substring(0, i).Trim());
            List<(string, string)>? ps = null;
            while (i < line.Length && line[i] == ';')
            {
                var k0 = ++i;
                while (i < line.Length && line[i] != '=' && line[i] != ':' && line[i] != ';')
                {
                    i++;
                }

                var key = Upper(line.Substring(k0, i - k0).Trim());
                var value = "";
                if (i < line.Length && line[i] == '=')
                {
                    i++;
                    var sb = new StringBuilder();
                    var quoted = false;
                    while (i < line.Length && (quoted || (line[i] != ';' && line[i] != ':')))
                    {
                        if (line[i] == '"')
                        {
                            quoted = !quoted;
                        }
                        else
                        {
                            sb.Append(line[i]);
                        }

                        i++;
                    }

                    value = sb.ToString();
                }

                (ps ??= new List<(string, string)>()).Add((key, value));
            }

            if (i >= line.Length || line[i] != ':')
            {
                return false;
            }

            prop = new Prop(name, ps, line.Substring(i + 1), lineNo);
            return true;
        }
    }
}
