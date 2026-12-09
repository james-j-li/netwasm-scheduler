using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

/// <summary>
/// 0.6.1: what a finger can do without a keyboard or a modifier key, for a host's menu or sheet
/// (<see cref="ContextMenuArgs.Actions"/>, <see cref="TimelineModel.TouchActionsFor"/>): run one with
/// <see cref="TimelineModel.RunTouchAction"/>. Flags: a menu gets the set that applies where it opened.
/// </summary>
[Flags]
public enum TouchActions
{
    None = 0,

    /// <summary>Selection mode: taps add events to the selection or take them out (Ctrl+click's equal).</summary>
    SelectSeveral = 1,

    /// <summary>The event's next drag pins it where it is dropped (Alt-drag's equal).</summary>
    PinHere = 2,

    /// <summary>Lets a pinned event go.</summary>
    Unpin = 4,

    /// <summary>A split event's next drag moves the whole event, not the part under the finger (Shift-drag's equal).</summary>
    MoveWhole = 8,

    /// <summary>A milestone at the menu's time and row (Alt+click's equal).</summary>
    Milestone = 16,

    /// <summary>Pastes what was copied at the menu's time and row (Ctrl+V's equal).</summary>
    Paste = 32,

    /// <summary>Renames the event in place (F2's equal).</summary>
    Rename = 64,

    /// <summary>Asks the host's editor (<see cref="TimelineOptions.OnEditRequest"/>; Shift+Enter's equal).</summary>
    Edit = 128,

    /// <summary>Deletes the event, or every selected event when it is one of several (Delete's equal).</summary>
    Delete = 256,

    /// <summary>Copies the selection (Ctrl+C's equal).</summary>
    Copy = 512,

    /// <summary>Cuts the selection (Ctrl+X's equal).</summary>
    Cut = 1024,
}

// Touch (0.6.1): selection mode, the actions that stand in for modifier keys, the compact grid, and hook points that fit
// the screen. Gestures themselves (long press, handles, edge scrolling, double tap) are in timeline.mjs.
public sealed partial class TimelineModel
{
    // A host's popup at a hook's point should fit: the point is kept where a 320 x 300 px popup fits in the window (8 px margin).
    private const int PopupWidth = 320, PopupHeight = 300;

    // The browser window, from timeline.mjs with each scroll report (0 until the first).
    private (double Width, double Height) _window;

    private int _fullGridWidth;

    /// <summary>
    /// 0.6.1: selection mode. While true a tap (or click) on an event adds it to the selection or takes it out, as Ctrl+click
    /// does. A long press on a bar turns it on; tapping empty space, Escape, or taking the last event out turns it off.
    /// A host shows it (a "3 selected · Done" bar) and leaves it with <see cref="SetSelectionMode"/>.
    /// </summary>
    public Signal<bool> SelectionMode { get; } = new(false);

    // Set by SetLongPressDelays; null keeps the options' delays.
    private readonly Signal<(int Event, int Select)?> _pressDelays = new(null);

    /// <summary>
    /// 0.6.1: the long presses in force, in ms: on a bar (<see cref="TimelineOptions.EventLongPressDelay"/>) and on empty
    /// space (<see cref="TimelineOptions.SelectLongPressDelay"/>), each falling back to <see cref="TimelineOptions.LongPressDelay"/>.
    /// </summary>
    public (int Event, int Select) LongPressDelays =>
        _pressDelays.Value ?? (Options.EventLongPressDelay ?? Options.LongPressDelay, Options.SelectLongPressDelay ?? Options.LongPressDelay);

    /// <summary>0.6.1: changes the two long presses while the timeline runs (a settings page); null keeps one as it is.</summary>
    public void SetLongPressDelays(int? eventDelay = null, int? selectDelay = null)
    {
        var now = LongPressDelays;
        _pressDelays.Value = (Math.Max(100, eventDelay ?? now.Event), Math.Max(100, selectDelay ?? now.Select));
    }

    /// <summary>0.6.1: true while the timeline is narrower than <see cref="TimelineOptions.CompactBelow"/>: the grid shows its first column, narrow.</summary>
    public Signal<bool> Compact { get; } = new(false);

    /// <summary>0.6.1: while <see cref="Compact"/>, every column of the grid shown over the timeline.</summary>
    public Signal<bool> GridExpanded { get; } = new(false);

    /// <summary>
    /// 0.7.0: how far, in pixels, the open compact grid's columns are scrolled sideways: with six columns or more they keep
    /// their widths and a sideways swipe (or wheel) over the grid scrolls them under the first.
    /// </summary>
    public Signal<int> GridScroll { get; } = new(0);

    // "id:pin" or "id:whole": the next drag of that event pins it, or moves the whole split event (a data attribute
    // timeline.mjs reads when a drag starts); cleared by the next drop.
    internal Signal<string?> Armed { get; } = new(null);

    /// <summary>Turns selection mode on or off (see <see cref="SelectionMode"/>).</summary>
    public void SetSelectionMode(bool on)
    {
        if (SelectionMode.Peek() == on)
        {
            return;
        }

        SelectionMode.Value = on;
        if (on)
        {
            LastAction.Value = "Selecting: tap events to add them or take them out; tap empty space when done.";
        }
    }

    /// <summary>Shows or hides the grid's other columns over the timeline while it is compact.</summary>
    public void SetGridExpanded(bool expanded)
    {
        if (!Compact.Peek() || GridExpanded.Peek() == expanded)
        {
            return;
        }

        GridExpanded.Value = expanded;
        GridWidth.Value = expanded ? Math.Max(MinGridWidth, Math.Min(_fullGridWidth, (int)_viewport.Width - 44)) : NarrowGridWidth(_viewport.Width);
        OnScroll(_viewport.Left, _viewport.Top, _viewport.Width, _viewport.Height);
    }

