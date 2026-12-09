using System.Globalization;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// Time ranges: named stretches of time behind the bars, across every row or inside one resource's row.
public sealed partial class TimelineModel
{
    private readonly Signal<int> _hiddenTones = new(0);
    private Dictionary<string, RangeBand> _bands = new(), _nextBands = new();
    private Dictionary<string, RangeBand> _labels = new(), _nextLabels = new();
    private IReadOnlyList<TimeRange>? _indexedRanges;
    private readonly Dictionary<int, List<TimeRange>> _rangesByResource = new();
    private readonly List<TimeRange> _globalRanges = new();

    /// <summary>
    /// The time ranges drawn behind the bars (see <see cref="TimeRange"/>). Change them with
    /// <see cref="AddRange"/>, <see cref="RemoveRange"/> and <see cref="SetRanges"/> (or set a new list).
    /// They are shown, not scheduled, and not undoable.
    /// </summary>
    public Signal<IReadOnlyList<TimeRange>> Ranges { get; } = new(Array.Empty<TimeRange>());

    /// <summary>Whether time ranges are drawn at all (true by default).</summary>
    public Signal<bool> ShowRanges { get; } = new(true);

    /// <summary>Adds a range, or replaces the one with the same <see cref="TimeRange.Id"/>.</summary>
    public void AddRange(TimeRange range)
    {
        var list = new List<TimeRange>(Ranges.Peek().Count + 1);
        var replaced = false;
        foreach (var r in Ranges.Peek())
        {
            if (r.Id == range.Id)
            {
                list.Add(range);
                replaced = true;
            }
            else
            {
                list.Add(r);
            }
        }

        if (!replaced)
        {
            list.Add(range);
        }

        Ranges.Value = list;
    }

    /// <summary>Takes away the range with this id. Returns whether there was one.</summary>
    public bool RemoveRange(string id)
    {
        var list = new List<TimeRange>();
        foreach (var r in Ranges.Peek())
        {
            if (r.Id != id)
            {
                list.Add(r);
            }
        }

        if (list.Count == Ranges.Peek().Count)
        {
            return false;
        }

        Ranges.Value = list;
        return true;
    }

    /// <summary>Replaces every range.</summary>
    public void SetRanges(IEnumerable<TimeRange> ranges) => Ranges.Value = new List<TimeRange>(ranges);

    /// <summary>Whether ranges of this tone are drawn (all are, by default).</summary>
    public bool IsToneVisible(RangeTone tone) => (_hiddenTones.Value & (1 << (int)tone)) == 0;

    /// <summary>Shows or hides the ranges of one tone.</summary>
    public void SetToneVisible(RangeTone tone, bool visible)
    {
        var mask = visible ? _hiddenTones.Peek() & ~(1 << (int)tone) : _hiddenTones.Peek() | (1 << (int)tone);
        if (mask != _hiddenTones.Peek())
        {
            _hiddenTones.Value = mask;
        }
    }

    private void IndexRanges(IReadOnlyList<TimeRange> ranges)
    {
        if (ReferenceEquals(ranges, _indexedRanges))
        {
            return;
        }

        _indexedRanges = ranges;
        _rangesByResource.Clear();
        _globalRanges.Clear();
        foreach (var r in ranges)
        {
            if (r.ResourceId is int resource)
            {
                if (!_rangesByResource.TryGetValue(resource, out var list))
                {
                    _rangesByResource[resource] = list = new List<TimeRange>();
                }

                list.Add(r);
            }
            else
            {
                _globalRanges.Add(r);
            }
        }
    }

    private static string ToneClass(RangeTone tone) => tone switch
    {
        RangeTone.Accent => " tone-accent",
        RangeTone.Warning => " tone-warning",
        RangeTone.Danger => " tone-danger",
        _ => " tone-neutral",
    };

    // The global ranges on screen, while Bands sorts them (parallel arrays: no new generic types). Kind: 0 a range,
    // 1 a calendar's day off (a holiday, a shutdown), 2 a calendar's day worked out of the week.
    private TimeRange?[] _onScreen = new TimeRange?[8];
    private int[] _onScreenX = new int[8], _onScreenWidth = new int[8], _onScreenKind = new int[8];

    /// <summary>
    /// Touched by <see cref="RefreshCalendars"/>: the calendars' exceptions (holidays, shutdowns, worked days) are drawn
    /// again.
    /// </summary>
    public Signal<int> CalendarRevision { get; } = new(0);

