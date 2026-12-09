using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Export;

/// <summary>0.7.0 part 2: how <see cref="TimelineExport.EventsCsv"/> and <see cref="TimelineExport.RowsCsv"/> write.</summary>
public sealed class CsvOptions
{
    /// <summary>The field separator: ',' (the default) or ';' (what a spreadsheet in a comma-decimal locale expects), or '\t'.</summary>
    public char Separator { get; init; } = ',';

    /// <summary>Start with a UTF-8 byte order mark, so that Excel reads the accents right. Default true.</summary>
    public bool Bom { get; init; } = true;

    /// <summary>
    /// Put an apostrophe before a text field that starts with =, +, - or @, so that a spreadsheet does not run it as a formula.
    /// Default true. Numbers and dates are never changed.
    /// </summary>
    public bool GuardFormulas { get; init; } = true;

    /// <summary>Only events that overlap [From, To) (<see cref="TimelineExport.EventsCsv"/>); null for no limit on that side.</summary>
    public DateTime? From { get; init; }

    /// <summary>See <see cref="From"/>.</summary>
    public DateTime? To { get; init; }

    /// <summary>More columns for <see cref="TimelineExport.EventsCsv"/>, after the standard ones: a header and a value.</summary>
    public IReadOnlyList<(string Header, Func<ScheduledEvent, string> Value)>? EventColumns { get; init; }

    /// <summary>The group header rows in <see cref="TimelineExport.RowsCsv"/> (the group's name in the first column). Default true.</summary>
    public bool GroupRows { get; init; } = true;
}

public static partial class TimelineExport
{
    /// <summary>The media type of CSV.</summary>
    public const string CsvMediaType = "text/csv;charset=utf-8";

    /// <summary>
    /// The events as CSV, in the order the timeline shows them (row by row as sorted, filtered and grouped, then by start):
    /// Resource, Event, Start, End, Work (h), Done (%), Id (the outside id when there is one, else the event's id), then
    /// <see cref="CsvOptions.EventColumns"/>. Times are "2027-03-15 08:00" whatever the locale; numbers use a full stop.
    /// Events the event filter hides are left out. Fields are quoted as RFC 4180 asks, and lines end in CRLF.
    /// </summary>
    public static string EventsCsv(TimelineModel timeline, CsvOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new CsvOptions();
        var csv = new CsvWriter(options);
        var l = timeline.Locale;
        csv.Text(l[TimelineText.Resource]).Text(l[TimelineText.CsvEvent]).Text(l[TimelineText.CsvStart]).Text(l[TimelineText.CsvEnd])
            .Text(l[TimelineText.CsvWork]).Text(l[TimelineText.CsvDone]).Text("Id");
        foreach (var (header, _) in options.EventColumns ?? [])
        {
            csv.Text(header);
        }

        csv.End();
        var schedule = timeline.Schedule;
        var filter = timeline.EventFilter.Peek();
        var hide = timeline.FilterMode.Peek() == FilterMode.Hide;
        var from = options.From ?? DateTime.MinValue;
        var to = options.To ?? DateTime.MaxValue;
        var events = new List<ScheduledEvent>();
        for (var row = 0; row < timeline.RowCount; row++)
        {
            if (timeline.ResourceOfRow(row) is not int resource)
            {
                continue;
            }

            events.Clear();
            foreach (var e in schedule.EventsOn(resource))
            {
                if (!e.IsRemoved && (filter is null || !hide || filter(e)) && e.Start < to && (e.End > from || (e.End == e.Start && e.Start >= from)))
                {
                    events.Add(e);
                }
            }

            events.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Id.CompareTo(b.Id));
            var name = schedule.Resources[resource].Name;
            foreach (var e in events)
            {
                csv.Text(name).Text(e.Name).Raw(Stamp(schedule.ToDisplay(e.Start))).Raw(Stamp(schedule.ToDisplay(e.End)))
                    .Raw(TimeText.Num(e.Work.TotalHours, 2)).Raw(TimeText.Num(e.PercentDone * 100, 1))
                    .Text(schedule.EventKeys?.KeyOf(e.Id) ?? TimeText.Int(e.Id));
                foreach (var (_, value) in options.EventColumns ?? [])
                {
                    csv.Text(value(e) ?? "");
                }

                csv.End();
            }
        }

