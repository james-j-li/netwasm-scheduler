using System.Diagnostics;

namespace Scheduling.Timeline;

// 0.7.0: resources added, renamed and removed from code, each one undo step. Their callbacks (OnResourceAdded, ...) are
// called by the host hooks after the edit, and after an undo or redo of one, by comparing the resources with what they were.
public sealed partial class TimelineModel
{
    /// <summary>
    /// 0.7.0: adds a resource (a row at the end, or where the sort and groups put it). One undo; null while read-only.
    /// </summary>
    public int? AddResource(string name, WorkCalendar? calendar = null)
    {
        if (ReadOnly.Peek())
        {
            LastAction.Value = "The timeline is read-only: nothing can be changed.";
            return null;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var r = History.AddResource(name, calendar);
        AfterEdit(Array.Empty<int>(), "Added " + name, sw);
        return r.Id;
    }

    /// <summary>0.7.0: renames a resource. One undo; false while read-only or for a resource that is not there.</summary>
    public bool RenameResource(int resourceId, string name)
    {
        if (!LiveResource(resourceId) || ReadOnly.Peek() || name == Schedule.Resources[resourceId].Name)
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var before = Schedule.Resources[resourceId].Name;
        History.RenameResource(resourceId, name);
        AfterEdit(Array.Empty<int>(), "Renamed " + before + " to " + name, sw);
        return true;
    }

    /// <summary>
    /// 0.7.0: removes a resource and its row. One with events is refused (false, and the status line says why) unless
    /// <paramref name="moveEventsTo"/> names another resource: they move there in the same undo step.
    /// </summary>
    public bool RemoveResource(int resourceId, int? moveEventsTo = null)
    {
        if (!LiveResource(resourceId) || ReadOnly.Peek())
        {
            return false;
        }

        var r = Schedule.Resources[resourceId];
        var count = Schedule.EventsOn(resourceId).Count;
        if (count > 0 && (moveEventsTo is not int to || !LiveResource(to) || to == resourceId))
        {
            LastAction.Value = r.Name + " has " + TimeText.Thousands(count) + (count == 1 ? " event" : " events") + ": move them first, or say where they go.";
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var moved = new List<int>(count);
        foreach (var e in Schedule.EventsOn(resourceId))
        {
            moved.Add(e.Id);
        }

        History.RemoveResource(resourceId, moveEventsTo);
        AfterEdit(moved, "Removed " + r.Name, sw);
        return true;
    }

    private bool LiveResource(int resourceId) => (uint)resourceId < (uint)Schedule.Resources.Count && !Schedule.Resources[resourceId].IsRemoved;
}
