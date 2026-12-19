using System.Diagnostics;
using System.Globalization;
using System.Text;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// Editing dependencies: the link handle and the keyboard route (L, then Enter), selecting a drawn line,
// deleting it, and the host's hook for its lag.
public sealed partial class TimelineModel
{
    // The links drawn by the last render of each path, for hit-testing a click on a line.
    private readonly List<(int From, int To)> _drawnMain = new();
    private readonly List<(int From, int To)> _drawnSelected = new();

    /// <summary>
    /// The selected dependency line (From waits ... To waits for From), or null: a click near a drawn line
    /// selects it, Delete or Backspace removes it, Enter (or a double-click) asks the host's
    /// <see cref="TimelineOptions.OnDependencyRequest"/>, Escape lets go.
    /// </summary>
    public Signal<(int From, int To)?> SelectedDependency { get; } = new(null);

    /// <summary>While the keyboard draws a link (L on a selected event): the event it starts from.</summary>
    public Signal<int?> LinkingFrom { get; } = new(null);

    /// <summary>
    /// Makes <paramref name="to"/> wait for <paramref name="from"/> (finish to start, plus
    /// <paramref name="lag"/> of working time), rescheduled and animated, one undo. A link that would close a
    /// loop, or that is already there, is refused: false, and <see cref="LastAction"/> says why.
    /// </summary>
    public bool Link(int from, int to, TimeSpan lag = default) => LinkCore(from, to, lag, DependencyType.FinishToStart, fromUi: false);

    /// <summary>
    /// Links <paramref name="from"/> to <paramref name="to"/> by <paramref name="type"/>: which end of the one
    /// (plus <paramref name="lag"/>; negative is a lead) holds which end of the other. As <see cref="Link(int, int, TimeSpan)"/> otherwise.
    /// </summary>
    public bool Link(int from, int to, TimeSpan lag, DependencyType type) => LinkCore(from, to, lag, type, fromUi: false);

