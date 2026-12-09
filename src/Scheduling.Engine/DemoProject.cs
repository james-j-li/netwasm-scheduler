using System;

namespace Scheduling;

/// <summary>
/// A generated project for demos and benchmarks: resources with jobs of four steps each, every step
/// on a random resource and depending on the step before it. Deterministic for a seed, on every
/// runtime (its own generator, not <see cref="Random"/>).
/// </summary>
public static class DemoProject
{
    /// <param name="resources">Rows on the timeline.</param>
    /// <param name="eventsPerResource">Average events per row; the total is rounded to whole jobs.</param>
    /// <param name="weeks">How far the jobs' start dates spread.</param>
    /// <param name="shifts">
    /// Give some crews their own calendar: Paint works an early shift (06:00-14:00), Logistics works
    /// Saturdays too (07:00-15:00, Monday to Saturday). The others work the standard 08:00-17:00 week.
    /// </param>
    /// <param name="rules">
    /// Put every 0.6 rule in play: the links between steps take all four types (some with a lead), and some
    /// steps get a deadline, a "finish no later than" or "must start on" date, a pin, or "as late as possible"; 0.6 part 2
    /// adds a second resource (half time, or full time and effort-driven), a split and buffers to some.
    /// </param>
    public static Schedule Create(int resources, int eventsPerResource, int weeks = 12, int seed = 1, DateTime? start = null, bool shifts = false, bool rules = false)
    {
        const int stepsPerJob = 4;
        var projectStart = start ?? new DateTime(2027, 1, 4, 8, 0, 0); // a Monday
        var schedule = new Schedule(WorkCalendar.Standard(), projectStart);
        var rng = new SplitMix(seed);

        for (var r = 0; r < resources; r++)
        {
            var crew = Crews[r % Crews.Length];
            var calendar = !shifts ? null : crew switch
            {
                "Paint" => EarlyShift,
                "Logistics" => SixDays,
                _ => null,
            };
            schedule.AddResource(crew + " " + Invariant.Pad(r / Crews.Length + 1, 3), calendar);
        }

        var jobs = resources * eventsPerResource / stepsPerJob;
        var spreadDays = Math.Max(1, weeks * 7 - 14); // leave room for the last jobs' later steps
        for (var j = 0; j < jobs; j++)
        {
            var firstStart = projectStart.AddDays(rng.Next(spreadDays)).Date + TimeSpan.FromHours(8 + rng.Next(8));
            var previous = -1;
            for (var k = 0; k < stepsPerJob; k++)
            {
                var work = TimeSpan.FromHours(2 + rng.Next(15)); // 2-16 working hours
                var e = schedule.AddEvent(
                    "Job " + (j + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " · " + Steps[k],
                    rng.Next(resources),
                    work,
                    k == 0 ? firstStart : null);
                if (previous >= 0)
                {
                    if (rules)
                    {
                        schedule.AddDependency(previous, e.Id, j % 7 == 0 ? TimeSpan.FromHours(-1) : TimeSpan.Zero, (DependencyType)((j + k) % 4));
                    }
                    else
                    {
                        schedule.AddDependency(previous, e.Id);
                    }
                }

                if (rules)
                {
                    // Set without rescheduling: ScheduleAll below places everything once.
                    var inputs = EventInputs.Of(e);
                    var rule = (j * 4 + k) % 60;
                    inputs = rule switch
                    {
                        3 => inputs.WithDeadline(firstStart.AddDays(4)),
                        10 => inputs.WithConstraint(ConstraintType.FinishNoLaterThan, firstStart.AddDays(3)),
                        17 => inputs.WithPin(firstStart.AddDays(1)),
                        26 => inputs.WithConstraint(ConstraintType.MustStartOn, firstStart.AddDays(2)),
                        39 => inputs.WithConstraint(ConstraintType.AsLateAsPossible, null),
                        5 when resources > 1 => inputs.WithAssignments(e.ResourceId, 1, [new Assignment((e.ResourceId + 1) % resources, 0.5)]),
                        21 => inputs.WithSplits([new EventSplit(TimeSpan.FromHours(1), TimeSpan.FromHours(4))]),
                        33 => inputs.WithBuffers(TimeSpan.FromHours(1), TimeSpan.FromHours(2)),
                        47 when resources > 3 => inputs.WithAssignments(e.ResourceId, 1, [new Assignment((e.ResourceId + 3) % resources, 1)]).WithEffortDriven(true),
                        _ => inputs,
                    };
                    schedule.SetInputs(e.Id, inputs);
                }

                previous = e.Id;
            }
        }

        schedule.ScheduleAll();
        return schedule;
    }

    private static readonly string[] Crews = ["Assembly", "Welding", "Paint", "Electrical", "QA", "Logistics", "Machining", "Packing"];

    private static readonly WorkCalendar EarlyShift = new(
        TimeSpan.FromHours(6), TimeSpan.FromHours(14),
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday);

    private static readonly WorkCalendar SixDays = new(
        TimeSpan.FromHours(7), TimeSpan.FromHours(15),
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday);

    private static readonly string[] Steps = ["Prepare", "Build", "Finish", "Inspect"];

    /// <summary>SplitMix64: small, fast and the same everywhere.</summary>
    private sealed class SplitMix(int seed)
    {
        private ulong _state = (ulong)seed * 0x9E3779B97F4A7C15UL + 1;

        public int Next(int maxExclusive)
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)(z % (ulong)maxExclusive);
        }
    }
}
