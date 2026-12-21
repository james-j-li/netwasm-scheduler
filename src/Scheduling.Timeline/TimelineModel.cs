using System.Diagnostics;
using System.Globalization;
using System.Text;
using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

/// <summary>A zoom level: how many pixels an hour is, and what the header's two rows count in.</summary>
public sealed record Zoom(string Name, double PxPerHour, TickUnit Minor, TickUnit Major)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Name;
}

/// <summary>
/// A unit of the time header. The first four are the units of 0.4 (their values are kept); the rest came
/// with the continuous scale of 0.5. From finest to coarsest: FiveMinutes, QuarterHour, Hour, ThreeHours,
/// SixHours, Day, Week, Month, Quarter, Year.
/// </summary>
public enum TickUnit { Hour, Day, Week, Month, FiveMinutes, QuarterHour, ThreeHours, SixHours, Quarter, Year }

/// <summary>The rendered window: rows [RowStart, RowEnd) and body pixels [X0, X1). Quantized, so equal most frames.</summary>
public readonly record struct RenderWindow(int RowStart, int RowEnd, double X0, double X1)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "RenderWindow";

    /// <summary>The scale (px an hour) the window was worked out at: a zoom changes the window even where its pixels do not.</summary>
    public double Scale { get; init; }
}

/// <summary>
/// One bar on screen, positioned inside its row. The key is everything visible about it, so it changes
/// exactly when the bar must; where the row itself is does not count, so a row that moves keeps its bars.
/// </summary>
public sealed record Bar(string Key, int Id, double X, double Y, double Width, string Classes)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Key;

    /// <summary>How much of it is done, in whole percent (0-100): the filled part of the bar.</summary>
    public int Done { get; init; }

    /// <summary>What <see cref="TimelineOptions.BarContent"/> gave for it, or null without the hook.</summary>
    public BarContent? Content { get; init; }

    /// <summary>For a milestone, the room its label has to the right of the diamond (to the next bar, at most 160 px).</summary>
    public int LabelRoom { get; init; }

    /// <summary>A milestone: a diamond at its instant, its label beside it.</summary>
    public bool IsMilestone { get; init; }

    /// <summary>Its left edge in body pixels. A zoom moves a bar without rebuilding it: this changes, the key does not.</summary>
    public double X { get; internal set; } = X;

    /// <summary>Its width in pixels (changes with the zoom, like <see cref="X"/>).</summary>
    public double Width { get; internal set; } = Width;

    // Touched when X or Width changed on this kept instance: the element's style follows.
    internal Signal<int> Moved { get; } = new(0);

    // What else the key holds, so that an unchanged bar is found again without building its key.
    internal string? Name { get; init; }

    /// <summary>Its height in pixels when a Pack or Overlap layout sets one; 0 takes the density's bar height.</summary>
    public int Height { get; init; }

    // Its BarContent badge shows (the bar is 90 px or wider).
    internal bool HasBadge { get; init; }

    // When it starts and ends (ticks): a bar is kept through a zoom, never through an edit of its times, which
    // rebuilds it (its hover card, its glide from the old place).
    internal long Start { get; init; }

    internal long End { get; init; }

    // Its pin, constraint and deadline marks, as text (null: none): a change rebuilds the bar.
    internal string? Marks { get; init; }

    /// <summary>
    /// The resource row it is drawn on. An event on several resources has a bar on each; the one on its primary
    /// resource carries the selection, the others have the class "assist".
    /// </summary>
    public int Row { get; init; } = -1;

    /// <summary>A split event's parts: the style of each (left and width in percent of the bar; null: one piece).</summary>
    public string[]? Parts { get; init; }

    /// <summary>The style of its set-up buffer's tail, in percent of the bar (null: none).</summary>
    public string? BufferBefore { get; init; }

    /// <summary>The style of its clean-up buffer's tail (null: none).</summary>
    public string? BufferAfter { get; init; }

    /// <summary>Its units on this row in whole percent (100: full time).</summary>
    public int Units { get; init; } = 100;

    // Parts, buffers and units as text (null: none of them): a change rebuilds the bar.
    internal string? Shape { get; init; }

    // 0.9.4: what its classes and shape were made of (TimelineModel.BarsIn): the bits of every class, the classes the rules
    // and BarContent added, where its buffers end and its parts as the engine had them. Equal on the next re-render, the
    // classes and the shape are taken from here instead of being built again.
    internal long Look { get; init; }

    internal string? Ruled { get; init; }

    internal string? Css { get; init; }

    internal long BufferStart { get; init; }

    internal long BufferEnd { get; init; }

    internal DateTime[]? PartsAt { get; init; }
}

/// <summary>
/// One row on screen: a resource, or a group's header (<see cref="Kind"/>). The same instance for as long as
/// the row stays in the rendered window, so its bars are not rebuilt when a row above it grows, or the rows
/// are sorted or folded: only its position, a signal, changes.
/// </summary>
public sealed class Row(int index, int top, int height, int lanes)
{
    /// <summary>The resource id; -1 on a group header.</summary>
    public int Index { get; } = index;

    /// <summary>A resource row or a group header.</summary>
    public RowKind Kind { get; init; } = RowKind.Resource;

    /// <summary>Unique among the rows: the resource id, or below zero for a group header.</summary>
    public int Key { get; init; } = index;

    /// <summary>A group header's name (null on a resource row).</summary>
    public string? Group { get; init; }

    internal int GroupId { get; init; } = -1;

    /// <summary>The depth in a tree (0 at the top; 1 under a group header).</summary>
    public int Level { get; init; }

    /// <summary>A group header, or a resource with children in the tree: it has a chevron.</summary>
    public bool HasChildren { get; init; }

    /// <summary>1 while its children show, 0 while they are folded away.</summary>
    public Signal<int> Expanded { get; } = new(1);

    /// <summary>A group header's resource count.</summary>
    public Signal<int> Count { get; } = new(0);

    /// <summary>Its place in the row list (zebra stripes and aria-rowindex follow it).</summary>
    public Signal<int> Position { get; } = new(0);

    internal int ViewHint;

    public Signal<int> Top { get; } = new(top);

    public Signal<int> Height { get; } = new(height);

    public Signal<int> Lanes { get; } = new(lanes);

    /// <summary>How many of the resource's events overlap another (a count beside its name).</summary>
    public Signal<int> Conflicts { get; } = new(0);

    internal Dictionary<int, Bar> Bars = new(), NextBars = new();

    // What BarsIn returned last, handed back unchanged while a big edit defers rows off screen; Refresh
    // brings a deferred row up to date after the frame is painted.
    internal IReadOnlyList<Bar>? Last;

    internal Signal<int> Refresh { get; } = new(0);

    internal bool Stale;

    internal Dictionary<string, RangeBand> Ranges = new(), NextRanges = new();
}

/// <summary>
/// One tick of the time header. <see cref="Today"/> marks today's column (a pill on its label), and
/// <see cref="Weekend"/> a day the schedule's calendar does not work (a quieter label).
/// </summary>
public sealed record Tick(string Key, double X, double Width, string Label, bool Major, bool Today = false, bool Weekend = false)
{
    /// <summary>0.7.0 part 3: a note on the tick ("23 h" on a daylight saving day of the display zone), or null.</summary>
    public string? Mark { get; init; }

    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => Key;
}

/// <summary>How tall rows are: <see cref="TimelineOptions.Density"/>.</summary>
public enum TimelineDensity
{
    /// <summary>28 px rows, 20 px bars.</summary>
    Compact,

    /// <summary>36 px rows, 24 px bars (<see cref="TimelineModel.RowHeight"/>).</summary>
    Default,

    /// <summary>44 px rows, 30 px bars.</summary>
    Comfortable,
}

/// <summary>Row geometry for a density, in pixels: a row with one lane, each further lane, a bar, and the space above a bar.</summary>
public readonly record struct RowMetrics(int Row, int Lane, int Bar, int Padding)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "RowMetrics";
}

/// <summary>How bars are painted: <see cref="TimelineOptions.BarStyle"/>.</summary>
public enum BarStyle
{
    /// <summary>A light tint of the bar's colour with a solid leading edge, and the label in the text colour (the default).</summary>
    Soft,

    /// <summary>The full colour, with a dark label.</summary>
    Solid,
}

/// <summary>Which dependency lines are drawn: <see cref="TimelineOptions.DependencyMode"/>.</summary>
public enum DependencyMode
{
    /// <summary>None.</summary>
    Off,

    /// <summary>Only the chain of the selected event and of the event under the pointer: what they wait for and what waits for them (the default).</summary>
    Focus,

    /// <summary>Every line with an end on screen, the selected event's chain on top.</summary>
    All,
}

/// <summary>What a user is about to do, for <see cref="TimelineOptions.CanEdit"/>.</summary>
public enum EditKind
{
    /// <summary>Drag in time or onto another resource, or an arrow key.</summary>
    Move,

    /// <summary>The right edge dragged, or + and -: the work changes, the start stays.</summary>
    Resize,

    /// <summary>The left edge dragged: the start changes, the end stays (see <see cref="TimelineModel.SetStart"/>).</summary>
    ResizeStart,

    /// <summary>A new event, drawn by dragging on empty space.</summary>
    Create,

    /// <summary>Delete or Backspace on the selected event.</summary>
    Delete,

    /// <summary>A new name typed over the bar.</summary>
    Rename,

    /// <summary>
    /// A dependency drawn with the link handle, or L then Enter: <see cref="EditRequest.EventId"/> is the event
    /// that would wait, <see cref="EditRequest.DependencyFrom"/> the one it would wait for.
    /// </summary>
    Link,

    /// <summary>A selected dependency line deleted (Delete or Backspace): <see cref="EditRequest.EventId"/> waits for <see cref="EditRequest.DependencyFrom"/> now.</summary>
    Unlink,

    /// <summary>How much is done, by the progress grip or the , and . keys.</summary>
    Progress,
}

/// <summary>
/// An edit a user is about to make, as it would be: the event (null for <see cref="EditKind.Create"/>),
/// the resource it would be on, its "not before" (or, for a resize, its current start), its work and its name.
/// </summary>
public sealed record EditRequest(EditKind Kind, int? EventId, int ResourceId, DateTime Start, TimeSpan Work, string Name)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "EditRequest " + Name;

    /// <summary>For <see cref="EditKind.Link"/> and <see cref="EditKind.Unlink"/>: the event that <see cref="EditRequest.EventId"/> would wait for (or waits for now).</summary>
    public int? DependencyFrom { get; init; }

    /// <summary>For <see cref="EditKind.Progress"/>: how much would be done, 0 to 1.</summary>
    public double? PercentDone { get; init; }
}

/// <summary>
/// A right-click, a long press, or the Menu key (Shift+F10) on the timeline: the event under it (null on
/// empty space), the resource and the time under the pointer, and where to open a menu (client pixels).
/// </summary>
public sealed record ContextMenuArgs(int? EventId, int ResourceId, DateTime Time, double ClientX, double ClientY)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "ContextMenuArgs";

    /// <summary>0.6.1: opened by a long press (a finger or a pen), not a right-click or a key: a host may show a bottom sheet instead of a menu at the point.</summary>
    public bool Touch { get; init; }

    /// <summary>
    /// 0.6.1: what the timeline can do here without a keyboard or a modifier (select several, pin where it is dropped next,
    /// move a split event whole, a milestone here, paste here...), for the host's menu: run one with
    /// <see cref="TimelineModel.RunTouchAction"/>. Set on every call, not only on touch.
    /// </summary>
    public TouchActions Actions { get; init; }

    /// <summary>0.6.1: the event's bar in client pixels (zero without an event, or when it is not on screen), to place a sheet or a popover by.</summary>
    public double Left { get; init; }

    public double Top { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }
}

/// <summary>
/// A right-click on a row of the grid, or on a group header (in the grid or across the body): the resource
/// (null on a group header), the group's name (null on a resource row), and where to open a menu (client
/// pixels). A right-click on a resource row's empty time is <see cref="ContextMenuArgs"/>, as before.
/// </summary>
/// <remarks>A plain class, not a record: a record's equality, hashing and printing are code in the download.</remarks>
public sealed class RowContextMenuArgs(int? resourceId, string? group, double clientX, double clientY)
{
    public int? ResourceId { get; } = resourceId;

    public string? Group { get; } = group;

    public double ClientX { get; } = clientX;

    public double ClientY { get; } = clientY;
}

/// <summary>A request to open the host's editor for an event, with the bar's client rectangle to place it by (zero when the bar is not on screen).</summary>
public sealed record EditRequestArgs(int EventId, double Left, double Top, double Width, double Height)
{
    /// <summary>A short description (records print every member, which costs download size in WebAssembly).</summary>
    public override string ToString() => "EditRequestArgs " + TimeText.Int(EventId);
}

/// <summary>How a timeline shows its events, and the hooks it calls.</summary>
public sealed class TimelineOptions
{
    /// <summary>
    /// Which of the eight bar colours (0-7: the --tl-step-0 to --tl-step-7 tokens, each with a
    /// --tl-step-N-soft tint) an event takes; by default all take the first. A demo colours by step,
    /// an app perhaps by status or by project. Values outside 0-7 wrap.
    /// </summary>
    public Func<ScheduledEvent, int> ColourOf { get; init; } = _ => 0;

    /// <summary>
    /// Where "now" is, for a line across the timeline, today's column and <see cref="TimelineModel.GoToToday"/>;
    /// null (the default) draws no line and takes today from the clock. An app passes
    /// <c>() =&gt; DateTime.Now</c> or <see cref="TimelineModel.LocalNow"/> (the same, smaller), in the same wall-clock time as the schedule.
    /// </summary>
    public Func<DateTime>? Now { get; init; }

    /// <summary>0.7.0 part 3: the language, week, clock and direction (null: English, Monday, 24 hours, left to right). TimelineModel.SetLocale changes it live.</summary>
    public TimelineLocale? Locale { get; init; }

    /// <summary>
    /// Whether the timeline moves: bars glide to where an edit put them, Level ripples across the
    /// screen, a zoom eases in. On by default; a reader who asks the system for reduced motion gets
    /// none either way.
    /// </summary>
    public bool Animate { get; init; } = true;

    /// <summary>
    /// No edits by any route: dragging, the keyboard, creating, deleting, renaming, undo, redo and Level
    /// all do nothing, and so do the model's edit methods called from code. Selecting, find, hover and
    /// zoom still work. The start value of <see cref="TimelineModel.ReadOnly"/>, which can change it later.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// 0.7.0: the default for events whose <see cref="ScheduledEvent.Editable"/> is null: false locks them all (an event set to true
    /// stays editable). The same for <see cref="StartEditable"/>, <see cref="DurationEditable"/>, <see cref="ResourceEditable"/>
    /// and <see cref="AllowOverlap"/>. <see cref="CanEdit"/> is still asked after them.
    /// </summary>
    public bool Editable { get => _editable; init { _editable = value; if (!value) { Rules = TimelineModel.NewRules; } } }

    private bool _editable = true;

    /// <summary>0.7.0: the default for <see cref="ScheduledEvent.StartEditable"/>: may a bar move in time (and its start edge)?</summary>
    public bool StartEditable { get => _startEditable; init { _startEditable = value; if (!value) { Rules = TimelineModel.NewRules; } } }

    private bool _startEditable = true;

    /// <summary>0.7.0: the default for <see cref="ScheduledEvent.DurationEditable"/>: may a bar's edges change its work?</summary>
    public bool DurationEditable { get => _durationEditable; init { _durationEditable = value; if (!value) { Rules = TimelineModel.NewRules; } } }

    private bool _durationEditable = true;

    /// <summary>0.7.0: the default for <see cref="ScheduledEvent.ResourceEditable"/>: may a bar move to another row?</summary>
    public bool ResourceEditable { get => _resourceEditable; init { _resourceEditable = value; if (!value) { Rules = TimelineModel.NewRules; } } }

    private bool _resourceEditable = true;

    /// <summary>0.7.0: the default for <see cref="ScheduledEvent.AllowOverlap"/>: false refuses any drop onto another event.</summary>
    public bool AllowOverlap { get => _allowOverlap; init { _allowOverlap = value; if (!value) { Rules = TimelineModel.NewRules; } } }

    private bool _allowOverlap = true;

    /// <summary>
    /// Asked before every edit a user makes in the timeline (move, resize, a moved start, create, delete,
    /// rename); return false to refuse it. The refused bar shakes and <see cref="TimelineModel.LastAction"/>
    /// says so. Edits made from code (<see cref="TimelineModel.Move"/> and the rest) are not asked: the
    /// host decides those itself.
    /// </summary>
    public Func<EditRequest, bool>? CanEdit { get; init; }

    /// <summary>
    /// Called on a right-click, a long press (touch) and the Menu key or Shift+F10, for the host to open
    /// its own menu. While it is set, the browser's own context menu does not open over the timeline.
    /// The event under the pointer, if any, is selected first.
    /// </summary>
    public Action<ContextMenuArgs>? OnContextMenu { get; init; }

    /// <summary>
    /// Called on a right-click on a row of the grid (a resource) or on a group header, for the host's row
    /// menu (hide, sort, fold, a resource's details...). While it is set, the browser's own menu does not
    /// open there.
    /// </summary>
    public Action<RowContextMenuArgs>? OnRowContextMenu { get; init; }

    /// <summary>
    /// Called when the user asks to edit an event in full: Enter on an event already selected with Enter
    /// (Enter twice), or Shift+Enter; and a double-click when <see cref="EditOnDoubleClick"/> is set. The
    /// host opens its editor beside <see cref="EditRequestArgs"/>'s rectangle. Not called while read-only.
    /// </summary>
    public Action<EditRequestArgs>? OnEditRequest { get; init; }

