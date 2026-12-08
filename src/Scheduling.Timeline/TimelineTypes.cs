namespace Scheduling.Timeline;

/// <summary>
/// A double-click on a dependency line, or Enter while one is selected: the host may open its own editor
/// for the link (its lag, or removing it) at <see cref="ClientX"/>, <see cref="ClientY"/> (client pixels).
/// </summary>
public sealed record DependencyRequestArgs(int From, int To, double ClientX, double ClientY)
{
    /// <summary>Which ends the link ties (its lag is <c>Schedule.LagOf(From, To)</c>).</summary>
    public DependencyType Type { get; init; }

    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "DependencyRequestArgs " + From.ToString(System.Globalization.CultureInfo.InvariantCulture) + " → " + To.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// What a bar shows, from <see cref="TimelineOptions.BarContent"/>: its <see cref="Label"/> (instead of the
/// event's name), a second line (<see cref="Detail"/>, shown at Comfortable density only), a short pill at
/// its right end (<see cref="Badge"/>, when the bar is wide enough) and classes added to the bar
/// (<see cref="CssClass"/>). Compared by value: a bar whose content is equal keeps its element.
/// </summary>
public readonly record struct BarContent(string Label, string? Detail = null, string? Badge = null, string? CssClass = null)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Label;
}

/// <summary>How a time range is tinted: the --tl-range-&lt;tone&gt; tokens.</summary>
public enum RangeTone
{
    /// <summary>A quiet grey: a holiday, a shutdown.</summary>
    Neutral,

    /// <summary>The accent colour: a sprint, a phase.</summary>
    Accent,

    /// <summary>Amber: maintenance, a freeze.</summary>
    Warning,

    /// <summary>Red: an outage, a deadline.</summary>
    Danger,
}

/// <summary>
/// A named stretch of time drawn behind the bars (<see cref="TimelineModel.Ranges"/>): across every row
/// when <see cref="ResourceId"/> is null, else inside that resource's row. A range with
/// <see cref="Start"/> equal to <see cref="End"/> is a deadline: a line with a flag. Ranges are shown, not
/// scheduled: the engine does not see them.
/// </summary>
public sealed record TimeRange(string Id, string Name, DateTime Start, DateTime End, int? ResourceId = null, RangeTone Tone = RangeTone.Neutral)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Id;

    /// <summary>No length: a deadline, drawn as a line with a flag.</summary>
    public bool IsDeadline => End <= Start;
}

/// <summary>
/// A time range on screen: kept by key (the same instance while nothing about it changed), positioned in
/// body pixels (for a resource's range, inside its row). A deadline has no width.
/// </summary>
public sealed record RangeBand(string Key, TimeRange Range, int X, int Width, string Classes)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Key;
}
