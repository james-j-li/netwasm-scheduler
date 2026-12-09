namespace Scheduling.Timeline;

// 0.7.0: the host callbacks' arguments. Plain classes (a record's equality, hashing and printing are code in the
// download), made only by the callbacks' own class, which a host that sets none of them does not carry.

/// <summary>What a drag on empty space does: <see cref="TimelineOptions.SelectMode"/>.</summary>
public enum SelectMode
{
    /// <summary>It makes an event there (as every release before 0.7).</summary>
    Create,

    /// <summary>
    /// It only draws the range and calls <see cref="TimelineOptions.OnSelect"/> with it; nothing is made. The range
    /// stays drawn until it is cleared (Escape, a click elsewhere, <see cref="TimelineModel.ClearSelectionRange"/>),
    /// so a host can anchor a form to it.
    /// </summary>
    Report,
}

/// <summary>A click, double-click or tap on an event's bar: <see cref="TimelineOptions.OnEventClick"/>, <see cref="TimelineOptions.OnEventDoubleClick"/>.</summary>
public sealed class EventClickArgs
{
    internal EventClickArgs(ScheduledEvent e, int resourceId, DateTime time, double clientX, double clientY, bool touch, int keys)
    {
        Event = e;
        ResourceId = resourceId;
        Time = time;
        ClientX = clientX;
        ClientY = clientY;
        Touch = touch;
        Shift = (keys & 1) != 0;
        Ctrl = (keys & 2) != 0;
        Alt = (keys & 4) != 0;
    }

    /// <summary>The event's id.</summary>
    public int EventId => Event.Id;

    /// <summary>The event (read it, change it through the model).</summary>
    public ScheduledEvent Event { get; }

    /// <summary>The row the bar is on (an event on several resources has a bar on each).</summary>
    public int ResourceId { get; }

    /// <summary>The time under the pointer.</summary>
    public DateTime Time { get; }

    /// <summary>The pointer in client pixels, moved where a 320 × 300 px popup fits in the window.</summary>
    public double ClientX { get; }

    /// <summary>See <see cref="ClientX"/>.</summary>
    public double ClientY { get; }

    /// <summary>A finger or a pen, not a mouse.</summary>
    public bool Touch { get; }

    /// <summary>Shift was held.</summary>
    public bool Shift { get; }

    /// <summary>Ctrl (or Cmd) was held.</summary>
    public bool Ctrl { get; }

    /// <summary>Alt was held.</summary>
    public bool Alt { get; }

    /// <summary>
    /// For <see cref="TimelineOptions.OnEventDoubleClick"/>: set it to stop what the timeline would do next (rename in place,
    /// or <see cref="TimelineOptions.OnEditRequest"/>). Ignored for a single click.
    /// </summary>
    public bool Handled { get; set; }
}

/// <summary>The pointer came onto an event's bar or left it (with a finger: the bar was selected or let go): <see cref="TimelineOptions.OnEventHover"/>.</summary>
public sealed class EventHoverArgs
{
    internal EventHoverArgs(ScheduledEvent e, bool entered, double clientX, double clientY, bool touch)
    {
        Event = e;
        Entered = entered;
        ClientX = clientX;
        ClientY = clientY;
        Touch = touch;
    }

    public int EventId => Event.Id;

    public ScheduledEvent Event { get; }

    /// <summary>True when the pointer came onto the bar (a finger: selected it), false when it left (let it go).</summary>
    public bool Entered { get; }

    /// <summary>The pointer in client pixels (clamped like the other hooks; the bar's corner for a finger).</summary>
    public double ClientX { get; }

    public double ClientY { get; }

    public bool Touch { get; }
}