    /// <summary>
    /// A double-click asks the host's editor (<see cref="OnEditRequest"/>) instead of renaming in place.
    /// Off by default: a double-click (or F2) opens a text box over the bar.
    /// </summary>
    public bool EditOnDoubleClick { get; init; }

    /// <summary>Row height: Compact 28, Default 36, Comfortable 44 px (start value of <see cref="TimelineModel.Density"/>).</summary>
    public TimelineDensity Density { get; init; } = TimelineDensity.Default;

    /// <summary>Soft (a tint and a coloured leading edge, the default) or Solid bars (start value of <see cref="TimelineModel.BarStyle"/>).</summary>
    public BarStyle BarStyle { get; init; } = BarStyle.Soft;

    /// <summary>Every other row lightly shaded (start value of <see cref="TimelineModel.Zebra"/>).</summary>
    public bool Zebra { get; init; }

    /// <summary>Which dependency lines are drawn; Focus by default (start value of <see cref="TimelineModel.DependencyMode"/>).</summary>
    public DependencyMode DependencyMode { get; init; } = DependencyMode.Focus;

    /// <summary>
    /// Called on a double-click on a dependency line, or Enter while one is selected, for the host to open
    /// its own editor for the link (its lag through <see cref="TimelineModel.SetLag"/>, or
    /// <see cref="TimelineModel.Unlink"/>). Not called while read-only.
    /// </summary>
    public Action<DependencyRequestArgs>? OnDependencyRequest { get; init; }

    /// <summary>
    /// Called when an edit made on the timeline would break a rule: an event's date rule can no longer be met, a pinned
    /// event breaks a link, a link would close a loop, or the edited event now overlaps another. It carries the ways
    /// out (<see cref="ConflictArgs.Fixes"/>) for the host's own dialog; the fix it calls and the edit are one undo step.
    /// Null (the default): edits behave as without it (a loop is refused, the rest is shown).
    /// </summary>
    public Action<ConflictArgs>? OnConflict
    {
        get => _onConflict;
        init
        {
            _onConflict = value;
            Prompts = value is null ? null : TimelineModel.NewPrompts;
        }
    }

    private readonly Action<ConflictArgs>? _onConflict;

    // Set only by OnConflict's setter, so the prompts are left out of a build whose host never sets it.
    internal Func<TimelineModel, TimelineModel.IConflictPrompts>? Prompts { get; private init; }

    // 0.7.0: set only by the setters of the callbacks below (pay for play: a host that sets none carries none of their code).
    internal Func<TimelineModel, TimelineModel.IHostHooks>? Hooks;

    // 0.7.0: set by a default above that is false; builds the timeline's rule checks (pay for play).
    internal Func<TimelineModel, TimelineModel.EditRules>? Rules;

    /// <summary>
    /// 0.7.0: where the time axis may go: scrolling, zooming out, GoTo, Today and ZoomToFit stop at its ends, and outside it
    /// is hatched (<c>--tl-out-of-range</c>), on the minimap too. Null: anywhere. Change it with <see cref="TimelineModel.SetValidRange"/>.
    /// </summary>
    public TimeWindow? ValidRange { get => _validRange; init { _validRange = value; if (value is not null) { Limits = TimelineModel.NewLimits; } } }

    private TimeWindow? _validRange;

    /// <summary>
    /// 0.7.0: days of the week with no width (a weekend away); an event on one shows as a thin seam mark where the day
    /// would be. Not all seven. Change them with <see cref="TimelineModel.SetHiddenDays"/>.
    /// </summary>
    public IReadOnlyList<DayOfWeek>? HiddenDays { get => _hiddenDays; init { _hiddenDays = value; if (value is { Count: > 0 }) { Limits = TimelineModel.NewLimits; } } }

    private IReadOnlyList<DayOfWeek>? _hiddenDays;

    /// <summary>
    /// 0.7.0: the hours of each day shown at Hours and Days zoom (the rest folded away; further out every hour shows), such as
    /// new HourRange(8, 18). Change them with <see cref="TimelineModel.SetVisibleHours"/>.
    /// </summary>
    public HourRange? VisibleHours { get => _visibleHours; init { _visibleHours = value; if (value is not null) { Limits = TimelineModel.NewLimits; } } }

    private HourRange? _visibleHours;

    // 0.7.0: set by any of the three above; builds the range limits (pay for play).
    internal Func<TimelineModel, TimelineModel.AxisLimits>? Limits;

