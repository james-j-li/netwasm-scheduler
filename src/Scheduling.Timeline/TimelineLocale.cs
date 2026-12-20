namespace Scheduling.Timeline;

/// <summary>
/// 0.9.1: how a language chooses the form of a word by a number (<see cref="TimelineLocale.Plural"/>), after the CLDR plural
/// rules for whole numbers. A word with forms lists them separated by "|", in the order the rule names them.
/// </summary>
public enum PluralRule
{
    /// <summary>one (1) | other: English, German, Dutch, Swedish, Italian, Spanish. A fraction is "other".</summary>
    OneOther,

    /// <summary>one (0 and 1, and the fractions below 2) | other: French, Brazilian Portuguese.</summary>
    OneUpToTwo,

    /// <summary>One form for every number: Chinese, Japanese, Korean.</summary>
    Single,

    /// <summary>zero | one | two | few (3-10, 103-110…) | many (11-99, 111-199…) | other (100, 101, 102…, fractions): Arabic.</summary>
    Arabic,

    /// <summary>one (1) | few (2-4, 22-24…, not 12-14) | many (0, 5-21, 25-31…) | other (fractions): Polish, and with the same forms Czech-like hosts' own.</summary>
    OneFewMany,
}

/// <summary>0.7.0 part 3: which way the timeline runs.</summary>
public enum TimelineDirection
{
    /// <summary>Time runs left to right, the names column on the left (the default).</summary>
    Ltr,

    /// <summary>Everything mirrored: time runs right to left, the names column on the right, text right-aligned.</summary>
    Rtl,
}

