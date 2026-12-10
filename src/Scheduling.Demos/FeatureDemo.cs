using NetWasm.UI.Reactive;
using Scheduling.Calendar;
using Scheduling.MySchedule;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>
/// One feature, shown alone: a small hand-shaped schedule on a live timeline, the steps to try it (each
/// ticks itself), the switches that matter for it and the code that sets it up. Hosts render it in their
/// own style; see <see cref="DemoCatalog"/>.
/// </summary>
public sealed class FeatureDemo
{
    public FeatureDemo(string id, string group, string title, string summary, Func<DemoContext, DemoInstance> build, params DemoStep[] steps)
    {
        Id = id;
        Group = group;
        Title = title;
        Summary = summary;
        Build = build;
        Steps = steps;
    }

    /// <summary>kebab-case and stable: it is the demo's URL (<c>?demo=link-drag</c>).</summary>
    public string Id { get; }

    /// <summary>One of <see cref="DemoCatalog.Groups"/>.</summary>
    public string Group { get; }

    public string Title { get; }

    /// <summary>One sentence: what this demo shows.</summary>
    public string Summary { get; }

    /// <summary>Zero to three things to try, each ticked by itself when done.</summary>
    public IReadOnlyList<DemoStep> Steps { get; }

    /// <summary>
    /// The C# that sets this demo up, as a user would write it: cut at build time from <see cref="Build"/>'s
    /// own source (between <c>// &lt;snippet id&gt;</c> and <c>// &lt;/snippet&gt;</c>), so it is the code that runs.
    /// </summary>
    public string Code => DemoSnippets.Of(Id);

    /// <summary>
    /// The most the timeline's box may take, in pixels; a host fits the box to the rows
    /// (TimelineModel.HeaderHeight + Model.Height, plus a minimap or summary row) up to this.
    /// </summary>
    public int Height { get; init; } = 520;

    /// <summary>False for a demo that is a card without a timeline of its own (<c>big-data</c>).</summary>
    public bool HasTimeline { get; init; } = true;

    /// <summary>Builds the demo. Hosts call <see cref="Start"/>, which also watches it for the steps.</summary>
    public Func<DemoContext, DemoInstance> Build { get; }

    /// <summary>Builds a fresh instance (call again to reset the demo) and starts ticking its steps.</summary>
    public DemoInstance Start(DemoContext context)
    {
        var instance = Build(context);
        instance.Demo = this;
        instance.Probe = context.Probe;
        context.Probe.Attach(instance.Model);
        return instance;
    }

    public override string ToString() => Id;
}

/// <summary>A thing to try. <see cref="Done"/> reads the model and the probe; once true, the step stays ticked.</summary>
public sealed class DemoStep(string text, Func<TimelineModel, DemoProbe, bool> done)
{
    public string Text { get; } = text;

    /// <summary>
    /// 0.6.1: the same step for a finger, where <see cref="Text"/> names a key, a hover, a right-click or a modifier
    /// ("Hold a bar, then drag it..."). Hosts show it on touch devices; null: <see cref="Text"/> fits both.
    /// </summary>
    public string? Touch { get; init; }

    public Func<TimelineModel, DemoProbe, bool> Done { get; } = done;

    public override string ToString() => Text;
}

/// <summary>What a demo is built with: the date it is anchored to, and the host's hook into the options.</summary>
public sealed class DemoContext
{
    /// <param name="today">Today (a fixed date in tests). The plan starts the Monday on or after it, at 08:00.</param>
    /// <param name="wrapOptions">
    /// The host's own wrapper around each demo's <see cref="TimelineOptions"/>, e.g. BlaizioNw's
    /// <c>chrome.Options</c>, which adds its menu, editor and link editor (and still runs the demo's own hooks).
    /// </param>
    public DemoContext(DateTime today, Func<TimelineOptions, TimelineOptions>? wrapOptions = null)
    {
        Today = today.Date;
        Now = Today.AddDays((8 - (int)Today.DayOfWeek) % 7).AddHours(8);
        WrapOptions = wrapOptions ?? (o => o);
    }

    public DateTime Today { get; }

    /// <summary>The Monday on or after <see cref="Today"/>, 08:00: where every demo's plan starts.</summary>
    public DateTime Now { get; }

    /// <summary>Applied to every demo's options last, after the catalog's own watch (see <see cref="DemoProbe"/>).</summary>
    public Func<TimelineOptions, TimelineOptions> WrapOptions { get; }

    /// <summary>Counts what happens in the demo built with this context, for its steps.</summary>
    public DemoProbe Probe { get; } = new();

    /// <summary>
    /// The demo's timeline: <c>new TimelineModel(schedule, options)</c>, with the probe's watch and then
    /// <see cref="WrapOptions"/> around <paramref name="options"/>. (Snippets show it as <c>new TimelineModel(</c>.)
    /// </summary>
    public TimelineModel Model(Schedule schedule, TimelineOptions options) => new(schedule, WrapOptions(Probe.Wrap(options)));
}

/// <summary>
/// A built demo: its schedule and timeline, and what the host shows around it. Every <c>Func</c> here reads
/// signals: call it inside a reactive lambda (<c>Text(() => instance.Notes!())</c>) and it stays current.
/// </summary>
public sealed class DemoInstance(Schedule schedule, TimelineModel model)
{
    private bool[]? _done;

    public Schedule Schedule { get; } = schedule;

    public TimelineModel Model { get; } = model;

    /// <summary>A line of status under the timeline (what just happened, what to look at).</summary>
    public Func<string>? Notes { get; init; }

    /// <summary>A few lines in a monospace block under the notes (a history list, a change log, JSON).</summary>
    public Func<string>? Log { get; init; }

