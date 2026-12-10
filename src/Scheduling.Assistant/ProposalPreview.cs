using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>
/// 0.9.0: a proposal drawn as ghosts over a timeline or a calendar (<c>timeline.Preview(proposal)</c>): a dashed box where each
/// event would go (dotted for the knock-on changes), a faint outline where it is now and a line between on the same row, and
/// the first change scrolled into view. One preview at a time; an edit of the schedule by anyone clears it. <see cref="Accept"/>
/// applies it as one undo step, <see cref="Reject"/> drops it.
/// </summary>
public sealed class ProposalPreview
{
    private readonly TimelineModel? _timeline;
    private readonly CalendarModel? _calendar;
    private readonly Schedule _schedule;
    private readonly Signal<int> _open = new(1);
    private bool _accepting;

    private ProposalPreview(Proposal proposal, TimelineModel? timeline, CalendarModel? calendar)
    {
        Proposal = proposal;
        _timeline = timeline;
        _calendar = calendar;
        _schedule = proposal.Owner.Schedule;
    }

    /// <summary>The preview on screen, or null.</summary>
    public static ProposalPreview? Current { get; private set; }

    /// <summary>Rises whenever a preview opens or closes (for a host's buttons).</summary>
    public static Signal<int> Changed { get; } = new(0);

    public Proposal Proposal { get; }

    /// <summary>Still on screen (not accepted, rejected or cleared).</summary>
    public bool IsOpen => _open.Value > 0;

    internal static ProposalPreview Show(Proposal proposal, TimelineModel? timeline, CalendarModel? calendar)
    {
        Current?.Close();
        var p = new ProposalPreview(proposal, timeline, calendar);
        Current = p;
        p._schedule.Changed += p.OnChanged;
        if (!proposal.Refused)
        {
            _ = new Effect(p.Draw);
            p.Reveal();
        }

        Changed.Value = Changed.Peek() + 1;
        proposal.Owner.Options.OnProposalPreview?.Invoke(new ProposalArgs(proposal, false));
        return p;
    }

    /// <summary>Applies the proposal (one undo step) and clears the preview. False when it was refused or is closed.</summary>
    public bool Accept(bool touch = false)
    {
        if (!IsOpen)
        {
            return false;
        }

        _accepting = true;
        try
        {
            var done = Proposal.Owner.Accept(Proposal, touch);
            Close();
            return done;
        }
        finally
        {
            _accepting = false;
        }
    }

    /// <summary>Drops the proposal and clears the preview.</summary>
    public void Reject(bool touch = false)
    {
        if (!IsOpen)
        {
            return;
        }

        Close();
        Proposal.Owner.Reject(Proposal, touch);
    }

    internal void Close()
    {
        if (_open.Peek() == 0)
        {
            return;
        }

        _schedule.Changed -= OnChanged;
        _open.Value = 0;
        if (Current == this)
        {
            Current = null;
        }

        Changed.Value = Changed.Peek() + 1;
    }

    // Any edit made while it shows (by a person, by code, an undo) clears it: it no longer says what it would do.
    private void OnChanged(ChangeSet set)
    {
        if (!_accepting && !set.IsLoad)
        {
            Close();
            Proposal.Owner.Options.OnProposalRejected?.Invoke(new ProposalArgs(Proposal, false));
        }
    }

    private void Draw()
    {
        if (_open.Value == 0)
        {
            Clear();
            return;
        }

        if (_timeline is { } m)
        {
            _ = m.Scale.Value;
            _ = m.Layout.Value;
            _ = m.Revision.Value;
            _ = m.RowList.Value;
            // 0.9.1: only the ghosts in the rendered window (the screen and a chunk around it, as the bars), so a proposal of
            // hundreds of events draws a few dozen; a scroll into new chunks draws the ones there.
            AssistantJs.Draw("[data-tl=\"" + TimeText.Int(m.InstanceKey) + "\"]", ".tl-body", TimelineBoxes(m, m.Rendered.Value), false);
        }
        else if (_calendar is { } c)
        {
            var layout = c.Layout.Value;
            AssistantJs.Draw("[data-cal=\"" + c.InstanceKey + "\"]", ".cal-events", CalendarBoxes(c, layout), true);
        }
    }

    private void Clear()
    {
        if (_timeline is { } m)
        {
            AssistantJs.Draw("[data-tl=\"" + TimeText.Int(m.InstanceKey) + "\"]", ".tl-body", "", false);
        }
        else if (_calendar is { } c)
        {
            AssistantJs.Draw("[data-cal=\"" + c.InstanceKey + "\"]", ".cal-events", "", true);
        }
    }

    private void Reveal()
    {
        var first = Proposal.Changes.FirstOrDefault();
        if (first is null)
        {
            return;
        }

        var t = (first.After ?? first.Before)!.Value.Start;
        if (_timeline is { } m)
        {
            m.GoTo(t);
        }
        else if (_calendar is { } c && c.VisibleRange is var (from, to) && _schedule.ToDisplay(t) is var shown && (shown < from || shown >= to))
        {
            c.GoTo(shown.Date);
        }
    }

    private static void Box(StringBuilder b, double x, double y, double w, double h, string classes, string text = "")
    {
        b.Append(TimeText.Num(x, 1)).Append('\u001f').Append(TimeText.Num(y, 1)).Append('\u001f').Append(TimeText.Num(w, 1)).Append('\u001f')
            .Append(TimeText.Num(h, 1)).Append('\u001f').Append(classes).Append('\u001f').Append(text.Replace('\n', ' ')).Append('\n');
    }

