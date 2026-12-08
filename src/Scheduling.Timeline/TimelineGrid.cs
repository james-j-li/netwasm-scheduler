namespace Scheduling.Timeline;

/// <summary>What a row of the timeline is: a resource, or the header of a group of them.</summary>
public enum RowKind
{
    /// <summary>One resource: its cells on the left, its bars on the right.</summary>
    Resource,

    /// <summary>A group's header (<see cref="TimelineModel.GroupBy"/>): a chevron, the name, a count, and a load strip across the time.</summary>
    Group,
}

/// <summary>The order of a sorted column: <see cref="TimelineModel.Sort"/>.</summary>
public enum SortDirection
{
    /// <summary>Not sorted: resources in the order they were added (their ids).</summary>
    None,

    /// <summary>A to Z, smallest first.</summary>
    Ascending,

    /// <summary>Z to A, largest first.</summary>
    Descending,
}

/// <summary>What <see cref="TimelineModel.EventFilter"/> does to the events it filters out.</summary>
public enum FilterMode
{
    /// <summary>They are not drawn (their dependency lines neither).</summary>
    Hide,

    /// <summary>They are drawn faint (25%) and the rubber band does not pick them.</summary>
    Dim,
}

/// <summary>How a row places events that overlap: <see cref="TimelineModel.SetLayout"/>.</summary>
public enum EventLayout
{
    /// <summary>Each overlap gets a lane of its own and the row grows (the default).</summary>
    Stack,

    /// <summary>The row keeps one row's height and its lanes get thinner (down to 10 px; past that they overlap the last).</summary>
    Pack,

    /// <summary>The row keeps one row's height and overlapping bars are drawn over each other, offset by 4 px.</summary>
    Overlap,
}

/// <summary>What a grid column shows: <see cref="TimelineColumn.Kind"/>.</summary>
public enum ColumnKind
{
    /// <summary>The resource's name, with its calendar, its conflict count and its lanes: the 0.4 label.</summary>
    Name,

    /// <summary>Text from <see cref="TimelineColumn.Value"/>.</summary>
    Text,

    /// <summary>A number from <see cref="TimelineColumn.Value"/>: right-aligned, tabular figures; sorted as numbers.</summary>
    Number,

    /// <summary>A pill with <see cref="TimelineColumn.Value"/>, in the tone of <see cref="TimelineColumn.Tone"/>.</summary>
    Badge,

    /// <summary>A circle with initials on one of the eight category colours, then the name (and <see cref="TimelineColumn.Detail"/> below it, Default and Comfortable density).</summary>
    Avatar,

    /// <summary>A thin track: the work booked in the rendered time range against the working time there, the part over 100% in the conflict colour, and a percentage.</summary>
    Load,
}

/// <summary>Where a cell's content sits.</summary>
public enum ColumnAlign
{
    /// <summary>Left (the default except for numbers).</summary>
    Start,

    /// <summary>Centred.</summary>
    Center,

    /// <summary>Right (the default for <see cref="ColumnKind.Number"/> and <see cref="ColumnKind.Load"/>).</summary>
    End,
}

/// <summary>
/// One column of the resource grid on the left (<see cref="TimelineOptions.Columns"/>). Cells are
/// rebuilt only when their text changes: keep <see cref="Value"/> a cheap read of the resource (its
/// name, its <see cref="Resource.Tag"/>), and call <see cref="TimelineModel.RefreshGrid"/> after the
/// data behind it changes.
/// </summary>
public sealed class TimelineColumn
{
    /// <summary>The column's name for <see cref="TimelineModel.Sort"/> and <see cref="TimelineModel.SetColumnWidth"/>.</summary>
    public required string Id { get; init; }

    /// <summary>The text in the header row.</summary>
    public string Header { get; init; } = "";

    /// <summary>The starting width in pixels.</summary>
    public int Width { get; init; } = 120;

    /// <summary>How narrow dragging its edge can make it.</summary>
    public int MinWidth { get; init; } = 48;

    public ColumnKind Kind { get; init; } = ColumnKind.Text;

    /// <summary>The cell's text (for Name and Avatar, the name; null takes the resource's name). Not used by Load.</summary>
    public Func<Resource, string?>? Value { get; init; }

    /// <summary>For <see cref="ColumnKind.Badge"/>: the pill's tone (Neutral by default).</summary>
    public Func<Resource, RangeTone>? Tone { get; init; }

    /// <summary>For <see cref="ColumnKind.Avatar"/>: a muted second line under the name; and which of the eight category colours (0-7) the circle takes, by default from the name.</summary>
    public Func<Resource, string?>? Detail { get; init; }

    /// <summary>For <see cref="ColumnKind.Avatar"/>: the circle's colour, 0-7 (values outside wrap); by default from the name.</summary>
    public Func<Resource, int>? Colour { get; init; }

    /// <summary>
    /// Clicking the header sorts by it (ascending, descending, off). A Load column sorts by booked over available
    /// time on screen when the sort is made (rows do not move as you scroll).
    /// </summary>
    public bool Sortable { get; init; } = true;

    /// <summary>The order to sort in; by default the cell text (numbers as numbers), ignoring case.</summary>
    public Comparison<Resource>? Compare { get; init; }

    /// <summary>Where the content sits; numbers and loads default to the right.</summary>
    public ColumnAlign? Align { get; init; }

    /// <summary>The 0.4 label column: "Resource", 220 px.</summary>
    public static TimelineColumn Name(string header = "Resource", int width = TimelineModel.LabelWidth) =>
        new() { Id = "name", Header = header, Width = width, MinWidth = 96, Kind = ColumnKind.Name };

    internal ColumnAlign EffectiveAlign => Align ?? (Kind is ColumnKind.Number or ColumnKind.Load ? ColumnAlign.End : ColumnAlign.Start);

    internal bool CanSort => Sortable;

    /// <summary>A short description (for logs).</summary>
    public override string ToString() => Id;
}