    /// <summary>The 1-4 switches that matter for this feature, for the host to render in its own style.</summary>
    public IReadOnlyList<DemoControl> Controls { get; init; } = [];

    /// <summary>A small menu or editor the demo wants shown at a client point (null while closed).</summary>
    public Func<DemoPopup?>? Popup { get; init; }

    /// <summary>Extra classes for the box around the timeline (e.g. "dark").</summary>
    public Func<string>? BoxClass { get; init; }

    /// <summary>Inline style for the box around the timeline (e.g. --tl-* tokens).</summary>
    public Func<string>? BoxStyle { get; init; }

    /// <summary>
    /// A stylesheet for this demo (plain CSS). Its selectors start with <c>[data-demo-box]</c>: the host puts
    /// that attribute on the box around the timeline and the text in a &lt;style&gt; element.
    /// </summary>
    public Func<string>? Css { get; init; }

    /// <summary>
    /// 0.7.0 part 2: a list of items to drag onto the timeline, shown above it (reactive; each item an element with
    /// <c>data-drag-key</c> inside <c>.g-items</c>, for <c>ExternalDrag.Make(".g-items [data-drag-key]", ...)</c>).
    /// </summary>
    public Func<IReadOnlyList<DemoItem>>? Items { get; init; }

    /// <summary>0.7.0 part 2: the heading over <see cref="Items"/>.</summary>
    public string? ItemsTitle { get; init; }

    /// <summary>0.7.0 part 2: a second timeline, shown under the first in its own box (<c>[data-demo-box2]</c>).</summary>
    public TimelineModel? Second { get; init; }

    /// <summary>0.7.0 part 2: the headings over the two timelines when there is a <see cref="Second"/>.</summary>
    public (string First, string Second)? Titles { get; init; }

    /// <summary>
    /// 0.7.0 part 2: the demo draws into a box of the host's: the host puts an element with the id of
    /// <see cref="PreviewSelector"/> below the timeline and, once it is in the page, runs this with that selector inside an
    /// effect (so it runs again when a signal it read changes).
    /// </summary>
    public Action<string>? Preview { get; init; }

    /// <summary>
    /// 0.8.0: calendars (week, day or month views, Scheduling.Calendar) shown in place of the timeline: one box each, side by
    /// side (one per resource), with the host's own title, arrows and view switcher above them driving every one of them.
    /// Each shares <see cref="Model"/>'s schedule, selection and undo.
    /// </summary>
    /// <summary>0.9.0: a list of results the demo keeps up to date (answers, slots, facts); the host draws each as a button.</summary>
    public Func<IReadOnlyList<DemoResult>>? Results { get; init; }

    /// <summary>0.9.0: the result list's heading (reactive).</summary>
    public Func<string>? ResultsTitle { get; init; }

    /// <summary>0.9.0: My schedule, drawn in the demo's box in place of the timeline (a phone-sized screen on a desktop).</summary>
    public MyScheduleModel? MySchedule { get; init; }

    public IReadOnlyList<CalendarModel> Calendars { get; init; } = [];

    /// <summary>0.8.0: headings over the <see cref="Calendars"/> (one each), or null.</summary>
    public IReadOnlyList<string>? CalendarTitles { get; init; }

    /// <summary>0.8.0: with <see cref="Calendars"/>, the timeline (<see cref="Model"/>) beside them as well (stacked on a phone).</summary>
    public bool CalendarWithTimeline { get; init; }

    /// <summary>0.8.0 part 2: the views the host's switcher offers over the calendars (null: day, week and month).</summary>
    public IReadOnlyList<CalendarViewKind>? CalendarViews { get; init; }

    /// <summary>The selector of the host's preview box (<see cref="Preview"/>).</summary>
    public const string PreviewSelector = "#demo-preview";

    /// <summary>The demo this was built from (set by <see cref="FeatureDemo.Start"/>).</summary>
    public FeatureDemo Demo { get; internal set; } = null!;

    /// <summary>What has happened so far (set by <see cref="FeatureDemo.Start"/>).</summary>
    public DemoProbe Probe { get; internal set; } = null!;

    /// <summary>Whether step <paramref name="step"/> is done. Reactive; once true it stays true.</summary>
    public bool IsDone(int step)
    {
        _done ??= new bool[Demo.Steps.Count];
        if (_done[step])
        {
            return true;
        }

        // What every step may depend on; the predicate reads any other signal itself.
        _ = Model.Revision.Value;
        _ = Model.LastAction.Value;
        _ = Probe.Version.Value;
        Probe.Sync();
        return _done[step] = Demo.Steps[step].Done(Model, Probe);
    }

    /// <summary>How many steps are done (reactive).</summary>
    public int DoneCount
    {
        get
        {
            var n = 0;
            for (var i = 0; i < Demo.Steps.Count; i++)
            {
                n += IsDone(i) ? 1 : 0;
            }

            return n;
        }
    }
}

/// <summary>0.7.0 part 2: an item of <see cref="DemoInstance.Items"/>: its key (<c>data-drag-key</c>), its name and a detail line.</summary>
public sealed class DemoItem(string key, string label, string detail = "")
{
    public string Key { get; } = key;

    public string Label { get; } = label;

    public string Detail { get; } = detail;
}

/// <summary>A small menu or form at a client point, drawn by the host: a title and controls.</summary>
public sealed class DemoPopup(string title, double clientX, double clientY, IReadOnlyList<DemoControl> items, Action close)
{
    public string Title { get; } = title;

    public double ClientX { get; } = clientX;

    public double ClientY { get; } = clientY;

    public IReadOnlyList<DemoControl> Items { get; } = items;

    /// <summary>Call on Escape or a click outside.</summary>
    public Action Close { get; } = close;
}
