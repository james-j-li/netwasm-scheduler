using System.Diagnostics;
using System.Text;

namespace Scheduling.Timeline;

// 0.7.0: what a user may do to each event. The five flags (ScheduledEvent.Editable ... AllowOverlap, null falling back to the
// TimelineOptions default of the same name) are checked before CanEdit; overlap and the event's area (ConstrainTo) on the
// result, after the edit, which is undone when it breaks one. A bar shows what it cannot do: no handle on a locked edge, a
// lock mark and the not-allowed cursor when it cannot move.
//
// Pay for play: the checks are a RuleChecks, built only when an option default is false or the schedule's events get flags or
// an area (the engine tells IRulesWatcher.RulesInUse); until then the EditRules base answers that all is open.
public sealed partial class TimelineModel : IRulesWatcher
{
    internal EditRules _rules = new();

    // Set by Allowed for an edit from the timeline of an event with rules to check on the result; AfterEdit checks them.
    private bool _checkRules;

    internal static EditRules NewRules(TimelineModel model) => new RuleChecks(model);

    void IRulesWatcher.RulesInUse()
    {
        if (_rules is not RuleChecks)
        {
            _rules = new RuleChecks(this);
        }
    }

    /// <summary>
    /// 0.7.0: sets an event's edit flags (null in each: the <see cref="TimelineOptions"/> default of the same name). One undo;
    /// false while read-only or for an event that is not there.
    /// </summary>
    public bool SetEditFlags(int eventId, EventEditFlags flags)
    {
        if (!Live(eventId) || ReadOnly.Peek())
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        History.SetEditFlags(eventId, flags);
        AfterEdit(new[] { eventId }, F(TimelineText.RulesChanged, Schedule.Events[eventId].Name), sw, "edit", eventId);
        return true;
    }

    /// <summary>
    /// 0.7.0: where an event may be dropped or resized to (null: anywhere): a time window, resources, a calendar. Shown tinted
    /// while it is dragged; a drop outside is refused. One undo.
    /// </summary>
    public bool SetConstrainTo(int eventId, EventArea? area)
    {
        if (!Live(eventId) || ReadOnly.Peek())
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        History.SetConstrainTo(eventId, area);
        AfterEdit(new[] { eventId }, area is null ? F(TimelineText.MayGoAnywhere, Schedule.Events[eventId].Name) : F(TimelineText.MustStay, Schedule.Events[eventId].Name, _rules.AreaText(area)), sw, "edit", eventId);
        return true;
    }

    /// <summary>No rules: every bar open, every edit allowed. <see cref="RuleChecks"/> does the work.</summary>
    internal class EditRules
    {
        public virtual string Classes(ScheduledEvent e) => "";

        public virtual string? LockedOut(EditRequest request, ScheduledEvent e) => null;

        public virtual bool HasRules(ScheduledEvent e) => false;

        public virtual string? BrokenRule(int focus) => null;

        public virtual string AreaText(EventArea area) => "";

        public virtual void ShowArea(int id)
        {
        }
    }

    private sealed class RuleChecks(TimelineModel m) : EditRules
    {
        private TimelineOptions Options => m.Options;

        private Schedule Schedule => m.Schedule;

        private bool CanChange(ScheduledEvent e) => e.Editable ?? Options.Editable;

        private bool CanMoveInTime(ScheduledEvent e) => CanChange(e) && (e.StartEditable ?? Options.StartEditable);

        private bool CanChangeWork(ScheduledEvent e) => CanChange(e) && (e.DurationEditable ?? Options.DurationEditable);

        private bool CanChangeRow(ScheduledEvent e) => CanChange(e) && (e.ResourceEditable ?? Options.ResourceEditable);

        private bool MayOverlap(ScheduledEvent e) => e.AllowOverlap ?? Options.AllowOverlap;

        // Every default open: an event with no flag of its own and no area needs no class and no check (the common case, fast).
        private bool OpenByDefault => Options.Editable && Options.StartEditable && Options.DurationEditable && Options.ResourceEditable && Options.AllowOverlap;