    // The ghosts on the timeline: in body pixels, from the axis (X) and the rows (RowTop). With a window (the timeline's
    // rendered rows and x range), only those in it; without one (not on screen yet), all.
    internal string TimelineBoxes(TimelineModel m, RenderWindow window = default)
    {
        var b = new StringBuilder();
        var d = m.Metrics;
        var all = window.RowEnd <= window.RowStart || window.X1 <= window.X0;
        bool In(int resourceId, double x0, double x1) =>
            all || (m.RowOf(resourceId) is var row && row >= window.RowStart && row < window.RowEnd && x1 >= window.X0 && x0 <= window.X1);
        foreach (var c in Proposal.Changes)
        {
            var cls = c.KnockOn ? "asst-ghost knock" : "asst-ghost";
            if (c.After is { } a && m.RowTop(a.ResourceId) is var top and >= 0)
            {
                var x = m.X(a.Start);
                var w = m.X(a.End) - x;
                var left = c.Before is { } bw && bw.ResourceId == a.ResourceId ? Math.Min(x, m.X(bw.Start)) : x;
                var right = c.Before is { } be && be.ResourceId == a.ResourceId ? Math.Max(x + Math.Max(6, w), m.X(be.End)) : x + Math.Max(6, w);
                if (!In(a.ResourceId, left - d.Bar, right + d.Bar))
                {
                    continue;
                }

                var y = top + d.Padding;
                if (a.End == a.Start)
                {
                    Box(b, x - d.Bar * 0.35, y + d.Bar * 0.15, d.Bar * 0.7, d.Bar * 0.7, cls + " ms");
                }
                else
                {
                    Box(b, x, y, Math.Max(6, w), d.Bar, cls, c.KnockOn ? "" : c.Name);
                }

                if (c.Before is { } was && was.ResourceId == a.ResourceId && was.Start != a.Start && !c.KnockOn)
                {
                    var x0 = m.X(was.Start);
                    var w0 = Math.Max(6, m.X(was.End) - x0);
                    Box(b, x0, y, w0, d.Bar, "asst-was");
                    var from = was.Start < a.Start ? x0 + w0 : x0;
                    var to = was.Start < a.Start ? x : x + Math.Max(6, w);
                    if (Math.Abs(to - from) > 10)
                    {
                        Box(b, Math.Min(from, to), y + d.Bar / 2.0, Math.Abs(to - from), 0, was.Start < a.Start ? "asst-link" : "asst-link back");
                    }
                }
            }
            else if (c.After is null && c.Before is { } gone && m.RowTop(gone.ResourceId) is var top0 and >= 0)
            {
                var x = m.X(gone.Start);
                if (!In(gone.ResourceId, x, Math.Max(x + 6, m.X(gone.End))))
                {
                    continue;
                }

                Box(b, x, top0 + d.Padding, Math.Max(6, m.X(gone.End) - x), d.Bar, "asst-ghost gone", c.Name);
            }
        }

        return b.ToString();
    }

    // The ghosts on the calendar's time grid (week, day, days): a block a day the event would cover.
    internal string CalendarBoxes(CalendarModel c, CalendarLayoutResult layout)
    {
        if (layout.Axis is not { } axis || layout.Columns.Count == 0)
        {
            return "";
        }

        var b = new StringBuilder();
        var px = Math.Max(20, c.Options.HourHeight) / 60.0;
        var colW = layout.ColumnWidth;
        foreach (var ch in Proposal.Changes)
        {
            var state = ch.After ?? ch.Before;
            if (state is not { } s)
            {
                continue;
            }

            var cls = ch.After is null ? "asst-ghost cal gone" : ch.KnockOn ? "asst-ghost cal knock" : "asst-ghost cal";
            var end = s.End > s.Start ? s.End : s.Start.AddMinutes(30);
            for (var col = 0; col < layout.Columns.Count; col++)
            {
                if (layout.ColumnResources.Length > col && layout.ColumnResources[col] != s.ResourceId)
                {
                    continue;
                }

                if (end <= axis.StartOf(col) || s.Start >= axis.EndOf(col))
                {
                    continue;
                }

                var y0 = Math.Max(0, axis.AxisOf(col, s.Start)) * px;
                var y1 = Math.Min(axis.Minutes, axis.AxisOf(col, end)) * px;
                Box(b, col * colW + 2, y0, colW - 6, Math.Max(18, y1 - y0 - 1), cls, ch.KnockOn ? "" : ch.Name);
            }
        }

        return b.ToString();
    }
}

/// <summary>0.9.0: <c>Preview(proposal)</c> on a timeline or a calendar.</summary>
public static class ProposalPreviews
{
    /// <summary>Draws the proposal over the timeline's bars (clearing any other preview) and scrolls its first change into view.</summary>
    public static ProposalPreview Preview(this TimelineModel timeline, Proposal proposal) => ProposalPreview.Show(proposal, timeline, null);

    /// <summary>Draws the proposal over the calendar's time grid (week, day and days views) and goes to its first change's date.</summary>
    public static ProposalPreview Preview(this CalendarModel calendar, Proposal proposal) => ProposalPreview.Show(proposal, null, calendar);
}
