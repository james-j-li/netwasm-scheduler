using NetWasm.UI.Reactive;
using Scheduling.Locales;
using Scheduling.Timeline;

namespace Scheduling.Demos;

/// <summary>0.7.0 part 3: TimelineLocale: languages, the first day of the week and the clock, and right to left.</summary>
internal static class LanguageDemos
{
    public static IEnumerable<FeatureDemo> All() =>
    [
        new("languages", DemoCatalog.TimeAndLanguage, "Languages",
            "TimelineLocale gives the header, the cards and the flags their words; Scheduling.Locales ships ten languages beside English, Arabic among them (right to left), and SetLocale switches while the timeline runs.",
            Languages,
            new DemoStep("Set Language to Deutsch: the header, the cards and the flags are German", (m, p) => p.Count("de") > 0),
            new DemoStep("Set Language to 日本語", (m, p) => p.Count("ja") > 0),
            new DemoStep("Hover a bar: its card is in that language", (m, p) => p.Count("hover") > 0) { Touch = "Tap a bar: its card is in that language" }),

        new("first-day-and-clock", DemoCatalog.TimeAndLanguage, "First day and clock",
            "A locale's FirstDayOfWeek starts the header's weeks and Clock24 picks 14:30 or 2:30 PM; Copy changes them on any language.",
            FirstDayAndClock,
            new DemoStep("Set Week starts to Sunday: the weeks in the header start on Sunday", (m, p) => p.Count("sunday") > 0),
            new DemoStep("Set Clock to 12 hours", (m, p) => p.Count("12") > 0),
            new DemoStep("Zoom in (Ctrl+wheel) until the header shows hours: they read 6 AM, 12 PM", (m, p) => !m.Locale.Clock24 && m.PxPerHour >= 7) { Touch = "Pinch apart until the header shows hours: they read 6 AM, 12 PM" }),

        new("plural-forms", DemoCatalog.TimeAndLanguage, "Plural forms",
            "TimelineLocale.Plural picks a word's form by its number with the language's own rule (one and other in English; 0 and 1 together in French; a form for two and for few in Arabic; one form in Japanese), without .NET's culture data: \"1 row\", \"2 rows\".",
            PluralForms,
            new DemoStep("Set Count to 1: one row and one day, in the singular", (m, p) => p.Count("one") > 0),
            new DemoStep("Set Language to العربية and Count to 2: Arabic has a form for two", (m, p) => p.Count("dual") > 0),
            new DemoStep("Set Count to 11 in العربية: another form again", (m, p) => p.Count("many") > 0)),

        new("right-to-left", DemoCatalog.TimeAndLanguage, "Right to left",
            "A locale with Direction = Rtl mirrors the whole timeline: time runs right to left, the names stand on the right, and a drag to the left is later.",
            RightToLeft,
            new DemoStep("Drag a bar to the left: in right to left that is later", (m, p) => p.Count("later") > 0) { Touch = "Hold a bar until it lifts and drag it to the left: in right to left that is later" },
            new DemoStep("Scroll on to next week (to the left)", (m, p) => p.Count("ahead") > 0) { Touch = "Swipe on to next week (to the left)" },
            new DemoStep("Set Direction to Left to right: the same plan, the other way round", (m, p) => p.Count("ltr") > 0)),
    ];

    private static Schedule Crew(DemoContext ctx, string[] names, string[] jobs)
    {
        var schedule = new Schedule(WorkCalendar.Standard(), ctx.Now);
        for (var i = 0; i < names.Length; i++)
        {
            var r = schedule.AddResource(names[i]);
            schedule.AddEvent(jobs[i % jobs.Length], r.Id, TimeSpan.FromHours(14 + i % 2 * 4), ctx.Now.AddDays(i % 2));
            schedule.AddEvent(jobs[(i + 2) % jobs.Length], r.Id, TimeSpan.FromHours(12), ctx.Now.AddDays(3 + i % 2));
        }

        schedule.ScheduleAll();
        return schedule;
    }

    // Six of the eleven on the buttons (a phone's width); the log lists every one shipped.
    private static readonly TimelineLocale[] Shown =
        [TimelineLocale.English, TimelineLocales.German, TimelineLocales.French, TimelineLocales.Spanish, TimelineLocales.ChineseSimplified, TimelineLocales.Japanese];

