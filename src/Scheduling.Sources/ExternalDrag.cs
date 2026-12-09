using Scheduling.Timeline;

namespace Scheduling.Sources;

/// <summary>0.7.0 part 2: what <see cref="ExternalDragOptions.OnExternalDrop"/> sets to have the drop make an event (one undo).</summary>
public sealed class ExternalCreate(string name, TimeSpan work)
{
    /// <summary>The new event's name.</summary>
    public string Name { get; } = name;

    /// <summary>Its work.</summary>
    public TimeSpan Work { get; } = work;
}

/// <summary>0.7.0 part 2: an item dragged in from outside over a timeline, or dropped on it (<see cref="ExternalDrag"/>).</summary>
public sealed class ExternalDropArgs
{
    internal ExternalDropArgs(TimelineModel timeline, string key, string label, object? payload, DateTime time, DateTime snapped, int resourceId, bool touch, bool keyboard)
    {
        Timeline = timeline;
        ItemKey = key;
        Label = label;
        Payload = payload;
        Time = time;
        SnappedTime = snapped;
        ResourceId = resourceId;
        Touch = touch;
        Keyboard = keyboard;
    }

    /// <summary>The timeline under the pointer.</summary>
    public TimelineModel Timeline { get; }

    /// <summary>The item's key: its <c>data-drag-key</c> attribute (or its id).</summary>
    public string ItemKey { get; }

    /// <summary>The item's text (its <c>data-drag-label</c>, or what it shows).</summary>
    public string Label { get; }

    /// <summary>What the host gave for the item (<see cref="ExternalDrag.Make(string, Func{string, object?}, ExternalDragOptions)"/>).</summary>
    public object? Payload { get; }

    /// <summary>The time under the start of the bar it would make.</summary>
    public DateTime Time { get; }

    /// <summary>That time snapped as a drag snaps (the bar's start; the engine moves it on to working time).</summary>
    public DateTime SnappedTime { get; }

    /// <summary>The resource whose row is under the pointer.</summary>
    public int ResourceId { get; }

    /// <summary>Whether a finger carries it.</summary>
    public bool Touch { get; }

    /// <summary>Whether the keyboard carries it (Enter, the arrows, Enter).</summary>
    public bool Keyboard { get; }

    /// <summary>
    /// Set in <see cref="ExternalDragOptions.OnExternalDrop"/> to have the timeline make the event (one undo step), at
    /// <see cref="SnappedTime"/> on <see cref="ResourceId"/>. Leave it null when the host makes it, or makes nothing.
    /// </summary>
    public ExternalCreate? Create { get; set; }

    /// <summary>After the drop: the id of the event <see cref="Create"/> made, or null.</summary>
    public int? CreatedId { get; internal set; }
}

/// <summary>0.7.0 part 2: the options of <see cref="ExternalDrag.Make(string, object?, ExternalDragOptions)"/>.</summary>
public sealed class ExternalDragOptions
{
    /// <summary>The timeline the items may be dropped on. Several: <see cref="Targets"/>.</summary>
    public TimelineModel? Target { get; init; }

    /// <summary>The timelines the items may be dropped on (with <see cref="Target"/>).</summary>
    public IReadOnlyList<TimelineModel>? Targets { get; init; }

    /// <summary>How long the bar drawn under the pointer is (2 hours by default); the drop's own length is the host's.</summary>
    public TimeSpan Work { get; init; } = TimeSpan.FromHours(2);

    /// <summary>A finger's long press before an item is picked up, in ms (400 by default); a swipe before that scrolls the list.</summary>
    public int LongPress { get; init; } = 400;

    /// <summary>Whether the item may land here: asked as it moves over a new row or time; false draws the place refused, and a drop there does nothing.</summary>
    public Func<ExternalDropArgs, bool>? AcceptDrop { get; init; }

    /// <summary>
    /// The item was dropped on a timeline (and accepted). Set <see cref="ExternalDropArgs.Create"/> to make the event, or
    /// make it yourself. Without this callback the drop makes an event named as the item, <see cref="Work"/> long.
    /// </summary>
    public Action<ExternalDropArgs>? OnExternalDrop { get; init; }

    /// <summary>The carried item came over a timeline's chart.</summary>
    public Action<ExternalDropArgs>? OnExternalDragEnter { get; init; }

    /// <summary>The carried item left a timeline's chart (or was put back).</summary>
    public Action<ExternalDropArgs>? OnExternalDragLeave { get; init; }
}