    // The first column alone: at most its own width, about a third of the timeline (at least 96 px).
    private int NarrowGridWidth(double width) => Math.Min(ColumnWidth(Columns[0].Id).Peek(), Math.Max(96, (int)(width * 0.34)));

    private void UpdateCompact(double width)
    {
        var compact = Options.CompactBelow > 0 && width > 0 && width < Options.CompactBelow;
        if (compact == Compact.Peek())
        {
            return;
        }

        if (compact)
        {
            _fullGridWidth = GridWidth.Peek();
            Compact.Value = true;
            GridWidth.Value = NarrowGridWidth(width);
        }
        else
        {
            Compact.Value = false;
            GridExpanded.Value = false;
            GridWidth.Value = _fullGridWidth;
        }
    }

    /// <summary>A client x kept where a popup of a sensible size (320 x 300 px) fits in the window.</summary>
    internal double ClampX(double x) => _window.Width > 0 ? Math.Max(8, Math.Min(x, _window.Width - PopupWidth - 8)) : x;

    internal double ClampY(double y) => _window.Height > 0 ? Math.Max(8, Math.Min(y, _window.Height - PopupHeight - 8)) : y;

    /// <summary>What <see cref="RunTouchAction"/> can do for this event (null: empty space), as the timeline is now.</summary>
    public TouchActions TouchActionsFor(int? eventId)
    {
        var editable = !ReadOnly.Peek();
        if (eventId is not int id || !Live(id))
        {
            return editable && !OverviewMode ? TouchActions.Milestone | (CanPaste ? TouchActions.Paste : 0) : TouchActions.None;
        }

        var e = Schedule.Events[id];
        var actions = TouchActions.SelectSeveral | TouchActions.Copy;
        if (editable)
        {
            actions |= TouchActions.Rename | TouchActions.Delete | TouchActions.Cut
                | (e.IsPinned ? TouchActions.Unpin : TouchActions.PinHere)
                | (e.Splits.Count > 0 ? TouchActions.MoveWhole : 0)
                | (Options.OnEditRequest is null ? 0 : TouchActions.Edit);
        }

        return actions;
    }

    /// <summary>
    /// Runs one touch action (one flag) for <paramref name="at"/>'s event, time and row (null: the selected event). Edits go
    /// through <see cref="TimelineOptions.CanEdit"/> as the user's own, and are undoable. Returns whether it did anything.
    /// </summary>
    public bool RunTouchAction(TouchActions action, ContextMenuArgs? at = null)
    {
        var id = at is null ? Selected.Peek() : at.EventId;
        var live = id is int i && Live(i);
        switch (action)
        {
            case TouchActions.SelectSeveral:
                if (live && !IsSelected(id!.Value))
                {
                    SelectOnly(id);
                }

                SetSelectionMode(true);
                return true;
            case TouchActions.PinHere or TouchActions.MoveWhole when live && !ReadOnly.Peek():
                Armed.Value = TimeText.Int(id!.Value) + (action == TouchActions.PinHere ? ":pin" : ":whole");
                LastAction.Value = action == TouchActions.PinHere
                    ? $"Drag “{Schedule.Events[id.Value].Name}”: it is pinned where you drop it."
                    : $"Drag “{Schedule.Events[id.Value].Name}”: the whole event moves, every part.";
                return true;
            case TouchActions.Unpin when live:
                return Unpin(id!.Value);
            case TouchActions.Milestone when at is not null && !OverviewMode && !ReadOnly.Peek():
                return CreateCore(at.ResourceId, SnapTime(X(at.Time)), TimeSpan.Zero, "Milestone", fromUi: true) is not null;
            case TouchActions.Paste when at is not null && CanPaste:
                return PasteCore(at.ResourceId, SnapTime(X(at.Time)), fromUi: true).Count > 0;
            case TouchActions.Rename when live:
                StartRename(id!.Value);
                return true;
            case TouchActions.Edit when live:
                return RequestEdit(id!.Value);
            case TouchActions.Delete when live:
                return IsSelected(id!.Value) && SelectionCount > 1 ? DeleteSelectionCore(fromUi: true) > 0 : DeleteCore(id.Value, fromUi: true);
            case TouchActions.Copy:
                if (live && !IsSelected(id!.Value))
                {
                    SelectOnly(id);
                }

                return Copy() > 0;
            case TouchActions.Cut:
                if (live && !IsSelected(id!.Value))
                {
                    SelectOnly(id);
                }

                return CutCore(fromUi: true) > 0;
            default:
                return false;
        }
    }

    /// <summary>A long press released without moving (touch): on an event, selection mode with it selected; then the menu.</summary>
    private void LongPress(int id, double bodyX, double bodyY, double clientX, double clientY)
    {
        if (id >= 0 && Live(id))
        {
            if (!IsSelected(id))
            {
                if (SelectionMode.Peek())
                {
                    ToggleSelected(id);
                }
                else
                {
                    SelectOnly(id);
                }
            }

            SetSelectionMode(true);
        }

        ContextMenu(id, bodyX, bodyY, clientX, clientY, touch: true);
    }

    /// <summary>A double tap on empty space (touch): the next preset closer in, about body x.</summary>
    private void ZoomInAt(double x)
    {
        for (var i = Presets.Length - 1; i >= 0; i--)
        {
            if (Presets[i].PxPerHour > _pph * 1.01)
            {
                ZoomTo(i, x);
                return;
            }
        }
    }
}