        return csv.ToString();
    }

    /// <summary>
    /// The grid as it is shown: a header of the column titles, then one line per row in the order shown (sorted, filtered,
    /// grouped, folded), with each column's value (a Load column gives its percentage). A group header row has the group's
    /// name in the first column (<see cref="CsvOptions.GroupRows"/>); a row in a tree is indented by two spaces a level.
    /// </summary>
    public static string RowsCsv(TimelineModel timeline, CsvOptions? options = null)
    {
        if (timeline is null)
        {
            throw new ArgumentNullException(nameof(timeline));
        }

        options ??= new CsvOptions();
        var csv = new CsvWriter(options);
        var columns = timeline.Columns;
        foreach (var c in columns)
        {
            csv.Text(c.Header == "Resource" ? timeline.Locale[TimelineText.Resource] : c.Header.Length > 0 ? c.Header : c.Id);
        }

        csv.End();
        var schedule = timeline.Schedule;
        for (var row = 0; row < timeline.RowCount; row++)
        {
            if (timeline.ResourceOfRow(row) is not int id)
            {
                if (options.GroupRows && timeline.GroupOfRow(row) is { } group)
                {
                    csv.Text(group);
                    for (var i = 1; i < columns.Count; i++)
                    {
                        csv.Raw("");
                    }

                    csv.End();
                }

                continue;
            }

            var resource = schedule.Resources[id];
            for (var i = 0; i < columns.Count; i++)
            {
                var c = columns[i];
                switch (c.Kind)
                {
                    case ColumnKind.Name:
                        csv.Text(new string(' ', 2 * timeline.LevelOfRow(row)) + (c.Value?.Invoke(resource) ?? resource.Name));
                        break;
                    case ColumnKind.Load:
                        csv.Raw(TimeText.Num(timeline.LoadIn(id).Ratio * 100, 0));
                        break;
                    case ColumnKind.Number:
                        csv.Number(c.Value?.Invoke(resource) ?? "");
                        break;
                    default:
                        csv.Text(c.Value?.Invoke(resource) ?? "");
                        break;
                }
            }

            csv.End();
        }

        return csv.ToString();
    }

    // "2027-03-15 08:00": ISO 8601 with a space, which spreadsheets read as a date and time in any locale.
    internal static string Stamp(DateTime t) => TimeText.Iso(t) + " " + TimeText.Clock(t);

    /// <summary>Fields into lines: quoted when they hold the separator, a quote, a line break or spaces at either end.</summary>
    private sealed class CsvWriter(CsvOptions options)
    {
        private readonly StringBuilder _sb = new(options.Bom ? "\uFEFF" : "");
        private bool _first = true;

        public CsvWriter Text(string value)
        {
            if (options.GuardFormulas && value.Length > 0 && value[0] is '=' or '+' or '-' or '@')
            {
                value = "'" + value;
            }

            return Raw(value);
        }

        // A number a column gives as text: kept as it is if it reads as one, else guarded as text.
        public CsvWriter Number(string value) => TimeText.TryNum(value, out _) ? Raw(value) : Text(value);

        public CsvWriter Raw(string value)
        {
            if (!_first)
            {
                _sb.Append(options.Separator);
            }

            _first = false;
            var quote = value.Length > 0 && (value[0] == ' ' || value[value.Length - 1] == ' ');
            for (var i = 0; i < value.Length && !quote; i++)
            {
                var c = value[i];
                quote = c == options.Separator || c is '"' or '\n' or '\r';
            }

            if (!quote)
            {
                _sb.Append(value);
                return this;
            }

            _sb.Append('"');
            foreach (var c in value)
            {
                _sb.Append(c);
                if (c == '"')
                {
                    _sb.Append('"');
                }
            }

            _sb.Append('"');
            return this;
        }

        public void End()
        {
            _sb.Append("\r\n");
            _first = true;
        }

        public override string ToString() => _sb.ToString();
    }
}
