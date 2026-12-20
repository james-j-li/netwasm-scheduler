namespace Scheduling.Calendar;

/// <summary>
/// 0.10.0: the server build's twin of CalendarJs.cs (net10.0, docs/server-rendering.md): no page, so every call does nothing
/// (calendar.mjs's exports do nothing without one either). Attach is not here: the view makes it only in the browser build.
/// Keep in step with CalendarJs.cs (and tests/Scheduling.Demos.Tests/CalendarJsStub.cs).
/// </summary>
internal static class CalendarJs
{
    public static void Detach(string calendar) { }

    public static void Say(string what) { }

    public static void Shake(string calendar, int id) { }

    public static string Rect(string calendar, int id) => "";

    public static void ScrollTo(string calendar, int minute) { }

    public static void RenameStart(string calendar, int id, string name) { }

    public static void Reveal(string calendar, string elementId) { }

    public static void ListReveal(string calendar, int top, int height) { }

    public static void YearReveal(string calendar, int month) { }
}