/// <summary>A click or a tap on empty chart space: <see cref="TimelineOptions.OnDateClick"/>.</summary>
public sealed class DateClickArgs
{
    internal DateClickArgs(DateTime time, DateTime snapped, int resourceId, bool working, double clientX, double clientY, bool touch, int keys)
    {
        Time = time;
        SnappedTime = snapped;
        ResourceId = resourceId;
        IsWorkingTime = working;
        ClientX = clientX;
        ClientY = clientY;
        Touch = touch;
        Shift = (keys & 1) != 0;
        Ctrl = (keys & 2) != 0;
        Alt = (keys & 4) != 0;
    }

    /// <summary>The time under the pointer, exactly.</summary>
    public DateTime Time { get; }

    /// <summary>The time snapped to the zoom's step (5 or 15 minutes; an hour at Weeks zoom).</summary>
    public DateTime SnappedTime { get; }

    /// <summary>The resource whose row it is.</summary>
    public int ResourceId { get; }

    /// <summary>Whether <see cref="Time"/> is working time on that resource's calendar.</summary>
    public bool IsWorkingTime { get; }

    public double ClientX { get; }

    public double ClientY { get; }

    public bool Touch { get; }

    public bool Shift { get; }

    public bool Ctrl { get; }

    public bool Alt { get; }
}

/// <summary>
/// A range drawn on empty space: <see cref="TimelineOptions.CanSelect"/> while it is drawn, <see cref="TimelineOptions.OnSelect"/>
/// when it is let go (in <see cref="SelectMode.Report"/>), <see cref="TimelineOptions.OnUnselect"/> when it is cleared.
/// </summary>
public sealed class SelectArgs
{
    internal SelectArgs(DateTime start, DateTime end, int resourceId, bool touch, DateTime workingStart)
    {
        WorkingStart = workingStart;
        Start = start;
        End = end;
        ResourceId = resourceId;
        Touch = touch;
    }

    /// <summary>Where it starts, snapped to the zoom's step.</summary>
    public DateTime Start { get; }

    /// <summary>Where it ends, snapped (after <see cref="Start"/>).</summary>
    public DateTime End { get; }

    /// <summary>The row it was drawn on.</summary>
    public int ResourceId { get; }

    /// <summary>
    /// 0.7.0 part 2: where an event created from this range would start: <see cref="Start"/>, or the next working time of the
    /// row's calendar when the range starts in time off (the engine moves a new event there). Show it before creating.
    /// </summary>
    public DateTime WorkingStart { get; }

    /// <summary>Drawn with a finger (a long press, then a drag).</summary>
    public bool Touch { get; }

    /// <summary>The drawn range in client pixels (zero while it is still being drawn): a host anchors its form to it.</summary>
    public double Left { get; internal set; }

    public double Top { get; internal set; }

    public double Width { get; internal set; }

    public double Height { get; internal set; }
}

/// <summary>Which edge of a bar a resize moves: <see cref="DragArgs.Edge"/>.</summary>
public enum DragEdge
{
    /// <summary>Not a resize: the whole bar moves.</summary>
    None,

    /// <summary>The start (the left edge): the end stays.</summary>
    Start,

    /// <summary>The end (the right edge): the work changes.</summary>
    End,
}

/// <summary>
/// A bar moved or resized, by mouse, finger or keyboard: <see cref="TimelineOptions.OnDragStart"/>, <see cref="TimelineOptions.OnDragMove"/>,
/// <see cref="TimelineOptions.OnDragEnd"/> and the <c>OnResize...</c> three. The same object goes to the start, every move and
/// the end of one drag, so a host may keep it.
/// </summary>
public sealed class DragArgs
{
    private readonly TimelineModel _model;
    private long _recorded = -1;
    private int _undoCount;

    internal DragArgs(TimelineModel model, ScheduledEvent e, int resourceId, DragEdge edge, bool touch, bool keyboard)
    {
        _model = model;
        Event = e;
        Edge = edge;
        Touch = touch;
        Keyboard = keyboard;
        OldStart = Start = e.Start;
        OldWork = Work = e.Work;
        OldResourceId = ResourceId = resourceId;
    }

