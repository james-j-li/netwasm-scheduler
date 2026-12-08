using Scheduling;

namespace Scheduling.Tests;

/// <summary>
/// 0.6: the four link types (and leads), constraints, deadlines, pinned events, backward scheduling and "as late as
/// possible". Each rule is checked by example, then by 300 random edits whose incremental result must equal a full
/// reschedule of the same inputs, and by 150 random edits undone back to the exact original.
/// </summary>
public class RulesTests
{
    private static DateTime D(int day, int hour) => new(2027, 1, day, hour, 0, 0); // 2027-01-04 is a Monday

    private static TimeSpan H(double hours) => TimeSpan.FromHours(hours);

    private static Schedule NewSchedule(int resources = 2)
    {
        var s = new Schedule(WorkCalendar.Standard(), D(4, 8));
        for (var i = 0; i < resources; i++)
        {
            s.AddResource("R" + i);
        }

        return s;
    }

    // ---- link types ------------------------------------------------------------------------------------

    [Fact]
    public void Each_link_type_ties_the_ends_it_names()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));          // Mon 08-12
        var ss = s.AddEvent("ss", 1, H(2));
        var ff = s.AddEvent("ff", 1, H(2));
        var sf = s.AddEvent("sf", 1, H(2), D(4, 8));
        var fs = s.AddEvent("fs", 1, H(2));
        s.AddDependency(a.Id, ss.Id, H(1), DependencyType.StartToStart);
        s.AddDependency(a.Id, ff.Id, H(1), DependencyType.FinishToFinish);
        s.AddDependency(a.Id, sf.Id, H(3), DependencyType.StartToFinish);
        s.AddDependency(a.Id, fs.Id, H(-1));       // a lead: an hour before a ends
        s.ScheduleAll();

        Assert.Equal(D(4, 9), ss.Start);             // a's start + 1 h
        Assert.Equal(D(4, 13), ff.End);              // a's end + 1 h
        Assert.Equal(D(4, 11), sf.End);              // a's start + 3 h
        Assert.Equal(D(4, 11), fs.Start);            // a's end - 1 h
        Assert.Equal(DependencyType.StartToStart, s.DependencyOf(a.Id, ss.Id)!.Value.Type);
        Assert.Equal(DependencyType.FinishToStart, s.DependencyOf(a.Id, fs.Id)!.Value.Type);

        // Changing a type reschedules what follows, and an undo puts it back.
        var history = new EditHistory(s);
        history.SetDependencyType(a.Id, ss.Id, DependencyType.FinishToStart);
        Assert.Equal(D(4, 13), ss.Start);
        history.Undo();
        Assert.Equal(D(4, 9), ss.Start);
        Assert.Equal(DependencyType.StartToStart, s.DependencyOf(a.Id, ss.Id)!.Value.Type);
    }

    [Fact]
    public void The_critical_path_and_slack_follow_every_link_type()
    {
        var s = NewSchedule(3);
        var a = s.AddEvent("a", 0, H(8));            // Mon
        var b = s.AddEvent("b", 1, H(4));            // starts with a: SS
        var c = s.AddEvent("c", 2, H(2));            // finishes with a: FF
        s.AddDependency(a.Id, b.Id, TimeSpan.Zero, DependencyType.StartToStart);
        s.AddDependency(a.Id, c.Id, TimeSpan.Zero, DependencyType.FinishToFinish);
        s.ScheduleAll();
        s.TrackCriticalPath = true;

        Assert.True(a.Critical);                     // it ends the project
        Assert.True(c.Critical);                     // it ends with it
        Assert.Equal(H(4), b.Slack);                 // b ends at 12:00, the project at 16:00
        Assert.False(b.Critical);
        Assert.Equal(D(4, 14), c.Start);
    }

    [Fact]
    public void A_loop_is_a_loop_whatever_the_types()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(1));
        var b = s.AddEvent("b", 0, H(1));
        s.AddDependency(a.Id, b.Id, TimeSpan.Zero, DependencyType.StartToStart);
        Assert.False(s.TryAddDependency(b.Id, a.Id, TimeSpan.Zero, DependencyType.FinishToFinish, out var cycle));
        Assert.Equal(new[] { b.Id, a.Id }, cycle);
    }

    // ---- constraints --------------------------------------------------------------------------------------

    [Fact]
    public void Each_constraint_places_or_flags_the_event()
    {
        var s = NewSchedule(2);
        var pre = s.AddEvent("pre", 0, H(9));        // Mon 08-17
        var e = s.AddEvent("e", 1, H(2));
        s.AddDependency(pre.Id, e.Id);
        s.ScheduleAll();
        Assert.Equal(D(5, 8), e.Start);

        void Check(ConstraintType type, DateTime date, DateTime start, bool violated)
        {
            s.SetConstraint(e.Id, type, date);
            Assert.Equal((start, violated), (e.Start, e.ConstraintViolated));
            Assert.Equal(type, e.Constraint);
        }

        Check(ConstraintType.StartNoEarlierThan, D(6, 10), D(6, 10), false);
        Check(ConstraintType.StartNoEarlierThan, D(4, 9), D(5, 8), false);          // the link is later: fine
        Check(ConstraintType.StartNoLaterThan, D(4, 10), D(5, 8), true);            // the link wins, flagged
        Check(ConstraintType.StartNoLaterThan, D(6, 10), D(5, 8), false);
        Check(ConstraintType.FinishNoEarlierThan, D(6, 12), D(6, 10), false);
        Check(ConstraintType.FinishNoLaterThan, D(4, 12), D(5, 8), true);
        Check(ConstraintType.MustStartOn, D(7, 9), D(7, 9), false);
        Check(ConstraintType.MustStartOn, D(4, 9), D(5, 8), true);                  // never breaks the link
        Check(ConstraintType.MustFinishOn, D(7, 17), D(7, 15), false);
        Check(ConstraintType.MustFinishOn, D(4, 12), D(5, 8), true);
        Assert.Equal(TimeSpan.Zero, s.LinkSlip(pre.Id, e.Id));

        // NotBefore is the "start no earlier than" date, and nothing else.
        s.SetConstraint(e.Id, ConstraintType.StartNoEarlierThan, D(6, 10));
        Assert.Equal(D(6, 10), e.NotBefore);
        s.SetConstraint(e.Id, ConstraintType.MustStartOn, D(6, 10));
        Assert.Null(e.NotBefore);
        Assert.Throws<ArgumentException>(() => s.SetConstraint(e.Id, ConstraintType.FinishNoLaterThan));

        // A move keeps a rule when its date does not change, and sets "not before" when it does.
        s.Move(e.Id, null, 0);
        Assert.Equal(ConstraintType.MustStartOn, e.Constraint);
        s.Move(e.Id, D(7, 8), 1);
        Assert.Equal((ConstraintType.StartNoEarlierThan, (DateTime?)D(7, 8)), (e.Constraint, e.ConstraintDate));
    }

    [Fact]
    public void A_deadline_is_shown_not_scheduled()
    {
        var s = NewSchedule(1);
        var e = s.AddEvent("e", 0, H(12));           // Mon 08 - Tue 11
        s.ScheduleAll();
        var history = new EditHistory(s);
        var sets = new List<ChangeSet>();
        s.Changed += sets.Add;
        history.SetDeadline(e.Id, D(5, 10));
        Assert.Equal((D(4, 8), D(5, 11)), (e.Start, e.End));
        Assert.True(e.MissesDeadline);
        Assert.Equal(new[] { e.Id }, sets[^1].EventsUpdated);
        history.SetDeadline(e.Id, D(6, 17));
        Assert.False(e.MissesDeadline);
        history.Undo();
        Assert.Equal(D(5, 10), e.Deadline);
        history.Undo();
        Assert.Null(e.Deadline);
    }

    // ---- pinned ----------------------------------------------------------------------------------------------

    [Fact]
    public void A_pinned_event_stays_and_reports_the_link_it_breaks()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(9));            // Mon 08-17
        var b = s.AddEvent("b", 1, H(2));
        var c = s.AddEvent("c", 1, H(2));
        s.AddDependency(a.Id, b.Id);
        s.AddDependency(b.Id, c.Id);
        s.ScheduleAll();
        var history = new EditHistory(s);

        history.Pin(b.Id, D(4, 13));
        Assert.True(b.IsPinned);
        Assert.Equal(D(4, 13), b.Start);             // before a ends: the link is broken
        Assert.Equal(H(4), s.LinkSlip(a.Id, b.Id));
        Assert.Equal(D(4, 15), c.Start);             // scheduled from where b is

        history.Move(a.Id, D(5, 8), 0);              // a moves; b does not
        Assert.Equal(D(4, 13), b.Start);
        Assert.Equal(H(9 + 4), s.LinkSlip(a.Id, b.Id));

        history.Undo();
        history.Undo();
        Assert.False(b.IsPinned);
        Assert.Equal(D(5, 8), b.Start);
        Assert.Equal(TimeSpan.Zero, s.LinkSlip(a.Id, b.Id));

        // Moved and pinned at once (an Alt-drop): one undo.
        history.Pin(b.Id, D(6, 9), resourceId: 0);
        Assert.Equal((0, D(6, 9), true), (b.ResourceId, b.Start, b.IsPinned));
        history.Undo();
        Assert.Equal((1, D(5, 8), false), (b.ResourceId, b.Start, b.IsPinned));
    }

    // ---- backward and as late as possible --------------------------------------------------------------------

    [Fact]
    public void A_backward_project_places_every_event_as_late_as_its_successors_allow()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 1, H(9));
        var c = s.AddEvent("c", 0, H(2));
        s.AddDependency(a.Id, b.Id);
        s.SetDirection(ScheduleDirection.Backward, D(8, 17)); // Friday 17:00
        s.TrackCriticalPath = true;

        Assert.Equal((D(8, 8), D(8, 17)), (b.Start, b.End));
        Assert.Equal((D(7, 13), D(7, 17)), (a.Start, a.End));
        Assert.Equal(D(8, 15), c.Start);
        Assert.Equal(D(7, 13), s.FirstStart);
        Assert.True(a.Critical && b.Critical);
        Assert.False(c.Critical);

        // A drag sets "start no later than"; links still win.
        var history = new EditHistory(s);
        history.Move(c.Id, D(6, 8), 0);
        Assert.Equal((ConstraintType.StartNoLaterThan, D(6, 8)), (c.Constraint, c.Start));
        history.Move(a.Id, D(8, 8), 0);              // later than b allows
        Assert.Equal(D(7, 13), a.Start);
        Assert.True(a.ConstraintViolated is false);  // "no later than" a later date: met

        // And a forward project again.
        s.SetDirection(ScheduleDirection.Forward);
        Assert.Equal(D(4, 8), a.Start);
        Assert.Null(s.ProjectDeadline);
        Assert.Throws<ArgumentException>(() => s.SetDirection(ScheduleDirection.Backward));
    }

    [Fact]
    public void As_late_as_possible_uses_its_slack_and_delays_nothing()
    {
        var s = NewSchedule(2);
        var a = s.AddEvent("a", 0, H(2));            // Mon 08-10
        var b = s.AddEvent("b", 1, H(9));            // waits for c: Tue
        var c = s.AddEvent("c", 1, H(9));            // Mon
        var l = s.AddEvent("late", 0, H(2));
        s.AddDependency(c.Id, b.Id);
        s.AddDependency(l.Id, b.Id);
        s.ScheduleAll();
        s.TrackCriticalPath = true;
        Assert.Equal(D(4, 8), l.Start);

        s.SetConstraint(l.Id, ConstraintType.AsLateAsPossible);
        Assert.Equal((D(4, 15), D(4, 17)), (l.Start, l.End)); // against b's start
        Assert.Equal(D(5, 8), b.Start);
        Assert.False(l.Critical);                    // its slack is counted from where it could start

        // Its successor moves later: it follows.
        s.Move(b.Id, D(6, 8), 1);
        Assert.Equal(D(5, 15), l.Start);
        // Without a successor it sits against the project's end.
        s.RemoveDependency(l.Id, b.Id);
        Assert.Equal(s.ProjectEnd, l.End);
        _ = a;
    }

    // ---- 0.6 part 2: calendars ------------------------------------------------------------------------------

    [Fact]
    public void An_event_calendar_overrides_its_resource_and_an_undo_puts_it_back()
    {
        var s = NewSchedule(1);
        var a = s.AddEvent("a", 0, H(4));
        var b = s.AddEvent("b", 0, H(6));
        s.AddDependency(a.Id, b.Id);
        s.ScheduleAll();
        Assert.Equal(D(4, 12), b.Start);
        var nights = new WorkCalendar(TimeSpan.FromHours(20), TimeSpan.FromHours(24), DayOfWeek.Monday, DayOfWeek.Tuesday);
        var h = new EditHistory(s);
        h.SetCalendar(b.Id, nights);
        Assert.Same(nights, b.Calendar);
        Assert.Same(nights, s.CalendarOf(b));
        Assert.Equal((D(4, 20), D(5, 22)), (b.Start, b.End));   // 20-24 Monday, 20-22 Tuesday
        h.Undo();
        Assert.Null(b.Calendar);
        Assert.Equal((D(4, 12), D(5, 9)), (b.Start, b.End));
    }

    // ---- randomized: incremental equals full, and undo returns the exact original ----------------------------

    public static TheoryData<string> Rules() => new()
    {
        "types", "StartNoEarlierThan", "StartNoLaterThan", "FinishNoEarlierThan", "FinishNoLaterThan",
        "MustStartOn", "MustFinishOn", "pinned", "backward", "alap",
        "calendars",
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void Random_edits_match_a_full_reschedule(string rule)
    {
        for (var seed = Seed(rule); seed < Seed(rule) + Runs; seed++)
        {
            MatchesFull(rule, seed);
        }
    }

    private static void MatchesFull(string rule, int seed)
    {
        var rng = new Random(seed);
        var s = Project(rule, rng);
        var history = new EditHistory(s, limit: 1000);
        for (var i = 0; i < 300; i++)
        {
            var what = Edit(s, history, rule, rng);
            var copy = Copy(s);
            copy.ScheduleAll();
            copy.TrackCriticalPath = true;
            var expected = Snapshot(copy);
            var actual = Snapshot(s);
            Assert.True(expected == actual, $"{rule}, seed {seed}, edit {i} ({what}):\nincremental {Diff(actual, expected)}\nfull        {Diff(expected, actual)}");
        }
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void Random_edits_undo_to_the_exact_original(string rule)
    {
        for (var seed = Seed(rule); seed < Seed(rule) + Runs; seed++)
        {
            UndoesToOriginal(rule, seed + 7);
        }
    }

    private static void UndoesToOriginal(string rule, int seed)
    {
        var rng = new Random(seed);
        var s = Project(rule, rng);
        var original = Snapshot(s);
        var history = new EditHistory(s, limit: 1000);
        for (var i = 0; i < 150; i++)
        {
            Edit(s, history, rule, rng);
        }

        while (history.CanUndo)
        {
            history.Undo();
        }

        Assert.True(original == Snapshot(s), $"{rule}, seed {seed}:\nnow      {Diff(Snapshot(s), original)}\noriginal {Diff(original, Snapshot(s))}");
    }

    /// <summary>A seed that is the same in every run (string hashes are not).</summary>
    private static int Seed(string rule)
    {
        var seed = 17;
        foreach (var c in rule)
        {
            seed = seed * 31 + c;
        }

        return seed & 0xffff;
    }

    /// <summary>Projects per rule: one, or RULES_RUNS for a longer local soak.</summary>
    private static readonly int Runs = int.TryParse(Environment.GetEnvironmentVariable("RULES_RUNS"), out var n) ? n : 1;

    /// <summary>A small random project that uses the rule from the start.</summary>
    private static Schedule Project(string rule, Random rng)
    {
        var s = rule == "calendars" ? CalendarSchedule(rng) : NewSchedule(4);
        for (var i = 0; i < 24; i++)
        {
            s.AddEvent("e" + i, rng.Next(4), H(rng.Next(8) == 0 ? 0 : rng.Next(1, 14)), rng.Next(3) == 0 ? D(4 + rng.Next(8), 8 + rng.Next(9)) : null);
        }

        for (var i = 0; i < 26; i++)
        {
            var from = rng.Next(24);
            var to = rng.Next(24);
            if (from != to && s.LagOf(from, to) is null)
            {
                s.TryAddDependency(from, to, Lag(rule, rng), Type(rule, rng), out _);
            }
        }

        if (rule == "backward")
        {
            s.SetDirection(ScheduleDirection.Backward, D(25, 17));
        }

        for (var i = 0; i < 6; i++)
        {
            Rule(s, null, rule, rng.Next(24), rng);
        }

        s.ScheduleAll();
        s.TrackCriticalPath = true;
        return s;
    }

    /// <summary>0.6 part 2: four resources on calendars with breaks, a shutdown, holidays and a worked Saturday.</summary>
    private static Schedule CalendarSchedule(Random rng)
    {
        var s = new Schedule(Calendars[0], D(4, 8));
        s.AddResource("R0");
        s.AddResource("R1", Calendars[1]);
        s.AddResource("R2", Calendars[2]);
        s.AddResource("R3", Calendars[3]);
        return s;
    }

    /// <summary>The calendars the "calendars" rule uses: on resources, and set on events by random edits.</summary>
    internal static readonly WorkCalendar[] Calendars = MakeCalendars();

    private static WorkCalendar[] MakeCalendars()
    {
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var lunch = new WorkCalendar(new[] { new WorkInterval(H(8), H(12)), new WorkInterval(H(13), H(17)) }, weekdays);
        lunch.AddHoliday(D(6, 0));
        lunch.AddException(new CalendarException("Stocktake", D(9, 0), D(9, 0), working: true, new[] { new WorkInterval(H(9), H(13)) }));
        var shifts = new WorkCalendar(new[] { new WorkInterval(H(6), H(10)), new WorkInterval(H(10.5), H(14)), new WorkInterval(H(15), H(22)) }, weekdays);
        shifts.AddException(new CalendarException("Shutdown", D(11, 0), D(15, 0)));
        var nights = new WorkCalendar(new[] { new WorkInterval(H(0), H(4)), new WorkInterval(H(20), H(24)) }, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday);
        nights.AddException(new CalendarException("Holiday", D(13, 0), D(13, 0)));
        var standard = WorkCalendar.Standard();
        standard.AddException(new CalendarException("Overtime Saturday", D(16, 0), D(16, 0), working: true));
        standard.AddHoliday(D(18, 0));
        return new[] { standard, lunch, shifts, nights };
    }

    private static TimeSpan Lag(string rule, Random rng) => H(rng.Next(3) == 0 ? rng.Next(-4, 5) : 0) * (rule == "types" || rng.Next(2) == 0 ? 1 : 0);

    private static DependencyType Type(string rule, Random rng) =>
        rule == "types" || rng.Next(4) == 0 ? (DependencyType)rng.Next(4) : DependencyType.FinishToStart;

    private static DateTime Date(Random rng) => D(4 + rng.Next(14), rng.Next(24)).AddMinutes(rng.Next(4) * 15);

    /// <summary>Applies the rule under test to an event (through the history, when there is one).</summary>
    private static string Rule(Schedule s, EditHistory? h, string rule, int id, Random rng)
    {
        switch (rule)
        {
            case "pinned":
                if (s.Events[id].IsPinned && rng.Next(3) == 0)
                {
                    if (h is null) s.Unpin(id); else h.Unpin(id);
                    return "unpin " + id;
                }

                var at = rng.Next(2) == 0 ? (DateTime?)null : Date(rng);
                if (h is null) s.Pin(id, at); else h.Pin(id, at, rng.Next(3) == 0 ? rng.Next(4) : null);
                return "pin " + id;
            case "calendars":
                var calendar = rng.Next(3) == 0 ? null : Calendars[rng.Next(Calendars.Length)];
                if (h is null) s.SetCalendar(id, calendar); else h.SetCalendar(id, calendar);
                return "calendar " + id;
            case "alap":
                var type = rng.Next(3) == 0 ? ConstraintType.AsSoonAsPossible : ConstraintType.AsLateAsPossible;
                if (h is null) s.SetConstraint(id, type); else h.SetConstraint(id, type);
                return type + " " + id;
            case "types":
            case "backward":
                var any = (ConstraintType)rng.Next(8);
                var date = any is ConstraintType.AsSoonAsPossible or ConstraintType.AsLateAsPossible ? (DateTime?)null : Date(rng);
                if (h is null) s.SetConstraint(id, any, date); else h.SetConstraint(id, any, date);
                return any + " " + id;
            default:
                var kind = Enum.Parse<ConstraintType>(rule);
                var d = Date(rng);
                if (rng.Next(4) == 0)
                {
                    kind = ConstraintType.AsSoonAsPossible;
                }

                if (h is null) s.SetConstraint(id, kind, d); else h.SetConstraint(id, kind, d);
                return kind + " " + id;
        }
    }

    private static string Edit(Schedule s, EditHistory h, string rule, Random rng)
    {
        var id = LiveEvent(s, rng);
        switch (rng.Next(14))
        {
            case 0:
            case 1:
                h.Move(id, rng.Next(4) == 0 ? null : Date(rng), rng.Next(s.Resources.Count));
                return "move " + id;
            case 2:
                h.SetWork(id, H(rng.Next(6) == 0 ? 0 : rng.Next(1, 14)));
                return "work " + id;
            case 3:
            case 4:
            {
                var to = LiveEvent(s, rng);
                if (to == id || s.LagOf(id, to) is not null || s.CycleIfLinked(id, to).Length > 0)
                {
                    return "no link";
                }

                h.AddDependency(id, to, Lag(rule, rng), Type(rule, rng));
                return "link " + id + "->" + to;
            }

            case 5:
                if (s.SuccessorsOf(id).Count == 0)
                {
                    return "no unlink";
                }

                var succ = s.SuccessorsOf(id)[rng.Next(s.SuccessorsOf(id).Count)].To;
                switch (rng.Next(3))
                {
                    case 0:
                        h.RemoveDependency(id, succ);
                        return "unlink " + id + "->" + succ;
                    case 1:
                        h.SetLag(id, succ, H(rng.Next(-4, 5)));
                        return "lag " + id + "->" + succ;
                    default:
                        h.SetDependencyType(id, succ, (DependencyType)rng.Next(4));
                        return "type " + id + "->" + succ;
                }

            case 6:
            case 7:
            case 8:
                return Rule(s, h, rule, id, rng);
            case 9:
                h.SetDeadline(id, rng.Next(3) == 0 ? null : Date(rng));
                return "deadline " + id;
            case 10:
                if (s.EventCount > 12)
                {
                    h.RemoveEvent(id);
                    return "remove " + id;
                }

                goto case 11;
            case 11:
                var added = h.AddEvent("n" + s.Events.Count, rng.Next(s.Resources.Count), H(rng.Next(1, 10)), rng.Next(2) == 0 ? Date(rng) : null);
                return "add " + added.Id;
            case 12:
            {
                var other = LiveEvent(s, rng);
                if (other == id)
                {
                    return "no group move";
                }

                h.MoveMany([(id, Date(rng), s.Events[id].ResourceId), (other, Date(rng), rng.Next(s.Resources.Count))]);
                return "move many " + id + "," + other;
            }

            default:
                if (rng.Next(6) == 0 && rule != "backward")
                {
                    h.Level();
                    return "level";
                }

                h.Undo();
                return "undo";
        }
    }

    private static int LiveEvent(Schedule s, Random rng)
    {
        while (true)
        {
            var id = rng.Next(s.Events.Count);
            if (!s.Events[id].IsRemoved)
            {
                return id;
            }
        }
    }

    /// <summary>The same inputs in a new schedule, not yet scheduled: the removed slots too, so ids match.</summary>
    private static Schedule Copy(Schedule s)
    {
        var copy = new Schedule(s.Calendar, s.ProjectStart);
        foreach (var r in s.Resources)
        {
            copy.AddResource(r.Name, r.Calendar);
        }

        foreach (var e in s.Events)
        {
            copy.AddEvent(e.Name, e.ResourceId, e.Work);
            copy.SetInputs(e.Id, EventInputs.Of(e));
        }

        foreach (var e in s.Events)
        {
            foreach (var d in s.SuccessorsOf(e.Id))
            {
                copy.AddDependency(d.From, d.To, d.Lag, d.Type);
            }
        }

        if (s.Direction == ScheduleDirection.Backward)
        {
            copy.SetDirection(ScheduleDirection.Backward, s.ProjectDeadline);
        }

        foreach (var e in s.Events)
        {
            if (e.IsRemoved)
            {
                copy.RemoveEvent(e.Id);
            }
        }

        return copy;
    }

    /// <summary>Every input and result of the live events, their dependencies, the resources and the project.</summary>
    private static string Snapshot(Schedule s) => string.Join(";", s.Events.Where(e => !e.IsRemoved).Select(e =>
            $"{e.Id},{e.ResourceId},{e.Start:O},es{e.EarlyStart:O},{e.End:O},{e.Lane},{e.Conflict},{e.Constraint},{e.ConstraintDate:O},{e.Deadline:O},{e.PinnedStart:O},{e.Work},cal{Array.IndexOf(Calendars, e.Calendar)}," +
            $"v{e.ConstraintViolated},c{e.Critical},s{e.Slack},ls{e.LateStart:O}," +
            string.Join("/", s.PredecessorsOf(e.Id).Select(d => $"{d.From}+{d.Lag}{d.Type}").OrderBy(x => x, StringComparer.Ordinal))))
        + "|" + string.Join(",", s.Resources.Select(r => $"{r.LaneCount}:{r.ConflictCount}")) + "|" + s.ConflictCount + "|" + s.DependencyCount
        + "|" + s.EventCount + "|" + s.ProjectEnd.ToString("O") + "|" + s.FirstStart.ToString("O");

    /// <summary>The first event that differs, for the failure message.</summary>
    private static string Diff(string a, string b)
    {
        var x = a.Split(';');
        var y = b.Split(';');
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            if (x[i] != y[i])
            {
                return x[i];
            }
        }

        return a.Length > 300 ? a[^300..] : a;
    }
}
