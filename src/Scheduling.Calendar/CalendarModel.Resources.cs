using NetWasm.UI.Reactive;
using Scheduling.Timeline;

namespace Scheduling.Calendar;

// 0.8.0 part 2: resource columns. The day and days views split each day into a column per shown resource (day by day,
// resource by resource): the axis is the days' axis with each day once a column, the blocks of a column are its resource's,
// a drop in another column moves the event there through the timeline's own route (MoveCore for its own row, a reassign for
// one of its other assignments), and what is drawn in a column is made for its resource. On a phone one or two columns show
// at a time and a swipe moves by resource, on into the next day.
public sealed partial class CalendarModel
{
    /// <summary>Resource columns are on (<see cref="CalendarOptions.ResourceColumns"/> to start with); set it to switch.</summary>
    public Signal<bool> ResourceColumns { get; }

    // The first resource shown on a phone (an index into the shown resources).
    internal Signal<int> ResourceOffset { get; } = new(0);

    // Whether a view splits its days by resource.
    internal bool ByResource(CalendarViewKind view) => ResourceColumns.Peek() && view is CalendarViewKind.Day or CalendarViewKind.Days;

    // Resource columns on a phone: a swipe moves by resource.
    private bool PhoneResources() => Narrow.Peek() && ByResource(View.Peek());

    /// <summary>The resources that get columns, in the schedule's order: those shown (<see cref="Resources"/>), not removed.</summary>
    public IReadOnlyList<int> ColumnResourceIds()
    {
        var list = new List<int>();
        foreach (var r in Schedule.Resources)
        {
            if (!r.IsRemoved && Shows(r.Id))
            {
                list.Add(r.Id);
            }
        }

        return list;
    }

    // How many resource columns a phone shows: two when they have room (0.9.1: 110 px each, a calendar from 264 px wide, which a
    // 300 px screen gives it, their names cut short, so that a drag can reach another person on a small phone), else one.
    internal static int PhoneColumns(int width) => width - NarrowGutter >= 220 ? 2 : 1;

    // A swipe of n columns on a phone: the next (or previous) resources; past the last, the next day's first.
    private void ShiftResources(int n)
    {
        var count = ColumnResourceIds().Count;
        if (count == 0)
        {
            return;
        }

        var at = ResourceOffset.Peek() + n;
        var day = Date.Peek();
        while (at >= count)
        {
            at -= count;
            day = NextShown(day, 1);
        }

        while (at < 0)
        {
            at += count;
            day = NextShown(day, -1);
        }

        // A window that would run past the last resource starts so that it ends on it.
        at = Math.Max(0, Math.Min(at, count - PhoneColumns(Size.Peek().W)));
        ResourceOffset.Value = at;
        GoTo(day);
        Status.Value = Fill(CalendarText.Showing, ColumnTitle());
    }

    // "Ana, Ben" (the resources a phone shows) and the day.
    private string ColumnTitle()
    {
        var layout = PeekLayout();
        var names = new List<string>();
        foreach (var c in layout.Columns)
        {
            if (c.ResourceName.Length > 0 && !names.Contains(c.ResourceName))
            {
                names.Add(c.ResourceName);
            }
        }

        return string.Join(", ", names) + " · " + Title;
    }

    // A column's resource, else the resource a new event is made on.
    internal int ResourceOfColumn(CalendarLayoutResult layout, int column) =>
        column >= 0 && column < layout.ColumnResources.Length && LiveResource(layout.ColumnResources[column]) ? layout.ColumnResources[column] : DefaultResource;

    // The resource a range or a new event is for, while a gesture in a column is handled (-1: DefaultResource).
    private int _resourceFor = -1;

    private int RangeResource => _resourceFor >= 0 && LiveResource(_resourceFor) ? _resourceFor : DefaultResource;

    // A block dropped in another resource's column: the timeline's own reassignment, one undo. The column it was grabbed in
    // says which of its rows it left (its own row: MoveCore; another of its assignments: that assignment moves).
    private bool MoveToResource(int id, DateTime start, int from, int to)
    {
        var e = Schedule.Events[id];
        if (!AllowedDay(id, start))
        {
            return false;
        }

        bool ok;
        if (from == e.ResourceId || !e.IsAssignedTo(from))
        {
            ok = Timeline.MoveCore(id, start, to, fromUi: true, "drop");
        }
        else
        {
            ok = Timeline.ReassignCore(id, from, to, start == e.Start ? null : start);
        }

        Said(id, ok, () => Timeline.F(TimelineText.MovedTo, e.Name, Schedule.Resources[to].Name));
        return ok;
    }
}