/// <summary>
/// 0.7.0 part 2: items dragged into a timeline from outside it: a list's items (any element a selector matches), with a mouse
/// or a pen, a finger's long press (a swipe still scrolls the list) or the keyboard (Enter picks up, the arrows move it, Enter
/// places it, Escape puts it back; a screen reader is told where it is). Over a timeline the row is tinted and the bar it
/// would make is drawn at the snapped time; near the chart's edges the timeline scrolls. <see cref="Connect"/> lets events
/// move between timelines that allow it (<see cref="TimelineOptions.AllowEventTransfer"/>).
/// </summary>
public sealed class ExternalDrag : IDisposable
{
    private static readonly Dictionary<int, ExternalDrag> Drags = new();
    private static readonly Dictionary<int, TimelineModel> Connected = new();
    private static int _next;
    private static bool _installed;
    private static Carry? _carry;

    private readonly int _id;
    private readonly Func<string, object?>? _payloadOf;
    private readonly object? _payload;

    private ExternalDrag(ExternalDragOptions options, object? payload, Func<string, object?>? payloadOf)
    {
        Options = options;
        _payload = payload;
        _payloadOf = payloadOf;
        _id = ++_next;
    }

    /// <summary>The options it was made with.</summary>
    public ExternalDragOptions Options { get; }

    /// <summary>Makes the elements <paramref name="selector"/> matches (now and later) draggable onto the target timelines, each with <paramref name="payload"/>.</summary>
    public static ExternalDrag Make(string selector, object? payload, ExternalDragOptions options) => Make(selector, payload, null, options);

    /// <summary>As <see cref="Make(string, object?, ExternalDragOptions)"/>, with each item's payload from its key (<c>data-drag-key</c>).</summary>
    public static ExternalDrag Make(string selector, Func<string, object?> payloadOf, ExternalDragOptions options) => Make(selector, null, payloadOf, options);