    public int EventId => Event.Id;

    /// <summary>The event (during the drag it is still where it was: the bar alone moves).</summary>
    public ScheduledEvent Event { get; }

    /// <summary>The edge a resize moves; <see cref="DragEdge.None"/> for a move.</summary>
    public DragEdge Edge { get; }

    /// <summary>A finger (a long press, or a handle of the selected bar), not a mouse.</summary>
    public bool Touch { get; }

    /// <summary>An arrow key, + or -: a start and an end around one step, with no moves between.</summary>
    public bool Keyboard { get; }

    /// <summary>Where it started before the drag.</summary>
    public DateTime OldStart { get; }

    /// <summary>Its work before the drag.</summary>
    public TimeSpan OldWork { get; }

    /// <summary>The row it was dragged from.</summary>
    public int OldResourceId { get; }

    /// <summary>Where it would start if let go now (snapped); after the end, where it starts.</summary>
    public DateTime Start { get; internal set; }

    /// <summary>Its work if let go now; after the end, its work.</summary>
    public TimeSpan Work { get; internal set; }

    /// <summary>The row under it now; after the end, the row it is on.</summary>
    public int ResourceId { get; internal set; }

    /// <summary>For the start callbacks: set it to stop the drag before anything moves (the bar goes back).</summary>
    public bool Cancel { get; set; }

    /// <summary>
    /// For the end callbacks: whether the edit was made. False when <see cref="TimelineOptions.CanEdit"/> or a rule refused it,
    /// when Escape cancelled it, or when the bar was let go where it began.
    /// </summary>
    public bool Committed { get; internal set; }

    /// <summary>
    /// After a committed end: undoes it, as one step. Safe to call once (later calls do nothing), and does nothing if anything
    /// was edited or undone since. Returns whether it undid.
    /// </summary>
    public bool Revert()
    {
        if (!Committed || _recorded < 0 || _model.History.Recorded != _recorded || _model.History.UndoCount != _undoCount || !_model.History.CanUndo)
        {
            return false;
        }

        _recorded = -1;
        _model.Undo();
        return true;
    }

    internal void Settled()
    {
        _recorded = _model.History.Recorded;
        _undoCount = _model.History.UndoCount;
    }
}

/// <summary>
/// 0.7.0 part 2: an event moved from one timeline to another (<see cref="TimelineOptions.OnEventLeave"/> on the one it left,
/// <see cref="TimelineOptions.OnEventReceive"/> on the one it came to).
/// </summary>
public sealed class EventTransferArgs(TimelineModel from, TimelineModel to, int oldEventId, int newEventId, string name, int resourceId, DateTime start, TimeSpan work, bool touch)
{
    /// <summary>The timeline it left.</summary>
    public TimelineModel From { get; } = from;

    /// <summary>The timeline it came to.</summary>
    public TimelineModel To { get; } = to;

    /// <summary>Its id in <see cref="From"/> (deleted there; an undo there brings it back).</summary>
    public int OldEventId { get; } = oldEventId;

    /// <summary>Its id in <see cref="To"/>.</summary>
    public int NewEventId { get; } = newEventId;

    /// <summary>Its name.</summary>
    public string Name { get; } = name;

    /// <summary>The resource in <see cref="To"/> it was dropped on.</summary>
    public int ResourceId { get; } = resourceId;

    /// <summary>Where it starts in <see cref="To"/> (snapped).</summary>
    public DateTime Start { get; } = start;

    /// <summary>Its work.</summary>
    public TimeSpan Work { get; } = work;

    /// <summary>Whether a finger moved it.</summary>
    public bool Touch { get; } = touch;
}

/// <summary>What is selected changed: <see cref="TimelineOptions.OnSelectionChanged"/>.</summary>
public sealed class SelectionChangedArgs
{
    internal SelectionChangedArgs(IReadOnlyList<int> ids, int? primary, (int From, int To)? link, bool selecting, bool touch)
    {
        Touch = touch;
        EventIds = ids;
        PrimaryId = primary;
        SelectedLink = link;
        SelectionMode = selecting;
    }

