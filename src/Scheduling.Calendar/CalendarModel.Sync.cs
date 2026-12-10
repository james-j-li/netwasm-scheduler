using Scheduling.Timeline;

namespace Scheduling.Calendar;

/// <summary>0.8.0 part 2: which way <see cref="CalendarModel.Sync"/> keeps a calendar and a timeline in step.</summary>
public sealed class CalendarSync
{
    /// <summary>The calendar shows the dates at the middle of the timeline as it scrolls and zooms (true by default).</summary>
    public bool CalendarFollows { get; init; } = true;

    /// <summary>The timeline scrolls to the dates the calendar goes to (true by default).</summary>
    public bool TimelineFollows { get; init; } = true;
}

// 0.8.0 part 2: a calendar and a timeline in step. One rule holds both ways: the time at the middle of the timeline is in the
// dates the calendar shows. When the timeline scrolls or zooms past them, the calendar goes to the dates that hold its middle;
// when the calendar goes to dates the middle is not in, the timeline scrolls (at once, so no time in between is reported) to
// put their middle there. Either move keeps the rule, so the other side has nothing to do: no loop, and a flag besides for a
// report that comes back while a move is being made.
public sealed partial class CalendarModel
{
    /// <summary>
    /// Keeps <paramref name="timeline"/> (on the page beside this calendar; it may share this calendar's model or not) and this
    /// calendar showing the same dates, each way as <paramref name="options"/> says. Dispose the result to stop.
    /// </summary>
    public IDisposable Sync(TimelineModel timeline, CalendarSync? options = null) =>
        new SyncLink(this, timeline ?? throw new ArgumentNullException(nameof(timeline)), options ?? new CalendarSync());

    private sealed class SyncLink : IDisposable
    {
        private readonly CalendarModel _calendar;
        private readonly TimelineModel _timeline;
        private readonly CalendarSync _options;
        private bool _moving;
        private bool _placed;

        public SyncLink(CalendarModel calendar, TimelineModel timeline, CalendarSync options)
        {
            (_calendar, _timeline, _options) = (calendar, timeline, options);
            timeline.Scrolled += TimelineMoved;
            calendar.RangeChanged += CalendarMoved;
            if (timeline.CentreTime is not null)
            {
                Place();
            }
        }

        // The first report of a timeline on screen: the calendar's dates win when the timeline follows, else the timeline's.
        private void Place()
        {
            _placed = true;
            if (_options.TimelineFollows)
            {
                CalendarMoved(null);
            }
            else
            {
                TimelineMoved();
            }
        }

        private void TimelineMoved()
        {
            if (!_placed)
            {
                // Not before the timeline has a width (a first report can come while it is hidden).
                if (_timeline.CentreTime is not null)
                {
                    Place();
                }

                return;
            }

            if (_moving || !_options.CalendarFollows || _timeline.CentreTime is not DateTime centre)
            {
                return;
            }

            var day = _calendar.Shown(centre).Date;
            var (start, end) = _calendar.PeekRange();
            if (day >= start && day < end)
            {
                return;
            }

            _moving = true;
            try
            {
                _calendar.GoTo(day);
            }
            finally
            {
                _moving = false;
            }
        }

        private void CalendarMoved(CalendarRangeArgs? _)
        {
            if (_moving || !_options.TimelineFollows || _timeline.CentreTime is not DateTime centre)
            {
                return;
            }

            var (start, end) = _calendar.PeekRange();
            var day = _calendar.Shown(centre).Date;
            if (day >= start && day < end)
            {
                return;
            }

            _moving = true;
            try
            {
                _timeline.CentreOn(_calendar.Back(start + (end - start) / 2));
            }
            finally
            {
                _moving = false;
            }
        }

        public void Dispose()
        {
            _timeline.Scrolled -= TimelineMoved;
            _calendar.RangeChanged -= CalendarMoved;
        }
    }

    // The dates shown, read without tracking (a sync runs inside other updates); the month's own days in the month view (not
    // the other months' days around them).
    internal (DateTime Start, DateTime End) PeekRange()
    {
        if (View.Peek() == CalendarViewKind.Month)
        {
            var first = new DateTime(Date.Peek().Year, Date.Peek().Month, 1);
            return (first, first.AddMonths(1));
        }

        // Before the first report (a timeline can report its size first), the range the date and view give.
        return _reported.Item1 == default ? VisibleRange : (_reported.Item1, _reported.Item2);
    }
}