    private static ExternalDrag Make(string selector, object? payload, Func<string, object?>? payloadOf, ExternalDragOptions options)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(options);
        var drag = new ExternalDrag(options, payload, payloadOf);
        Drags[drag._id] = drag;
        Install();
        ExternalJs.Source(drag._id, selector, Math.Max(100, options.LongPress));
        return drag;
    }

    /// <summary>
    /// Lets events be dragged between these timelines: out of one whose options allow it (<see cref="TimelineOptions.AllowEventTransfer"/>)
    /// into another that allows it too. Each side takes one undo step (deleted there, created here), and is told
    /// (<see cref="TimelineOptions.OnEventLeave"/>, <see cref="TimelineOptions.OnEventReceive"/>).
    /// </summary>
    public static void Connect(params TimelineModel[] timelines)
    {
        foreach (var t in timelines)
        {
            Connected[t.InstanceKey] = t;
        }

        Install();
    }

    /// <summary>Stops the items being draggable.</summary>
    public void Dispose()
    {
        if (Drags.Remove(_id))
        {
            ExternalJs.RemoveSource(_id);
        }
    }

    private IEnumerable<TimelineModel> TargetList()
    {
        if (Options.Target is { } t)
        {
            yield return t;
        }

        foreach (var x in Options.Targets ?? [])
        {
            yield return x;
        }
    }

    private static void Install()
    {
        if (!_installed)
        {
            _installed = true;
            ExternalJs.Install(Command);
        }
    }

    // ---- the carry -------------------------------------------------------------------------------------------------

    // What is carried: a list item (Drag) or an event of another timeline (From, EventId).
    private sealed class Carry
    {
        public ExternalDrag? Drag;
        public TimelineModel? From;
        public int EventId;
        public string Key = "";
        public string Label = "";
        public object? Payload;
        public bool Touch;
        public bool Keyboard;
        public TimeSpan Work;
        public Dictionary<int, TimelineModel> Targets = new();
        public TimelineModel? Over;
        public ExternalDropArgs? Last;
        public (int Resource, DateTime Snapped) Asked = (-1, default);
        public bool Refused;
        public double X;
        public int Resource = -1;
    }

    internal static void Command(string text)
    {
        var p = text.Split(':');
        switch (p[0])
        {
            case "begin" when p.Length >= 5 && int.TryParse(p[1], out var id) && Drags.TryGetValue(id, out var drag):
                Begin(drag, p[2], string.Join(':', p, 4, p.Length - 4), p[3] == "1", keyboard: false);
                break;
            case "t" when p.Length >= 5 && int.TryParse(p[1], out var fromKey) && int.TryParse(p[2], out var eventId):
                BeginTransfer(fromKey, eventId, p[3] == "1");
                break;
            case "over" when p.Length == 4 && _carry is { } c && int.TryParse(p[1], out var key):
                Over(c, key, Num(p[2]), Num(p[3]));
                break;
            case "out" when _carry is { } c:
                Leave(c);
                ExternalJs.Clear();
                break;
            case "drop" when p.Length == 4 && _carry is { } c && int.TryParse(p[1], out var key):
                Over(c, key, Num(p[2]), Num(p[3]));
                Drop(c);
                break;
            case "cancel":
                if (_carry is { } gone)
                {
                    Leave(gone);
                }

                _carry = null;
                ExternalJs.Clear();
                break;
            case "kpick" when p.Length >= 4 && int.TryParse(p[1], out var id) && Drags.TryGetValue(id, out var drag):
                Begin(drag, p[2], string.Join(':', p, 3, p.Length - 3), touch: false, keyboard: true);
                KeyStart();
                break;
            case "kmove" when p.Length == 3 && _carry is { Keyboard: true } c:
                KeyMove(c, (int)Num(p[1]), (int)Num(p[2]));
                break;
            case "kdrop" when _carry is { Keyboard: true } c:
                Drop(c);
                break;
            case "kcancel" when _carry is { Keyboard: true } c:
                Leave(c);
                _carry = null;
                ExternalJs.Clear();
                ExternalJs.Say("Put back.");
                break;
        }
    }

    // Whole pixels and steps (external.mjs rounds them): no floating-point parser in the download.
    private static int Num(string s) => TimeText.TryInt(s, out var v) ? v : 0;

    private static void Begin(ExternalDrag drag, string key, string label, bool touch, bool keyboard)
    {
        var c = new Carry { Drag = drag, Key = key, Label = label, Touch = touch, Keyboard = keyboard, Work = drag.Options.Work };
        c.Payload = drag._payloadOf is { } of ? of(key) : drag._payload;
        foreach (var t in drag.TargetList())
        {
            c.Targets[t.InstanceKey] = t;
        }

        _carry = c;
        ExternalJs.SetTargets(string.Join(',', c.Targets.Keys));
    }

    private static void BeginTransfer(int fromKey, int eventId, bool touch)
    {
        if (!Connected.TryGetValue(fromKey, out var from) || !from.Options.AllowEventTransfer || (uint)eventId >= (uint)from.Schedule.Events.Count)
        {
            _carry = null;
            ExternalJs.SetTargets("");
            return;
        }

        var e = from.Schedule.Events[eventId];
        var c = new Carry { From = from, EventId = eventId, Key = TimeText.Int(eventId), Label = e.Name, Payload = e, Touch = touch, Work = e.Work };
        foreach (var t in Connected.Values)
        {
            if (t != from && t.Options.AllowEventTransfer)
            {
                c.Targets[t.InstanceKey] = t;
            }
        }

        _carry = c;
        ExternalJs.SetTargets(string.Join(',', c.Targets.Keys));
    }

    // The pointer (or the keyboard's place) over timeline key at body (x, y): the preview, the host asked when it changed.
    private static void Over(Carry c, int key, double x, double y)
    {
        if (!c.Targets.TryGetValue(key, out var m))
        {
            return;
        }

        if (c.Over != m)
        {
            Leave(c);
            c.Over = m;
            c.Asked = (-1, default);
        }

        if (m.ResourceAt(Math.Max(0, y)) is not int resource)
        {
            ExternalJs.Clear();
            c.Last = null;
            return;
        }

        var time = m.TimeAt(x);
        var snapped = m.SnappedTimeAt(x);
        var args = new ExternalDropArgs(m, c.Key, c.Label, c.Payload, time, snapped, resource, c.Touch, c.Keyboard);
        var entered = c.Last is null;
        c.Last = args;
        c.X = x;
        c.Resource = resource;
        if (entered)
        {
            c.Drag?.Options.OnExternalDragEnter?.Invoke(args);
        }

        if (c.Asked != (resource, snapped))
        {
            c.Asked = (resource, snapped);
            c.Refused = c.Drag?.Options.AcceptDrop is { } accept && !accept(args);
        }

        // Where it would really go: the engine starts it at the next working instant of the row's calendar.
        var calendar = m.Schedule.Resources[resource].Calendar ?? m.Schedule.Calendar;
        var start = calendar.NextWorkingInstant(snapped);
        var x0 = (int)Math.Round(m.X(start));
        var x1 = (int)Math.Round(m.X(c.Work > TimeSpan.Zero ? calendar.AddWork(start, c.Work) : start));
        var (top, height) = m.RowBounds(resource);
        ExternalJs.Show(key, top, height, x0, Math.Max(x1 - x0, 8), c.Refused, c.Label);
        if (c.Keyboard)
        {
            ExternalJs.Reveal(key, x0, top);
        }
    }

    private static void Leave(Carry c)
    {
        if (c.Last is { } last)
        {
            c.Drag?.Options.OnExternalDragLeave?.Invoke(last);
        }

        c.Last = null;
        c.Over = null;
    }

    private static void Drop(Carry c)
    {
        _carry = null;
        ExternalJs.Clear();
        if (c.Last is not { } args || c.Refused)
        {
            Leave(c);
            if (c.Keyboard)
            {
                ExternalJs.Say(c.Refused ? "It cannot go there. Put back." : "Put back.");
            }

            return;
        }

        var m = args.Timeline;
        if (c.From is { } from)
        {
            // Another timeline's event: created here (one undo here), deleted there (one undo there).
            var e = from.Schedule.Events[c.EventId];
            ExternalJs.Activate(m.InstanceKey);
            if (m.Create(args.ResourceId, args.SnappedTime, e.Work, e.Name) is int made)
            {
                ExternalJs.Activate(from.InstanceKey);
                from.Delete(c.EventId);
                ExternalJs.Activate(m.InstanceKey);
                var moved = new EventTransferArgs(from, m, c.EventId, made, e.Name, args.ResourceId, m.Schedule.Events[made].Start, e.Work, c.Touch);
                from.Options.OnEventLeave?.Invoke(moved);
                m.Options.OnEventReceive?.Invoke(moved);
            }

            return;
        }

        var options = c.Drag!.Options;
        if (options.OnExternalDrop is { } dropped)
        {
            dropped(args);
        }
        else
        {
            args.Create = new ExternalCreate(c.Label, options.Work);
        }

        if (args.Create is { } create)
        {
            ExternalJs.Activate(m.InstanceKey);
            args.CreatedId = m.Create(args.ResourceId, args.SnappedTime, create.Work, create.Name);
        }

        if (c.Keyboard)
        {
            ExternalJs.Say(args.CreatedId is null ? "Dropped." : "Placed " + c.Label + ".");
        }
    }

    // ---- the keyboard ------------------------------------------------------------------------------------------------

    private static void KeyStart()
    {
        if (_carry is not { } c || c.Targets.Count == 0)
        {
            _carry = null;
            ExternalJs.Stop();
            return;
        }

        var (key, m) = c.Targets.First();
        var (start, _) = m.VisibleTime;
        var resource = m.ResourceOfRow(0) ?? 0;
        for (var v = 0; v < m.RowCount; v++)
        {
            if (m.ResourceOfRow(v) is int r && m.RowBounds(r).Top >= 0)
            {
                resource = r;
                break;
            }
        }

        Over(c, key, m.X(start) + 24, m.RowBounds(resource).Top + 2);
        Say(c, "Picked up " + c.Label + ". The arrow keys move it, Enter places it, Escape puts it back. ");
    }

    private static void KeyMove(Carry c, int dx, int dy)
    {
        if (c.Over is not { } m || c.Resource < 0)
        {
            return;
        }

        var x = c.X;
        if (dx != 0)
        {
            // An arrow is an hour (or the zoom's step, if longer); with Shift (4 from external.mjs), a day.
            var t = m.SnappedTimeAt(x);
            t = Math.Abs(dx) >= 4 ? t.AddDays(Math.Sign(dx)) : t.AddMinutes(Math.Max(60, m.SnapStepMinutes) * dx);
            x = m.X(t) + 0.5;
        }

        var row = m.RowOf(c.Resource) + dy;
        while (row >= 0 && row < m.RowCount && m.ResourceOfRow(row) is null)
        {
            row += Math.Sign(dy);
        }

        var resource = row >= 0 && row < m.RowCount && m.ResourceOfRow(row) is int r ? r : c.Resource;
        Over(c, m.InstanceKey, x, m.RowBounds(resource).Top + 2);
        Say(c, "");
    }

    private static void Say(Carry c, string lead)
    {
        if (c.Last is not { } a)
        {
            return;
        }

        // Where it would start: the next working instant of the row's calendar.
        var m = a.Timeline;
        var calendar = m.Schedule.Resources[a.ResourceId].Calendar ?? m.Schedule.Calendar;
        ExternalJs.Say(lead + c.Label + ": " + m.Schedule.Resources[a.ResourceId].Name + ", " + TimeText.DateAndTime(calendar.NextWorkingInstant(a.SnappedTime)) + (c.Refused ? ", not allowed here" : ""));
    }
}
