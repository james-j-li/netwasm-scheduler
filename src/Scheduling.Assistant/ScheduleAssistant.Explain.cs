using Scheduling.Timeline;

namespace Scheduling.Assistant;

public sealed partial class ScheduleAssistant
{
    /// <summary>
    /// Why an event sits where it does: what holds its start (a pin, the link that drives it, its date rule, the project start,
    /// a wait for working time), how its work spans the calendar, its slack, what it holds up, its deadline and its conflicts,
    /// as facts with a sentence each.
    /// </summary>
    public Explanation Explain(int eventId)
    {
        if (!Live(eventId))
        {
            return new Explanation { EventId = eventId, Summary = F(AssistantText.NoSuchEvent, TimeText.Int(eventId)) };
        }

        EnsureCritical();
        var e = Schedule.Events[eventId];
        var cal = Schedule.CalendarOf(e);
        var facts = new List<ExplainFact>
        {
            new(FactKind.When, F(AssistantText.ExplainWhen, e.Name, When(e.Start), When(e.End)), time: e.Start),
        };

        if (e.PercentDone > 0)
        {
            facts.Add(new ExplainFact(FactKind.Progress, F(AssistantText.ExplainProgress, TimeText.Int((int)Math.Round(e.PercentDone * 100)))));
        }

        var held = false;
        if (e.PinnedStart is DateTime pin)
        {
            facts.Add(new ExplainFact(FactKind.Pinned, F(AssistantText.ExplainPinned, When(pin)), time: pin));
            held = true;
        }

        // The link that decides the start: the predecessor whose requirement is the latest and reaches the event.
        int? driver = null;
        DateTime driverRaw = default;
        var driverText = "";
        var latest = DateTime.MinValue;
        foreach (var d in Schedule.PredecessorsOf(eventId))
        {
            var p = Schedule.Events[d.From];
            var startSide = d.Type is DependencyType.FinishToStart or DependencyType.StartToStart;
            var anchor = d.Type is DependencyType.FinishToStart or DependencyType.FinishToFinish ? p.End : p.Start;
            var t = d.Lag >= TimeSpan.Zero ? cal.AddWork(anchor, d.Lag) : cal.SubtractWork(anchor, -d.Lag);
            // As a start: an end-side link asks for the start that ends the work then.
            var asStart = startSide ? t : cal.SubtractWork(t, e.Work);
            var reaches = startSide ? cal.NextWorkingInstant(t) >= e.Start - TimeSpan.FromMinutes(1) : t >= e.End - TimeSpan.FromMinutes(1);
            if (reaches && asStart > latest)
            {
                latest = asStart;
                driver = d.From;
                driverRaw = t;
                var type = Locale[d.Type switch
                {
                    DependencyType.StartToStart => TimelineText.StartToStart,
                    DependencyType.FinishToFinish => TimelineText.FinishToFinish,
                    DependencyType.StartToFinish => TimelineText.StartToFinish,
                    _ => TimelineText.FinishToStart,
                }];
                driverText = d.Lag == TimeSpan.Zero ? type : type + ", " + (d.Lag > TimeSpan.Zero ? "+" : "−") + Len(d.Lag);
            }
        }

        if (driver is int dr && !held)
        {
            facts.Add(new ExplainFact(FactKind.WaitsFor, F(AssistantText.ExplainWaits, Schedule.Events[dr].Name, driverText), dr, driverRaw));
            held = true;
            if (driverRaw < e.Start - TimeSpan.FromMinutes(1) && cal.NextWorkingInstant(driverRaw) >= e.Start - TimeSpan.FromMinutes(1))
            {
                facts.Add(new ExplainFact(FactKind.CalendarGap, F(AssistantText.ExplainCalendar, ResourceName(e.ResourceId), When(e.Start)), time: e.Start));
            }
        }

        if (e.Constraint == ConstraintType.StartNoEarlierThan && e.ConstraintDate is DateTime nb)
        {
            facts.Add(new ExplainFact(FactKind.NotBefore, F(AssistantText.ExplainNotBefore, When(nb)), time: nb));
            if (!held && nb < e.Start - TimeSpan.FromMinutes(1) && cal.NextWorkingInstant(nb) >= e.Start - TimeSpan.FromMinutes(1))
            {
                facts.Add(new ExplainFact(FactKind.CalendarGap, F(AssistantText.ExplainCalendar, ResourceName(e.ResourceId), When(e.Start)), time: e.Start));
            }

            held = true;
        }
        else if (e.Constraint is not (ConstraintType.AsSoonAsPossible or ConstraintType.StartNoEarlierThan))
        {
            facts.Add(new ExplainFact(FactKind.DateRule, F(AssistantText.ExplainRule, RuleText(e), ""), time: e.ConstraintDate));
            held = true;
        }

        if (!held)
        {
            var first = cal.NextWorkingInstant(Schedule.ProjectStart);
            facts.Add(new ExplainFact(FactKind.ProjectStart, W(AssistantText.ExplainProjectStart), time: Schedule.ProjectStart));
            if (Schedule.ProjectStart < first - TimeSpan.FromMinutes(1) && first >= e.Start - TimeSpan.FromMinutes(1))
            {
                facts.Add(new ExplainFact(FactKind.CalendarGap, F(AssistantText.ExplainCalendar, ResourceName(e.ResourceId), When(e.Start)), time: e.Start));
            }
        }

        if (!e.IsMilestone && e.End - e.Start > e.Duration + TimeSpan.FromMinutes(1))
        {
            facts.Add(new ExplainFact(FactKind.Span, F(AssistantText.ExplainSpan, Len(e.Duration), Len(e.End - e.Start))));
        }

        facts.Add(e.Critical
            ? new ExplainFact(FactKind.Critical, W(AssistantText.ExplainCritical))
            : new ExplainFact(FactKind.Slack, F(AssistantText.ExplainSlack, Len(e.Slack))));

        var blocks = Schedule.SuccessorsOf(eventId).Select(d => d.To).Where(Live).Distinct().ToArray();
        if (blocks.Length > 0)
        {
            facts.Add(new ExplainFact(FactKind.Blocks, F(AssistantText.ExplainBlocks, Words.List(blocks.Select(b => "“" + Schedule.Events[b].Name + "”"), 3)), blocks[0]));
        }

        if (e.Deadline is DateTime dl)
        {
            facts.Add(new ExplainFact(FactKind.Deadline, e.MissesDeadline
                ? F(AssistantText.ExplainDeadlineMissed, When(dl), Len(e.End - dl))
                : F(AssistantText.ExplainDeadlineMet, When(dl)), time: dl));
        }

        var conflicts = Conflicts().Conflicts.Where(c => c.EventIds.Contains(eventId)).ToArray();
        foreach (var c in conflicts)
        {
            facts.Add(new ExplainFact(FactKind.Conflict, F(AssistantText.ExplainConflict, c.Reason), c.EventIds.FirstOrDefault(i => i != eventId)));
        }

        var stop = Locale[TimelineText.FullStop];
        var result = new Explanation
        {
            EventId = eventId,
            Facts = facts,
            DrivenBy = driver,
            Slack = e.Slack,
            Critical = e.Critical,
            Blocks = blocks,
            Conflicts = conflicts,
            Status = StatusOf(e, Now),
            EventIds = new[] { eventId }.Concat(driver is int x ? new[] { x } : Array.Empty<int>()).Concat(blocks).ToArray(),
            ResourceIds = new[] { e.ResourceId },
        };
        result.Summary = facts.Count > 1 && facts[1].Kind != FactKind.Progress ? facts[0].Sentence + stop + " " + facts[1].Sentence + stop
            : facts[0].Sentence + stop;
        return result;
    }
}
