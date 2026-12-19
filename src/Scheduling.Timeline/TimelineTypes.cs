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
    public override string ToString() => "DependencyRequestArgs " + TimeText.Int(From) + " → " + TimeText.Int(To);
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

/// <summary>What an edit ran into (<see cref="ConflictArgs.Kind"/>).</summary>
public enum ConflictKind
{
    /// <summary>An event's date rule can no longer be met (<see cref="ScheduledEvent.ConstraintViolated"/>).</summary>
    Constraint,

    /// <summary>A pinned event now breaks one of its links (or breaks it by more).</summary>
    PinnedLink,

    /// <summary>The link asked for would close a loop: it has not been made.</summary>
    Loop,

    /// <summary>The edited event now overlaps another on one of its rows.</summary>
    Overlap,
}

/// <summary>What a <see cref="ConflictFix"/> does.</summary>
public enum ConflictFixKind
{
    /// <summary>Takes the event's date rule away (as soon as possible).</summary>
    RemoveConstraint,

    /// <summary>Pins the event: on its date, or where it was put.</summary>
    Pin,

    /// <summary>Removes a link: the broken one, or the one that closes the loop (and then makes the new link).</summary>
    DropLink,

    /// <summary>Levels the resource the overlap is on.</summary>
    LevelResource,

    /// <summary>Takes the edit back.</summary>
    Cancel,
}

/// <summary>One way out of a conflict, for the host's dialog: a button label, what it will do in plain words, and the action.</summary>
public sealed class ConflictFix
{
    internal ConflictFix(ConflictFixKind kind, string label, string consequence, Action apply)
    {
        Kind = kind;
        Label = label;
        Consequence = consequence;
        Apply = apply;
    }

    public ConflictFixKind Kind { get; }

    /// <summary>Short, for a button: “Remove the constraint”.</summary>
    public string Label { get; }

    /// <summary>What happens then, in a sentence.</summary>
    public string Consequence { get; }

    /// <summary>
    /// Applies the fix: with the edit, one undo step (Cancel takes the edit back). Does nothing once another edit has
    /// been made since, or when called a second time.
    /// </summary>
    public Action Apply { get; }
}

/// <summary>
/// An edit ran into a rule (<see cref="TimelineOptions.OnConflict"/>): what happened and the ways out. The edit has been
/// made (a loop excepted: that link is not made until a fix makes it); the host shows its own dialog and calls one
/// fix's <see cref="ConflictFix.Apply"/>. Calling none keeps the edit as it is.
/// </summary>
public sealed class ConflictArgs
{
    internal ConflictArgs(ConflictKind kind, int eventId, int? otherEventId, string message, IReadOnlyList<ConflictFix> fixes)
    {
        Kind = kind;
        EventId = eventId;
        OtherEventId = otherEventId;
        Message = message;
        Fixes = fixes;
    }

    public ConflictKind Kind { get; }

    /// <summary>The event the conflict is about: the one whose rule breaks, the pinned one, the link's successor, the one that overlaps.</summary>
    public int EventId { get; }

    /// <summary>The other event in it, if there is one: what pushes it, the other end of the link, what it overlaps.</summary>
    public int? OtherEventId { get; }

    /// <summary>What happened, in a sentence, for the dialog's text.</summary>
    public string Message { get; }

    /// <summary>The ways out, the last of them Cancel.</summary>
    public IReadOnlyList<ConflictFix> Fixes { get; }

    /// <summary>Below the left end of the event's bar, in client pixels (0 when it is not on screen): where a popover can go.</summary>
    public double ClientX { get; internal set; }

    /// <summary>See <see cref="ClientX"/>.</summary>
    public double ClientY { get; internal set; }
}

/// <summary>
/// 0.9.3: a size for <see cref="TimelineOptions.InitialViewport"/>: the timeline's whole box (the grid and the time area), in
/// CSS pixels.
/// </summary>
public sealed record TimelineViewport(double Width, double Height)
{
    /// <summary>
    /// 0.10.0: the time the first render opens on, <see cref="At"/> of the way across the time area, as
    /// <see cref="TimelineModel.GoTo"/> places it (null: the start of the axis, as before). A page's scroll box starts at 0 before
    /// its scripts run, so the first render offsets the header and the body instead (the stylesheet works the offset out from the
    /// box's real width, so a phone's narrower time area opens on the same time); timeline.mjs turns it into the real scroll
    /// position when it attaches, in the same frame. Pass the time the host's own <see cref="TimelineModel.GoTo"/> after mount
    /// asks for (today at 08:00, say): that call then has nothing left to do.
    /// </summary>
    public DateTime? Start { get; init; }

    /// <summary>
    /// 0.10.0: open on now (<see cref="TimelineOptions.Now"/>, else the clock when the model is made), as
    /// <see cref="TimelineModel.GoToToday"/> places it; that call then does nothing while the view has not moved. A publish-time
    /// prerender's now is when it was made: the browser's first render uses its own, and the offset in the page follows it
    /// before the first frame (a site that rebuilds daily stays on the right day). <see cref="Start"/> wins when both are set.
    /// </summary>
    public bool Today { get; init; }

    /// <summary>0.10.0: how far across the time area <see cref="Start"/> or <see cref="Today"/> opens (0 to 1; a third, as GoTo).</summary>
    public double At { get; init; } = 1.0 / 3;

    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "TimelineViewport " + TimeText.Num(Width, 0) + " x " + TimeText.Num(Height, 0);
}
