using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Small helpers the demos share outside their snippets.</summary>
internal static class Kit
{
    /// <summary>The timeline's own status line: what the last action did, or why it was refused.</summary>
    public static Func<string> Status(TimelineModel m) => () => m.LastAction.Value;

    /// <summary>A choice between named values.</summary>
    public static DemoChoice Choice<T>(string label, (string Name, T Value)[] options, Func<T> get, Action<T> set)
    {
        var names = new string[options.Length];
        for (var i = 0; i < options.Length; i++)
        {
            names[i] = options[i].Name;
        }

        return new DemoChoice(
            label,
            names,
            () =>
            {
                var v = get();
                foreach (var o in options)
                {
                    if (EqualityComparer<T>.Default.Equals(o.Value, v))
                    {
                        return o.Name;
                    }
                }

                return "";
            },
            name =>
            {
                foreach (var o in options)
                {
                    if (o.Name == name)
                    {
                        set(o.Value);
                    }
                }
            });
    }

    /// <summary>Undo and Redo buttons, enabled when there is something to do.</summary>
    public static DemoControl[] UndoRedo(TimelineModel m) =>
    [
        new DemoAction("Undo", m.Undo) { Enabled = () => { _ = m.Revision.Value; return m.History.CanUndo; }, Title = "Ctrl+Z" },
        new DemoAction("Redo", m.Redo) { Enabled = () => { _ = m.Revision.Value; return m.History.CanRedo; }, Title = "Ctrl+Shift+Z or Ctrl+Y" },
    ];

    /// <summary>"Tue 10:00".</summary>
    public static string When(DateTime t) => TimeText.Day3(t) + " " + TimeText.Clock(t);

    /// <summary>The id of the live event called <paramref name="name"/>, or -1.</summary>
    public static int IdOf(Schedule s, string name)
    {
        foreach (var e in s.Events)
        {
            if (!e.IsRemoved && e.Name == name)
            {
                return e.Id;
            }
        }

        return -1;
    }

    /// <summary>How many live milestones there are.</summary>
    public static int Milestones(Schedule s)
    {
        var n = 0;
        foreach (var e in s.Events)
        {
            n += !e.IsRemoved && e.IsMilestone ? 1 : 0;
        }

        return n;
    }

    /// <summary>How many dependencies of <paramref name="type"/> the schedule has.</summary>
    public static int Links(Schedule s, DependencyType type)
    {
        var n = 0;
        foreach (var e in s.Events)
        {
            foreach (var d in s.SuccessorsOf(e.Id))
            {
                if (d.Type == type)
                {
                    n++;
                }
            }
        }

        return n;
    }

    /// <summary>Hours as "6 h" or "1.5 h".</summary>
    public static string Hours(TimeSpan t) => TimeText.Num(t.TotalHours, 2) + " h";
}
