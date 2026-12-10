using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>Small helpers the demos share outside their snippets.</summary>
internal static class Kit
{
    /// <summary>The timeline's own status line: what the last action did, or why it was refused.</summary>
    public static Func<string> Status(TimelineModel m) => () => m.LastAction.Value;

    /// <summary>
    /// 0.9.1: English or Arabic (right to left) for a demo whose output is not the timeline itself (the minimap, the PNG,
    /// the print pages), so that it can be seen mirrored.
    /// </summary>
    public static DemoChoice Language(TimelineModel m, DemoProbe? probe = null) =>
        Choice("Language", [("English", false), ("العربية", true)], () => { _ = m.LocaleRevision.Value; return m.IsRtl; }, rtl =>
        {
            m.SetLocale(rtl ? Scheduling.Locales.TimelineLocales.Arabic : TimelineLocale.English);
            if (rtl) probe?.Mark("arabic");
        });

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

    /// <summary>
    /// A button that presses a key in the timeline as the keyboard does (the same command, so the same edit and the same
    /// undo), for a step that needs a key on a phone.
    /// </summary>
    public static DemoAction Key(TimelineModel m, string label, string key, bool shift = false) =>
        new(label, () => m.Command("key:" + key + ":" + (shift ? "s" : ""))) { Title = "The " + key + " key, for a finger" };

    /// <summary>A button that runs a touch action (<see cref="TouchActions"/>) on the selected event.</summary>
    public static DemoAction Touch(TimelineModel m, string label, TouchActions action) =>
        new(label, () => m.RunTouchAction(action)) { Enabled = () => m.Selected.Value is not null && !m.ReadOnly.Value, Title = "TimelineModel.RunTouchAction(TouchActions." + action + ")" };

    /// <summary>The touch actions of a long press (or right-click) as a small menu: one item per action that applies there.</summary>
    public static DemoPopup? ActionsMenu(TimelineModel m, Signal<ContextMenuArgs?> menu)
    {
        if (menu.Value is not { } a)
        {
            return null;
        }

        var items = new List<DemoControl>();
        // 0.7.0 part 3: the names in the timeline's language (TimelineLocale.ActionName).
        foreach (var action in new[]
        {
            TouchActions.Milestone, TouchActions.Paste, TouchActions.SelectSeveral, TouchActions.Rename, TouchActions.Edit, TouchActions.PinHere,
            TouchActions.Unpin, TouchActions.MoveWhole, TouchActions.Copy, TouchActions.Cut, TouchActions.Delete,
        })
        {
            var label = m.Locale.ActionName(action);
            if ((a.Actions & action) != 0)
            {
                items.Add(new DemoAction(label, () =>
                {
                    menu.Value = null;
                    m.RunTouchAction(action, a);
                }));
            }
        }

        var title = a.EventId is int id ? m.Schedule.Events[id].Name : m.Schedule.Resources[a.ResourceId].Name + ", " + m.Locale.ShortDay(m.Shown(a.Time)) + " " + m.Locale.Clock(m.Shown(a.Time));
        return new DemoPopup(title, a.ClientX, a.ClientY, items, () => menu.Value = null);
    }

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