        private bool Plain(ScheduledEvent e) =>
            e.Editable is null && e.StartEditable is null && e.DurationEditable is null && e.ResourceEditable is null && e.AllowOverlap is null && e.ConstrainTo is null;

        /// <summary>The bar's classes for its rules: locked, lock-x (not in time), lock-y (not to another row), lock-s and lock-e (no handle on that edge), area.</summary>
        public override string Classes(ScheduledEvent e)
        {
            if (OpenByDefault && Plain(e))
            {
                return "";
            }

            if (!CanChange(e))
            {
                return " locked lock-x lock-y lock-s lock-e";
            }

            var time = CanMoveInTime(e);
            var work = CanChangeWork(e);
            return (time ? "" : " lock-x") + (CanChangeRow(e) ? "" : " lock-y") + (time && work ? "" : " lock-s") + (work ? "" : " lock-e")
                + (e.ConstrainTo is null ? "" : " area");
        }

        // Why the flags refuse this edit, or null.
        public override string? LockedOut(EditRequest request, ScheduledEvent e)
        {
            if (OpenByDefault && Plain(e))
            {
                return null;
            }

            if (!CanChange(e))
            {
                return m.F(TimelineText.IsLocked, e.Name);
            }

            switch (request.Kind)
            {
                case EditKind.Move when request.Start != e.Start && !CanMoveInTime(e):
                    return m.F(TimelineText.CannotMoveInTime, e.Name);
                case EditKind.Move when request.ResourceId != e.ResourceId && !CanChangeRow(e):
                    return m.F(TimelineText.StaysOn, e.Name, Schedule.Resources[e.ResourceId].Name);
                case EditKind.Resize when !CanChangeWork(e):
                    return m.F(TimelineText.WorkFixed, e.Name);
                case EditKind.ResizeStart when !CanMoveInTime(e) || !CanChangeWork(e):
                    return m.F(TimelineText.StartFixed, e.Name);
                default:
                    return null;
            }
        }

        // Whether an edit of it needs the check on the result: it may not overlap (or the default says none may), or it has an area.
        public override bool HasRules(ScheduledEvent e) => !Options.AllowOverlap || e.AllowOverlap == false || e.ConstrainTo is not null || OverlapLimitsExist();

        // Whether any event refuses overlap: then a drop of any other onto it is checked as well. Counted once per schedule revision.
        private bool OverlapLimitsExist()
        {
            if (_noOverlapRevision != Schedule.Revision)
            {
                _noOverlapRevision = Schedule.Revision;
                _anyNoOverlap = false;
                foreach (var e in Schedule.Events)
                {
                    if (!e.IsRemoved && e.AllowOverlap == false)
                    {
                        _anyNoOverlap = true;
                        break;
                    }
                }
            }

            return _anyNoOverlap;
        }

        private long _noOverlapRevision = -1;
        private bool _anyNoOverlap;
        private readonly List<ScheduledEvent> _ruleHits = new();

        // After an edit from the timeline: the first rule the moved events break, or null.
        public override string? BrokenRule(int focus)
        {
            if (!m.Live(focus))
            {
                return null;
            }

            if (Broken(Schedule.Events[focus]) is { } why)
            {
                return why;
            }

            if (m._multi.Peek() is { } multi && multi.Contains(focus))
            {
                foreach (var id in multi)
                {
                    if (id != focus && m.Live(id) && Broken(Schedule.Events[id]) is { } other)
                    {
                        return other;
                    }
                }
            }

            return null;
        }