    private static DemoInstance Languages(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx, ["Kitchen", "Bar", "Floor"], ["Prep", "Stock take", "Deep clean", "Menu tasting"]);
        var chosen = new Signal<string>("English");

        // <snippet languages>
        TimelineLocales.RegisterAll();                                                            // de, fr, es, it, pt, nl, sv, zh-Hans, ja, ar
        var timeline = ctx.Model(schedule, new TimelineOptions                                    // snippet-hide
        {                                                                                          // snippet-hide
            OnEventHover = a => { if (a.Entered && chosen.Peek() != "English") probe.Mark("hover"); }, // snippet-hide
        });                                                                                        // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Locale = TimelineLocales.German });
        void Use(TimelineLocale locale) => timeline.SetLocale(locale);                            // live
        // </snippet>
        timeline.SetScale(6);                                                                     // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.LocaleRevision.Value; return timeline.Locale.NativeName + ": " + timeline.Locale.LongDay(ctx.Now) + ", " + timeline.Locale.Clock(ctx.Now) + "."; },
            Log = () =>
            {
                _ = timeline.LocaleRevision.Value;
                var l = timeline.Locale;
                return string.Join("\n", l.Name + " · " + l.NativeName, string.Join(" ", l.ShortDays), string.Join(" ", l.ShortMonths), TimelineLocale.Fill(l[TimelineText.HoursOfWork], "6"), TimelineLocale.Fill(l[TimelineText.Done], "40"),
                    "Shipped: " + string.Join(", ", TimelineLocales.All.Select(x => x.Name + " " + x.NativeName)));
            },
            Controls =
            [
                Kit.Choice("Language", Shown.Select(l => (l.NativeName, l.NativeName)).ToArray(), () => chosen.Value, v =>
                {
                    chosen.Value = v;
                    var locale = Shown.First(l => l.NativeName == v);
                    Use(locale);
                    if (locale.Name is "de" or "ja") probe.Mark(locale.Name);                     // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }

    private static DemoInstance FirstDayAndClock(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx, ["Surgery A", "Surgery B", "Ward"], ["Clinic", "Rounds", "Theatre list", "Handover"]);
        var first = new Signal<DayOfWeek>(DayOfWeek.Monday);
        var clock = new Signal<bool>(true);

        // <snippet first-day-and-clock>
        var timeline = ctx.Model(schedule, new TimelineOptions());                                // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions());
        void Apply() => timeline.SetLocale(TimelineLocale.English.Copy(
            firstDay: first.Peek(),                                                               // Sunday: weeks start on Sunday
            clock24: clock.Peek()));                                                              // false: 2:30 PM
        // </snippet>
        timeline.SetScale(6);                                                                     // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.LocaleRevision.Value; return "Weeks start on " + timeline.Locale.Days[(int)timeline.Locale.FirstDayOfWeek] + "; " + timeline.Locale.Clock(ctx.Now.AddHours(6.5)) + " is half past two."; },
            Controls =
            [
                Kit.Choice("Week starts", [("Monday", DayOfWeek.Monday), ("Sunday", DayOfWeek.Sunday), ("Saturday", DayOfWeek.Saturday)], () => first.Value, v =>
                {
                    first.Value = v;
                    Apply();
                    if (v == DayOfWeek.Sunday) probe.Mark("sunday");                              // snippet-hide
                }),
                Kit.Choice("Clock", [("24 hours", true), ("12 hours", false)], () => clock.Value, v =>
                {
                    clock.Value = v;
                    Apply();
                    if (!v) probe.Mark("12");                                                     // snippet-hide
                }),
            ],
        };
    }

    private static DemoInstance PluralForms(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx, ["Kitchen", "Bar", "Floor"], ["Prep", "Stock take", "Deep clean", "Menu tasting"]);
        var count = new Signal<int>(5);
        // <snippet plural-forms>
        var timeline = ctx.Model(schedule, new TimelineOptions());                                // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Locale = TimelineLocales.Arabic }); // or any
        string Said(TimelineLocale l, int n) =>                                                   // "2 rows · 2 days"
            TimelineLocale.Fill(l.Plural(n, l[TimelineText.Rows]), TimeText.Int(n))               // the form for n
            + " · " + TimelineLocale.Fill(l.Plural(n, l[TimelineText.DaysCount]), TimeText.Int(n));
        // A locale of your own: Plurals = PluralRule.OneFewMany (Polish, Czech, Russian ...) and its words with three forms,
        // "{0} wiersz|{0} wiersze|{0} wierszy", in the rule's order; Plural(5, word) is "5 wierszy".
        // </snippet>
        timeline.SetScale(6);                                                                     // snippet-hide
        void Marks()                                                                              // snippet-hide
        {                                                                                         // snippet-hide
            var (n, ar) = (count.Peek(), timeline.Locale.Plurals == PluralRule.Arabic);            // snippet-hide
            if (n == 1) probe.Mark("one");                                                        // snippet-hide
            if (ar && n == 2) probe.Mark("dual");                                                 // snippet-hide
            if (ar && n == 11) probe.Mark("many");                                                // snippet-hide
        }                                                                                         // snippet-hide

        TimelineLocale[] languages = [TimelineLocale.English, TimelineLocales.French, TimelineLocales.Arabic, TimelineLocales.Japanese];
        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.LocaleRevision.Value; return Said(timeline.Locale, count.Value); },
            Log = () =>
            {
                _ = timeline.LocaleRevision.Value;
                var l = timeline.Locale;
                return l.NativeName + " (" + l.Plurals + ")\n" + string.Join("\n", new[] { 0, 1, 2, 5, 11, 21, 101 }.Select(n => Said(l, n)));
            },
            Controls =
            [
                Kit.Choice("Language", languages.Select(l => (l.NativeName, l)).ToArray(), () => { _ = timeline.LocaleRevision.Value; return timeline.Locale; }, l =>
                {
                    timeline.SetLocale(l);
                    Marks();
                }),
                Kit.Choice("Count", new[] { 0, 1, 2, 5, 11, 21, 101 }.Select(n => (TimeText.Int(n), n)).ToArray(), () => count.Value, n =>
                {
                    count.Value = n;
                    Marks();
                }),
            ],
        };
    }

    private static DemoInstance RightToLeft(DemoContext ctx)
    {
        var probe = ctx.Probe;                                                                    // snippet-hide
        var schedule = Crew(ctx, ["الفريق أ", "الفريق ب", "المستودع"], ["تركيب", "فحص", "تسليم", "صيانة"]);
        var direction = new Signal<string>("rtl");

        // <snippet right-to-left>
        var timeline = ctx.Model(schedule, new TimelineOptions                                    // snippet-hide
        {                                                                                          // snippet-hide
            Locale = TimelineLocales.Arabic,                                                      // snippet-hide
            OnDragEnd = a => { if (a.Start > a.OldStart) probe.Mark("later"); },                  // snippet-hide
            OnVisibleRangeChanged = a => { if (a.Start > ctx.Now.AddDays(5)) probe.Mark("ahead"); }, // snippet-hide
        });                                                                                        // snippet-hide
        // snippet-show: var timeline = new TimelineModel(schedule, new TimelineOptions { Locale = TimelineLocales.Arabic }); // Direction = Rtl
        void SetDirection(TimelineDirection d) =>
            timeline.SetLocale(TimelineLocales.Arabic.Copy(direction: d));                         // live: the centre stays
        // </snippet>
        timeline.SetScale(6);                                                                     // snippet-hide

        return new DemoInstance(schedule, timeline)
        {
            Notes = () => { _ = timeline.LocaleRevision.Value; return timeline.IsRtl ? "Right to left: later is to the left." : "Left to right."; },
            Controls =
            [
                Kit.Choice("Direction", [("Right to left", "rtl"), ("Left to right", "ltr")], () => direction.Value, v =>
                {
                    direction.Value = v;
                    SetDirection(v == "rtl" ? TimelineDirection.Rtl : TimelineDirection.Ltr);
                    if (v == "ltr") probe.Mark("ltr");                                            // snippet-hide
                }),
                .. Kit.UndoRedo(timeline),
            ],
        };
    }
}
