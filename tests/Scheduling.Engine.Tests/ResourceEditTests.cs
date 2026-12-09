using Scheduling;

namespace Scheduling.Tests;

/// <summary>0.7.0: resources added, renamed and removed through the history, and undone.</summary>
public class ResourceEditTests
{
    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    private static string Snapshot(Schedule s) => string.Join(";", s.Events.Where(e => !e.IsRemoved).Select(e =>
            $"{e.Id},{e.Name},{e.ResourceId},{string.Join("/", e.Assignments.Select(a => a.ResourceId))},{e.Start:O},{e.End:O},{e.Lane},{e.Conflict},{e.NotBefore:O},{e.Work}"))
        + "|" + string.Join(",", s.Resources.Select(r => $"{r.Name}:{r.IsRemoved}:{r.LaneCount}:{r.ConflictCount}:{s.EventsOn(r.Id).Count}"))
        + "|" + s.ConflictCount + "|" + s.EventCount + "|" + s.ResourceCount + "|" + s.ProjectEnd.ToString("O");

    private static int LiveResource(Schedule s, Random rng)
    {
        while (true)
        {
            var r = rng.Next(s.Resources.Count);
            if (!s.Resources[r].IsRemoved)
            {
                return r;
            }
        }
    }

    [Fact]
    public void Adding_renaming_and_removing_a_resource_are_one_undo_each()
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 1, 4, 8, 0, 0));
        s.AddResource("A");
        s.AddResource("B");
        var e = s.AddEvent("e", 0, H(4));
        s.ScheduleAll();
        var history = new EditHistory(s);
        var original = Snapshot(s);
        var version = s.ResourceVersion;

        var c = history.AddResource("C");
        Assert.Equal(2, c.Id);
        Assert.Equal(3, s.ResourceCount);
        Assert.True(s.ResourceVersion > version);
        history.RenameResource(c.Id, "Cee");
        Assert.Equal("Cee", s.Resources[2].Name);

        // With events: refused unless they go somewhere.
        Assert.False(history.RemoveResource(0));
        Assert.False(history.RemoveResource(0, 0));
        Assert.True(history.RemoveResource(0, c.Id));
        Assert.True(s.Resources[0].IsRemoved);
        Assert.Equal(c.Id, e.ResourceId);
        Assert.Equal(2, s.ResourceCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Move(e.Id, e.Start, 0));
        Assert.False(history.RemoveResource(0));

        history.Undo();
        Assert.False(s.Resources[0].IsRemoved);
        Assert.Equal(0, e.ResourceId);
        history.Undo();
        Assert.Equal("C", s.Resources[2].Name);
        history.Undo();
        Assert.True(s.Resources[2].IsRemoved);
        Assert.Equal(original, Snapshot(s).Replace(",C:True:1:0:0", ""));
        history.Redo();
        Assert.False(s.Resources[2].IsRemoved);
        Assert.Equal(2, s.Resources[2].Id);
    }

    [Fact]
    public void An_event_on_both_resources_only_leaves_the_removed_one()
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 1, 4, 8, 0, 0));
        s.AddResource("A");
        s.AddResource("B");
        var e = s.AddEvent("e", 0, H(4));
        s.AddAssignment(e.Id, 1);
        s.ScheduleAll();
        var history = new EditHistory(s);
        Assert.True(history.RemoveResource(0, 1));
        Assert.Equal(1, e.ResourceId);
        Assert.Single(e.Assignments);
        history.Undo();
        Assert.Equal(0, e.ResourceId);
        Assert.True(e.IsAssignedTo(1));
    }

    [Fact]
    public void Undoing_150_random_edits_with_resources_gives_back_the_original()
    {
        var s = DemoProject.Create(resources: 12, eventsPerResource: 8, seed: 23, shifts: true);
        var original = Snapshot(s);
        var history = new EditHistory(s);
        var rng = new Random(29);
        var removes = 0;
        for (var step = 0; step < 150; step++)
        {
            var r = LiveResource(s, rng);
            switch (rng.Next(8))
            {
                case 0:
                    history.AddResource("added " + step);
                    break;
                case 1:
                    history.RenameResource(r, "renamed " + step);
                    break;
                case 2 when s.ResourceCount > 2:
                {
                    var to = LiveResource(s, rng);
                    removes += history.RemoveResource(r, to == r ? null : to) ? 1 : 0;
                    break;
                }

                case 3 when history.CanUndo:
                    history.Undo();
                    break;
                default:
                {
                    var id = rng.Next(s.Events.Count);
                    if (!s.Events[id].IsRemoved)
                    {
                        history.Move(id, s.ProjectStart.AddDays(rng.Next(30)).AddHours(rng.Next(9)), r);
                    }

                    break;
                }
            }
        }

        Assert.True(removes > 3);
        Assert.NotEqual(original, Snapshot(s));
        while (history.CanUndo)
        {
            history.Undo();
        }

        // Every slot added is taken away again; the rest is exactly as it was.
        var was = original.Split('|');
        var now = Snapshot(s).Split('|');
        Assert.Equal(12, s.ResourceCount);
        Assert.Equal(was[0], now[0]);
        Assert.Equal(was[1], string.Join(",", now[1].Split(',').Take(12)));
        Assert.All(now[1].Split(',').Skip(12), x => Assert.Contains(":True:", x, StringComparison.Ordinal));
        Assert.Equal(was[2..], now[2..]);
    }
}
