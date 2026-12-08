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
        var zoom = ZoomIndex.Value;
        _ = _hiddenTones.Value;
        var (cache, next) = label ? (_labels, _nextLabels) : (_bands, _nextBands);
        var result = new List<RangeBand>();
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

                var classes = (label ? (r.IsDeadline ? "tl-range-label deadline" : "tl-range-label") : r.IsDeadline ? "tl-deadline" : "tl-range") + ToneClass(r.Tone);
                var key = string.Concat(r.Id, "|", x.ToString(CultureInfo.InvariantCulture), "|", width.ToString(CultureInfo.InvariantCulture), "|", classes, "|", r.Name, "|", zoom.ToString(CultureInfo.InvariantCulture));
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

    /// <summary>The ranges of one resource that touch the rendered window, x in body pixels, drawn inside its row.</summary>
    public IReadOnlyList<RangeBand> RangesIn(Row row)
    {
        var w = Rendered.Value;
        var ranges = Ranges.Value;
        var show = ShowRanges.Value;
        var zoom = ZoomIndex.Value;
        _ = _hiddenTones.Value;
        if (!show || ranges.Count == 0)
        {
            row.Ranges.Clear();
            return Array.Empty<RangeBand>();
        }

        IndexRanges(ranges);
        if (!_rangesByResource.TryGetValue(row.Index, out var own))
        {
            row.Ranges.Clear();
            return Array.Empty<RangeBand>();
        }

        var result = new List<RangeBand>(own.Count);
        foreach (var r in own)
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

            var classes = "tl-row-range" + ToneClass(r.Tone);
            var key = string.Concat(r.Id, "|", x.ToString(CultureInfo.InvariantCulture), "|", width.ToString(CultureInfo.InvariantCulture), "|", classes, "|", r.Name, "|", zoom.ToString(CultureInfo.InvariantCulture));
            if (!row.Ranges.TryGetValue(key, out var band))
            {
                band = new RangeBand(key, r, x, width, classes);
            }

            row.NextRanges[key] = band;
            result.Add(band);
        }

        (row.Ranges, row.NextRanges) = (row.NextRanges, row.Ranges);
        row.NextRanges.Clear();
        return result;
    }
}