    /// <summary>0.7.0: a click on an event's bar (a tap with a finger), after it is selected.</summary>
    public Action<EventClickArgs>? OnEventClick { get => _onEventClick; init { _onEventClick = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0: a double-click on an event's bar (a finger: a tap on the bar that is already selected), before the timeline
    /// renames it or calls <see cref="OnEditRequest"/>; set <see cref="EventClickArgs.Handled"/> to stop that.
    /// </summary>
    public Action<EventClickArgs>? OnEventDoubleClick { get => _onEventDoubleClick; init { _onEventDoubleClick = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: the pointer came onto a bar or left it (<see cref="EventHoverArgs.Entered"/>); with a finger, a bar was selected or let go.</summary>
    public Action<EventHoverArgs>? OnEventHover { get => _onEventHover; init { _onEventHover = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a click or tap on empty chart space: the time (exact and snapped), the row, and whether it is working time there.</summary>
    public Action<DateClickArgs>? OnDateClick { get => _onDateClick; init { _onDateClick = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0: what a drag on empty space does (a long press and a drag with a finger): <see cref="Timeline.SelectMode.Create"/>
    /// makes an event (the default, as before), <see cref="Timeline.SelectMode.Report"/> only draws the range and calls
    /// <see cref="OnSelect"/>.
    /// </summary>
    public SelectMode SelectMode { get => _selectMode; init { _selectMode = value; if (value != SelectMode.Create) Hooks = TimelineModel.NewHooks; } }

    /// <summary>0.7.0: asked while a range is drawn on empty space (in either mode): false turns it to the refused style, and letting go then does nothing.</summary>
    public Func<SelectArgs, bool>? CanSelect { get => _canSelect; init { _canSelect = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a range was drawn on empty space and let go, in <see cref="Timeline.SelectMode.Report"/>: its start, end, row and rectangle.</summary>
    public Action<SelectArgs>? OnSelect { get => _onSelect; init { _onSelect = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: the drawn range was cleared (Escape, a click elsewhere, <see cref="TimelineModel.ClearSelectionRange"/>).</summary>
    public Action<SelectArgs>? OnUnselect { get => _onUnselect; init { _onUnselect = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    private readonly Action<EventClickArgs>? _onEventClick, _onEventDoubleClick;
    private readonly Action<EventHoverArgs>? _onEventHover;
    private readonly Action<DateClickArgs>? _onDateClick;
    private readonly SelectMode _selectMode;
    private readonly Func<SelectArgs, bool>? _canSelect;
    private readonly Action<SelectArgs>? _onSelect, _onUnselect;

    /// <summary>
    /// 0.7.0: a bar starts to move (its first movement with a mouse or a lifted finger; before each arrow-key step). Set
    /// <see cref="DragArgs.Cancel"/> to stop it. Touch: <see cref="DragArgs.Touch"/>; keyboard: <see cref="DragArgs.Keyboard"/>.
    /// </summary>
    public Action<DragArgs>? OnDragStart { get => _onDragStart; init { _onDragStart = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0: while a bar is dragged, at most once an animation frame, with where it would land (<see cref="DragArgs.Start"/>,
    /// <see cref="DragArgs.ResourceId"/>). Built and called only when set; never for the keyboard.
    /// </summary>
    public Action<DragArgs>? OnDragMove { get => _onDragMove; init { _onDragMove = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0: a move ended: let go (after the edit), cancelled with Escape, or refused. <see cref="DragArgs.Committed"/> says
    /// whether it changed anything, and <see cref="DragArgs.Revert"/> undoes it.
    /// </summary>
    public Action<DragArgs>? OnDragEnd { get => _onDragEnd; init { _onDragEnd = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: an edge of a bar starts to move (<see cref="DragArgs.Edge"/>; + and - on the keyboard move the end). Cancellable.</summary>
    public Action<DragArgs>? OnResizeStart { get => _onResizeStart; init { _onResizeStart = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: while an edge is dragged, at most once a frame; only when set.</summary>
    public Action<DragArgs>? OnResizeMove { get => _onResizeMove; init { _onResizeMove = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a resize ended (see <see cref="OnDragEnd"/>).</summary>
    public Action<DragArgs>? OnResizeEnd { get => _onResizeEnd; init { _onResizeEnd = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0 part 2: an event may be dragged out of this timeline into another one on the page that allows it too (and one
    /// may come in). The move is two edits, each with its own undo: deleted here, created there. Off by default. The drag
    /// itself is carried by Scheduling.Sources (<c>ExternalDrag.Connect</c>).
    /// </summary>
    public bool AllowEventTransfer { get => _allowTransfer; init { _allowTransfer = value; if (value) { Hooks = TimelineModel.NewHooks; } } }

    private readonly bool _allowTransfer;

    /// <summary>0.7.0 part 2: an event left this timeline for another one (<see cref="AllowEventTransfer"/>); it is deleted here (one undo).</summary>
    public Action<EventTransferArgs>? OnEventLeave { get; init; }

    /// <summary>0.7.0 part 2: an event came in from another timeline (<see cref="AllowEventTransfer"/>); it is created here (one undo).</summary>
    public Action<EventTransferArgs>? OnEventReceive { get; init; }

    /// <summary>
    /// 0.7.0 part 2: a file is about to be saved from this timeline (Scheduling.Export: CSV, PNG, the print layout; or a
    /// .ics a host saves through it). Set <see cref="ExportArgs.Handled"/> to keep the browser from downloading it, for
    /// instance to upload it instead.
    /// </summary>
    public Action<ExportArgs>? OnExport { get; init; }

    /// <summary>
    /// 0.7.0: what is selected changed: the events, the primary one, the selected dependency line, the touch selection mode.
    /// Called once for each change, by mouse, finger, keyboard or code.
    /// </summary>
    public Action<SelectionChangedArgs>? OnSelectionChanged { get => _onSelectionChanged; init { _onSelectionChanged = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>
    /// 0.7.0: the time on screen changed, once it settled (about 120 ms after the last scroll or zoom step), and once when the
    /// timeline is first shown.
    /// </summary>
    public Action<VisibleRangeArgs>? OnVisibleRangeChanged { get => _onVisibleRangeChanged; init { _onVisibleRangeChanged = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a resource was added (<see cref="TimelineModel.AddResource"/>), or its removal undone.</summary>
    public Action<ResourceArgs>? OnResourceAdded { get => _onResourceAdded; init { _onResourceAdded = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a resource was renamed (<see cref="TimelineModel.RenameResource"/>, or an undo of it).</summary>
    public Action<ResourceArgs>? OnResourceChanged { get => _onResourceChanged; init { _onResourceChanged = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    /// <summary>0.7.0: a resource was removed (<see cref="TimelineModel.RemoveResource"/>), or its adding undone.</summary>
    public Action<ResourceArgs>? OnResourceRemoved { get => _onResourceRemoved; init { _onResourceRemoved = value; if (value is not null) { Hooks = TimelineModel.NewHooks; } } }

    private readonly Action<DragArgs>? _onDragStart, _onDragMove, _onDragEnd, _onResizeStart, _onResizeMove, _onResizeEnd;
    private readonly Action<SelectionChangedArgs>? _onSelectionChanged;
    private readonly Action<VisibleRangeArgs>? _onVisibleRangeChanged;
    private readonly Action<ResourceArgs>? _onResourceAdded, _onResourceChanged, _onResourceRemoved;

    /// <summary>
    /// What each bar shows (its label, a second line at Comfortable density, a badge at its right end, extra
    /// classes); null (the default) shows the event's name. Called for the bars in the rendered window
    /// whenever they are recomputed: keep it cheap. Results are compared by value, so a bar whose content
    /// is unchanged keeps its element.
    /// </summary>
    public Func<ScheduledEvent, BarContent>? BarContent { get; init; }

    /// <summary>
    /// The resource grid's columns, left to right; null (the default) has the one Name column of 0.4
    /// ("Resource", 220 px). See <see cref="TimelineColumn"/>.
    /// </summary>
    public IReadOnlyList<TimelineColumn>? Columns { get; init; }

    /// <summary>Groups the rows under headers by this name (start value of <see cref="TimelineModel.GroupBy"/>).</summary>
    public Func<Resource, string>? GroupBy { get; init; }

    /// <summary>The resource each sits under in a tree (start value of <see cref="TimelineModel.ParentOf"/>); wins over <see cref="GroupBy"/>.</summary>
    public Func<Resource, int?>? ParentOf { get; init; }

    /// <summary>How rows place overlapping events (start value of <see cref="TimelineModel.EventLayout"/>): Stack by default.</summary>
    public EventLayout Layout { get; init; } = EventLayout.Stack;

    /// <summary>
    /// A strip under the timeline with the whole axis on it, how busy each moment is, and the visible window as
    /// a frame to drag (start value of <see cref="TimelineModel.ShowMinimap"/>). Off by default.
    /// </summary>
    public bool Minimap { get; init; }

    /// <summary>
    /// A row pinned at the foot of the timeline (above the minimap) with a count per header tick across the
    /// screen: events running, or working hours booked (start value of <see cref="TimelineModel.SummaryMode"/>). Off by default.
    /// </summary>
    public SummaryMode Summary { get; init; }

    /// <summary>
    /// 0.6.1: how long a finger (or a pen) rests before a long press counts, in milliseconds (450 by default): on a bar it
    /// picks the bar up to move it, on empty space it starts drawing a new event, and released without moving it opens
    /// the menu (<see cref="OnContextMenu"/>). Moving first scrolls instead. A mouse is never affected.
    /// </summary>
    public int LongPressDelay { get; init; } = 450;

    /// <summary>0.6.1: the long press on a bar (pick it up, select several, its menu); null takes <see cref="LongPressDelay"/>.</summary>
    public int? EventLongPressDelay { get; init; }

    /// <summary>0.6.1: the long press on empty space (draw a new event, the selection box in selection mode, the menu there); null takes <see cref="LongPressDelay"/>.</summary>
    public int? SelectLongPressDelay { get; init; }

    /// <summary>
    /// 0.6.1: under this width of the timeline (pixels; 640 by default, 0 never) the grid shows only its first column, narrow,
    /// with a handle in its header that expands every column over the timeline (<see cref="TimelineModel.Compact"/>,
    /// <see cref="TimelineModel.SetGridExpanded"/>).
    /// </summary>
    public int CompactBelow { get; init; } = 640;

    /// <summary>
    /// 0.9.3: the timeline's size before the page has measured it, so that its first render already has the rows, the header
    /// ticks and the bars of the start of the axis (scrolled to the top left, where a page's scroll box is before its scripts
    /// run): a publish-time prerender or a server render then shows the schedule, not only its frame, and the browser's own
    /// first render is the same markup (so hydration keeps it). The first report from the page replaces it. Null (the
    /// default): nothing is rendered in the time area until then, as before. Pick a desktop size (1280 x 800, say): wider
    /// or taller only renders more; a size under <see cref="CompactBelow"/> would draw the compact grid on every screen (the
    /// stylesheet draws it on a screen under 640 px wide until the page measures the timeline). The now line and today's mark
    /// wait for the measure, since a prerender's "now" is when it was made. See README, "Prerendering and server rendering".
    /// </summary>
    public TimelineViewport? InitialViewport { get; init; }
}

/// <summary>
/// What the timeline shows, in C#: zoom, the rendered window, the selection, and the geometry that
/// turns events into bars. The view renders from it; timeline.mjs feeds it scroll positions and drops.
/// </summary>
public sealed partial class TimelineModel
{
    /// <summary>A row with one lane at the Default density; each further lane adds <see cref="LaneHeight"/>. The current values are in <see cref="Metrics"/>.</summary>
    public const int RowHeight = 36;

    /// <summary>A further lane at the Default density (see <see cref="Metrics"/> for the current density).</summary>
    public const int LaneHeight = 28;
    public const int HeaderHeight = 52;
    public const int LabelWidth = 220;
    public const int SnapMinutes = 15;

    // The window moves in chunks and keeps one chunk of margin on each side: scrolling inside it changes
    // nothing, so most scroll reports cost a comparison and no DOM work. 0.7.0 part 3: chunks of 8 rows and
    // 300 px (were 16 and 600). The late frames in bench/sections.mjs all followed a re-render, and what a
    // re-render frame costs (style, layout, paint, hit testing) grows with everything held in the window, not
    // only with what is new: with about 45% fewer bars held, that frame stays inside its 16 ms. A re-render
    // runs in the scroll event, before the frame paints, so a 300 px margin does not show blank space.
    private const int RowChunk = 8;
    private const double XChunk = 300;

    private readonly List<ScheduledEvent> _hits = new();

    // NetWasm.UI's Each re-renders an item whose instance changed, even under the same key with equal
    // values. So the same bar (or tick) is handed back as the same object for as long as nothing about
    // it changed: a recompute then builds DOM only for what is new. Fresh records every time rebuilt
    // every bar on every scroll chunk (bench/README.md, "What the spike found").
    private Dictionary<string, Tick> _ticks = new(), _nextTicks = new();
    private Dictionary<int, Row> _rows = new(), _nextRows = new();

    // Row r spans [_rowTop[r], _rowTop[r + 1]): rows grow with their lanes, so position is a prefix sum,
    // rebuilt when the engine says a lane count changed.
    private int[] _rowTop = [0];
    private int _layoutVersion = -1;
    private RowMetrics _metrics;
    private (double Left, double Top, double Width, double Height) _viewport;

    // Enter on an event that Enter has just revealed asks the host's editor (Enter twice).
    private int _enterArmed = -1;

    public TimelineModel(Schedule schedule, TimelineOptions? options = null)
    {
        Options = options ?? new TimelineOptions();
        LastAction.Value = T(TimelineText.MouseHint);
        _prompts = Options.Prompts?.Invoke(this);
        Schedule = schedule;
        History = new EditHistory(schedule);
        Origin = schedule.ProjectStart.Date;
        // The axis runs to a week past the end, whole weeks; moves can push the end later, so it grows.
        Horizon = new Signal<DateTime>(AxisEnd(schedule.ProjectEnd));
        ReadOnly = new Signal<bool>(Options.ReadOnly);
        Density = new Signal<TimelineDensity>(Options.Density);
        BarStyle = new Signal<BarStyle>(Options.BarStyle);
        Zebra = new Signal<bool>(Options.Zebra);
        DependencyMode = new Signal<DependencyMode>(Options.DependencyMode);
        ShowMinimap = new Signal<bool>(Options.Minimap);
        SummaryMode = new Signal<SummaryMode>(Options.Summary);
        _metrics = MetricsOf(Options.Density);
        GroupBy = new Signal<Func<Resource, string>?>(Options.GroupBy);
        ParentOf = new Signal<Func<Resource, int?>?>(Options.ParentOf);
        InitGrid();
        Selection = new Computed<IReadOnlyCollection<int>>(EffectiveSelection);
        EnsureLayout();
        WatchRowInputs();
        _hooks = Options.Hooks?.Invoke(this);
        if (Options.Limits is { } limits)
        {
            // 0.7.0: ValidRange, HiddenDays, VisibleHours.
            _limits = limits(this);
            _limits.Valid = Options.ValidRange;
            _limits.SetHidden(Options.HiddenDays);
            _limits.Hours = Options.VisibleHours;
            _limits.Changed();
            _fold = _limits.Folds ? _limits : null;
        }

        if (Options.Rules is { } rules)
        {
            _rules = rules(this);
        }

        schedule.WatchRules(this);
        if (!Options.Editable || !Options.StartEditable)
        {
            // 0.7.0: levelling keeps the events these defaults lock where they are.
            schedule.EditableByDefault = false;
        }

        if (Options.InitialViewport is { Width: > 0, Height: > 0 } first)
        {
            // 0.9.3: as if timeline.mjs had reported the scroll box at its start with this size: the first render (a prerender,
            // a server render, and the browser's own first render, which must be the same markup to be adopted) has rows,
            // header ticks and bars. The first real report replaces it.
            _firstView = new Signal<bool>(true);
            _window = (first.Width, first.Height);
            var left = 0.0;
            // 0.10.0: opened on a time (Start, Today): the window around it, and the offset the view draws until timeline.mjs
            // scrolls there (the scroll box itself starts at 0 in a page before its scripts run).
            if ((first.Start ?? (first.Today ? Now() : null)) is { } open && (_limits is null || !_limits.RefusesToday(open)))
            {
                _viewport = (0, 0, first.Width, first.Height);
                UpdateCompact(first.Width);
                _opening = (open, Math.Max(0, Math.Min(1, first.At)));
                left = OpeningLeft(first.Width);
                _openedToday = first.Start is null;
            }

            Rewindow(left, 0, first.Width, first.Height);
        }
    }

    public Schedule Schedule { get; }

    /// <summary>The component's version (the package version it was built as), for an about line.</summary>
    public static string Version => PackageVersion.Value;

    public TimelineOptions Options { get; }

    /// <summary>Every drop goes through it, so it can be undone.</summary>
    public EditHistory History { get; }

    /// <summary>Time at x = 0.</summary>
    public DateTime Origin { get; }

    public Signal<DateTime> Horizon { get; }

    public Signal<RenderWindow> Rendered { get; } = new(default);

    /// <summary>Touched after the engine changes events: everything that reads it recomputes.</summary>
    public Signal<int> Revision { get; } = new(0);

    // 0.7.0 part 2: touched by Refresh(resources) when a loader's events move the project's end, which Revision does not cover.
    private readonly Signal<int> _ends = new(0);

    /// <summary>Touched when row heights change (a resource gained or lost a lane, or the density changed).</summary>
    public Signal<int> Layout { get; } = new(0);

    /// <summary>
    /// The selected event, or with several selected the primary one (the last clicked): what the keyboard,
    /// the editor and the menu act on. Setting it selects that event alone. Every selected event is in
    /// <see cref="Selection"/>.
    /// </summary>
    public Signal<int?> Selected { get; } = new(null);

    /// <summary>The event under the pointer, while <see cref="DependencyMode"/> is Focus (its chain is drawn).</summary>
    public Signal<int?> Hovered { get; } = new(null);

    public Signal<bool> ShowCritical { get; } = new(false);

    /// <summary>
    /// Whether dependency lines are drawn at all (true by default). Kept from 0.2 as a master switch: which
    /// lines are drawn is <see cref="DependencyMode"/> (Off, Focus or All).
    /// </summary>
    public Signal<bool> ShowDependencies { get; } = new(true);

    /// <summary>Which dependency lines are drawn: Off, Focus (the selected and hovered events' chains; the default) or All.</summary>
    public Signal<DependencyMode> DependencyMode { get; }

    /// <summary>While true, nothing can be edited (see <see cref="TimelineOptions.ReadOnly"/>). Set it to lock or unlock the timeline.</summary>
    public Signal<bool> ReadOnly { get; }

    /// <summary>The current row height. Read it here; change it with <see cref="SetDensity"/>, which lays the rows out again.</summary>
    public Signal<TimelineDensity> Density { get; }

    /// <summary>Soft or Solid bars; set it to restyle.</summary>
    public Signal<BarStyle> BarStyle { get; }

    /// <summary>Every other row lightly shaded; set it to switch.</summary>
    public Signal<bool> Zebra { get; }

    /// <summary>What the last action did, in the locale's words (a status line for the host).</summary>
    public Signal<string> LastAction { get; } = new("");

    public double Width
    {
        get
        {
            // 0.7.0: read so that limits set later widen or narrow it.
            _ = _axisVersion.Value;
            return _fold is null ? (Horizon.Value - Origin).TotalHours * PxPerHour : _fold.X(Horizon.Value, PxPerHour);
        }
    }

    public double Height
    {
        get
        {
            _ = Layout.Value;
            return _rowTop[^1];
        }
    }

    /// <summary>Row geometry at the current density.</summary>
    public RowMetrics Metrics => _metrics;

    /// <summary>Row geometry for a density: Compact 28/23/20, Default 36/28/24, Comfortable 44/35/30 (row, lane, bar).</summary>
    public static RowMetrics MetricsOf(TimelineDensity density) => density switch
    {
        TimelineDensity.Compact => new RowMetrics(28, 23, 20, 4),
        TimelineDensity.Comfortable => new RowMetrics(44, 35, 30, 7),
        _ => new RowMetrics(RowHeight, LaneHeight, 24, 6),
    };

    /// <summary>The top of a resource's row in body pixels, or -1 when it has no row (filtered out or folded away).</summary>
    public int RowTop(int resourceId) => RowOf(resourceId) is var v and >= 0 ? _rowTop[v] : -1;

    /// <summary>The view row at body y (clamped to the first and last row): see <see cref="ResourceOfRow"/> and <see cref="ResourceAt"/>.</summary>
    public int RowAt(double y)
    {
        int lo = 0, hi = _viewRes.Length - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) >> 1;
            if (_rowTop[mid] <= y)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return Math.Max(0, lo);
    }

    /// <summary>Rebuilds row positions if a lane count (or the density) changed. Returns whether it did.</summary>
    private bool EnsureLayout()
    {
        var resourcesChanged = _rowsBuiltFor != Schedule.ResourceVersion;
        if (Schedule.LayoutVersion == _layoutVersion && !resourcesChanged)
        {
            return false;
        }

        if (resourcesChanged)
        {
            // 0.7.0: a resource renamed (or added, removed, back again): the rows on screen are made again.
            _rows.Clear();
            BuildRows();
            if (_rowsBuiltFor >= 0)
            {
                RowList.Value = RowList.Peek() + 1;
            }
        }

        LayoutRows();
        _layoutVersion = Schedule.LayoutVersion;
        return true;
    }

    private static void SetIfChanged(Signal<int> signal, int value)
    {
        if (signal.Peek() != value)
        {
            signal.Value = value;
        }
    }

    /// <summary>
    /// Changes the row height: rows are laid out again at the new size and the time under the top of the
    /// screen stays there. (The rows above keep their place in the list; the scroll position is not moved.)
    /// </summary>
    public void SetDensity(TimelineDensity density)
    {
        if (density == Density.Peek())
        {
            return;
        }

        _metrics = MetricsOf(density);
        Density.Value = density;
        _layoutVersion = -1;
        EnsureLayout();
        Rewindow(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
        Layout.Value = Layout.Peek() + 1;
        Revision.Value = Revision.Peek() + 1;
    }

    /// <summary>A time's x in body pixels at the current scale.</summary>
    public double X(DateTime t) => _fold is null ? (t - Origin).TotalHours * _pph : _fold.X(t, _pph);

    /// <summary>The time at body x.</summary>
    public DateTime TimeAt(double x) => _fold is null ? Origin + TimeSpan.FromTicks((long)(x / _pph * TimeSpan.TicksPerHour)) : _fold.TimeAt(x, _pph);


    // ---- the rendered window ----------------------------------------------------------------------

    /// <summary>"left,top,width,height" of the scroll box, from timeline.mjs on every scroll.</summary>
    public void OnScrollMessage(string message)
    {
        // 0.7.0 part 3: read in place, without Split (no garbage on every scroll).
        var at = 0;
        var left = Field(message, ref at);
        var top = Field(message, ref at);
        var width = Field(message, ref at);
        var height = Field(message, ref at);
        if (at < message.Length)
        {
            _window = (Field(message, ref at), Field(message, ref at));
        }

        OnScroll(left, top, width, height);
    }

    private static double Field(string s, ref int at)
    {
        var end = s.IndexOf(',', at);
        if (end < 0)
        {
            end = s.Length;
        }

        var v = TimeText.TryNum(s.AsSpan(at, end - at), out var n) ? n : throw new FormatException("Not a number.");
        at = end + 1;
        return v;
    }

    /// <summary>
    /// The scroll box's place and size, as timeline.mjs reports them (a test or a host without a page may call it too). The
    /// first report replaces <see cref="TimelineOptions.InitialViewport"/>.
    /// </summary>
    public void OnScroll(double left, double top, double width, double height)
    {
        if (_firstView?.Peek() == true)
        {
            _firstView.Value = false;
            // 0.10.0: where timeline.mjs scrolled the opening offset to: GoTo and GoToToday leave the view there while it has not moved.
            _opened = _opening is null ? null : left;
        }
        else if (_opened is { } opened && Math.Abs(left - opened) >= 1)
        {
            _opened = null;
        }

        Rewindow(left, top, width, height);
    }

    // 0.9.3: true while the window is the one TimelineOptions.InitialViewport gave (nothing measured yet); null without one,
    // so that a timeline without it reads nothing new. While true, nothing that depends on the clock is drawn (the now line,
    // today's column and header mark): a publish-time prerender would show them where they were when it was made.
    private readonly Signal<bool>? _firstView;

    /// <summary>0.9.3: true while the timeline shows <see cref="TimelineOptions.InitialViewport"/> and no measured viewport.</summary>
    public bool ShowsInitialViewport => _firstView?.Value == true;

    // 0.10.0: TimelineViewport.Start or Today: the opening time's x and how far across the time area it goes (null: none); the
    // scroll position timeline.mjs turned it into (null once the view has moved), and whether it was now.
    // 0.10.1: kept as the time, not its x, so that a zoom before the page measures (SetScale, a preset) opens on it at that scale.
    private readonly (DateTime Time, double At)? _opening;
    private double? _opened;
    private readonly bool _openedToday;

    // 0.10.0: the opening offset for the stylesheet while the first render shows (null otherwise): the time's x, how far across,
    // and the body's width (the scroll's end). The stylesheet works the offset out from the scroll box's own width.
    // 0.10.1: the x at the current scale (PxPerHour subscribes, so a zoom before the page measures redraws it).
    internal string? OpeningStyle => _opening is { } o && ShowsInitialViewport
        ? ";--tl-open:" + TimeText.Num(XAt(o.Time, PxPerHour), 2) + "px;--tl-open-at:" + TimeText.Num(o.At, 4) + ";--tl-open-end:" + Fmt(Width) + "px"
        : null;

    // The scroll position that puts the opening time At of the way across a time area this wide, within the axis: the window
    // the first render draws around it (the stylesheet draws the same time there from the box's real width).
    private double OpeningLeft(double width)
    {
        if (_opening is not { } o)
        {
            return _viewport.Left;
        }

        var body = Math.Max(0, width - GridWidth.Peek());
        // The axis's width read without subscribing (a model made inside a host's computation must not depend on it).
        var axis = _fold is null ? (Horizon.Peek() - Origin).TotalHours * _pph : _fold.X(Horizon.Peek(), _pph);
        return Math.Min(ClampLeft(X(o.Time) - body * o.At), Math.Max(0, axis - body));
    }

    // The window for a viewport: from a report (OnScroll), or again after something changed the geometry (a zoom, a fold).
    private void Rewindow(double left, double top, double width, double height)
    {
        _viewport = (left, top, width, height);
        UpdateCompact(width);
        if (Schedule.TimeKind == TimeKind.Utc)
        {
            TrackCentre(left + width / 2);
        }

        // Both edges come from the same chunk index, so they move together: one re-render per chunk
        // crossed, not one for each edge.
        // Rows have their own heights, so the last visible row is looked up rather than counted.
        var rows = _viewRes.Length;
        var rowChunk = RowAt(top) / RowChunk;
        var lastChunk = Math.Max(rowChunk, RowAt(top + Math.Max(0, height - HeadHeight)) / RowChunk);
        var rowStart = Math.Max(0, (rowChunk - 1) * RowChunk);
        var rowEnd = Math.Min(rows, (lastChunk + 2) * RowChunk);

        // The body starts after the sticky label column, so its visible x range is [left, left + width - labels).
        var xChunk = Math.Floor(left / XChunk);
        var visibleX = Math.Max(0, width - GridWidth.Peek());
        var x0 = Math.Max(0, (xChunk - 1) * XChunk);
        var x1 = (xChunk + 2 + Math.Floor(visibleX / XChunk)) * XChunk;

        var window = new RenderWindow(rowStart, rowEnd, x0, x1) { Scale = _pph };
        if (window != Rendered.Peek())
        {
            Rendered.Value = window;
        }

        Scrolled?.Invoke();
    }

    // 0.8.0 part 2: told on every scroll and zoom (a calendar in step with the timeline: CalendarModel.Sync); null otherwise.
    internal Action? Scrolled;

    // The time at the middle of the time area, once the view has said where it is.
    internal DateTime? CentreTime => _viewport.Width > 0 ? TimeAt(_viewport.Left + Math.Max(0, _viewport.Width - GridWidth.Peek()) / 2) : null;

    // Scrolls at once (no smooth scroll: no time in between is reported) so that a time is in the middle of the time area.
    internal void CentreOn(DateTime time)
    {
        var body = Math.Max(0, _viewport.Width - GridWidth.Peek());
        TimelineJs.ScrollTo(JsKey, ClampLeft(X(time) - body / 2), _viewport.Top, false);
    }

    private int Colour(ScheduledEvent e) => Options.ColourOf(e) & 7;

    /// <summary>Scrolls the time axis so that <paramref name="time"/> is a third of the way across the screen.</summary>
    public void GoTo(DateTime time)
    {
        var bodyWidth = Math.Max(0, _viewport.Width - GridWidth.Peek());
        var left = ClampLeft(X(time) - bodyWidth / 3);
        // 0.10.0: already there: the first render opened on this time (TimelineViewport.Start) and the view has not moved since.
        // Compared by the time, not the aim: on a phone the stylesheet's grid (a third of the screen) and the measured one can
        // differ by a few pixels, which would otherwise be a small smooth scroll.
        if (_opened is { } opened && Math.Abs(_viewport.Left - opened) < 1 && _opening is { } o && Math.Abs(X(time) - X(o.Time)) < 1)
        {
            return;
        }

        TimelineJs.ScrollTo(JsKey, left, _viewport.Top, true);
    }

    /// <summary>Scrolls to now: <see cref="TimelineOptions.Now"/>, else the clock.</summary>
    public void GoToToday()
    {
        var now = Now();
        if (_limits is not null && _limits.RefusesToday(now))
        {
            return;
        }

        // 0.10.0: opened on now (TimelineViewport.Today) and not moved since: it is there (minutes later, a pixel or two off).
        if (!(_openedToday && _opened is { } opened && Math.Abs(_viewport.Left - opened) < 1))
        {
            GoTo(now);
        }

        LastAction.Value = now < Origin || now > Horizon.Peek()
            ? F(TimelineText.TodayOutside, Locale.ShortDay(Shown(now)) + " " + Locale.DayMonth(Shown(now)))
            : F(TimelineText.Today, When(now));
    }

    internal DateTime Now() => Options.Now?.Invoke() ?? LocalNow();

    /// <summary>
    /// The browser's local wall-clock time, as <c>DateTime.Now</c> gives it but read from the page: the
    /// time zone code and data that <c>DateTime.Now</c> brings into the WebAssembly download stay out.
    /// Pass it as <see cref="TimelineOptions.Now"/>.
    /// </summary>
    public static DateTime LocalNow() => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMilliseconds(Math.Floor(TimelineJs.LocalNowMs()));

    /// <summary>
    /// 0.7.0 part 2: the browser's offset from UTC at a UTC time (daylight saving included), read from the page as
    /// <see cref="LocalNow"/> is. For files that carry UTC times: pass it as <c>IcsImportOptions.UtcOffset</c> and
    /// <c>IcsExportOptions.UtcOffset</c>, so that no time zone data comes into the download.
    /// </summary>
    public static TimeSpan UtcOffsetAt(DateTime utc) =>
        TimeSpan.FromMinutes(TimelineJs.LocalOffset(Math.Floor((utc - new DateTime(1970, 1, 1)).TotalMilliseconds)));

    // ---- what is on screen ------------------------------------------------------------------------

    public IReadOnlyList<Row> VisibleRows()
    {
        var w = Rendered.Value;
        _ = RowList.Value;
        var end = Math.Min(w.RowEnd, _viewRes.Length);
        var rows = new List<Row>(Math.Max(0, end - w.RowStart));
        for (var v = w.RowStart; v < end; v++)
        {
            var row = RowFor(v);
            _nextRows[row.Key] = row;
            rows.Add(row);
        }

        (_rows, _nextRows) = (_nextRows, _rows);
        _nextRows.Clear();
        _windowCalls++;
        return rows;
    }

    /// <summary>
    /// Zoomed out to Weeks, about a thousand bars are on screen, too small to drag or read: they are
    /// drawn on a canvas (<see cref="OverviewRects"/>) instead of being elements.
    /// </summary>
    public bool OverviewMode => _pph < CanvasBelow;

    /// <summary>The bars of one row inside the rendered window, y relative to the row.</summary>
    public IReadOnlyList<Bar> BarsIn(Row row)
    {
        var started = Stopwatch.GetTimestamp();
        var w = Rendered.Value;
        _ = Revision.Value;
        if (OverviewMode || row.Kind != RowKind.Resource)
        {
            row.Bars.Clear();
            return Array.Empty<Bar>();
        }

        // After a big edit (a group drop) only what is on screen is rebuilt at once; the rest of the
        // rendered window catches up after that frame is painted (see AfterEdit).
        _ = row.Refresh.Value;
        var deferring = _deferOffscreen || _zoomDefer;
        var (visLeft, visRight) = (_viewport.Left - 40, _viewport.Left + Math.Max(0, _viewport.Width - LabelWidth) + 40);
        if (deferring && row.Last is { } last
            && (row.Top.Peek() >= _viewport.Top + _viewport.Height || row.Top.Peek() + row.Height.Peek() <= _viewport.Top))
        {
            MarkStale(row);
            return last;
        }

        var pph = _pph;
        var critical = ShowCritical.Value;
        var selected = Selected.Value;
        _ = Selection.Value;
        var linkFrom = LinkingFrom.Value;
        var linked = LinkedTo(selected);
        // Bars that overlap the selected one get a full red outline; elsewhere a conflict is a corner notch.
        var sel = selected is int sid && !Schedule.Events[sid].IsRemoved && Schedule.Events[sid].ConflictOn(row.Index)
            ? Schedule.Events[sid]
            : null;
        var from = TimeAt(w.X0);
        var to = TimeAt(w.X1);
        var contentOf = Options.BarContent;
        var eventFilter = EventFilter.Value;
        var dim = FilterMode.Value == Timeline.FilterMode.Dim;
        var layout = EventLayout.Value;
        var lanes = row.Lanes.Peek();

        _hits.Clear();
        Schedule.EventsInWindow(row.Index, from, to, _hits);
        // 0.9.4: the list is made only once a bar differs from the one at its place in what this row returned last time;
        // when none does, that list is returned again.
        var was = row.Last;
        List<Bar>? bars = null;
        var count = 0;
        for (var i = 0; i < _hits.Count; i++)
        {
            var e = _hits[i];
            var filtered = eventFilter is not null && !eventFilter(e);
            if (filtered && !dim)
            {
                continue;
            }

            var milestone = e.IsMilestone;
            var x = milestone ? F(X(e.Start)) - MilestoneHalf : X(e.Start);
            var width = milestone ? 2 * MilestoneHalf : Math.Max(3, _fold is null ? (e.End - e.Start).TotalHours * pph : X(e.End) - x);
            if (deferring && (x + width < visLeft || x > visRight))
            {
                // Off screen to the side: keep the bar as it was if that was off screen too (it is
                // brought up to date after the frame), else build it now.
                if (row.Bars.TryGetValue(e.Id, out var kept) && (kept.X + kept.Width < visLeft || kept.X > visRight))
                {
                    MarkStale(row);
                    row.NextBars[e.Id] = kept;
                    Add(kept);
                    continue;
                }

                if (kept is null)
                {
                    MarkStale(row);
                    continue;
                }
            }

            var assist = e.ResourceId != row.Index;
            var lane = assist ? e.LaneOn(row.Index) : e.Lane;
            var (y, height) = BarY(lane, lanes, layout);
            BarContent? content = contentOf is null ? null : contentOf(e);
            var inSelection = IsSelected(e.Id);
            var units = milestone ? 100 : (int)Math.Round(e.UnitsOn(row.Index) * 100);
            var buffered = !milestone && (e.BufferStart != e.Start || e.BufferEnd != e.End);
            var split = !milestone && e.Parts is not null;
            var marked = e.IsPinned || e.Deadline is not null || e.ConstraintDate is not null && e.Constraint != ConstraintType.StartNoEarlierThan;
            var css = content is { CssClass: { Length: > 0 } c0 } ? c0 : null;
            var ruled = _rules.Classes(e);
            // 0.9.4: everything the classes are made of, as bits (beside the strings the rules and BarContent add): the bar this
            // row drew last time keeps its classes and its shape when they are the same, so a re-render (a scroll, a selection
            // elsewhere) builds no strings for a bar that has not changed.
            var look = (milestone ? 1L : 0) | (long)Colour(e) << 1
                | (assist ? 1L << 4 : 0) | (e.AssignmentCount > 1 ? 1L << 5 : 0) | (e.SeriesId is null ? 0 : 1L << 6)
                | (split ? 1L << 7 : 0) | (buffered ? 1L << 8 : 0) | (!milestone && units != 100 ? 1L << 9 : 0)
                | (e.ConflictOn(row.Index) ? 1L << 10 : 0)
                | (sel is not null && e.Id != sel.Id && e.BufferStart < sel.BufferEnd && sel.BufferStart < e.BufferEnd ? 1L << 11 : 0)
                | (critical ? (e.Critical ? 1L << 12 : 1L << 13) : 0)
                | (inSelection ? (selected == e.Id && !assist ? 1L << 14 : 1L << 15) : linked is not null && linked.Contains(e.Id) ? 1L << 16 : 0)
                | (linkFrom == e.Id ? 1L << 17 : 0) | (filtered ? 1L << 18 : 0) | (marked ? 1L << 19 : 0)
                | (long)layout << 20 | (lanes > 1 ? 1L << 23 : 0) | (height < 14 ? 1L << 24 : 0) | (long)Math.Min(lane, 2) << 25
                | (_fold is not null && !milestone && X(e.End) - x < 1 ? 1L << 27 : 0);
            row.Bars.TryGetValue(e.Id, out var bar);
            string classes;
            string[]? parts;
            string? before, after, shape;
            if (bar is not null && bar.Look == look && bar.Start == e.Start.Ticks && bar.End == e.End.Ticks
                && string.Equals(bar.Ruled, ruled, StringComparison.Ordinal) && string.Equals(bar.Css, css, StringComparison.Ordinal)
                && (!split && !buffered || bar.Units == units && bar.BufferStart == e.BufferStart.Ticks && bar.BufferEnd == e.BufferEnd.Ticks && SameParts(bar.PartsAt, e.Parts)))
            {
                classes = bar.Classes;
                (shape, parts, before, after) = (bar.Shape, bar.Parts, bar.BufferBefore, bar.BufferAfter);
            }
            else
            {
                parts = null;
                before = after = null;
                shape = milestone ? null : ShapeOf(e, row.Index, out parts, out before, out after, out _);
                classes = (milestone ? "bar milestone step-" : "bar step-") + Colour(e)
                    + (assist ? " assist" : "")
                    + (e.AssignmentCount > 1 ? " multi" : "")
                    + (e.SeriesId is null ? "" : " repeat") // 0.7.0 part 3: an occurrence of a repeating series
                    + (shape is null ? "" : (parts is null ? "" : " split") + (before is not null || after is not null ? " buffered" : "") + (units != 100 ? " part" : ""))
                    + ((look & 1L << 10) != 0 ? " conflict" : "")
                    + ((look & 1L << 11) != 0 ? " overlap" : "")
                    + (critical ? (e.Critical ? " critical" : " noncritical") : "")
                    + (inSelection ? (selected == e.Id && !assist ? " selected primary" : " selected") : linked is not null && linked.Contains(e.Id) ? " linked" : "")
                    + (linkFrom == e.Id ? " link-from" : "")
                    + (filtered ? " filtered" : "")
                    + (marked ? " marked" : "")
                    + (layout == Timeline.EventLayout.Stack ? "" : LayoutClass(lane, lanes, layout, height))
                    + (css is null ? "" : " " + css)
                    + ruled
                    + ((look & 1L << 27) != 0 ? " seam" : ""); // 0.7.0: on a hidden day or hour
            }

            var done = milestone ? 0 : (int)Math.Round(e.PercentDone * 100);
            var room = milestone ? MilestoneLabelRoom(i, e) : 0;
            // Everything visible is in the key, so that a change rebuilds the bar and nothing else does; except
            // where it is and how wide (a zoom moves every bar): those change on the kept bar, whose element
            // follows. The bar this row drew last time is reused when nothing else changed, without a key.
            var badge = content is { Badge: { Length: > 0 } } && width >= 90;
            var marks = marked ? MarksOf(e) : null;
            if (bar is null
                || bar.Start != e.Start.Ticks || bar.End != e.End.Ticks
                || bar.Y != y || bar.Height != height || bar.Done != done || bar.LabelRoom != room || bar.HasBadge != badge
                || !string.Equals(bar.Classes, classes, StringComparison.Ordinal)
                || !string.Equals(bar.Name, e.Name, StringComparison.Ordinal)
                || !string.Equals(bar.Marks, marks, StringComparison.Ordinal)
                || !string.Equals(bar.Shape, shape, StringComparison.Ordinal)
                || !Nullable.Equals(bar.Content, content))
            {
                var key = string.Concat(
                    string.Concat(TimeText.Int(e.Id), "|", TimeText.Int(e.Start.Ticks / TimeSpan.TicksPerMinute), "|", TimeText.Int((e.End - e.Start).Ticks / TimeSpan.TicksPerMinute), "|", Fmt(y), "|", classes, "|", e.Name, _zoneKey),
                    done == 0 ? "" : "|d" + TimeText.Int(done),
                    room == 0 ? "" : "|r" + TimeText.Int(room),
                    content is { } c ? string.Concat("|c", c.Label, "\u0001", c.Detail, "\u0001", c.Badge, badge ? "\u0001b" : "") : "",
                    height == 0 ? "" : "|h" + TimeText.Int(height))
                    + (marks is null ? "" : "|m" + marks) + (shape is null ? "" : "|s" + shape) + (assist ? "|@" + TimeText.Int(row.Index) : "");
                bar = new Bar(key, e.Id, x, y, width, classes)
                {
                    Done = done, Content = content, LabelRoom = room, IsMilestone = milestone, Name = e.Name, Height = height, HasBadge = badge,
                    Start = e.Start.Ticks, End = e.End.Ticks, Marks = marks, Row = row.Index, Shape = shape, Parts = parts, BufferBefore = before, BufferAfter = after, Units = units,
                    Look = look, Ruled = ruled, Css = css, BufferStart = e.BufferStart.Ticks, BufferEnd = e.BufferEnd.Ticks, PartsAt = e.Parts,
                };
            }
            else if (bar.X != x || bar.Width != width)
            {
                bar.X = x;
                bar.Width = width;
                bar.Moved.Value = bar.Moved.Peek() + 1;
            }

            row.NextBars[e.Id] = bar;
            Add(bar);
        }

        (row.Bars, row.NextBars) = (row.NextBars, row.Bars);
        row.NextBars.Clear();
        IReadOnlyList<Bar> result = bars is not null ? bars : was is not null && count == was.Count ? was : Copied();
        row.Last = result;
        ReportBars(started);
        return result;

        void Add(Bar b)
        {
            if (bars is null && was is not null && count < was.Count && ReferenceEquals(was[count], b))
            {
                count++;
                return;
            }

            bars ??= Copied();
            bars.Add(b);
        }

        List<Bar> Copied()
        {
            var list = new List<Bar>(Math.Max(_hits.Count, count));
            for (var k = 0; k < count; k++)
            {
                list.Add(was![k]);
            }

            return list;
        }
    }

    // Two split events' parts are the same (Shape makes a new array each time a row is ordered, and never changes one).
    private static bool SameParts(DateTime[]? a, DateTime[]? b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (a is null || b is null || a.Length != b.Length)
        {
            return false;
        }

        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    // For the benchmark: how many times the rendered window changed, and what building bars cost in C# (bench/timeline.mjs's
    // "C# re-renders" lines). 0.9.4: added up here and sent once after the frame is painted ("perf"), not once a row: that
    // was a call to the page, a string and a JSON.parse for every row of every re-render.
    private void ReportBars(long started)
    {
        _barsMs += (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        if (!_barsReportDue)
        {
            _barsReportDue = true;
            TimelineJs.AfterPaint(JsKey, "perf");
        }
    }

    private bool _barsReportDue;

    /// <summary>
    /// A bar's parts (a split event) and buffers as the styles of their elements, in percent of the bar (so a zoom keeps
    /// them), and its units on a row; their text is the key's. Null when it has none (one piece, no buffers, full time).
    /// </summary>
    private static string? ShapeOf(ScheduledEvent e, int row, out string[]? parts, out string? before, out string? after, out int units)
    {
        parts = null;
        before = after = null;
        units = (int)Math.Round(e.UnitsOn(row) * 100);
        var count = e.SegmentCount;
        if (count == 1 && e.BufferStart == e.Start && e.BufferEnd == e.End && units == 100)
        {
            return null;
        }

        var span = Math.Max(1, (e.End - e.Start).TotalMinutes) / 100;
        var text = TimeText.Int(units);
        if (count > 1)
        {
            parts = new string[count];
            for (var k = 0; k < count; k++)
            {
                parts[k] = "left:" + Pct((e.SegmentStart(k) - e.Start).TotalMinutes / span) + "%;width:" + Pct((e.SegmentEnd(k) - e.SegmentStart(k)).TotalMinutes / span) + "%";
                text += "|" + parts[k];
            }
        }

        if (e.BufferStart != e.Start)
        {
            var w = Pct((e.Start - e.BufferStart).TotalMinutes / span);
            before = "width:" + w + "%;left:-" + w + "%";
            text += "|b" + before;
        }

        if (e.BufferEnd != e.End)
        {
            after = "width:" + Pct((e.BufferEnd - e.End).TotalMinutes / span) + "%";
            text += "|a" + after;
        }

        return text;
    }

    /// <summary>A percentage to a hundredth.</summary>
    private static string Pct(double v) => TimeText.Num(Math.Round(v * 100) / 100);

    /// <summary>What a bar's marks show, as text: its pin and the links it breaks, its constraint, its deadline.</summary>
    private string MarksOf(ScheduledEvent e)
    {
        var text = e.IsPinned ? "p" + TimeText.Int((long)WorstSlip(e).TotalMinutes) : "";
        if (e.ConstraintDate is DateTime c && e.Constraint != ConstraintType.StartNoEarlierThan)
        {
            text += "|c" + TimeText.Int((int)e.Constraint) + (e.ConstraintViolated ? "v" : "") + TimeText.Int(c.Ticks / TimeSpan.TicksPerMinute);
        }

        if (e.Deadline is DateTime d)
        {
            text += "|d" + (e.MissesDeadline ? "m" : "") + TimeText.Int(d.Ticks / TimeSpan.TicksPerMinute);
        }

        return text;
    }

    /// <summary>The most working time by which a pinned event breaks one of its links (zero: none).</summary>
    internal TimeSpan WorstSlip(ScheduledEvent e)
    {
        var worst = TimeSpan.Zero;
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var d in pass == 0 ? Schedule.PredecessorsOf(e.Id) : Schedule.SuccessorsOf(e.Id))
            {
                var slip = Schedule.LinkSlip(d.From, d.To);
                if (slip > worst)
                {
                    worst = slip;
                }
            }
        }

        return worst;
    }

    /// <summary>
    /// Where <paramref name="t"/> falls along a bar, in percent of its width (outside 0-100 past its ends): so
    /// a mark stays put through a zoom, which resizes the bar without rebuilding it. A milestone's is its middle.
    /// </summary>
    internal static string PercentAlong(ScheduledEvent e, DateTime t) => e.IsMilestone
        ? "50"
        : TimeText.Num((t - e.Start).TotalMinutes / Math.Max(1, (e.End - e.Start).TotalMinutes) * 100, 2);

    /// <summary>"ne" (no earlier than: an opening bracket), "nl" (no later than: a closing one) or "must" (a filled pin).</summary>
    internal static string ConstraintMark(ConstraintType type) => type switch
    {
        ConstraintType.StartNoEarlierThan or ConstraintType.FinishNoEarlierThan => "ne",
        ConstraintType.StartNoLaterThan or ConstraintType.FinishNoLaterThan => "nl",
        _ => "must",
    };

    /// <summary>Half a milestone's diamond, in pixels: it is 14 px across, centred on its instant.</summary>
    public const int MilestoneHalf = 7;

    /// <summary>
    /// Where a milestone's label starts, from its instant: past the diamond and past the place the link dot
    /// takes beside it (the stylesheet's <c>.bar.milestone .bar-label</c> left, 36 px from the bar's left edge).
    /// </summary>
    private const int MilestoneLabelAt = 36 - MilestoneHalf;

    /// <summary>The room a milestone's label has: up to the next bar in its lane, at most 160 px.</summary>
    private int MilestoneLabelRoom(int index, ScheduledEvent e)
    {
        var room = 160;
        for (var j = index + 1; j < _hits.Count; j++)
        {
            var next = _hits[j];
            if (next.Lane == e.Lane && next.Start >= e.Start)
            {
                room = Math.Min(room, F(X(next.Start) - X(e.Start)) - MilestoneLabelAt - 6);
                break;
            }
        }

        return Math.Max(0, room);
    }

    private int _windowCalls;

    // A big edit renders what is on screen first; the rows it left behind catch up a few at a time, each
    // batch after a frame is painted.
    private const int DeferAbove = 200, CatchUpRows = 12;
    private readonly List<Row> _stale = new();
    private bool _deferOffscreen;

    // 0.7.0 part 2: set during a wheel or pinch zoom step (a folded axis has about 1.4 times the bars on screen).
    private bool _zoomDefer;

    private void MarkStale(Row row)
    {
        if (!row.Stale)
        {
            row.Stale = true;
            _stale.Add(row);
        }
    }

    /// <summary>Brings up to date the next few rows a big edit deferred; asks for another round while any are left.</summary>
    private void CatchUp()
    {
        var n = Math.Min(CatchUpRows, _stale.Count);
        var batch = _stale.GetRange(_stale.Count - n, n);
        _stale.RemoveRange(_stale.Count - n, n);
        foreach (var row in batch)
        {
            row.Stale = false;
            row.Refresh.Value = row.Refresh.Peek() + 1;
        }

        if (_stale.Count > 0)
        {
            TimelineJs.AfterPaint(JsKey, "catchup");
        }
    }

    private readonly HashSet<int> _linked = new();
    private (int Id, int Revision) _linkedFor = (-1, -1);

    /// <summary>The events the selected one waits for and that wait for it: drawn picked out.</summary>
    private HashSet<int>? LinkedTo(int? selected)
    {
        if (selected is not int id || Schedule.Events[id].IsRemoved)
        {
            return null;
        }

        var key = (id, Revision.Peek());
        if (_linkedFor != key)
        {
            _linked.Clear();
            foreach (var d in Schedule.PredecessorsOf(id))
            {
                _linked.Add(d.From);
            }

            foreach (var d in Schedule.SuccessorsOf(id))
            {
                _linked.Add(d.To);
            }

            _linkedFor = key;
        }

        return _linked;
    }

    // ---- markers ----------------------------------------------------------------------------------

    /// <summary>Where the project ends, in body pixels: a line that slides when an edit moves the end.</summary>
    public int ProjectEndX
    {
        get
        {
            _ = Revision.Value;
            _ = Scale.Value;
            _ = _ends.Value;
            // Scheduled backward from a deadline, the date that comes out is the start.
            return F(X(Schedule.Direction == ScheduleDirection.Backward ? Schedule.FirstStart : Schedule.ProjectEnd));
        }
    }

    public string ProjectEndLabel
    {
        get
        {
            _ = Revision.Value;
            _ = _ends.Value;
            return Schedule.Direction == ScheduleDirection.Backward
                ? F(TimelineText.Starts, When(Schedule.FirstStart))
                : F(TimelineText.Ends, When(Schedule.ProjectEnd));
        }
    }

    /// <summary>Where <see cref="TimelineOptions.Now"/> is, in body pixels; null when there is no now line or it is off the axis.</summary>
    public int? NowX
    {
        get
        {
            _ = Scale.Value;
            if (Options.Now is null)
            {
                return null;
            }

            if (_firstView?.Value == true)
            {
                return null; // 0.9.3: not before the page has measured the timeline (InitialViewport)
            }

            var now = Options.Now();
            return now < Origin || now > Horizon.Value ? null : F(X(now));
        }
    }

    /// <summary>Today's column in body pixels (x, width), for one faint tint behind every row; null when today is off the axis.</summary>
    public (int X, int Width)? TodayColumn
    {
        get
        {
            _ = Scale.Value;
            _ = _axisVersion.Value;
            if (_firstView?.Value == true)
            {
                return null; // 0.9.3: as NowX
            }

            var today = Now().Date;
            return today < Origin || today >= Horizon.Value ? null : (F(X(today)), _fold is null ? F(24 * _pph) : F(X(today.AddDays(1))) - F(X(today)));
        }
    }

    /// <summary>
    /// Flags in <see cref="OverviewRects"/>: the low three bits are the step colour, then these; from bit 8
    /// up, how much of it is done in whole percent (drawn as a darker left part); above that, the rule marks: pinned,
    /// date rule not met, deadline missed.
    /// </summary>
    private const int FlagConflict = 8, FlagDimmed = 16, FlagCritical = 32, FlagSelected = 64, FlagMilestone = 128, DoneShift = 8,
        FlagPinned = 1 << 16, FlagRuleBroken = 1 << 17, FlagLate = 1 << 18;

    /// <summary>
    /// The rendered window's bars for the canvas, six numbers each: x, y (body pixels), width, height
    /// (0: the density's bar height; set by the Pack and Overlap layouts), flags, event id. Empty unless
    /// <see cref="OverviewMode"/>. Bars under a pixel wide stay in (the canvas merges them per pixel).
    /// </summary>
    public double[] OverviewRects()
    {
        var started = Stopwatch.GetTimestamp();
        var w = Rendered.Value;
        _ = Revision.Value;
        var critical = ShowCritical.Value;
        var selected = Selected.Value;
        if (!OverviewMode)
        {
            return Array.Empty<double>();
        }

        var pph = _pph;
        var from = TimeAt(w.X0);
        var to = TimeAt(w.X1);
        var rects = new List<double>(6 * 1024);
        _ = RowList.Value;
        var eventFilter = EventFilter.Value;
        var dim = FilterMode.Value == Timeline.FilterMode.Dim;
        var layout = EventLayout.Value;
        var end = Math.Min(w.RowEnd, _viewRes.Length);
        for (var v = w.RowStart; v < end; v++)
        {
            var r = _viewRes[v];
            if (r < 0)
            {
                continue;
            }

            var lanes = Schedule.Resources[r].LaneCount;
            _hits.Clear();
            Schedule.EventsInWindow(r, from, to, _hits);
            foreach (var e in _hits)
            {
                var filtered = eventFilter is not null && !eventFilter(e);
                if (filtered && !dim)
                {
                    continue;
                }

                var flags = Colour(e)
                    | (e.ConflictOn(r) ? FlagConflict : 0)
                    | (critical ? (e.Critical ? FlagCritical : FlagDimmed) : filtered ? FlagDimmed : 0)
                    | (selected == e.Id ? FlagSelected : 0)
                    | (e.IsMilestone ? FlagMilestone : (int)Math.Round(e.PercentDone * 100) << DoneShift)
                    | (e.IsPinned ? FlagPinned : 0) | (e.ConstraintViolated ? FlagRuleBroken : 0) | (e.MissesDeadline ? FlagLate : 0);
                var (y, height) = BarY(e.LaneOn(r), lanes, layout);
                var width = _fold is null ? (e.End - e.Start).TotalHours * pph : X(e.End) - X(e.Start);
                // Whole pixels, two at least, down to Weeks (1 px an hour or more); further out the true
                // place and width, to a quarter pixel (the canvas adds up the bars that share a pixel).
                var coarse = pph >= 1;
                rects.Add(coarse ? Math.Round(X(e.Start)) : Math.Round(X(e.Start) * 4) / 4);
                rects.Add(_rowTop[v] + y);
                rects.Add(e.IsMilestone ? 0 : coarse ? Math.Max(2, Math.Round(width)) : Math.Round(width * 4) / 4);
                rects.Add(height);
                rects.Add(flags);
                rects.Add(e.Id);
            }
        }

        var result = rects.ToArray();
        ReportBars(started);
        return result;
    }
    private double _barsMs;

    // ---- dependency lines -------------------------------------------------------------------------

    private readonly HashSet<int> _visible = new();
    private readonly StringBuilder _path = new();
    private readonly StringBuilder _leadPath = new();
    private readonly StringBuilder _brokenPath = new();
    private Computed<string[]>? _mainPaths;
    private Computed<string[]>? _selectedPaths;

    /// <summary>
    /// The lines under the selected event's: in All mode one SVG path for every dependency with an end in
    /// the rendered window (from the predecessor's end or start to the successor's start or end, by type,
    /// with an arrowhead; one element whatever the count, so the lines cost a string and an attribute, not a
    /// node each); in Focus mode the chain of the event under the pointer. A lead's last stretch is in
    /// <see cref="DependencyLeadPath"/>, a link a pinned event breaks in <see cref="DependencyBrokenPath"/>.
    /// </summary>
    public string DependencyPath() => MainPaths()[0];

    /// <summary>The last stretch of each drawn link with a lead (negative lag), drawn dashed.</summary>
    public string DependencyLeadPath() => MainPaths()[1];

    /// <summary>Each drawn link that a pinned event breaks, drawn dashed in the conflict colour.</summary>
    public string DependencyBrokenPath() => MainPaths()[2];

    private string[] MainPaths() => (_mainPaths ??= new Computed<string[]>(BuildMainPaths)).Value;

    private string[] SelectedPaths() => (_selectedPaths ??= new Computed<string[]>(BuildSelectedPaths)).Value;

    private static readonly string[] NoPaths = { "", "", "" };

    private string[] TakePaths(StringBuilder main)
    {
        var result = new[] { main.ToString(), _leadPath.ToString(), _brokenPath.ToString() };
        _leadPath.Clear();
        _brokenPath.Clear();
        return result;
    }

    private string[] BuildMainPaths()
    {
        // Revision, not Layout: an edit that changes the layout bumps both, Layout first, and reading
        // only the later one draws the lines once per edit instead of twice.
        var w = Rendered.Value;
        _ = Revision.Value;
        _ = RowList.Value;
        _drawnMain.Clear();
        _leadPath.Clear();
        _brokenPath.Clear();
        if (!DependenciesDrawn || w.RowEnd <= w.RowStart)
        {
            return NoPaths;
        }

        _path.Clear();
        if (DependencyMode.Value == Timeline.DependencyMode.Focus)
        {
            // Hovered is read only in this mode, so in All mode the pointer costs nothing.
            if (Hovered.Value is int hovered && hovered != Selected.Value)
            {
                ChainPath(hovered, _path, _drawnMain);
            }

            return TakePaths(_path);
        }

        var from = TimeAt(w.X0);
        var to = TimeAt(w.X1);
        _visible.Clear();
        _ = EventFilter.Value;
        _ = FilterMode.Value;
        var end = Math.Min(w.RowEnd, _viewRes.Length);
        for (var v = w.RowStart; v < end; v++)
        {
            if (_viewRes[v] < 0)
            {
                continue;
            }

            _hits.Clear();
            Schedule.EventsInWindow(_viewRes[v], from, to, _hits);
            foreach (var e in _hits)
            {
                _visible.Add(e.Id);
            }
        }

        foreach (var id in _visible)
        {
            foreach (var d in Schedule.SuccessorsOf(id))
            {
                AppendLink(_path, d, _drawnMain, true);
            }

            foreach (var d in Schedule.PredecessorsOf(id))
            {
                if (!_visible.Contains(d.From))
                {
                    AppendLink(_path, d, _drawnMain, true);
                }
            }
        }

        return TakePaths(_path);
    }

    /// <summary>The selected event's chain (what it waits for and what waits for it, through every step), drawn on top in the focus colour.</summary>
    public string SelectedDependencyPath() => SelectedPaths()[0];

    /// <summary>The selected chain's leads, dashed in the focus colour.</summary>
    public string SelectedDependencyLeadPath() => SelectedPaths()[1];

    /// <summary>The selected chain's broken links, dashed in the conflict colour.</summary>
    public string SelectedDependencyBrokenPath() => SelectedPaths()[2];

    private string[] BuildSelectedPaths()
    {
        _ = Revision.Value;
        _ = RowList.Value;
        _ = Scale.Value;
        _drawnSelected.Clear();
        _leadPath.Clear();
        _brokenPath.Clear();
        if (Selected.Value is not int id || !DependenciesDrawn)
        {
            return NoPaths;
        }

        var path = new StringBuilder();
        ChainPath(id, path, _drawnSelected);
        return TakePaths(path);
    }

    private const int ChainLimit = 400;

    /// <summary>
    /// The lines of an event's chain: upstream through its predecessors and downstream through its
    /// successors (not sideways into its predecessors' other successors), at most <see cref="ChainLimit"/> links.
    /// </summary>
    private void ChainPath(int id, StringBuilder path, List<(int From, int To)> drawn)
    {
        if ((uint)id >= (uint)Schedule.Events.Count || Schedule.Events[id].IsRemoved)
        {
            return;
        }

        var links = 0;
        for (var pass = 0; pass < 2; pass++)
        {
            var upstream = pass == 0;
            var queue = new Queue<int>();
            var seen = new HashSet<int> { id };
            queue.Enqueue(id);
            while (queue.Count > 0 && links < ChainLimit)
            {
                var at = queue.Dequeue();
                foreach (var d in upstream ? Schedule.PredecessorsOf(at) : Schedule.SuccessorsOf(at))
                {
                    AppendLink(path, d, drawn, true);
                    links++;
                    var next = upstream ? d.From : d.To;
                    if (seen.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Lines are drawn while <see cref="ShowDependencies"/> is on, <see cref="DependencyMode"/> is not Off,
    /// and the zoom is Days or Hours: at Weeks zoom about a thousand bars are on screen and their lines are
    /// a grey wash that costs frames to repaint.
    /// </summary>
    public bool DependenciesDrawn => ShowDependencies.Value && DependencyMode.Value != Timeline.DependencyMode.Off && _pph >= CanvasBelow;

    /// <summary>The middle of an event's bar in body pixels; -1 when its row is not shown.</summary>
    private int MiddleY(ScheduledEvent e) => MiddleY(e, e.ResourceId);

    /// <summary>The middle of an event's bar on one of its rows, in body pixels; -1 when that row is not shown.</summary>
    private int MiddleY(ScheduledEvent e, int resourceId)
    {
        var v = RowOf(resourceId);
        if (v < 0)
        {
            return -1;
        }

        var (y, height) = BarY(e.LaneOn(resourceId), Schedule.Resources[resourceId].LaneCount, _eventLayout);
        return _rowTop[v] + y + (height == 0 ? _metrics.Bar : height) / 2;
    }

    /// <summary>
    /// A bar's top inside its row and its height (0: the density's bar height) in a layout. Stack gives each
    /// lane its own place; Pack thins the lanes to fit one row (at least 10 px; lanes past what fits overlap
    /// the last); Overlap draws them over each other, 4 px apart (at most 8).
    /// </summary>
    private (int Y, int Height) BarY(int lane, int lanes, EventLayout layout)
    {
        var m = _metrics;
        switch (layout)
        {
            case Timeline.EventLayout.Pack when lanes > 1:
                var room = m.Row - 2 * m.Padding + 2;
                var pitch = Math.Max(12, room / lanes);
                var fit = Math.Max(1, room / pitch);
                return (m.Padding + Math.Min(lane, fit - 1) * pitch, pitch - 2);
            case Timeline.EventLayout.Overlap when lanes > 1:
                return (m.Padding - 2 + Math.Min(lane, 2) * 4, m.Bar - 4);
            default:
                return (m.Padding + (layout == Timeline.EventLayout.Stack ? lane * m.Lane : 0), 0);
        }
    }

    /// <summary>The classes a Pack or Overlap layout adds: a thin bar hides its label; a later lane is drawn over the first, a little lighter.</summary>
    private static string LayoutClass(int lane, int lanes, EventLayout layout, int height) => layout switch
    {
        _ when lanes <= 1 => "",
        Timeline.EventLayout.Pack => height < 14 ? " packed thin" : " packed",
        _ => lane == 0 ? " layered" : lane == 1 ? " layered l1" : " layered l2",
    };

    private readonly (int X, int Y)[] _corners = new (int, int)[6];

    /// <summary>
    /// The corners of the line from <paramref name="fromId"/> to <paramref name="toId"/>, in whole body
    /// pixels, into <see cref="_corners"/>; returns how many. By <paramref name="type"/>, the line leaves the
    /// predecessor's end (rightwards) or start (leftwards) and reaches the successor's start (from the left)
    /// or end (from the right). A milestone's line leaves or reaches the tip of its diamond.
    /// </summary>
    private int LinkCorners(int fromId, int toId, DependencyType type)
    {
        var a = Schedule.Events[fromId];
        var b = Schedule.Events[toId];
        if (!IsShown(a) || !IsShown(b))
        {
            return 0;
        }

        // Out: +1 from a finish, -1 from a start. In: +1 into a start (from the left), -1 into a finish.
        var fromFinish = type is DependencyType.FinishToStart or DependencyType.FinishToFinish;
        var toStart = type is DependencyType.FinishToStart or DependencyType.StartToStart;
        var dOut = fromFinish ? 1 : -1;
        var dIn = toStart ? 1 : -1;
        var x1 = F(X(fromFinish ? a.End : a.Start)) + (a.IsMilestone ? dOut * MilestoneHalf : 0);
        var x2 = F(X(toStart ? b.Start : b.End)) - (b.IsMilestone ? dIn * MilestoneHalf : 0);
        var (y1, y2) = (MiddleY(a), MiddleY(b));
        const int stub = 8;
        var c = _corners;
        // One turn where both stubs reach: beside the end it leaves (finish to start, start to finish) or
        // past both ends (start to start: left of both; finish to finish: right of both).
        int? turn = type switch
        {
            DependencyType.FinishToStart => x2 - x1 >= 2 * stub ? x1 + stub : null,
            DependencyType.StartToFinish => x1 - x2 >= 2 * stub ? x1 - stub : null,
            DependencyType.StartToStart => Math.Min(x1, x2) - stub,
            _ => Math.Max(x1, x2) + stub,
        };
        if (turn is int t)
        {
            c[0] = (x1, y1);
            c[1] = (t, y1);
            c[2] = (t, y2);
            c[3] = (x2, y2);
            return 4;
        }

        // The ends are too close (or the wrong way round) to turn in between: go round, through the gap
        // between the two bars' lanes.
        var between = y2 >= y1 ? y1 + _metrics.Lane / 2 : y1 - _metrics.Lane / 2;
        c[0] = (x1, y1);
        c[1] = (x1 + dOut * stub, y1);
        c[2] = (x1 + dOut * stub, between);
        c[3] = (x2 - dIn * stub, between);
        c[4] = (x2 - dIn * stub, y2);
        c[5] = (x2, y2);
        return 6;
    }

    /// <summary>A dependency's type, for a line known by its two ends (finish to start if there is none).</summary>
    private DependencyType TypeOf(int from, int to) => Schedule.DependencyOf(from, to) is { } d ? d.Type : DependencyType.FinishToStart;

    /// <summary>
    /// Whether a link is broken where it is drawn: only a pinned event can break one (forward, the successor;
    /// backward, the predecessor too), so the slip is measured for those alone.
    /// </summary>
    private bool IsBroken(Dependency d) =>
        (Schedule.Events[d.To].IsPinned || Schedule.Events[d.From].IsPinned) && Schedule.LinkSlip(d.From, d.To) > TimeSpan.Zero;

    /// <summary>
    /// A link's line and arrowhead into <paramref name="path"/>. With <paramref name="extras"/>, a link a
    /// pinned event breaks goes to the broken path instead, and a lead's last stretch to the lead path.
    /// </summary>
    private void AppendLink(StringBuilder path, Dependency d, List<(int From, int To)>? drawn, bool extras)
    {
        var n = LinkCorners(d.From, d.To, d.Type);
        if (n == 0)
        {
            // An end has no bar (its row is filtered out or folded away, or the event filter hides it):
            // the line is left out. Cheaper than a stub to the row's edge, and nothing points nowhere.
            return;
        }

        drawn?.Add((d.From, d.To));
        if (extras && IsBroken(d))
        {
            path = _brokenPath;
        }

        var lead = extras && d.Lag < TimeSpan.Zero && path != _brokenPath;
        var (px, py) = AppendRounded(path, _corners, n, !lead);
        var (x2, y2) = _corners[n - 1];
        if (lead)
        {
            _leadPath.Append('M').Append(px).Append(',').Append(py).Append('L').Append(x2).Append(',').Append(y2);
        }

        // The arrowhead points the way the line comes in: rightwards into a start, leftwards into a finish.
        var back = d.Type is DependencyType.FinishToStart or DependencyType.StartToStart ? 5 : -5;
        path.Append('M').Append(x2 - back).Append(',').Append(y2 - 4)
            .Append('L').Append(x2).Append(',').Append(y2)
            .Append('L').Append(x2 - back).Append(',').Append(y2 + 4);
    }

    /// <summary>
    /// An axis-aligned polyline with each corner rounded (radius 4 or less), in whole pixels; without
    /// <paramref name="last"/>, it stops where its last stretch begins. Returns that point.
    /// </summary>
    private static (int X, int Y) AppendRounded(StringBuilder path, (int X, int Y)[] p, int n, bool last)
    {
        const int radius = 4;
        path.Append('M').Append(p[0].X).Append(',').Append(p[0].Y);
        var prev = p[0];
        var pen = p[0];
        for (var i = 1; i < n - 1; i++)
        {
            var at = p[i];
            var next = p[i + 1];
            var inLength = Math.Abs(at.X - prev.X) + Math.Abs(at.Y - prev.Y);
            var outLength = Math.Abs(next.X - at.X) + Math.Abs(next.Y - at.Y);
            if (inLength == 0)
            {
                continue;
            }

            var r = Math.Min(radius, Math.Min(inLength / 2, outLength / 2));
            if (r <= 0 || outLength == 0)
            {
                path.Append('L').Append(at.X).Append(',').Append(at.Y);
                prev = pen = at;
                continue;
            }

            var (inX, inY) = (Math.Sign(at.X - prev.X), Math.Sign(at.Y - prev.Y));
            var (outX, outY) = (Math.Sign(next.X - at.X), Math.Sign(next.Y - at.Y));
            pen = (at.X + outX * r, at.Y + outY * r);
            path.Append('L').Append(at.X - inX * r).Append(',').Append(at.Y - inY * r)
                .Append('Q').Append(at.X).Append(',').Append(at.Y).Append(' ').Append(pen.X).Append(',').Append(pen.Y);
            prev = at;
        }

        if (last)
        {
            path.Append('L').Append(p[n - 1].X).Append(',').Append(p[n - 1].Y);
        }

        return pen;
    }

    // Whole pixels: formatting doubles was most of the cost of the path.
    private static int F(double v) => (int)Math.Round(v);

    // ---- who may edit -----------------------------------------------------------------------------

    /// <summary>
    /// Read-only refuses every edit, from anywhere. <see cref="TimelineOptions.CanEdit"/> is asked about
    /// edits from the timeline itself (<paramref name="fromUi"/>); a refusal shakes the bar and says so.
    /// </summary>
    internal bool Allowed(EditRequest request, bool fromUi)
    {
        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return false;
        }

        if (fromUi && request.EventId is int flagged && Live(flagged) && _rules.LockedOut(request, Schedule.Events[flagged]) is { } why)
        {
            Refuse(flagged, why);
            return false;
        }

        if (fromUi && Options.CanEdit is { } canEdit && !canEdit(request))
        {
            LastAction.Value = F(TimelineText.NotAllowed, Describe(request));
            if (request.EventId is int id)
            {
                TimelineJs.Shake(JsKey, id);
            }

            return false;
        }

        if (fromUi && request.EventId is int rules && (request.Kind is EditKind.Move or EditKind.Resize or EditKind.ResizeStart) && _rules.HasRules(Schedule.Events[rules]))
        {
            // Overlap and the event's area are checked on the result, after the edit (AfterEdit undoes a breach).
            _checkRules = true;
        }

        return true;
    }

    private string Describe(EditRequest r)
    {
        var name = r.EventId is int id ? Schedule.Events[id].Name : r.Name;
        return r.Kind switch
        {
            EditKind.Move => F(TimelineText.DescMove, name, Schedule.Resources[r.ResourceId].Name),
            EditKind.Resize => F(TimelineText.DescResize, name),
            EditKind.ResizeStart => F(TimelineText.DescResizeStart, name),
            EditKind.Create => F(TimelineText.DescCreate, Schedule.Resources[r.ResourceId].Name),
            EditKind.Delete => F(TimelineText.DescDelete, name),
            EditKind.Link => F(TimelineText.DescLink, name, r.DependencyFrom is int f ? Schedule.Events[f].Name : ""),
            EditKind.Unlink => F(TimelineText.DescUnlink, r.DependencyFrom is int f2 ? Schedule.Events[f2].Name : "", name),
            EditKind.Progress => F(TimelineText.DescProgress, name),
            _ => F(TimelineText.DescRename, name),
        };
    }

    internal bool Live(int eventId) => (uint)eventId < (uint)Schedule.Events.Count && !Schedule.Events[eventId].IsRemoved;

    // ---- changing the schedule --------------------------------------------------------------------

    /// <summary>"id,move|resize|start,dx,dy" from timeline.mjs: the bar's snapped pixel offset when it was dropped.</summary>
    public void Drop(string message)
    {
        DropCore(message);
        if (_hooks is { } hooks)
        {
            var p = message.Split(',');
            hooks.Dropped(p.Length > 3 ? Num(p[2]) : 0, p.Length > 3 ? Num(p[3]) : 0);
        }
    }

    private void DropCore(string message)
    {
        var p = message.Split(',');
        // "id@row": the bar on another of the event's rows than its primary one.
        var at = p[0].IndexOf('@');
        var id = TimeText.ParseInt(at < 0 ? p[0] : p[0].Substring(0, at));
        if (!Live(id))
        {
            return;
        }

        var dx = Num(p[2]);
        var dy = Num(p[3]);
        var e = Schedule.Events[id];
        if (Armed.Peek() is not null)
        {
            Armed.Value = null;
        }

        var snap = Snap;
        var shift = _fold is null ? TimeSpan.FromMinutes(Math.Round(dx / _pph * 60 / snap) * snap) : _fold.Shift(p[1] == "resize" ? e.End : e.Start, dx, snap);
        var onRow = at < 0 ? e.ResourceId : TimeText.ParseInt(p[0].Substring(at + 1));
        if (p[1].StartsWith("seg", StringComparison.Ordinal) && TimeText.ParseInt(p[1].Substring(3)) is var part and > 0)
        {
            MovePart(e, part, shift);
            return;
        }

        if (onRow != e.ResourceId && e.IsAssignedTo(onRow) && p[1] == "move")
        {
            DropAssist(e, onRow, shift, dy);
            return;
        }

        switch (p[1])
        {
            case "resize" or "start" when shift == TimeSpan.Zero:
                // 0.7.0: let go where it began: nothing changes, and no undo step is made.
                break;
            case "resize":
                SetWorkCore(id, SnapWork(WorkFor(e, Schedule.CalendarOf(e).WorkBetween(e.Start, e.End + shift))), fromUi: true, "drop", TimelineText.ResizedTo);
                break;
            case "start":
                SetStartCore(id, e.Start + shift, fromUi: true, "drop");
                break;
            default:
                // The resource row under the middle of the bar where it was let go; over a group header (not
                // a drop target) it stays on its own.
                var row = MiddleY(e) is var middle and >= 0 ? ResourceAt(middle + dy) ?? e.ResourceId : e.ResourceId;
                if (shift == TimeSpan.Zero && row == e.ResourceId && !(p.Length > 4 && p[4] == "pin"))
                {
                    break;
                }

                if (p.Length > 4 && p[4] == "pin")
                {
                    // Alt held: pinned where it landed, one undo.
                    PinCore(id, e.Start + shift, row, fromUi: true);
                }
                else if (IsSelected(id) && SelectionCount > 1)
                {
                    MoveSelection(shift, PositionOf(row) - PositionOf(e.ResourceId), "drop", id);
                }
                else
                {
                    MoveCore(id, e.Start + shift, row, fromUi: true, "drop");
                }

                break;
        }
    }

    /// <summary>Work in whole snap steps (5 or 15 minutes at the current scale), one at least.</summary>
    private TimeSpan SnapWork(TimeSpan work)
    {
        var snap = Math.Min(Snap, SnapMinutes);
        return TimeSpan.FromMinutes(Math.Max(snap, Math.Round(work.TotalMinutes / snap) * snap));
    }

    /// <summary>
    /// Moves an event from code (a form, a command): not before <paramref name="notBefore"/>, on
    /// <paramref name="resourceId"/>. Undoable, animated and shown like a drop.
    /// </summary>
    public void Move(int eventId, DateTime notBefore, int resourceId) => MoveCore(eventId, notBefore, resourceId, fromUi: false, "edit");

    /// <summary>
    /// Moves an event from code onto <paramref name="resourceId"/>, not before <paramref name="notBefore"/>;
    /// null takes the constraint away (as soon as its predecessors allow). Undoable and animated.
    /// </summary>
    public void Move(int eventId, DateTime? notBefore, int resourceId) => MoveCore(eventId, notBefore, resourceId, fromUi: false, "edit");

    internal bool MoveCore(int eventId, DateTime? notBefore, int resourceId, bool fromUi, string kind)
    {
        var e = Schedule.Events[eventId];
        if (!Live(eventId) || !Allowed(new EditRequest(EditKind.Move, eventId, resourceId, notBefore ?? e.Start, e.Work, e.Name), fromUi))
        {
            return false;
        }

        if (resourceId != e.ResourceId && e.IsAssignedTo(resourceId))
        {
            Refuse(eventId, "“" + e.Name + "” is on " + Schedule.Resources[resourceId].Name + " already");
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.Move(eventId, notBefore, resourceId);
        AfterEdit(changed, F(TimelineText.MovedTo, e.Name, Schedule.Resources[resourceId].Name), sw, kind, eventId);
        return true;
    }

    /// <summary>
    /// Pins an event at <paramref name="start"/> (null: where it is) on <paramref name="resourceId"/> (null: its
    /// own): the engine no longer moves it, and a link it breaks is drawn dashed in the conflict colour. One
    /// undo; an Alt-drag of a bar does the same where it is let go.
    /// </summary>
    public bool Pin(int eventId, DateTime? start = null, int? resourceId = null) =>
        Live(eventId) && PinCore(eventId, start ?? Schedule.Events[eventId].Start, resourceId ?? Schedule.Events[eventId].ResourceId, fromUi: false);

    /// <summary>Lets a pinned event go: it is scheduled by its links and constraint again. One undo.</summary>
    public bool Unpin(int eventId)
    {
        if (!Live(eventId) || !Schedule.Events[eventId].IsPinned || !Allowed(EditOf(EditKind.Move, eventId), fromUi: false))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        AfterEdit(History.Unpin(eventId), F(TimelineText.Unpinned, Schedule.Events[eventId].Name), sw, "edit", eventId);
        return true;
    }

    private bool PinCore(int eventId, DateTime start, int resourceId, bool fromUi)
    {
        var e = Schedule.Events[eventId];
        if (!Live(eventId) || !Allowed(new EditRequest(EditKind.Move, eventId, resourceId, start, e.Work, e.Name), fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.Pin(eventId, start, resourceId);
        AfterEdit(changed, F(TimelineText.PinnedAt, e.Name, When(e.Start)), sw, fromUi ? "drop" : "edit", eventId);
        return true;
    }

    /// <summary>
    /// Sets an event's date rule (<see cref="ConstraintType"/>; a date for all but "as soon as" and "as late as
    /// possible"), rescheduled and animated, one undo. Returns false for an event that is not there.
    /// </summary>
    public bool SetConstraint(int eventId, ConstraintType type, DateTime? date = null)
    {
        if (date is null && type is not (ConstraintType.AsSoonAsPossible or ConstraintType.AsLateAsPossible))
        {
            throw new ArgumentException(type + " needs a date.", nameof(date));
        }

        if (!Live(eventId) || !Allowed(EditOf(EditKind.Move, eventId), fromUi: false))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        AfterEdit(History.SetConstraint(eventId, type, date), F(TimelineText.NameColon, Schedule.Events[eventId].Name, ConstraintName(type, Locale) + (date is { } d ? " " + When(d) : "")), sw, "edit", eventId);
        return true;
    }

    /// <summary>
    /// Gives an event its own working calendar (null: back to its resource's), rescheduled and animated, one undo: a
    /// night job on a day crew's row. Returns false for an event that is not there.
    /// </summary>
    public bool SetCalendar(int eventId, WorkCalendar? calendar)
    {
        if (!Live(eventId) || !Allowed(EditOf(EditKind.Move, eventId), fromUi: false))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        AfterEdit(History.SetCalendar(eventId, calendar), F(TimelineText.NameColon, Schedule.Events[eventId].Name, T(calendar is null ? TimelineText.ResourceCalendar : TimelineText.ItsOwnCalendar)), sw, "edit", eventId);
        return true;
    }

    /// <summary>Sets or clears (null) an event's deadline: a flag on its bar, and its end past it in the conflict colour. One undo.</summary>
    public bool SetDeadline(int eventId, DateTime? deadline)
    {
        if (!Live(eventId) || !Allowed(EditOf(EditKind.Move, eventId), fromUi: false))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        AfterEdit(History.SetDeadline(eventId, deadline), F(TimelineText.NameColon, Schedule.Events[eventId].Name, deadline is { } d ? F(TimelineText.DeadlineAt, When(d)) : T(TimelineText.NoDeadline)), sw, "edit", eventId);
        return true;
    }

    private EditRequest EditOf(EditKind kind, int eventId)
    {
        var e = Schedule.Events[eventId];
        return new EditRequest(kind, eventId, e.ResourceId, e.Start, e.Work, e.Name);
    }

    /// <summary>"Start no earlier than", "Must finish on", "As late as possible", ...</summary>
    public static string ConstraintName(ConstraintType type) => ConstraintName(type, TimelineLocale.English);

    internal static string ConstraintName(ConstraintType type, TimelineLocale l) => l[type switch
    {
        ConstraintType.StartNoEarlierThan => TimelineText.StartNoEarlierThan,
        ConstraintType.StartNoLaterThan => TimelineText.StartNoLaterThan,
        ConstraintType.FinishNoEarlierThan => TimelineText.FinishNoEarlierThan,
        ConstraintType.FinishNoLaterThan => TimelineText.FinishNoLaterThan,
        ConstraintType.MustStartOn => TimelineText.MustStartOn,
        ConstraintType.MustFinishOn => TimelineText.MustFinishOn,
        ConstraintType.AsLateAsPossible => TimelineText.AsLateAsPossible,
        _ => TimelineText.AsSoonAsPossible,
    }];

    /// <summary>Changes an event's work from code. Undoable, animated and shown like a resize.</summary>
    public void SetWork(int eventId, TimeSpan work) => SetWorkCore(eventId, work, fromUi: false, "edit", TimelineText.SetTo);

    internal bool SetWorkCore(int eventId, TimeSpan work, bool fromUi, string kind, TimelineText what)
    {
        var e = Schedule.Events[eventId];
        if (!Live(eventId) || !Allowed(new EditRequest(EditKind.Resize, eventId, e.ResourceId, e.Start, work, e.Name), fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.SetWork(eventId, work);
        AfterEdit(changed, F(what, e.Name, TimeText.Num(work.TotalHours)), sw, kind, eventId);
        return true;
    }

    /// <summary>
    /// Moves an event's start to <paramref name="start"/> and keeps its end, as dragging the left edge of
    /// its bar does. In engine terms: <see cref="ScheduledEvent.NotBefore"/> becomes <paramref name="start"/>
    /// and <see cref="ScheduledEvent.Work"/> the working time between the first working instant at or after
    /// it and the old end (whole snap steps, at least one), in one undoable edit
    /// (<see cref="EditHistory.Update"/>). The end stays where it was unless a predecessor holds the event
    /// later than <paramref name="start"/>, or <paramref name="start"/> is at or after the end (then the
    /// event keeps one snap step of work).
    /// </summary>
    /// <returns>Whether it was changed (false while read-only).</returns>
    public bool SetStart(int eventId, DateTime start) => SetStartCore(eventId, start, fromUi: false, "edit");

    internal bool SetStartCore(int eventId, DateTime start, bool fromUi, string kind)
    {
        var e = Schedule.Events[eventId];
        if (!Live(eventId))
        {
            return false;
        }

        var calendar = Schedule.CalendarOf(e);
        var work = SnapWork(WorkFor(e, calendar.WorkBetween(calendar.NextWorkingInstant(start), e.End)));
        if (!Allowed(new EditRequest(EditKind.ResizeStart, eventId, e.ResourceId, start, work, e.Name), fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.Update(eventId, start, e.ResourceId, work, "Resize start of " + e.Name);
        AfterEdit(changed, F(TimelineText.StartsAt, e.Name, When(e.Start), TimeText.Num(work.TotalHours)), sw, kind, eventId);
        return true;
    }

    /// <summary>
    /// Adds an event on <paramref name="resourceId"/>, not before <paramref name="start"/>, with
    /// <paramref name="work"/> of working time, and selects it. Undoable (an undo removes it) and animated.
    /// </summary>
    /// <returns>The new event's id; null while read-only.</returns>
    public int? Create(int resourceId, DateTime start, TimeSpan work, string name = "New event") =>
        CreateCore(resourceId, start, work, name, fromUi: false);

    internal int? CreateCore(int resourceId, DateTime start, TimeSpan work, string name, bool fromUi)
    {
        if (!Allowed(new EditRequest(EditKind.Create, null, resourceId, start, work, name), fromUi))
        {
            return null;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var e = History.AddEvent(name, resourceId, work, start);
        AfterEdit(new[] { e.Id }, work == TimeSpan.Zero
            ? F(TimelineText.AddedMilestone, name, Schedule.Resources[resourceId].Name, When(e.Start))
            : F(TimelineText.AddedEvent, name, Schedule.Resources[resourceId].Name, When(e.Start), TimeText.Num(work.TotalHours)), sw, "edit", e.Id);
        SelectOnly(e.Id);
        return e.Id;
    }

    /// <summary>
    /// Deletes an event and its dependencies; what waited for it is rescheduled. Undoable: an undo brings
    /// it back with its dependencies, under the same id.
    /// </summary>
    /// <returns>Whether it was deleted (false while read-only, or if it was already gone).</returns>
    public bool Delete(int eventId) => DeleteCore(eventId, fromUi: false);

    internal bool DeleteCore(int eventId, bool fromUi)
    {
        if (!Live(eventId))
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        if (!Allowed(new EditRequest(EditKind.Delete, eventId, e.ResourceId, e.Start, e.Work, e.Name), fromUi))
        {
            return false;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = History.RemoveEvent(eventId);
        ForgetRemoved();

        AfterEdit(changed, F(TimelineText.DeletedOne, e.Name), sw, "edit");
        return true;
    }

    /// <summary>Renames an event. Undoable.</summary>
    /// <returns>Whether it was renamed (false while read-only, for an empty name, or the same one).</returns>
    public bool Rename(int eventId, string name) => RenameCore(eventId, name, fromUi: false);

    internal bool RenameCore(int eventId, string name, bool fromUi)
    {
        name = name.Trim();
        if (!Live(eventId) || name.Length == 0 || name == Schedule.Events[eventId].Name)
        {
            return false;
        }

        var e = Schedule.Events[eventId];
        if (!Allowed(new EditRequest(EditKind.Rename, eventId, e.ResourceId, e.Start, e.Work, name), fromUi))
        {
            return false;
        }

        var old = e.Name;
        var sw = Stopwatch.StartNew();
        History.Rename(eventId, name);
        AfterEdit(new[] { eventId }, F(TimelineText.RenamedEvent, old, name), sw, "edit");
        return true;
    }

    /// <summary>
    /// Opens a text box over the event's bar to rename it (what F2 and a double-click do): Enter keeps the
    /// new name, Escape lets it be. Scrolls the bar into view first. Does nothing while read-only.
    /// </summary>
    public void StartRename(int eventId)
    {
        if (!Live(eventId))
        {
            return;
        }

        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return;
        }

        var e = Schedule.Events[eventId];
        if (OverviewMode)
        {
            ZoomTo(1);
        }

        SelectOnly(eventId);
        ScrollIntoView(e, centre: false);
        TimelineJs.RenameStart(JsKey, eventId, e.Name);
        LastAction.Value = F(TimelineText.Renaming, e.Name);
    }

    /// <summary>Asks the host's editor (<see cref="TimelineOptions.OnEditRequest"/>) to edit an event. Returns whether one was asked.</summary>
    public bool RequestEdit(int eventId)
    {
        if (Options.OnEditRequest is not { } hook || !Live(eventId) || ReadOnly.Peek())
        {
            return false;
        }

        var p = TimelineJs.BarRect(JsKey, eventId).Split(',');
        var rect = p.Length == 4 ? (Num(p[0]), Num(p[1]), Num(p[2]), Num(p[3])) : (0d, 0d, 0d, 0d);
        hook(new EditRequestArgs(eventId, rect.Item1, rect.Item2, rect.Item3, rect.Item4));
        return true;
    }

    /// <summary>Selects an event and scrolls it into the middle of the screen, with a pulse to find it by.</summary>
    public void Reveal(int eventId)
    {
        if (!Live(eventId))
        {
            return;
        }

        // A folded group or tree opens to show it.
        EnsureShown(Schedule.Events[eventId].ResourceId);
        SelectOnly(eventId);
        ScrollIntoView(Schedule.Events[eventId], centre: true);
        TimelineJs.Pulse(JsKey, eventId);
    }

    /// <summary>
    /// Reveals the next event (after the selected one, wrapping round) whose name contains
    /// <paramref name="text"/>, ignoring case. Returns whether there was one.
    /// </summary>
    public bool FindNext(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        var events = Schedule.Events;
        var start = (Selected.Peek() ?? -1) + 1;
        for (var i = 0; i < events.Count; i++)
        {
            var e = events[(start + i) % events.Count];
            // Events the filters hide are not found (a folded one is: its row opens).
            if (!e.IsRemoved && e.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                && (uint)e.ResourceId < (uint)_resPass.Length && _resPass[e.ResourceId] && PassesEventFilter(e))
            {
                Reveal(e.Id);
                LastAction.Value = F(TimelineText.Found, e.Name, Schedule.Resources[e.ResourceId].Name);
                return true;
            }
        }

        LastAction.Value = F(TimelineText.NotFound, text);
        return false;
    }

    /// <summary>Delays events until none overlaps another on its resource; one undo takes it back.</summary>
    public void Level()
    {
        if (ReadOnly.Peek())
        {
            LastAction.Value = T(TimelineText.ReadOnly);
            return;
        }

        var sw = Stopwatch.StartNew();
        var endBefore = Schedule.ProjectEnd;
        var conflicts = Schedule.ConflictCount;
        BeginEdit();
        var delayed = History.Level();
        var what = delayed.Count == 0
            ? T(TimelineText.NothingOverlaps)
            : F(TimelineText.Levelled, TimeText.Thousands(conflicts), TimeText.Thousands(delayed.Count), When(Schedule.ProjectEnd), When(endBefore));
        AfterEdit(delayed, what, sw, "level");
    }

    /// <summary>Undoes the last edit (Ctrl+Z).</summary>
    public void Undo() => Step(undo: true);

    /// <summary>Applies again the last edit undone (Ctrl+Shift+Z or Ctrl+Y).</summary>
    public void Redo() => Step(undo: false);

    private void Step(bool undo)
    {
        var label = undo ? History.NextUndo : History.NextRedo;
        if (label is null || ReadOnly.Peek())
        {
            return;
        }

        BeginEdit();
        var sw = Stopwatch.StartNew();
        var changed = undo ? History.Undo() : History.Redo();
        // An undone add (or a redone delete) takes away what may be selected.
        ForgetRemoved();

        AfterEdit(changed, F(undo ? TimelineText.Undid : TimelineText.Redid, label), sw, label.StartsWith("Level", StringComparison.Ordinal) ? "level" : "undo");
    }

    /// <summary>
    /// A command from timeline.mjs: "undo", "redo", "key:&lt;key&gt;:&lt;s if Shift&gt;" while the timeline has
    /// focus, "zoomby:&lt;factor&gt;:&lt;body x&gt;" for Ctrl+wheel, pinch, Ctrl+= and Ctrl+-, "fit" for Ctrl+0,
    /// "glide:&lt;px an hour&gt;:&lt;hours at the left edge&gt;" for each frame of a glide, "create:&lt;x0&gt;:&lt;x1&gt;:&lt;y&gt;" for a
    /// drag on empty space, "milestone:&lt;x&gt;:&lt;y&gt;" for Alt+click there, "menu:&lt;id|-1&gt;:&lt;body x&gt;:&lt;body y&gt;:&lt;client x&gt;:&lt;client y&gt;",
    /// "dblclick:&lt;id&gt;", "rename:&lt;id&gt;:&lt;name&gt;", "hover:&lt;id|-1&gt;", "click:&lt;body x&gt;:&lt;body y&gt;:&lt;client x&gt;:&lt;client y&gt;:&lt;clicks&gt;"
    /// on empty space (a dependency line there is selected), "band:&lt;x0&gt;:&lt;y0&gt;:&lt;x1&gt;:&lt;y1&gt;:&lt;a if adding&gt;" for a
    /// Shift+drag, "linkstart:&lt;id&gt;" and "link:&lt;from&gt;:&lt;to&gt;" for the link handle, "progress:&lt;id&gt;:&lt;0..1&gt;" for the
    /// progress grip, and "selectall", "copy", "cut", "paste:&lt;body x|none&gt;:&lt;body y&gt;".
    /// </summary>
    public void Command(string command)
    {
        if (command.StartsWith("rename:", StringComparison.Ordinal))
        {
            var colon = command.IndexOf(':', 7);
            if (colon > 7 && TimeText.TryInt(command.AsSpan(7, colon - 7), out var renameId))
            {
                RenameCore(renameId, command[(colon + 1)..], fromUi: true);
            }

            return;
        }

        var p = command.Split(':');
        if (p[0] != "hover")
        {
            _enterArmed = p[0] == "key" && p.Length == 3 && p[1] == "Enter" ? _enterArmed : -1;
        }

        switch (p[0])
        {
            case "undo":
                Undo();
                break;
            case "h":
                _hooks?.Command(p);
                break;
            case "catchup":
                // The rows and bars a big edit left for later (off screen): brought up to date now.
                CatchUp();
                break;
            case "perf":
                _barsReportDue = false;
                TimelineJs.Report("{\"barsCalls\":" + TimeText.Int(_windowCalls) + ",\"barsMsTotal\":" + Fmt(_barsMs) + "}");
                break;
            case "redo":
                Redo();
                break;
            case "key" when p.Length == 3:
                Key(p[1], p[2] == "s");
                break;
            case "zoom" when p.Length == 3:
                // 0.4's steps between levels (most detail is 0, so zooming in is a step down).
                ZoomTo(ZoomIndex.Peek() - (int)Num(p[1]), Num(p[2]));
                break;
            case "zoomby" when p.Length == 3:
                // Ctrl+wheel, pinch, Ctrl+= and Ctrl+-: a factor about a body x, at most once a frame. 0.7.0 part 2: only the
                // bars on screen follow each step; the rest of the rendered window catches up once the zoom rests.
                _zoomDefer = true;
                SetScale(_pph * Num(p[1]), Num(p[2]));
                _zoomDefer = false;
                break;
            case "zoomrest":
                if (_stale.Count > 0)
                {
                    CatchUp();
                }

                break;
            case "glide" when p.Length == 3:
                GlideTo(Num(p[1]), Num(p[2]));
                break;
            case "fit":
                ZoomToFit();
                break;
            case "gridx" when p.Length == 2:
                // 0.7.0: the open compact grid's columns scrolled sideways (six or more).
                GridScroll.Value = (int)Num(p[1]);
                break;
            case "minimap":
                SendMinimap(p.Length == 2 ? (int)Num(p[1]) : 0);
                break;
            case "aux":
                SendAux();
                break;
            case "hist" when p.Length == 2:
                // H on a focused grid row, or its toggle: the row key is the resource id.
                if (TimeText.TryInt(p[1], out var histRow) && histRow >= 0)
                {
                    ToggleHistogram(histRow);
                }

                break;
            case "create" when p.Length == 4:
                if (_hooks?.Create(Num(p[1]), Num(p[2]), Num(p[3])) != true)
                {
                    CreateByDrag(Num(p[1]), Num(p[2]), Num(p[3]));
                }

                break;
            case "milestone" when p.Length == 3:
                CreateMilestoneAt(Num(p[1]), Num(p[2]));
                break;
            case "menu" when p.Length == 6:
                ContextMenu(TimeText.ParseInt(p[1]), Num(p[2]), Num(p[3]), Num(p[4]), Num(p[5]));
                break;
            case "press" when p.Length == 6:
                // A long press released without moving (touch): select several, and the menu.
                LongPress(TimeText.ParseInt(p[1]), Num(p[2]), Num(p[3]), Num(p[4]), Num(p[5]));
                break;
            case "coarse":
                // timeline.mjs on a touch screen, once: the opening hint in a finger's words.
                if (LastAction.Peek() == T(TimelineText.MouseHint))
                {
                    LastAction.Value = T(TimelineText.TouchHint);
                }

                break;
            case "tapsel" when p.Length >= 2:
                // A tap on the selected bar (touch): the host's editor, else rename in place (a double-click's equal).
                var tapped = TimeText.ParseInt(p[1]);
                if (_hooks?.DoubleClick(p) == true)
                {
                    break;
                }

                if (!RequestEdit(tapped))
                {
                    StartRename(tapped);
                }

                break;
            case "rowmenu" when p.Length == 4:
                RowContextMenu(TimeText.ParseInt(p[1]), Num(p[2]), Num(p[3]));
                break;
            case "dblclick" when p.Length >= 2:
                var id = TimeText.ParseInt(p[1]);
                if (_hooks?.DoubleClick(p) == true)
                {
                    break;
                }

                if (!(Options.EditOnDoubleClick && RequestEdit(id)))
                {
                    StartRename(id);
                }

                break;
            case "hover" when p.Length >= 2:
                var hovered = TimeText.ParseInt(p[1]);
                int? value = hovered >= 0 && Live(hovered) ? hovered : null;
                if (Hovered.Peek() != value)
                {
                    Hovered.Value = value;
                }

                _hooks?.Hover(value, p);

                break;
            case "click" when p.Length >= 6:
                ClickEmpty(Num(p[1]), Num(p[2]), Num(p[3]), Num(p[4]), p[5][0] == '2', p[5].Length > 1, p.Length > 6 ? (int)Num(p[6]) : 0);
                break;
            case "band" when p.Length == 6:
                SelectBand(Num(p[1]), Num(p[2]), Num(p[3]), Num(p[4]), p[5] == "a");
                break;
            case "area" when p.Length == 2:
                // A bar with an area (ConstrainTo) starts to move: where it may go is tinted.
                _rules.ShowArea(TimeText.ParseInt(p[1]));
                break;
            case "linkstart" when p.Length == 2:
                LinkStart(TimeText.ParseInt(p[1]));
                break;
            case "link" when p.Length is 3 or 4:
                LinkCore(TimeText.ParseInt(p[1]), TimeText.ParseInt(p[2]), TimeSpan.Zero, p.Length == 4 ? (DependencyType)(TimeText.ParseInt(p[3]) & 3) : DependencyType.FinishToStart, fromUi: true);
                break;
            case "progress" when p.Length == 3:
                SetPercentDoneCore(TimeText.ParseInt(p[1]), Num(p[2]), fromUi: true);
                break;
            case "selectall":
                SelectAllOnResource();
                break;
            case "copy":
                Copy();
                break;
            case "cut":
                Cut();
                break;
            case "colwidth" when p.Length == 3:
                SetColumnWidth(p[1], (int)Num(p[2]));
                break;
            case "gridwidth" when p.Length == 2:
                SetGridWidth((int)Num(p[1]));
                break;
            case "fold" when p.Length == 2:
                ToggleRowByKey(TimeText.ParseInt(p[1]));
                break;
            case "paste" when p.Length == 3:
                PasteAtPointer(p[1] == "none" ? null : Num(p[1]), p[1] == "none" ? null : Num(p[2]));
                break;
        }
    }

    /// <summary>A drag across empty space from body x <paramref name="x0"/> to <paramref name="x1"/> at body y: a new event there.</summary>
    private void CreateByDrag(double x0, double x1, double y)
    {
        if (OverviewMode)
        {
            return;
        }

        var (a, b) = (SnapTime(Math.Min(x0, x1)), SnapTime(Math.Max(x0, x1)));
        if (ResourceAt(y) is not int resource)
        {
            return;
        }

        var calendar = Schedule.Resources[resource].Calendar ?? Schedule.Calendar;
        var work = SnapWork(calendar.WorkBetween(calendar.NextWorkingInstant(a), b));
        CreateCore(resource, a, work, "New event", fromUi: true);
    }

    private void ContextMenu(int id, double bodyX, double bodyY, double clientX, double clientY, bool touch = false)
    {
        if (Options.OnContextMenu is not { } hook)
        {
            return;
        }

        int? eventId = id >= 0 && Live(id) ? id : null;
        // Not on a group header: it is no resource.
        if ((eventId is int e ? Schedule.Events[e].ResourceId : ResourceAt(bodyY)) is not int resource)
        {
            return;
        }

        if (eventId is int selected && Selected.Peek() != selected)
        {
            // Inside a selection of several it becomes the primary one, and the rest stay selected.
            if (IsSelected(selected))
            {
                Selected.Value = selected;
            }
            else
            {
                SelectOnly(selected);
            }
        }

        var rect = eventId is int ev ? TimelineJs.BarRect(JsKey, ev).Split(',') : [];
        hook(new ContextMenuArgs(eventId, resource, TimeAt(bodyX), ClampX(clientX), ClampY(clientY))
        {
            Touch = touch,
            Actions = TouchActionsFor(eventId),
            Left = rect.Length == 4 ? Num(rect[0]) : 0,
            Top = rect.Length == 4 ? Num(rect[1]) : 0,
            Width = rect.Length == 4 ? Num(rect[2]) : 0,
            Height = rect.Length == 4 ? Num(rect[3]) : 0,
        });
    }

    /// <summary>A right-click on a row's key (a resource id, or below zero a group header): the host's row menu.</summary>
    private void RowContextMenu(int key, double clientX, double clientY)
    {
        if (Options.OnRowContextMenu is not { } hook)
        {
            return;
        }

        if (key >= 0)
        {
            if (key < Schedule.Resources.Count)
            {
                hook(new RowContextMenuArgs(key, null, ClampX(clientX), ClampY(clientY)));
            }

            return;
        }

        if (_groupNamesById.Count > -key - 1)
        {
            hook(new RowContextMenuArgs(null, _groupNamesById[-key - 1], ClampX(clientX), ClampY(clientY)));
        }
    }

    // ---- the keyboard -------------------------------------------------------------------------------

    /// <summary>
    /// Arrow keys move the selected event (Shift: further), up and down onto the next resource; + and -
    /// change its work; [ and ] select the one before or after it on its resource; Enter brings it to
    /// the middle of the screen (and Enter again, or Shift+Enter, asks the host's editor); F2 renames it;
    /// Delete or Backspace deletes it; Escape lets go of it. With nothing selected, an arrow selects the
    /// first event on screen.
    /// </summary>
    private void Key(string key, bool shift)
    {
        if (key == "Escape")
        {
            if (LinkingFrom.Peek() is not null)
            {
                LinkingFrom.Value = null;
                LastAction.Value = T(TimelineText.NoLinkMadeKey);
                return;
            }

            SelectedDependency.Value = null;
            ClearSelection();
            _hooks?.Escape();
            return;
        }

        // A selected dependency line takes Delete, Enter and Escape (above) before any event does.
        if (SelectedDependency.Peek() is (int from, int to) && KeyOnDependency(key, from, to))
        {
            return;
        }

        if (Selected.Peek() is not int id || !Live(id))
        {
            if (FirstOnScreen() is { } first)
            {
                SelectOnly(first.Id);
                LastAction.Value = F(TimelineText.SelectedKeys, first.Name);
            }

            return;
        }

        var e = Schedule.Events[id];
        if (LinkingFrom.Peek() is int linkFrom && KeyWhileLinking(key, linkFrom, e))
        {
            return;
        }

        var (fine, coarse) = ZoomIndex.Peek() switch
        {
            0 => (TimeSpan.FromMinutes(SnapMinutes), TimeSpan.FromHours(1)),
            1 => (TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            _ => (TimeSpan.FromDays(1), TimeSpan.FromDays(7)),
        };
        var step = shift ? coarse : fine;
        var workStep = ZoomIndex.Peek() == 0 ? TimeSpan.FromMinutes(SnapMinutes) : TimeSpan.FromHours(1);
        var group = SelectionCount > 1;
        // 0.7.0: an arrow-key step (or + and -) is a drag of its own for the host's callbacks: a start and an end around it.
        var life = key is "ArrowRight" or "ArrowLeft" or "ArrowUp" or "ArrowDown" ? 1 : key is "+" or "=" or "-" && !e.IsMilestone && !group ? 2 : 0;
        if (life != 0 && _hooks is { } hooks && !hooks.KeyStart(id, life == 2))
        {
            return;
        }

        KeyStep(key, shift, e, id, step, workStep, group);
        if (life != 0)
        {
            _hooks?.KeyEnd();
        }
    }

    private void KeyStep(string key, bool shift, ScheduledEvent e, int id, TimeSpan step, TimeSpan workStep, bool group)
    {
        switch (key)
        {
            case "ArrowRight" when group:
                MoveSelection(step, 0, "edit", id);
                break;
            case "ArrowLeft" when group:
                MoveSelection(-step, 0, "edit", id);
                break;
            case "ArrowUp" when group:
                MoveSelection(TimeSpan.Zero, -1, "edit", id);
                break;
            case "ArrowDown" when group:
                MoveSelection(TimeSpan.Zero, 1, "edit", id);
                break;
            case "Delete" or "Backspace" when group:
                DeleteSelectionCore(fromUi: true);
                break;
            case "ArrowRight":
                KeyMove(e, e.Start + step, e.ResourceId);
                break;
            case "ArrowLeft":
                KeyMove(e, e.Start - step, e.ResourceId);
                break;
            case "ArrowUp" when ResourceSteps(e.ResourceId, -1) != e.ResourceId:
                KeyMove(e, e.Start, ResourceSteps(e.ResourceId, -1));
                break;
            case "ArrowDown" when ResourceSteps(e.ResourceId, 1) != e.ResourceId:
                KeyMove(e, e.Start, ResourceSteps(e.ResourceId, 1));
                break;
            case "+" or "=" when !e.IsMilestone:
                if (SetWorkCore(id, e.Work + workStep, fromUi: true, "edit", TimelineText.SetTo))
                {
                    ScrollIntoView(e, centre: false);
                }

                break;
            case "-" when e.Work > TimeSpan.FromMinutes(SnapMinutes):
                if (SetWorkCore(id, TimeSpan.FromTicks(Math.Max(TimeSpan.FromMinutes(SnapMinutes).Ticks, (e.Work - workStep).Ticks)), fromUi: true, "edit", TimelineText.SetTo))
                {
                    ScrollIntoView(e, centre: false);
                }

                break;
            case "," or "." when !e.IsMilestone:
                SetPercentDoneCore(id, Math.Round(e.PercentDone * 20 + (key == "." ? 1 : -1)) / 20, fromUi: true);
                break;
            case "l" or "L":
                StartLinking(e);
                break;
            case "[" or "]":
                if (Neighbour(e, key == "]") is { } next)
                {
                    SelectOnly(next.Id);
                    ScrollIntoView(next, centre: false);
                    LastAction.Value = F(TimelineText.SelectedOne, next.Name);
                }

                break;
            case "Enter":
                if ((shift || _enterArmed == id) && RequestEdit(id))
                {
                    _enterArmed = -1;
                    break;
                }

                Reveal(id);
                _enterArmed = id;
                break;
            case "F2":
                StartRename(id);
                break;
            case "Delete" or "Backspace":
                DeleteCore(id, fromUi: true);
                break;
        }
    }

    private void KeyMove(ScheduledEvent e, DateTime notBefore, int resourceId)
    {
        var before = (e.Start, e.ResourceId);
        if (!MoveCore(e.Id, notBefore, resourceId, fromUi: true, "edit"))
        {
            return;
        }

        if (resourceId == before.ResourceId && notBefore < before.Start && e.Start == before.Start)
        {
            // It asked to start earlier and could not: say what holds it.
            ScheduledEvent? waitsFor = null;
            foreach (var d in Schedule.PredecessorsOf(e.Id))
            {
                var p = Schedule.Events[d.From];
                if (waitsFor is null || p.End > waitsFor.End)
                {
                    waitsFor = p;
                }
            }

            LastAction.Value = waitsFor is null
                ? F(TimelineText.CannotStartEarlier, e.Name)
                : F(TimelineText.CannotStartEarlierWaits, e.Name, waitsFor.Name);
        }

        ScrollIntoView(e, centre: false);
    }

    /// <summary>The event before or after <paramref name="e"/> on its resource, by start.</summary>
    private ScheduledEvent? Neighbour(ScheduledEvent e, bool after)
    {
        // Ordered by start (then end, then id), so the neighbours are next to it.
        // Events the filters hide (or dim) are passed over.
        var list = Schedule.EventsOn(e.ResourceId);
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Id == e.Id)
            {
                for (var j = after ? i + 1 : i - 1; j >= 0 && j < list.Count; j += after ? 1 : -1)
                {
                    if (PassesEventFilter(list[j]))
                    {
                        return list[j];
                    }
                }

                return null;
            }
        }

        return null;
    }

    /// <summary>The earliest event in the first row on screen that has one.</summary>
    private ScheduledEvent? FirstOnScreen()
    {
        var (left, top, width, height) = _viewport;
        var from = TimeAt(left);
        var to = TimeAt(left + Math.Max(0, width - GridWidth.Peek()));
        var last = RowAt(top + Math.Max(0, height - HeadHeight - FootHeight));
        for (var v = RowAt(top); v <= last && v < _viewRes.Length; v++)
        {
            if (_viewRes[v] < 0)
            {
                continue;
            }

            _hits.Clear();
            Schedule.EventsInWindow(_viewRes[v], from, to, _hits);
            ScheduledEvent? first = null;
            foreach (var h in _hits)
            {
                if (PassesEventFilter(h) && (first is null || h.Start < first.Start))
                {
                    first = h;
                }
            }

            if (first is not null)
            {
                return first;
            }
        }

        return null;
    }

    /// <summary>Scrolls so the event is on screen: into the middle, or only as far as it takes.</summary>
    private void ScrollIntoView(ScheduledEvent e, bool centre)
    {
        var (left, top, width, height) = _viewport;
        var bodyWidth = Math.Max(0, width - GridWidth.Peek());
        var bodyHeight = Math.Max(0, height - HeadHeight - FootHeight);
        var x = X(e.Start);
        var barWidth = Math.Min(Math.Max(3, X(e.End) - x), bodyWidth * 0.6);
        var v = RowOf(e.ResourceId);
        if (v < 0)
        {
            return;
        }

        var y = _rowTop[v];
        var rowHeight = _rowTop[v + 1] - y;
        double newLeft = left, newTop = top;
        if (centre || x < left || x + barWidth > left + bodyWidth)
        {
            newLeft = Math.Max(0, centre ? x - bodyWidth / 3 : x < left ? x - 48 : x + barWidth - bodyWidth + 48);
        }

        if (centre || y < top || y + rowHeight > top + bodyHeight)
        {
            newTop = Math.Max(0, centre ? y - bodyHeight / 3 : y < top ? y - 8 : y + rowHeight - bodyHeight + 8);
        }

        if (newLeft != left || newTop != top)
        {
            TimelineJs.ScrollTo(JsKey, newLeft, newTop, true);
        }
    }

    // ---- animation --------------------------------------------------------------------------------

    /// <summary>Bars are elements (not the Weeks canvas) and the app wants motion.</summary>
    private bool Animating => Options.Animate && !OverviewMode;

    /// <summary>Before an edit: timeline.mjs notes where every bar on screen is, to glide them from there.</summary>
    private readonly IConflictPrompts? _prompts;

    internal void BeginEdit()
    {
        if (Animating)
        {
            TimelineJs.FlipBefore(JsKey);
        }

        _prompts?.Watch();
    }

    /// <summary>
    /// After the engine changed events: grow the axis, lay rows out again if lanes changed, re-render,
    /// and let the bars glide from where they were (<paramref name="kind"/>: drop, edit, undo or level;
    /// <paramref name="focus"/> is the event the edit was about, which lands with a spring).
    /// </summary>
    internal void AfterEdit(IReadOnlyCollection<int> changed, string what, Stopwatch sw, string kind = "edit", int focus = -1)
    {
        var refused = false;
        if (_checkRules)
        {
            _checkRules = false;
            if (_rules.BrokenRule(focus) is { } why)
            {
                // 0.7.0: it landed over an event that allows no overlap, or outside its area: put back, no redo, and say why.
                History.Undo();
                History.ForgetRedo();
                what = F(TimelineText.NotAllowed, why);
                refused = true;
                TimelineJs.Shake(JsKey, focus);
            }
        }

        var engineMs = sw.Elapsed.TotalMilliseconds;
        var horizon = AxisEnd(Schedule.ProjectEnd);
        if (horizon > Horizon.Peek())
        {
            Horizon.Value = horizon;
        }

        if (EnsureLayout())
        {
            // Rows below a grown row moved: the rows on screen are found again at the new heights.
            Rewindow(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
            Layout.Value = Layout.Peek() + 1;
        }

        // The conflict count beside each resource's name on screen.
        foreach (var row in _rows.Values)
        {
            if (row.Kind == RowKind.Resource)
            {
                SetIfChanged(row.Conflicts, Schedule.Resources[row.Index].ConflictCount);
            }
        }

        // A big edit (a group drop, Level) rebuilds the bars on screen now and the rest of the rendered
        // window after the frame is painted: the result shows at once, the margin follows.
        var hadStale = _stale.Count > 0;
        _deferOffscreen = changed.Count > DeferAbove && !OverviewMode;
        Revision.Value = Revision.Peek() + 1;
        _deferOffscreen = false;
        if (_stale.Count > 0 && !hadStale)
        {
            TimelineJs.AfterPaint(JsKey, "catchup");
        }

        var totalMs = sw.Elapsed.TotalMilliseconds;

        LastAction.Value = refused ? what : F(changed.Count == 1 ? TimelineText.ChangedOne : TimelineText.ChangedMany, what, TimeText.Num(engineMs, 1), TimeText.Num(totalMs - engineMs, 1), TimeText.Int(changed.Count));
        TimelineJs.Report("{\"lastEngineMs\":" + Fmt(engineMs) + ",\"lastRenderMs\":" + Fmt(totalMs - engineMs) + ",\"lastChanged\":" + TimeText.Int(changed.Count) + "}");
        if (Animating)
        {
            TimelineJs.FlipAfter(JsKey, kind, focus);
        }

        if (kind is "drop" or "edit")
        {
            _prompts?.Check(changed, focus);
        }

        _hooks?.Edited();
    }

    /// <summary>
    /// A click from timeline.mjs: an event id, or -1 for empty space (nothing selected). "id:c" (Ctrl or
    /// Cmd held) adds the event to the selection or takes it out; "id:s" (Shift) selects the events between
    /// the primary one and it on the same resource.
    /// </summary>
    public void Select(string id)
    {
        var colon = id.IndexOf(':');
        var value = TimeText.ParseInt(colon < 0 ? id : id[..colon]);
        var modifier = colon < 0 ? "" : id[(colon + 1)..];
        _enterArmed = -1;
        if (SelectedDependency.Peek() is not null)
        {
            SelectedDependency.Value = null;
        }

        if (value < 0 || !Live(value))
        {
            ClearSelection();
            return;
        }

        switch (modifier)
        {
            case "c":
                ToggleSelected(value);
                break;
            case "s":
                SelectRangeTo(value);
                break;
            default:
                // In selection mode (touch: a long press, then taps) a tap adds the event or takes it out.
                if (SelectionMode.Peek())
                {
                    ToggleSelected(value);
                    if (SelectionCount == 0)
                    {
                        SetSelectionMode(false);
                    }
                }
                else
                {
                    SelectOnly(value);
                }

                break;
        }
    }

    /// <summary>
    /// Shows or hides the critical path. Showing it computes it once (a pass over every event, timed);
    /// while it shows, the engine keeps it current through each drop at the cost of what the drop touched.
    /// </summary>
    public double ToggleCritical()
    {
        var sw = Stopwatch.StartNew();
        var show = !ShowCritical.Peek();
        Schedule.TrackCriticalPath = show;
        var ms = sw.Elapsed.TotalMilliseconds;
        if (Options.Animate)
        {
            TimelineJs.Fx(JsKey, "critical");
        }

        ShowCritical.Value = show;
        return ms;
    }

    private static DateTime AxisEnd(DateTime end)
    {
        var d = end.Date.AddDays(7);
        return d.AddDays((8 - (int)d.DayOfWeek) % 7);
    }

    private static double Num(string s) => TimeText.TryNum(s, out var v) ? v : throw new FormatException("Not a number.");

    public static string Fmt(double v) => TimeText.Num(v);
}