/// <summary>
/// 0.7.0 part 3: the names of the words a <see cref="TimelineLocale"/> holds (<see cref="TimelineLocale.Words"/> is in this
/// order). The English of each is in TimelineLocale.cs; {0} to {3} are filled in.
/// </summary>
public enum TimelineText
{
    Resource,
    Rows,
    RowsOf,
    WeekOf,
    WeekShort,
    QuarterShort,
    Now,
    Starts,
    Ends,
    HoursOfWork,
    Milestone,
    Done,
    Deadline,
    MissedBy,
    NotMet,
    Repeats,
    OwnCalendar,
    Priority,
    DragDone,
    Hours,
    Minutes,
    DaysCount,
    DragNotBefore,
    DragPin,
    DragStarts,
    DragEnds,
    DragPart,
    DragNew,
    LinkHandleTitle,
    LinkHandleStartTitle,
    NewName,
    WouldLoop,
    AlreadyLinked,
    LinkFromStart,
    LinkFromFinish,
    FinishToStart,
    StartToStart,
    FinishToFinish,
    StartToFinish,
    MinimapLabel,
    WaitsFor,
    MoreResource,
    MoreResources,
    EffortDriven,
    EffortDrivenFirst,
    InParts,
    Buffers,
    Pinned,
    BreaksLink,
    Critical,
    Slack,
    Overlaps,
    StartNoEarlierThan,
    StartNoLaterThan,
    FinishNoEarlierThan,
    FinishNoLaterThan,
    MustStartOn,
    MustFinishOn,
    AsLateAsPossible,
    AsSoonAsPossible,
    RoleDescription,
    Help,
    HelpReadOnly,
    Resources,
    ResizeGrid,
    ResizeColumn,
    SortBy,
    FoldGrid,
    ShowGrid,
    BookedHours,
    Events,
    Overview,
    RowConflicts,
    RowLanes,
    LoadTitle,
    Histogram,
    HistogramTitle,
    Fold,
    Unfold,
    FoldGroup,
    UnfoldGroup,
    GroupLabel,
    NoGroup,
    Breaks,
    DaysAWeek,
    ConflictRule,
    RemoveConstraint,
    RemoveConstraintDetail,
    PinOnDate,
    PinOnDateDetail,
    ConflictPinned,
    DropLink,
    DropLinkDetail,
    ConflictOverlap,
    AnotherEvent,
    Quoted,
    LevelResource,
    LevelResourceDetail,
    Cancel,
    CancelDetail,
    Cancelled,
    DroppedAndLinked,
    ConflictLoop,
    DropLoopLink,
    DropLoopLinkDetail,
    NoLinkMade,
    NotLinkedLoop,
    RulesChanged,
    MayGoAnywhere,
    MustStay,
    IsLocked,
    CannotMoveInTime,
    StaysOn,
    WorkFixed,
    StartFixed,
    WouldOverlap,
    AreaAfter,
    AreaBefore,
    AreaOn,
    AreaOr,
    AreaWorkingHours,
    ReadOnly,
    NotAllowed,
    ChangedOne,
    ChangedMany,
    MouseHint,
    TouchHint,
    CannotWaitForItself,
    AlreadyWaits,
    NotLinkedLoopPath,
    Linked,
    WaitsForHow,
    NoLag,
    Unlinked,
    LinkingFrom,
    LinkingFromNext,
    EnterMakesWait,
    GoToAnother,
    SelectedLink,
    FullStop,
    LinkDeleteHint,
    LinkDeleteEditHint,
    EventsSelected,
    SelectedOne,
    SelectedKeys,
    NothingSelected,
    SelectFirst,
    BoxEmpty,
    MovedEvents,
    DeletedEvents,
    CopyFirst,
    CopiedOne,
    CopiedMany,
    CutOne,
    CutMany,
    NothingToPaste,
    PastedOne,
    PastedMany,
    AndOneLink,
    AndLinks,
    IsDone,
    Edited,
    AlsoOn,
    OffResource,
    Takes,
    NameColon,
    IsEffortDriven,
    IsFixedDuration,
    SplitAt,
    OnePiece,
    BuffersSet,
    HasPriority,
    NothingToLevelOptions,
    LevelledOptions,
    LevelSplit,
    AlreadyOn,
    MovedOn,
    JoinedParts,
    MovedPart,
    AddedResource,
    RenamedResource,
    ResourceHasOne,
    ResourceHasMany,
    RemovedResource,
    HistogramShown,
    HistogramHidden,
    AllHistogramsShown,
    AllHistogramsHidden,
    RowsOwnOrder,
    SortedAscending,
    SortedDescending,
    FoldedGroup,
    UnfoldedGroup,
    FoldedRow,
    UnfoldedRow,
    SelectingTouch,
    DragPinned,
    DragWhole,
    HostStoppedMove,
    HostStoppedResize,
    SelectedRange,
    TodayOutsideRange,
    TodayOutside,
    Today,
    TimesShownIn,
    CalendarsChanged,
    MovedTo,
    Unpinned,
    PinnedAt,
    ResourceCalendar,
    ItsOwnCalendar,
    DeadlineAt,
    NoDeadline,
    SetTo,
    ResizedTo,
    StartsAt,
    AddedMilestone,
    AddedEvent,
    DeletedOne,
    RenamedEvent,
    Renaming,
    Found,
    NotFound,
    NothingOverlaps,
    Levelled,
    Undid,
    Redid,
    NoLinkMadeKey,
    CannotStartEarlier,
    CannotStartEarlierWaits,
    DescMove,
    DescResize,
    DescResizeStart,
    DescCreate,
    DescDelete,
    DescLink,
    DescUnlink,
    DescProgress,
    DescRename,
    ActionMilestone,
    ActionPaste,
    ActionSelectSeveral,
    ActionRename,
    ActionEdit,
    ActionPinHere,
    ActionUnpin,
    ActionMoveWhole,
    ActionCopy,
    ActionCut,
    ActionDelete,
    CsvEvent,
    CsvStart,
    CsvEnd,
    CsvWork,
    CsvDone,
    PrintTitle,
    ChartPicture,
    ChartPicturePart,
    NewEvent,
    PageOf,
}

