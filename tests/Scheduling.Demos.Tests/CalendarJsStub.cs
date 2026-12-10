// The calendar's [JSImport] declarations (src/Scheduling.Calendar/CalendarJs.cs) as no-ops, so that CalendarModel runs
// without a browser. Keep in step with CalendarJs.cs. Say records the last answer for the tests.
namespace Scheduling.Calendar;

internal static class CalendarJs
{
    public static string LastSay { get; set; } = "";

    public static void Detach(string calendar) { }

    public static void Say(string what) => LastSay = what;

    public static void Shake(string calendar, int id) { }

    public static string Rect(string calendar, int id) => "0,0,100,24";

    public static void ScrollTo(string calendar, int y) { }

    public static void RenameStart(string calendar, int id, string name) { }

    public static void Reveal(string calendar, string elementId) { }

    public static void ListReveal(string calendar, int top, int height) { }

    public static void YearReveal(string calendar, int month) { }
}