    private bool LinkCore(int from, int to, TimeSpan lag, DependencyType type, bool fromUi)
    {
        if (!Live(from) || !Live(to))
        {
            return false;
        }

        var a = Schedule.Events[from];
        var b = Schedule.Events[to];
        if (from == to)
        {
            LastAction.Value = F(TimelineText.CannotWaitForItself, a.Name);
            return false;
        }

        if (Schedule.LagOf(from, to) is not null)
        {
            LastAction.Value = F(TimelineText.AlreadyWaits, b.Name, a.Name);
            return false;
        }

        var cycle = Schedule.CycleIfLinked(from, to);
        if (cycle.Length > 1 && Options.OnConflict is { } hook && _prompts is { } prompts && !ReadOnly.Peek())
        {
            // The host is asked: the link that closes the loop could go instead.
            prompts.Loop(hook, from, to, lag, type, cycle);
            return false;
        }

        if (cycle.Length > 0)
        {
            var loop = new StringBuilder();
            foreach (var id in cycle)
            {
                loop.Append(Schedule.Events[id].Name).Append(" → ");
            }

            LastAction.Value = F(TimelineText.NotLinkedLoopPath, b.Name, a.Name, loop.Append(a.Name).ToString());
            TimelineJs.Shake(JsKey, to);
            return false;
        }

        if (!Allowed(new EditRequest(EditKind.Link, to, b.ResourceId, b.Start, b.Work, b.Name) { DependencyFrom = from }, fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.AddDependency(from, to, lag, type);
        LinkingFrom.Value = null;
        AfterEdit(changed, F(TimelineText.Linked, TypeName(type, Locale), b.Name, a.Name, lag == TimeSpan.Zero ? "" : " " + Lag(lag, Locale)), sw, "edit", to);
        return true;
    }

    /// <summary>
    /// Changes which ends a dependency ties (<see cref="DependencyType"/>), rescheduled and animated, one undo.
    /// Returns whether there was such a dependency.
    /// </summary>
    public bool SetDependencyType(int from, int to, DependencyType type)
    {
        if (!Live(from) || !Live(to) || Schedule.DependencyOf(from, to) is not { } before)
        {
            return false;
        }

        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return false;
        }

        if (before.Type == type)
        {
            return true;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.SetDependencyType(from, to, type);
        AfterEdit(changed, F(TimelineText.WaitsForHow, Schedule.Events[to].Name, Schedule.Events[from].Name, TypeName(type, Locale)), sw, "edit", to);
        return true;
    }

    /// <summary>The selected line's type, or null when none is selected.</summary>
    public DependencyType? SelectedDependencyType =>
        SelectedDependency.Value is (int from, int to) && Schedule.DependencyOf(from, to) is { } d ? d.Type : null;

    /// <summary>"finish to start", "start to start", "finish to finish", "start to finish".</summary>
    public static string TypeName(DependencyType type) => TypeName(type, TimelineLocale.English);

    internal static string TypeName(DependencyType type, TimelineLocale l) => l[type switch
    {
        DependencyType.StartToStart => TimelineText.StartToStart,
        DependencyType.FinishToFinish => TimelineText.FinishToFinish,
        DependencyType.StartToFinish => TimelineText.StartToFinish,
        _ => TimelineText.FinishToStart,
    }];

    /// <summary>"FS", "SS", "FF", "SF".</summary>
    public static string TypeCode(DependencyType type) => type switch
    {
        DependencyType.StartToStart => "SS",
        DependencyType.FinishToFinish => "FF",
        DependencyType.StartToFinish => "SF",
        _ => "FS",
    };

    /// <summary>Takes away the dependency of <paramref name="to"/> on <paramref name="from"/>; one undo. Returns whether there was one.</summary>
    public bool Unlink(int from, int to) => UnlinkCore(from, to, fromUi: false);

    private bool UnlinkCore(int from, int to, bool fromUi)
    {
        if (!Live(from) || !Live(to) || Schedule.LagOf(from, to) is null)
        {
            return false;
        }

        var b = Schedule.Events[to];
        if (!Allowed(new EditRequest(EditKind.Unlink, to, b.ResourceId, b.Start, b.Work, b.Name) { DependencyFrom = from }, fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.RemoveDependency(from, to);
        if (SelectedDependency.Peek() == (from, to))
        {
            SelectedDependency.Value = null;
        }

        AfterEdit(changed, F(TimelineText.Unlinked, b.Name, Schedule.Events[from].Name), sw, "edit", to);
        return true;
    }

    /// <summary>
    /// Changes the lag of the dependency of <paramref name="to"/> on <paramref name="from"/> (working time
    /// between the one's end and the other's start; negative overlaps them). One undo. Returns whether there
    /// was such a dependency.
    /// </summary>
    public bool SetLag(int from, int to, TimeSpan lag)
    {
        if (!Live(from) || !Live(to) || Schedule.LagOf(from, to) is not { } before)
        {
            return false;
        }

        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return false;
        }

        if (before == lag)
        {
            return true;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.SetLag(from, to, lag);
        AfterEdit(changed, F(TimelineText.WaitsForHow, Schedule.Events[to].Name, Schedule.Events[from].Name, lag == TimeSpan.Zero ? T(TimelineText.NoLag) : Lag(lag, Locale)), sw, "edit", to);
        return true;
    }

    /// <summary>"+2 h", "+30 min", "−1 h"; "0 h" for none.</summary>
    public static string Lag(TimeSpan lag) => Lag(lag, TimelineLocale.English);

    internal static string Lag(TimeSpan lag, TimelineLocale l)
    {
        var sign = lag < TimeSpan.Zero ? "−" : "+";
        var abs = lag.Duration();
        if (abs == TimeSpan.Zero)
        {
            return TimelineLocale.Fill(l[TimelineText.Hours], "0");
        }

        return abs.TotalHours >= 1 || abs.TotalMinutes % 60 == 0
            ? sign + TimelineLocale.Fill(l[TimelineText.Hours], TimeText.Num(abs.TotalHours))
            : sign + TimelineLocale.Fill(l[TimelineText.Minutes], TimeText.Num(abs.TotalMinutes, 0));
    }

    // ---- the keyboard route -------------------------------------------------------------------------------

    private void StartLinking(ScheduledEvent e)
    {
        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return;
        }

        SelectOnly(e.Id);
        LinkingFrom.Value = e.Id;
        LastAction.Value = F(TimelineText.LinkingFrom, e.Name);
    }

    /// <summary>While linking: the arrow keys and [ ] walk to another event, Enter links. Every other key is ignored.</summary>
    private bool KeyWhileLinking(string key, int from, ScheduledEvent at)
    {
        ScheduledEvent? next = key switch
        {
            "[" or "ArrowLeft" => Neighbour(at, after: false),
            "]" or "ArrowRight" => Neighbour(at, after: true),
            "ArrowUp" => NearestOnAnotherRow(at, -1),
            "ArrowDown" => NearestOnAnotherRow(at, +1),
            _ => null,
        };
        if (next is not null)
        {
            Selected.Value = next.Id;
            ScrollIntoView(next, centre: false);
            LastAction.Value = next.Id == from
                ? F(TimelineText.LinkingFromNext, next.Name)
                : F(TimelineText.EnterMakesWait, next.Name, Schedule.Events[from].Name);
            return true;
        }

        if (key == "Enter")
        {
            if (at.Id == from)
            {
                LastAction.Value = F(TimelineText.GoToAnother, at.Name);
            }
            else
            {
                LinkCore(from, at.Id, TimeSpan.Zero, DependencyType.FinishToStart, fromUi: true);
            }
        }

        return true;
    }

    /// <summary>The event nearest in time to <paramref name="e"/> on the next resource up or down that has any (within 50 rows).</summary>
    private ScheduledEvent? NearestOnAnotherRow(ScheduledEvent e, int direction)
    {
        // Through the rows as shown (sorted, grouped, filtered); a hidden event is not a target.
        var at = PositionOf(e.ResourceId);
        for (int p = at + direction, tries = 0; at >= 0 && p >= 0 && p < _resOrder.Length && tries < 50; p += direction, tries++)
        {
            var list = Schedule.EventsOn(_resOrder[p]);
            if (list.Count > 0)
            {
                var best = list[0];
                foreach (var x in list)
                {
                    if (Math.Abs((x.Start - e.Start).Ticks) < Math.Abs((best.Start - e.Start).Ticks))
                    {
                        best = x;
                    }
                }

                return best;
            }
        }

        return null;
    }

    private bool KeyOnDependency(string key, int from, int to)
    {
        switch (key)
        {
            case "Delete" or "Backspace":
                UnlinkCore(from, to, fromUi: true);
                return true;
            case "Enter":
                var chip = DependencyChip;
                var client = chip is { } c ? TimelineJs.ClientPoint(c.X, c.Y).Split(',') : Array.Empty<string>();
                RequestDependencyEdit(from, to, client.Length == 2 ? Num(client[0]) : 0, client.Length == 2 ? Num(client[1]) : 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Asks the host's <see cref="TimelineOptions.OnDependencyRequest"/> about a link. Returns whether one was asked.</summary>
    public bool RequestDependencyEdit(int from, int to, double clientX = 0, double clientY = 0)
    {
        if (Options.OnDependencyRequest is not { } hook || ReadOnly.Peek() || !Live(from) || !Live(to) || Schedule.LagOf(from, to) is null)
        {
            return false;
        }

        hook(new DependencyRequestArgs(from, to, ClampX(clientX), ClampY(clientY)) { Type = Schedule.DependencyOf(from, to)!.Value.Type });
        return true;
    }

    // ---- the link handle ---------------------------------------------------------------------------------

    /// <summary>
    /// The link handle was picked up on <paramref name="from"/>: hands timeline.mjs the events a link from it
    /// may not reach - those it would loop through (everything upstream of it, and itself), and those that
    /// already wait for it - so the drag can say so under the pointer without asking again.
    /// </summary>
    private void LinkStart(int from)
    {
        if (!Live(from))
        {
            TimelineJs.LinkTargets("");
            return;
        }

        var loop = new HashSet<int> { from };
        var queue = new Queue<int>();
        queue.Enqueue(from);
        // With OnConflict set a loop is the host's to settle (drop the closing link), so only the event itself is refused.
        while (Options.OnConflict is null && queue.Count > 0 && loop.Count < 100_000)
        {
            foreach (var d in Schedule.PredecessorsOf(queue.Dequeue()))
            {
                if (loop.Add(d.From))
                {
                    queue.Enqueue(d.From);
                }
            }
        }

        var text = new StringBuilder();
        foreach (var id in loop)
        {
            text.Append(id).Append(',');
        }

        text.Append('|');
        foreach (var d in Schedule.SuccessorsOf(from))
        {
            text.Append(d.To).Append(',');
        }

        TimelineJs.LinkTargets(text.ToString());
    }

    // ---- selecting a line ------------------------------------------------------------------------------

    /// <summary>
    /// A click on empty space (body pixels): a dependency line within 5 px of it (among those drawn) is
    /// selected, and a double-click on one asks the host about it; anywhere else lets go of everything.
    /// </summary>
    private void ClickEmpty(double x, double y, double clientX, double clientY, bool twice, bool touch = false, int keys = 0)
    {
        _enterArmed = -1;
        // A finger is wider than a pointer: 12 px either side of a line instead of 5.
        if (HitDependency(x, y, touch ? 12 : 5) is (int from, int to))
        {
            ClearSelection();
            SelectedDependency.Value = (from, to);
            var dep = Schedule.DependencyOf(from, to)!.Value;
            var lag = dep.Lag;
            LastAction.Value = F(TimelineText.SelectedLink, TypeName(dep.Type, Locale), Schedule.Events[to].Name, Schedule.Events[from].Name, lag == TimeSpan.Zero ? "" : " " + Lag(lag, Locale))
                + T(ReadOnly.Peek() ? TimelineText.FullStop : Options.OnDependencyRequest is null ? TimelineText.LinkDeleteHint : TimelineText.LinkDeleteEditHint);
            if (twice)
            {
                RequestDependencyEdit(from, to, clientX, clientY);
            }

            return;
        }

        SelectedDependency.Value = null;
        ClearSelection();
        if (twice && touch)
        {
            // A double tap on empty space (touch): one preset closer, about the finger.
            ZoomInAt(x);
        }

        _hooks?.DateClick(x, y, clientX, clientY, touch, keys);
    }

    /// <summary>The drawn link nearest to (x, y) within <paramref name="within"/> px, or null.</summary>
    private (int From, int To)? HitDependency(double x, double y, double within = 5)
    {
        if (!DependenciesDrawn)
        {
            return null;
        }

        (int, int)? best = null;
        var bestDistance = within;
        void Test(List<(int From, int To)> links)
        {
            foreach (var (from, to) in links)
            {
                if (!Live(from) || !Live(to))
                {
                    continue;
                }

                var n = LinkCorners(from, to, TypeOf(from, to));
                for (var i = 0; i < n - 1; i++)
                {
                    var d = DistanceToSegment(x, y, _corners[i], _corners[i + 1]);
                    if (d <= bestDistance)
                    {
                        bestDistance = d;
                        best = (from, to);
                    }
                }
            }
        }

        if (SelectedDependency.Peek() is (int pf, int pt))
        {
            Test(new List<(int, int)> { (pf, pt) });
        }

        Test(_drawnSelected);
        Test(_drawnMain);
        return best;
    }

    private static double DistanceToSegment(double x, double y, (int X, int Y) a, (int X, int Y) b)
    {
        // Axis-aligned segments: clamp the point onto the segment's box.
        var cx = Math.Min(Math.Max(x, Math.Min(a.X, b.X)), Math.Max(a.X, b.X));
        var cy = Math.Min(Math.Max(y, Math.Min(a.Y, b.Y)), Math.Max(a.Y, b.Y));
        return Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
    }

    /// <summary>The selected dependency line, drawn 2 px in the accent colour over the others.</summary>
    public string PickedDependencyPath()
    {
        _ = Revision.Value;
        _ = Rendered.Value;
        if (SelectedDependency.Value is not (int from, int to) || !DependenciesDrawn || !Live(from) || !Live(to) || Schedule.LagOf(from, to) is null)
        {
            return "";
        }

        var path = new StringBuilder();
        AppendLink(path, Schedule.DependencyOf(from, to)!.Value, null, false);
        return path.ToString();
    }

    /// <summary>
    /// The selected line's lag, at the middle of its longest stretch (body pixels): "+2 h", or an empty text
    /// (drawn as a small dot) for none. Null when no line is selected or lines are not drawn.
    /// </summary>
    public (int X, int Y, string Text)? DependencyChip
    {
        get
        {
            _ = Revision.Value;
            _ = Scale.Value;
            _ = Layout.Value;
            if (SelectedDependency.Value is not (int from, int to) || !DependenciesDrawn || !Live(from) || !Live(to) || Schedule.DependencyOf(from, to) is not { } dep)
            {
                return null;
            }

            var lag = dep.Lag;

            var n = LinkCorners(from, to, TypeOf(from, to));
            if (n == 0)
            {
                return null;
            }

            var (best, length) = (0, -1);
            for (var i = 0; i < n - 1; i++)
            {
                var l = Math.Abs(_corners[i + 1].X - _corners[i].X) + Math.Abs(_corners[i + 1].Y - _corners[i].Y);
                if (l > length)
                {
                    (best, length) = (i, l);
                }
            }

            var (a, b) = (_corners[best], _corners[best + 1]);
            var text = lag == TimeSpan.Zero ? "" : Lag(lag);
            if (dep.Type != DependencyType.FinishToStart)
            {
                text = text.Length == 0 ? TypeCode(dep.Type) : TypeCode(dep.Type) + " " + text;
            }

            return ((a.X + b.X) / 2, (a.Y + b.Y) / 2, text);
        }
    }
}