/// <summary>
/// 0.7.0 part 3: the timeline's language: the names of days and months, the first day of the week, a 12 or 24 hour clock,
/// the direction, and every word the timeline itself draws (the header, the hover card, the flags, the drag pill). English
/// is the default; Scheduling.Locales has de, fr, es, it, pt, nl, sv, zh-Hans, ja and ar, and a host makes its own (an object
/// initializer of the properties that differ from English, or <see cref="Copy"/>) and adds it with <see cref="Register"/>. No .NET culture data
/// (ICU) is used: the names are this class's own arrays.
/// </summary>
public sealed class TimelineLocale
{
    // A short list, looked through (no dictionary or case-blind comparer in the download).
    private static readonly List<TimelineLocale> Registered = new();

#if NETWASM
    private static List<TimelineLocale> Locales => Registered;
#else
    // 0.10.0: a copy taken under the lock, on a server (see Register).
    private static List<TimelineLocale> Locales
    {
        get
        {
            lock (Registered)
            {
                return new List<TimelineLocale>(Registered);
            }
        }
    }
#endif

    /// <summary>The language tag: "en", "de", "zh-Hans".</summary>
    public string Name { get; init; } = "en";

    /// <summary>The language's own name, for a picker ("Deutsch").</summary>
    public string NativeName { get; init; } = "English";

    /// <summary>Day names, Sunday first (7).</summary>
    public string[] Days { get; init; } = "Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday".Split('|');

    /// <summary>Short day names, Sunday first (7).</summary>
    public string[] ShortDays { get; init; } = "Sun|Mon|Tue|Wed|Thu|Fri|Sat".Split('|');

    /// <summary>Month names, January first (12).</summary>
    public string[] Months { get; init; } = "January|February|March|April|May|June|July|August|September|October|November|December".Split('|');

    /// <summary>Short month names, January first (12).</summary>
    public string[] ShortMonths { get; init; } = "Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec".Split('|');

    /// <summary>0.9.1: how words with a number choose their form (<see cref="Plural"/>): one and other unless set.</summary>
    public PluralRule Plurals
    {
        get => _plurals;
        init
        {
            _plurals = value;
            _chooser = value == PluralRule.OneOther ? null : new Chooser(value);
        }
    }

    private PluralRule _plurals;

    // Made only by a locale that sets another rule, so that an app in English carries none of the other rules' code.
    private Chooser? _chooser;

    private class Chooser(PluralRule rule)
    {
        public virtual int Form(double count) => PluralForm(rule, count);
    }

    /// <summary>Where a week starts in the header.</summary>
    public DayOfWeek FirstDayOfWeek { get; init; } = DayOfWeek.Monday;

    /// <summary>A 24 hour clock ("14:30"); false: 12 hours ("2:30 PM").</summary>
    public bool Clock24 { get; init; } = true;

    /// <summary>AM and PM, for a 12 hour clock.</summary>
    public string[] AmPm { get; init; } = "AM|PM".Split('|');

    /// <summary>Right to left (Arabic, Hebrew): the whole timeline mirrored.</summary>
    public TimelineDirection Direction { get; init; } = TimelineDirection.Ltr;

    /// <summary>How a day and month are written: "{d} {m}" (14 Dec) or "{m} {d}" (Dec 14) or "{d}. {m}".</summary>
    public string DayMonthPattern { get; init; } = "{d} {m}";

    /// <summary>How a month and year are written: "{m} {y}" or "{y}年{m}".</summary>
    public string MonthYearPattern { get; init; } = "{m} {y}";

    /// <summary>The day ticks' label: "{w} {d}" ("Mon 14").</summary>
    public string DayTickPattern { get; init; } = "{w} {d}";

    // ---- the words ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Every word the timeline draws, one per <see cref="TimelineText"/> in its order ({0} to {3} are filled in). A locale
    /// made by a host may give fewer: what is missing is English. <see cref="With"/> changes one.
    /// </summary>
    public string[] Words { get; init; } = EnglishWords;