        private string? Broken(ScheduledEvent e)
        {
            if (e.ConstrainTo is { } area && !area.Allows(e.Start, e.End, e.ResourceId))
            {
                return m.F(TimelineText.MustStay, e.Name, AreaText(area));
            }

            if (e.IsMilestone)
            {
                return null;
            }

            // Over another event on its row: refused when either of them allows no overlap.
            _ruleHits.Clear();
            Schedule.EventsInWindow(e.ResourceId, e.Start, e.End, _ruleHits);
            foreach (var o in _ruleHits)
            {
                if (o.Id != e.Id && !o.IsMilestone && o.Start < e.End && e.Start < o.End && (!MayOverlap(e) || !MayOverlap(o)))
                {
                    return m.F(TimelineText.WouldOverlap, e.Name, o.Name);
                }
            }

            return null;
        }

        public override string AreaText(EventArea area)
        {
            var text = "";
            if (area.From is { } from)
            {
                text = m.F(TimelineText.AreaAfter, m.When(from));
            }

            if (area.To is { } to)
            {
                text += (text.Length == 0 ? "" : ", ") + m.F(TimelineText.AreaBefore, m.When(to));
            }

            if (area.ResourceIds is { Count: > 0 } ids)
            {
                for (var i = 0; i < ids.Count; i++)
                {
                    var on = (uint)ids[i] < (uint)Schedule.Resources.Count ? Schedule.Resources[ids[i]].Name : "?";
                    text += i == 0 ? (text.Length == 0 ? "" : ", ") + m.F(TimelineText.AreaOn, on) : m.F(TimelineText.AreaOr, on);
                }
            }

            if (area.Calendar is not null)
            {
                text += (text.Length == 0 ? "" : ", ") + m.T(TimelineText.AreaWorkingHours);
            }

            return text;
        }

        /// <summary>
        /// "area:id" from timeline.mjs as a drag of a bar with an area starts: the allowed parts of the rendered window, as few
        /// rectangles as rows and working stretches allow ("x,y,w,h;..." in body pixels), for it to tint (the rest is dimmed).
        /// </summary>
        public override void ShowArea(int id)
        {
            if (!m.Live(id) || Schedule.Events[id].ConstrainTo is not { } area)
            {
                return;
            }

            var w = m.Rendered.Peek();
            var x0 = w.X0;
            var x1 = w.X1;
            if (area.From is { } from)
            {
                x0 = Math.Max(x0, m.X(from));
            }

            if (area.To is { } to)
            {
                x1 = Math.Min(x1, m.X(to));
            }

            // Spans of time: the window, cut to the calendar's working stretches when it has one; then runs of allowed rows next
            // to each other. One rectangle for each span and run.
            var text = new StringBuilder();
            if (x1 > x0)
            {
                if (area.Calendar is { } calendar)
                {
                    for (var day = m.TimeAt(x0).Date; day < m.TimeAt(x1); day = day.AddDays(1))
                    {
                        foreach (var h in calendar.HoursOf(day))
                        {
                            AreaSpan(text, area, Math.Max(x0, m.X(day + h.Start)), Math.Min(x1, m.X(day + h.End)));
                        }
                    }
                }
                else
                {
                    AreaSpan(text, area, x0, x1);
                }
            }

            TimelineJs.AreaShow(text.ToString(), F(w.X0), F(w.X1), m._rowTop[m._viewRes.Length]);
        }

        private void AreaSpan(StringBuilder text, EventArea area, double a, double b)
        {
            if (b <= a)
            {
                return;
            }

            var start = area.ResourceIds is null ? 0 : -1;
            for (var v = 0; v <= m._viewRes.Length; v++)
            {
                var ok = v < m._viewRes.Length && (area.ResourceIds is null || (m._viewRes[v] >= 0 && area.AllowsResource(m._viewRes[v])));
                if (ok && start < 0)
                {
                    start = v;
                }
                else if (!ok && start >= 0)
                {
                    text.Append(text.Length == 0 ? "" : ";").Append(TimeText.Int(F(a))).Append(',').Append(TimeText.Int(m._rowTop[start])).Append(',')
                        .Append(TimeText.Int(F(b) - F(a))).Append(',').Append(TimeText.Int(m._rowTop[v] - m._rowTop[start]));
                    start = -1;
                }
            }
        }
    }
}
