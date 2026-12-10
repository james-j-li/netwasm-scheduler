using System.Runtime.InteropServices.JavaScript;

namespace Scheduling.Calendar;

/// <summary>0.8.0: the [JSImport] declarations for calendar.mjs.</summary>
internal static partial class CalendarJs
{
    private const string Module = "calendar";

    /// <summary>
    /// Starts the per-frame work on a calendar's root: drags of blocks and bars and their edges, drawing new events, taps,
    /// long presses, swipes, the keyboard and the size, each sent to C# as one command when it is let go.
    /// </summary>
    [JSImport("attach", Module)]
    public static partial void Attach(JSObject root, Action<string> onCommand);

    [JSImport("detach", Module)]
    public static partial void Detach(string calendar);

    /// <summary>The answer to a question calendar.mjs just asked ("ok" or "no").</summary>
    [JSImport("say", Module)]
    public static partial void Say(string what);

    /// <summary>The block or bar of an event shakes: its edit was refused.</summary>
    [JSImport("shake", Module)]
    public static partial void Shake(string calendar, int id);

    /// <summary>"left,top,width,height" of an event's first block or bar in client pixels, or "".</summary>
    [JSImport("rect", Module)]
    public static partial string Rect(string calendar, int id);

    /// <summary>Scrolls the time grid so that <paramref name="y"/> (px from the grid's top) is near the top.</summary>
    [JSImport("scrollTo", Module)]
    public static partial void ScrollTo(string calendar, int minute);

    /// <summary>A text box over the event's block to rename it: Enter sends "rename:id:name".</summary>
    [JSImport("renameStart", Module)]
    public static partial void RenameStart(string calendar, int id, string name);

    /// <summary>Keeps the focused slot or cell in view.</summary>
    [JSImport("reveal", Module)]
    public static partial void Reveal(string calendar, string elementId);

    /// <summary>0.8.0 part 2: scrolls the list so that its rows from <paramref name="top"/> (px) for <paramref name="height"/> are in view.</summary>
    [JSImport("listReveal", Module)]
    public static partial void ListReveal(string calendar, int top, int height);

    /// <summary>0.8.0 part 2: scrolls the year so that a month (0 to 11; -1: the top) is at the top, once it is drawn.</summary>
    [JSImport("yearReveal", Module)]
    public static partial void YearReveal(string calendar, int month);
}