    /// <summary>A word by its name: <c>locale[TimelineText.Now]</c>.</summary>
    public string this[TimelineText text] => (uint)text < (uint)Words.Length ? Words[(int)text] : EnglishWords[(int)text];

    /// <summary>A copy with one word changed (a host's own wording, in any locale).</summary>
    public TimelineLocale With(TimelineText text, string word)
    {
        // Words past the timeline's (a calendar's, 0.8.0) are kept.
        var words = new string[Math.Max(EnglishWords.Length, Words.Length)];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = i < EnglishWords.Length ? this[(TimelineText)i] : Words[i];
        }

        words[(int)text] = word;
        return Copy(words);
    }

    /// <summary>Words one to a line (a locale's table): the lines, in <see cref="TimelineText"/> order.</summary>
    public static string[] Lines(string text) => text.Replace("\r", "").Split('\n');

    /// <summary>The name of a touch action in this language, for a host's long-press menu.</summary>
    public string ActionName(TouchActions action) => this[action switch
    {
        TouchActions.Milestone => TimelineText.ActionMilestone,
        TouchActions.Paste => TimelineText.ActionPaste,
        TouchActions.SelectSeveral => TimelineText.ActionSelectSeveral,
        TouchActions.Rename => TimelineText.ActionRename,
        TouchActions.Edit => TimelineText.ActionEdit,
        TouchActions.PinHere => TimelineText.ActionPinHere,
        TouchActions.Unpin => TimelineText.ActionUnpin,
        TouchActions.MoveWhole => TimelineText.ActionMoveWhole,
        TouchActions.Copy => TimelineText.ActionCopy,
        TouchActions.Cut => TimelineText.ActionCut,
        _ => TimelineText.ActionDelete,
    }];

    // English, one word a line (one literal, split once: an array initializer would cost code for each word). 0.9.4: as UTF-8
    // bytes, decoded once: a string literal is two bytes a character in the WebAssembly download, this about half that.
    private static readonly string[] EnglishWords = Lines(System.Text.Encoding.UTF8.GetString(
        """
        Resource
        {0} row|{0} rows
        {0} of {1} row|{0} of {1} rows
        Week of {0}
        W
        Q
        Now
        Starts {0}
        Ends {0}
        {0} h of work
        Milestone
        {0}% done
        Deadline
        missed by
        not met
        Repeats: {0}
        Its own calendar: {0}
        priority {0}
        Drag to set how much is done
        {0} h
        {0} min
        {0} day|{0} days
        Not before {0}
        Pin at {0}
        Starts {0}, same end
        Ends {0}
        Part {0} starts {1}
        New event · {0}
        Drag to another event to make it wait for this one (drop on its left half: its start; right half: its finish)
        Drag to another event to tie it to this one's start
        New name
        Would loop
        Already linked
        From the start: drop on an event's start or finish half
        From the finish: drop on an event's start or finish half
        finish to start
        start to start
        finish to finish
        start to finish
        Visible time: Left and Right pan, Shift further, + and - zoom
        waits for {0}, {1} wait for it
        With {0} more resource
        With {0} more resources
        effort-driven
        Effort-driven
        in {0} parts
        buffers
        Pinned
        Breaks the link with “{0}” by {1}
        On the critical path
        Slack {0}
        Overlaps another event on this resource
        Start no earlier than
        Start no later than
        Finish no earlier than
        Finish no later than
        Must start on
        Must finish on
        As late as possible
        As soon as possible
        resource timeline
        Resource timeline. Click an event, then arrow keys move it, Shift moves it further, + and - change its work, comma and period how much is done, [ and ] go to its neighbours, L then Enter links it to another, F2 renames it, Delete deletes it. Ctrl+click or Shift+drag selects several; Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste. Drag on empty space to add an event, Alt+click for a milestone.
        Resource timeline, read-only. Click an event to select it; [ and ] go to its neighbours, Enter brings it into view.
        Resources
        Drag to resize the grid
        Drag to resize the column
        Sort by {0}
        Fold the grid to its first column
        Show every column of the grid
        Booked hours
        Events
        Overview
        {0} of its events overlap another
        Up to {0} events overlap here; they are stacked in {0} lanes
        {0} h booked of {1} h available on screen
        Histogram (H)
        Booked time against capacity under this row (H)
        Fold
        Unfold
        Fold {0}
        Unfold {0}
        {0}, group
        (none)
        breaks
        {0} days a week
        “{0}” can no longer keep its rule ({1}): what it waits for puts it later.
        Remove the constraint
        “{0}” loses its date rule and goes where its links put it.
        Pin it on its date
        “{0}” stays on {1}; the link that pushes it is broken, drawn dashed.
        “{0}” is pinned, so “{1}” waiting for “{2}” is broken by {3} h of work.
        Drop the link
        “{0}” no longer waits for “{1}”.
        “{0}” now overlaps {1} on {2}.
        another event
        “{0}”
        Level {0}
        What overlaps on {0} is delayed until nothing does.
        Cancel
        The change is taken back; nothing else changes.
        Cancelled: {0}
        Dropped “{0} → {1}” and linked “{1} → {2}”
        “{0}” waiting for “{1}” would close a loop: {2}.
        Drop “{0} → {1}”
        That link goes, so “{1}” no longer waits for “{0}”, and “{2}” waits for “{1}”.
        No link is made.
        Not linked: it would have closed a loop.
        Rules of “{0}” changed
        “{0}” may go anywhere
        “{0}” must stay {1}
        “{0}” is locked
        “{0}” cannot move in time
        “{0}” stays on {1}
        the work of “{0}” is fixed
        the start of “{0}” is fixed
        “{0}” would overlap “{1}”
        after {0}
        before {0}
        on {0}
         or {0}
        in its working hours
        The timeline is read-only: nothing can be changed.
        Not allowed: {0}.
        {0}: 1 event changed. Engine {1} ms, re-render {2} ms.
        {0}: {3} events changed. Engine {1} ms, re-render {2} ms.
        Drag a bar to move it (up and down changes the resource), drag its edges to change its start or its work, drag on empty space to add an event.
        Swipe to scroll. Tap a bar for its handles, hold it to move it; hold empty space to add an event.
        “{0}” cannot wait for itself.
        “{0}” already waits for “{1}”.
        Not linked: “{0}” waiting for “{1}” would make a loop ({2}).
        Linked {0}: “{1}” waits for “{2}”{3}
        “{0}” waits for “{1}” {2}
        with no lag
        Unlinked: “{0}” no longer waits for “{1}” (Ctrl+Z puts the link back)
        Linking from “{0}”: go to the event that should wait for it ([ ] or the arrow keys), then Enter. Escape cancels.
        Linking from “{0}”: go to the event that should wait for it, then Enter.
        Enter makes “{0}” wait for “{1}”; Escape cancels.
        Go to another event first: “{0}” cannot wait for itself.
        Selected the link ({0}): “{1}” waits for “{2}”{3}
        .
        . Delete removes it.
        . Delete removes it, Enter edits it.
        {0} events selected. Drag one or use the arrow keys to move them all; Delete deletes them; Ctrl+C copies them.
        Selected “{0}”.
        Selected “{0}”. Arrow keys move it, + and - change its work, [ and ] go to its neighbours, F2 renames it.
        Nothing selected.
        Select an event first: Ctrl+A selects every event on its resource.
        The box touched no event.
        Moved {0} events
        Deleted {0} events (Ctrl+Z brings them back)
        Select events to copy first.
        Copied “{0}”: Ctrl+V pastes it under the pointer.
        Copied {0} events and {1} links among them: Ctrl+V pastes them under the pointer.
        Cut {0} event: Ctrl+V pastes it under the pointer.
        Cut {0} events: Ctrl+V pastes them under the pointer.
        Nothing to paste: Ctrl+C copies the selected events.
        Pasted 1 event{0} on {1} (one Ctrl+Z takes it away)
        Pasted {2} events{0} on {1} (one Ctrl+Z takes them away)
         and 1 link
         and {0} links
        “{0}” is {1}% done
        Edited “{0}”
        “{0}” is on {1} too
        “{0}” is off {1}
        “{0}” takes {1}% of {2}
        “{0}”: {1}
        “{0}” is effort-driven
        “{0}” is a fixed duration
        Split “{0}” at {1}
        “{0}” is one piece again
        “{0}”: {1} h before, {2} h after
        “{0}” has priority {1}
        Nothing to level with these options
        Levelled: {0} moved; the project ends {1} (was {2})
        , {0} split
        “{0}” is on {1} already
        Moved “{0}” on {1}
        Joined two parts of “{0}”
        Moved part {0} of “{1}”
        Added {0}
        Renamed {0} to {1}
        {0} has {1} event: move them first, or say where they go.
        {0} has {1} events: move them first, or say where they go.
        Removed {0}
        Histogram of {0} shown (H on its row hides it).
        Histogram of {0} hidden.
        Every histogram shown.
        Every histogram hidden.
        Rows in their own order.
        Rows sorted by {0}, ascending.
        Rows sorted by {0}, descending.
        Folded {0}: {1} rows. Last fold {2} ms.
        Unfolded {0}: {1} rows. Last fold {2} ms.
        Folded {0}. Last fold {1} ms.
        Unfolded {0}. Last fold {1} ms.
        Selecting: tap events to add them or take them out; tap empty space when done.
        Drag “{0}”: it is pinned where you drop it.
        Drag “{0}”: the whole event moves, every part.
        The host stopped that move.
        The host stopped that resize.
        Selected {0} – {1} on {2}.
        Today ({0}) is outside the valid range.
        Today ({0}) is outside this schedule.
        Today, {0}.
        Times are shown in {0}.
        Calendars changed, rescheduled
        Moved “{0}” to {1}
        Unpinned “{0}”
        Pinned “{0}” at {1} (Ctrl+Z unpins it)
        its resource's calendar
        its own calendar
        deadline {0}
        no deadline
        Set “{0}” to {1} h of work
        Resized “{0}” to {1} h of work
        “{0}” starts {1}, {2} h of work
        Added the milestone “{0}” on {1}, {2} (F2 renames it)
        Added “{0}” on {1}, {2}, {3} h (F2 renames it)
        Deleted “{0}” (Ctrl+Z brings it back)
        Renamed “{0}” to “{1}”
        Renaming “{0}”: Enter keeps the new name, Escape lets it be.
        Found “{0}” on {1}. Arrow keys move it, + and - change its work.
        No event's name contains “{0}”.
        Nothing overlaps: nothing to level
        Levelled {0} overlapping events by delaying {1}; the project ends {2} (was {3})
        Undid “{0}”
        Redid “{0}”
        No link made.
        “{0}” cannot start earlier: it is at the start of the project.
        “{0}” cannot start earlier: it waits for “{1}”.
        moving “{0}” to {1}
        changing the work of “{0}”
        moving the start of “{0}”
        adding an event on {0}
        deleting “{0}”
        making “{0}” wait for “{1}”
        removing the link from “{0}” to “{1}”
        changing how much of “{0}” is done
        renaming “{0}”
        Add a milestone here
        Paste here
        Select several
        Rename
        Edit…
        Pin where I drop it next
        Unpin
        Move the whole event next
        Copy
        Cut
        Delete
        Event
        Start
        End
        Work (h)
        Done (%)
        Schedule
        The chart as a picture
        The chart as a picture, part {0} of {1}
        New event
        Page {0} of {1}
        """u8));

    // ---- the locales ----------------------------------------------------------------------------------------------------

    /// <summary>English (the default).</summary>
    public static TimelineLocale English { get; } = new();

    /// <summary>Adds or replaces a locale under its <see cref="Name"/> (a host's own, or an override of one shipped).</summary>
    public static void Register(TimelineLocale locale)
    {
#if !NETWASM
        // 0.10.0: on a server, requests may register and look up at once (the browser has one thread).
        lock (Registered)
#endif
        Add(locale);
    }

    private static void Add(TimelineLocale locale)
    {
        for (var i = 0; i < Registered.Count; i++)
        {
            if (string.Equals(Registered[i].Name, locale.Name, StringComparison.Ordinal))
            {
                Registered[i] = locale;
                return;
            }
        }

        Registered.Add(locale);
    }

    /// <summary>A registered locale by its exact name ("de", "zh-Hans"), or English for "en"; null if none.</summary>
    public static TimelineLocale? Find(string name)
    {
        foreach (var l in Locales)
        {
            if (string.Equals(l.Name, name, StringComparison.Ordinal))
            {
                return l;
            }
        }

        return name == "en" ? English : null;
    }

    /// <summary>The registered locales (English first).</summary>
    public static IReadOnlyList<TimelineLocale> All
    {
        get
        {
            var list = new List<TimelineLocale> { English };
            foreach (var l in Locales)
            {
                if (l.Name != "en")
                {
                    list.Add(l);
                }
            }

            return list;
        }
    }

    /// <summary>A copy with another first day of the week, clock or direction (the rest kept).</summary>
    public TimelineLocale Copy(DayOfWeek? firstDay = null, bool? clock24 = null, TimelineDirection? direction = null) => Copy(Words, firstDay, clock24, direction);

    private TimelineLocale Copy(string[] words, DayOfWeek? firstDay = null, bool? clock24 = null, TimelineDirection? direction = null) => new()
    {
        Name = Name, NativeName = NativeName, Days = Days, ShortDays = ShortDays, Months = Months, ShortMonths = ShortMonths,
        FirstDayOfWeek = firstDay ?? FirstDayOfWeek, Clock24 = clock24 ?? Clock24, AmPm = AmPm, Direction = direction ?? Direction,
        DayMonthPattern = DayMonthPattern, MonthYearPattern = MonthYearPattern, DayTickPattern = DayTickPattern, Words = words,
        _plurals = _plurals, _chooser = _chooser,
    };

    // ---- formatting ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// 0.9.1: the form of <paramref name="forms"/> ("{0} event|{0} events", forms separated by "|" in the order of
    /// <see cref="Plurals"/>) for <paramref name="count"/>; a word with one form is itself, and a missing form is the last
    /// one. No .NET culture data: the rules are <see cref="PluralRule"/>'s.
    /// </summary>
    public string Plural(double count, string forms)
    {
        var form = FormOf(count);
        var start = 0;
        for (var k = 0; k < forms.Length; k++)
        {
            if (forms[k] == '|')
            {
                if (form-- == 0)
                {
                    return forms.Substring(start, k - start);
                }

                start = k + 1;
            }
        }

        return start == 0 ? forms : forms.Substring(start);
    }

    // Which form a number takes here; English and the other one-and-other languages make no Chooser.
    internal int FormOf(double count) => _chooser is { } c ? c.Form(count) : count == 1 ? 0 : 1;

    /// <summary>0.9.1: which form (counted from 0 in the rule's order) a number takes under a rule.</summary>
    public static int PluralForm(PluralRule rule, double count)
    {
        var n = count < 0 ? -count : count;
        var whole = n == Math.Floor(n);
        var i = n < long.MaxValue ? (long)n : long.MaxValue;
        switch (rule)
        {
            case PluralRule.Single:
                return 0;
            case PluralRule.OneUpToTwo:
                return i < 2 ? 0 : 1;
            case PluralRule.Arabic:
                {
                    if (!whole)
                    {
                        return 5;
                    }

                    var h = i % 100;
                    return i == 0 ? 0 : i == 1 ? 1 : i == 2 ? 2 : h >= 3 && h <= 10 ? 3 : h >= 11 ? 4 : 5;
                }

            case PluralRule.OneFewMany:
                {
                    if (!whole)
                    {
                        return 3;
                    }

                    var t = i % 10;
                    var h = i % 100;
                    return i == 1 ? 0 : t >= 2 && t <= 4 && (h < 12 || h > 14) ? 1 : 2;
                }

            default:
                return whole && i == 1 ? 0 : 1;
        }
    }

    /// <summary>
    /// A pattern's {0} to {3} filled in (once each place, left to right). 0.9.1: a word with plural forms that was not given
    /// its number (<see cref="Plural"/>) reads in its last form ("other").
    /// </summary>
    public static string Fill(string pattern, string a, string b = "", string c = "", string d = "") => Fill(pattern, int.MaxValue, a, b, c, d);

    // Fill of the form-th "|" form of a word (the last one when it has fewer), in one walk.
    internal static string Fill(string pattern, int form, string a, string b = "", string c = "", string d = "")
    {
        var sb = new System.Text.StringBuilder(pattern.Length + 32);
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            var k = i + 2 < pattern.Length && ch == '{' && pattern[i + 2] == '}' ? pattern[i + 1] - '0' : -1;
            if (ch == '|')
            {
                if (form-- == 0)
                {
                    break;
                }

                sb.Clear();
            }
            else if (k >= 0 && k < 4)
            {
                sb.Append(k == 0 ? a : k == 1 ? b : k == 2 ? c : d);
                i += 2;
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    public string ShortDay(DateTime t) => ShortDays[(int)t.DayOfWeek];

    public string DayMonth(DateTime t) => DayMonthPattern.Replace("{d}", TimeText.Int(t.Day)).Replace("{m}", ShortMonths[t.Month - 1]);

    public string LongDay(DateTime t) => Days[(int)t.DayOfWeek] + " " + DayMonthPattern.Replace("{d}", TimeText.Int(t.Day)).Replace("{m}", Months[t.Month - 1]);

    public string MonthYear(DateTime t, bool longName) => MonthYearPattern.Replace("{m}", longName ? Months[t.Month - 1] : ShortMonths[t.Month - 1]).Replace("{y}", TimeText.Int(t.Year));

    public string DayTick(DateTime t) => DayTickPattern.Replace("{w}", ShortDays[(int)t.DayOfWeek]).Replace("{d}", TimeText.Int(t.Day));

    /// <summary>"14:30", or "2:30 PM" on a 12 hour clock.</summary>
    public string Clock(DateTime t) => Clock24
        ? TimeText.Two(t.Hour) + ":" + TimeText.Two(t.Minute)
        : TimeText.Int(t.Hour % 12 == 0 ? 12 : t.Hour % 12) + ":" + TimeText.Two(t.Minute) + " " + AmPm[t.Hour < 12 ? 0 : 1];

    /// <summary>An hour tick: "09", or "9 AM".</summary>
    public string Hour(DateTime t) => Clock24 ? TimeText.Two(t.Hour) : TimeText.Int(t.Hour % 12 == 0 ? 12 : t.Hour % 12) + " " + AmPm[t.Hour < 12 ? 0 : 1];

    /// <summary>"Mon 14 Dec 09:00" in this language.</summary>
    public string DateAndTime(DateTime t) => ShortDay(t) + " " + DayMonth(t) + " " + Clock(t);

    /// <summary>A day of the week's place in this locale's week (0 for <see cref="FirstDayOfWeek"/>).</summary>
    public int DayIndex(DayOfWeek d) => ((int)d - (int)FirstDayOfWeek + 7) % 7;
}