    // A calendar exception as a range to draw, made once each (a few: a list, not a dictionary of a new type).
    private readonly List<TimeRange> _exceptionRanges = new();
    private readonly List<CalendarException> _exceptionsSeen = new();

    private TimeRange ExceptionRange(CalendarException x)
    {
        var at = _exceptionsSeen.IndexOf(x);
        if (at >= 0)
        {
            return _exceptionRanges[at];
        }

        var r = new TimeRange("cal" + TimeText.Int(_exceptionRanges.Count), x.Name, x.First, x.End);
        _exceptionsSeen.Add(x);
        _exceptionRanges.Add(r);
        return r;
    }

    /// <summary>Whether a calendar's days off and worked days are drawn: while a day is 6 px or wider, as the weekend shading.</summary>
    private bool ExceptionsDrawn => 24 * _pph >= 6;

    private void Place(ref int count, TimeRange r, int x, int width, int kind, bool sort)
    {
        if (count == _onScreenX.Length)
        {
            Array.Resize(ref _onScreenX, count * 2);
            Array.Resize(ref _onScreenWidth, count * 2);
            Array.Resize(ref _onScreen, count * 2);
            Array.Resize(ref _onScreenKind, count * 2);
        }

        // In x order (by hand: a generic sort over a new type costs download size), as they come.
        var at = count++;
        while (sort && at > 0 && _onScreenX[at - 1] > x)
        {
            _onScreenX[at] = _onScreenX[at - 1];
            _onScreenWidth[at] = _onScreenWidth[at - 1];
            _onScreen[at] = _onScreen[at - 1];
            _onScreenKind[at] = _onScreenKind[at - 1];
            at--;
        }

        (_onScreenX[at], _onScreenWidth[at], _onScreen[at], _onScreenKind[at]) = (x, width, r, kind);
    }

    /// <summary>
    /// The ranges across every row that touch the rendered window, as bands in body pixels (a deadline: a
    /// line), the same instance while nothing about one changed.
    /// </summary>
    public IReadOnlyList<RangeBand> GlobalRanges() => Bands(label: false);

    /// <summary>The names of the ranges across every row, for pills hanging from the header.</summary>
    public IReadOnlyList<RangeBand> RangeLabels() => Bands(label: true);

    private IReadOnlyList<RangeBand> Bands(bool label)
    {
        var w = Rendered.Value;
        var ranges = Ranges.Value;
        var show = ShowRanges.Value;
        _ = _hiddenTones.Value;
        var (cache, next) = label ? (_labels, _nextLabels) : (_bands, _nextBands);
        // 0.7.0: with no groups the first row has bars, so the names go into the header's top band, not under it.
        var inHead = label && GroupBy.Value is null && ParentOf.Value is null ? " in-head" : "";
        _ = CalendarRevision.Value;
        var result = new List<RangeBand>();
        var count = 0;
        if (show)
        {
            IndexRanges(ranges);
            foreach (var r in _globalRanges)
            {
                if (!IsToneVisible(r.Tone))
                {
                    continue;
                }

                var x = F(X(r.Start));
                var width = r.IsDeadline ? 0 : Math.Max(1, F(X(r.End)) - x);
                if (x + width < w.X0 - 200 || x > w.X1)
                {
                    continue;
                }

                Place(ref count, r, x, width, 0, label);
            }
        }

        // The schedule's calendar: its days off hatched finely across every row, its worked days cleared of the
        // weekend's shading (a row on its own calendar covers both with its own).
        if (ExceptionsDrawn)
        {
            foreach (var ex in Schedule.Calendar.Exceptions)
            {
                var x = F(X(ex.First));
                var width = Math.Max(1, F(X(ex.End)) - x);
                if (x + width < w.X0 - 200 || x > w.X1)
                {
                    continue;
                }

                Place(ref count, ExceptionRange(ex), x, width, ex.IsWorking ? 2 : 1, label);
            }
        }

        {
            // The pills under the header must not cover each other: left to right, a pill that would start
            // before the one before it ends (with a little gap) becomes a dot, its name in its tooltip.
            var lastEnd = int.MinValue;
            for (var i = 0; i < count; i++)
            {
                var (r, x, width, kind) = (_onScreen[i]!, _onScreenX[i], _onScreenWidth[i], _onScreenKind[i]);
                _onScreen[i] = null;
                var dot = false;
                if (label)
                {
                    dot = x < lastEnd + 4;
                    var pill = dot ? 10 : Math.Min(256, 14 + r.Name.Length * 6 + (r.IsDeadline ? 2 : 0));
                    lastEnd = Math.Max(lastEnd, x + pill);
                }

                var classes = kind != 0
                    ? (label ? "tl-range-label" + (dot ? " dot" : "") + (kind == 1 ? " holiday" : " worked") : kind == 1 ? "tl-holiday" : "tl-worked") + ToneClass(kind == 1 ? RangeTone.Neutral : RangeTone.Accent)
                    : (label ? (r.IsDeadline ? "tl-range-label deadline" : "tl-range-label") + (dot ? " dot" : "") : r.IsDeadline ? "tl-deadline" : "tl-range") + ToneClass(r.Tone);
                classes += inHead;
                var key = string.Concat(r.Id, "|", TimeText.Int(x), "|", TimeText.Int(width), "|", classes, "|", r.Name);
                if (!cache.TryGetValue(key, out var band))
                {
                    band = new RangeBand(key, r, x, width, classes);
                }

                next[key] = band;
                result.Add(band);
            }
        }

        cache.Clear();
        if (label)
        {
            (_labels, _nextLabels) = (next, cache);
        }
        else
        {
            (_bands, _nextBands) = (next, cache);
        }

        return result;
    }

