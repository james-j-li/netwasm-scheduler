using System.Text;
using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.6 part 2: conflict prompts (TimelineOptions.OnConflict and its fixes).</summary>
internal static class ConflictDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("conflict-prompts", DemoCatalog.Rules, "Conflict prompts",
            "With OnConflict set, an edit that breaks a rule asks the host first: it says what happened and offers fixes in plain words (remove the constraint, pin it, drop the link, level, cancel); the edit and the fix are one undo.",
            ConflictPrompts,
            new DemoStep("Stretch Foundations into Tuesday: Frame misses its date; pick a fix", (m, p) => p.Count("Constraint") > 0) { Touch = "Tap Foundations and drag its right handle into Tuesday: Frame misses its date; pick a fix" },
            new DemoStep("Link Inspect to Foundations: it would close a loop; drop the old link", (m, p) => p.Count("Loop") > 0) { Touch = "Tap Inspect and drag its end dot onto Foundations: it would close a loop; drop the old link" },
            new DemoStep("Drag Hoist test onto Lift roof: they overlap; level the Crane", (m, p) => p.Count("Overlap") > 0) { Touch = "Hold Hoist test and drag it onto Lift roof: they overlap; level the Crane" }),
    ];

    private static DemoInstance ConflictPrompts(DemoContext ctx)
    {
        var asked = new Signal<ConflictArgs?>(null);
        // <snippet conflict-prompts>
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        var crew = schedule.AddResource("Crew");
        var crane = schedule.AddResource("Crane");
        var foundations = schedule.AddEvent("Foundations", crew.Id, TimeSpan.FromHours(9));
        var frame = schedule.AddEvent("Frame", crew.Id, TimeSpan.FromHours(6));
        schedule.SetConstraint(frame.Id, ConstraintType.MustStartOn, ctx.Now.AddDays(1));   // Tuesday 08:00
        var roof = schedule.AddEvent("Lift roof", crane.Id, TimeSpan.FromHours(6));
        var inspect = schedule.AddEvent("Inspect", crew.Id, TimeSpan.FromHours(6));
        schedule.AddEvent("Hoist test", crane.Id, TimeSpan.FromHours(7));
        schedule.AddDependency(foundations.Id, frame.Id);
        schedule.AddDependency(frame.Id, roof.Id);
        schedule.AddDependency(roof.Id, inspect.Id);
        schedule.ScheduleAll();
        var timeline = ctx.Model(schedule, new TimelineOptions
        {
            ColourOf = e => e.Id + 1,
            DependencyMode = DependencyMode.All,
            // The host's own dialog: args.Message, and a button per fix (fix.Label, fix.Consequence, fix.Apply()).
            OnConflict = args => asked.Value = args,
        });
        // </snippet>
        _ = inspect;
        timeline.SetScale(10);
        var p = ctx.Probe;
        return new DemoInstance(schedule, timeline)
        {
            Notes = Kit.Status(timeline),
            Log = () =>
            {
                var a = asked.Value;
                _ = timeline.Revision.Value;
                if (a is null)
                {
                    return "No conflict open. Undo takes an edit and its fix back in one step.";
                }

                var text = new StringBuilder(a.Kind.ToString()).Append(": ").Append(a.Message).Append('\n');
                foreach (var f in a.Fixes)
                {
                    text.Append("  ").Append(f.Label).Append(" - ").Append(f.Consequence).Append('\n');
                }

                return text.ToString();
            },
            Controls = [.. Kit.UndoRedo(timeline)],
            Popup = () => asked.Value is { } a ? Prompt(a, asked, p) : null,
        };
    }

    /// <summary>The demo's small chooser: the message as its title, a button per fix (its consequence as the tooltip).</summary>
    private static DemoPopup Prompt(ConflictArgs a, Signal<ConflictArgs?> asked, DemoProbe p)
    {
        var items = new List<DemoControl>();
        foreach (var f in a.Fixes)
        {
            items.Add(new DemoAction(f.Label, () =>
            {
                asked.Value = null;
                f.Apply();
                p.Mark(a.Kind.ToString());
            }) { Title = f.Consequence });
        }

        return new DemoPopup(a.Message, a.ClientX, a.ClientY, items, () => asked.Value = null);
    }
}