    /// <summary>Every selected event (empty when none is).</summary>
    public IReadOnlyList<int> EventIds { get; }

    /// <summary>The primary one (the one the keyboard and the handles act on).</summary>
    public int? PrimaryId { get; }

    /// <summary>The selected dependency line, if one is.</summary>
    public (int From, int To)? SelectedLink { get; }

    /// <summary>Whether the touch selection mode is on (taps add and remove): <see cref="TimelineModel.SelectionMode"/>.</summary>
    public bool SelectionMode { get; }

    /// <summary>Whether the last pointer on the timeline was a finger or a pen (false after a mouse, a key or the wheel).</summary>
    public bool Touch { get; }
}

/// <summary>The time on screen changed (a scroll or a zoom that settled): <see cref="TimelineOptions.OnVisibleRangeChanged"/>.</summary>
public sealed class VisibleRangeArgs
{
    internal VisibleRangeArgs(DateTime start, DateTime end, double scale, string? preset, bool touch)
    {
        Touch = touch;
        Start = start;
        End = end;
        Scale = scale;
        Preset = preset;
    }

    /// <summary>The time at the left edge of the chart.</summary>
    public DateTime Start { get; }

    /// <summary>The time at the right edge.</summary>
    public DateTime End { get; }

    /// <summary>Pixels an hour.</summary>
    public double Scale { get; }

    /// <summary>The zoom preset's name ("Hours", "Days", ...) when the scale is one, else null.</summary>
    public string? Preset { get; }

    /// <summary>Whether a finger moved it (a swipe or a pinch): the last pointer on the timeline was touch or a pen.</summary>
    public bool Touch { get; }
}

/// <summary>A resource added, renamed or removed (by the model's methods, or an undo of them): <see cref="TimelineOptions.OnResourceAdded"/> and the others.</summary>
public sealed class ResourceArgs
{
    internal ResourceArgs(Resource resource, string? oldName)
    {
        Resource = resource;
        OldName = oldName;
    }

    public int ResourceId => Resource.Id;

    public Resource Resource { get; }

    /// <summary>For a rename: the name it had.</summary>
    public string? OldName { get; }
}

/// <summary>0.7.0 part 2: what <see cref="TimelineOptions.OnExport"/> is told about.</summary>
public enum ExportKind
{
    /// <summary>Comma-separated values: the events, or the grid's rows as shown.</summary>
    Csv,

    /// <summary>A picture of the chart (one per tile when it is too big for one).</summary>
    Png,

    /// <summary>The print layout, about to go to the browser's print dialog (and from there to a printer or a PDF).</summary>
    Print,

    /// <summary>An iCalendar file.</summary>
    Ics,
}

/// <summary>0.7.0 part 2: a file about to be saved (<see cref="TimelineOptions.OnExport"/>).</summary>
public sealed class ExportArgs(TimelineModel timeline, ExportKind kind, string fileName, string mediaType, string? text, string? dataUrl)
{
    public TimelineModel Timeline { get; } = timeline;

    public ExportKind Kind { get; } = kind;

    /// <summary>The name it is saved under ("plan.csv", "plan-2.png").</summary>
    public string FileName { get; } = fileName;

    public string MediaType { get; } = mediaType;

    /// <summary>The text of a text file (CSV, iCalendar); null for a picture.</summary>
    public string? Text { get; } = text;

    /// <summary>A picture as a data: URL (base64 PNG); null for text and for <see cref="ExportKind.Print"/>.</summary>
    public string? DataUrl { get; } = dataUrl;

    /// <summary>Set it to keep the browser from saving (or printing) it: the host takes care of it.</summary>
    public bool Handled { get; set; }
}