    /// <summary>
    /// The ranges of one resource that touch the rendered window, x in body pixels, drawn inside its row; and, for a
    /// resource on its own calendar, that calendar's days off (finely hatched) and worked days.
    /// </summary>
    public IReadOnlyList<RangeBand> RangesIn(Row row)
    {
        var w = Rendered.Value;
        var ranges = Ranges.Value;
        var show = ShowRanges.Value;
        _ = _hiddenTones.Value;
        _ = CalendarRevision.Value;
        var calendar = row.Kind == RowKind.Resource ? Schedule.Resources[row.Index].Calendar : null;
        var exceptions = calendar is { Exceptions.Count: > 0 } && ExceptionsDrawn ? calendar.Exceptions : null;
        List<TimeRange>? own = null;
        if (show && ranges.Count > 0)
        {
            IndexRanges(ranges);
            _rangesByResource.TryGetValue(row.Index, out own);
        }

        if (own is null && exceptions is null)
        {
            row.Ranges.Clear();
            return Array.Empty<RangeBand>();
        }

        var result = new List<RangeBand>();
        if (exceptions is not null)
        {
            foreach (var ex in exceptions)
            {
                var x = F(X(ex.First));
                var width = Math.Max(2, F(X(ex.End)) - x);
                if (x + width < w.X0 || x > w.X1)
                {
                    continue;
                }

                AddRowBand(row, result, ExceptionRange(ex), x, width, ex.IsWorking ? "tl-row-worked tone-accent" : "tl-row-holiday tone-neutral");
            }
        }

        foreach (var r in own ?? (IEnumerable<TimeRange>)Array.Empty<TimeRange>())
        {
            if (!IsToneVisible(r.Tone))
            {
                continue;
            }

            var x = F(X(r.Start));
            var width = Math.Max(2, F(X(r.End)) - x);
            if (x + width < w.X0 || x > w.X1)
            {
                continue;
            }

            AddRowBand(row, result, r, x, width, "tl-row-range" + ToneClass(r.Tone));
        }

        (row.Ranges, row.NextRanges) = (row.NextRanges, row.Ranges);
        row.NextRanges.Clear();
        return result;
    }

    private static void AddRowBand(Row row, List<RangeBand> result, TimeRange r, int x, int width, string classes)
    {
        var key = string.Concat(r.Id, "|", TimeText.Int(x), "|", TimeText.Int(width), "|", classes, "|", r.Name);
        if (!row.Ranges.TryGetValue(key, out var band))
        {
            band = new RangeBand(key, r, x, width, classes);
        }

        row.NextRanges[key] = band;
        result.Add(band);
    }

    /// <summary>
    /// After a calendar's exceptions or hours changed (<see cref="WorkCalendar.AddException"/>,
    /// <see cref="WorkCalendar.RemoveException"/>): reschedules everything and draws the days off and worked days again.
    /// Not an undo step: calendars are the host's settings, like ranges.
    /// </summary>
    public void RefreshCalendars()
    {
        BeginEdit();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Schedule.ScheduleAll();
        CalendarRevision.Value = CalendarRevision.Peek() + 1;
        var all = new List<int>(Schedule.EventCount);
        foreach (var e in Schedule.Events)
        {
            if (!e.IsRemoved)
            {
                all.Add(e.Id);
            }
        }

        AfterEdit(all, "Calendars changed, rescheduled", sw, "level");
    }
}
