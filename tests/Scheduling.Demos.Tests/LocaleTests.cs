using Scheduling.Assistant;
using Scheduling.Calendar;
using Scheduling.MySchedule;
using Scheduling.Locales;
using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 3: TimelineLocale: the header and the card in a language, the week's first day, the clock, right to left.</summary>
public class LocaleTests
{
    // Monday 14 December 2026, 08:00.
    private static readonly DateTime Monday = new(2026, 12, 14, 8, 0, 0);

    private static TimelineModel Model(TimelineLocale? locale, double scale)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        var r = s.AddResource("Crew");
        s.AddEvent("Job", r.Id, TimeSpan.FromHours(6));
        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions { Locale = locale });
        m.SetScale(scale);
        m.OnScroll(0, 0, 3000, 400);
        return m;
    }

    [Fact]
    public void Every_shipped_locale_is_complete()
    {
        Assert.Equal(11, TimelineLocales.All.Count);
        Assert.Equal(["en", "de", "fr", "es", "it", "pt", "nl", "sv", "zh-Hans", "ja", "ar"], TimelineLocales.All.Select(l => l.Name));
        var count = Enum.GetValues<TimelineText>().Length;
        var english = TimelineLocale.English;
        Assert.Equal(count, english.Words.Length);
        // 0.8.0: the calendar's words follow the timeline's in every shipped language but English (whose calendar words
        // live in Scheduling.Calendar, so the timeline alone does not carry them).
        var calendar = Enum.GetValues<CalendarText>().Length;
        Assert.Equal(calendar, CalendarWords.English.Length);
        Assert.Equal(Enum.GetValues<AssistantText>().Length, AssistantWords.English.Length);
        Assert.Equal(count + calendar, AssistantWords.Offset);
        Assert.Equal(Enum.GetValues<MyText>().Length, MyWords.English.Length);
        Assert.Equal(MyWords.AssistantWordCount, AssistantWords.English.Length);
        Assert.Equal(count + calendar + AssistantWords.English.Length, MyWords.Offset);
        Assert.Equal(count, CalendarWords.Offset);
        foreach (var l in TimelineLocales.All)
        {
            Assert.Equal(7, l.Days.Length);
            Assert.Equal(7, l.ShortDays.Length);
            Assert.Equal(12, l.Months.Length);
            Assert.Equal(12, l.ShortMonths.Length);
            Assert.Equal(2, l.AmPm.Length);
            // 0.9.0: and the assistant's words after the calendar's.
            // 0.9.0: and My schedule's words after the assistant's.
            Assert.Equal(l.Name == "en" ? count : count + calendar + AssistantWords.English.Length + MyWords.English.Length, l.Words.Length);
            Assert.True(l.Name == "en" || MyWords.Complete(l), l.Name + " lacks My schedule words");
            foreach (var t in Enum.GetValues<MyText>())
            {
                var w = MyWords.Of(l, t);
                var en = MyWords.English[(int)t];
                Assert.False(string.IsNullOrWhiteSpace(w), l.Name + " " + t + " is empty");
                for (var i = 0; i < 4; i++)
                {
                    var p = "{" + i + "}";
                    Assert.True(en.Contains(p) == w.Contains(p), l.Name + " " + t + ": " + p + " in \"" + w + "\"");
                }
            }

            Assert.True(l.Name == "en" || AssistantWords.Complete(l), l.Name + " lacks assistant words");
            foreach (var t in Enum.GetValues<AssistantText>())
            {
                var w = AssistantWords.Of(l, t);
                var en = AssistantWords.English[(int)t];
                Assert.False(string.IsNullOrWhiteSpace(w), l.Name + " " + t + " is empty");
                for (var i = 0; i < 4; i++)
                {
                    var p = "{" + i + "}";
                    Assert.True(en.Contains(p) == w.Contains(p), l.Name + " " + t + ": " + p + " in \"" + w + "\"");
                }
            }

            Assert.True(l.Name == "en" || CalendarWords.Complete(l), l.Name + " lacks calendar words");
            foreach (var t in Enum.GetValues<CalendarText>())
            {
                var w = CalendarWords.Of(l, t);
                var en = CalendarWords.English[(int)t];
                Assert.False(string.IsNullOrWhiteSpace(w), l.Name + " " + t + " is empty");
                for (var i = 0; i < 4; i++)
                {
                    var p = "{" + i + "}";
                    Assert.True(en.Contains(p) == w.Contains(p), l.Name + " " + t + ": " + p + " in \"" + w + "\"");
                }
            }

            foreach (var t in Enum.GetValues<TimelineText>())
            {
                var w = l[t];
                Assert.False(string.IsNullOrWhiteSpace(w) && t is not TimelineText.FullStop, l.Name + " " + t + " is empty");
                // The same places to fill, no more and no fewer.
                for (var i = 0; i < 4; i++)
                {
                    var p = "{" + i + "}";
                    Assert.True(english[t].Contains(p) == w.Contains(p), l.Name + " " + t + ": " + p + " in \"" + w + "\"");
                }
            }
        }

        Assert.Equal(TimelineDirection.Rtl, TimelineLocales.Arabic.Direction);
        Assert.All(TimelineLocales.All.Where(l => l.Name != "ar"), l => Assert.Equal(TimelineDirection.Ltr, l.Direction));
    }

    [Fact]
    public void Counts_take_the_plural_form_of_each_language()
    {
        // 0.9.1: "1 event", "2 events": each language's rule (CLDR's for whole numbers) on 0, 1, 2, 5, 11, 21 and 101.
        long[] n = [0, 1, 2, 5, 11, 21, 101];
        string Events(TimelineLocale l, long k) => TimelineLocale.Fill(l.Plural(k, CalendarWords.Of(l, CalendarText.EventsCount)), k.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var expected = new Dictionary<string, string[]>
        {
            ["en"] = ["0 events", "1 event", "2 events", "5 events", "11 events", "21 events", "101 events"],
            ["de"] = ["0 Termine", "1 Termin", "2 Termine", "5 Termine", "11 Termine", "21 Termine", "101 Termine"],
            ["fr"] = ["0 événement", "1 événement", "2 événements", "5 événements", "11 événements", "21 événements", "101 événements"],
            ["es"] = ["0 eventos", "1 evento", "2 eventos", "5 eventos", "11 eventos", "21 eventos", "101 eventos"],
            ["it"] = ["0 eventi", "1 evento", "2 eventi", "5 eventi", "11 eventi", "21 eventi", "101 eventi"],
            ["pt"] = ["0 evento", "1 evento", "2 eventos", "5 eventos", "11 eventos", "21 eventos", "101 eventos"],
            ["nl"] = ["0 afspraken", "1 afspraak", "2 afspraken", "5 afspraken", "11 afspraken", "21 afspraken", "101 afspraken"],
            ["sv"] = ["0 händelser", "1 händelse", "2 händelser", "5 händelser", "11 händelser", "21 händelser", "101 händelser"],
            ["zh-Hans"] = ["0 个事件", "1 个事件", "2 个事件", "5 个事件", "11 个事件", "21 个事件", "101 个事件"],
            ["ja"] = ["0 件の予定", "1 件の予定", "2 件の予定", "5 件の予定", "11 件の予定", "21 件の予定", "101 件の予定"],
            ["ar"] = ["0 حدث", "حدث واحد", "حدثان", "5 أحداث", "11 حدثًا", "21 حدثًا", "101 حدث"],
        };
        foreach (var l in TimelineLocales.All)
        {
            Assert.Equal(expected[l.Name], n.Select(k => Events(l, k)));
        }

        // The rules themselves, form by form (Polish's for a host's own locale).
        Assert.Equal([1, 0, 1, 1, 1, 1, 1], n.Select(k => TimelineLocale.PluralForm(PluralRule.OneOther, k)));
        Assert.Equal([0, 0, 1, 1, 1, 1, 1], n.Select(k => TimelineLocale.PluralForm(PluralRule.OneUpToTwo, k)));
        Assert.Equal([0, 0, 0, 0, 0, 0, 0], n.Select(k => TimelineLocale.PluralForm(PluralRule.Single, k)));
        Assert.Equal([0, 1, 2, 3, 4, 4, 5], n.Select(k => TimelineLocale.PluralForm(PluralRule.Arabic, k)));
        Assert.Equal([2, 0, 1, 2, 2, 2, 2], n.Select(k => TimelineLocale.PluralForm(PluralRule.OneFewMany, k)));
        Assert.Equal(1, TimelineLocale.PluralForm(PluralRule.OneFewMany, 22));
        Assert.Equal(2, TimelineLocale.PluralForm(PluralRule.OneFewMany, 12));
        Assert.Equal(1, TimelineLocale.PluralForm(PluralRule.OneOther, 1.5));   // "1.5 days"
        Assert.Equal(3, TimelineLocale.PluralForm(PluralRule.Arabic, 103));

        // The timeline's own counts: the rows column header, a calendar's "+2 more", the assistant's sentences.
        var pl = new TimelineLocale { Name = "pl", Plurals = PluralRule.OneFewMany };
        Assert.Equal("{0} dzień", pl.Plural(1, "{0} dzień|{0} dni|{0} dni|{0} dnia"));
        Assert.Equal("{0} dnia", pl.Plural(1.5, "{0} dzień|{0} dni|{0} dni|{0} dnia"));
        Assert.Equal("one", TimelineLocale.English.Plural(1, "one"));                 // one form: itself
        Assert.Equal("b", TimelineLocales.Arabic.Plural(101, "a|b"));                 // a missing form: the last
        Assert.Equal("2 rows", TimelineLocale.Fill(TimelineLocale.English[TimelineText.Rows], "2")); // no number given: "other"
        var m = Model(null, 6);
        Assert.Equal("1 row", m.CountText);
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        s.AddResource("Ana");
        s.AddResource("Ben");
        s.ScheduleAll();
        Assert.Equal("2 rows", new TimelineModel(s, new TimelineOptions()).CountText);
        Assert.Equal("صفان", new TimelineModel(s, new TimelineOptions { Locale = TimelineLocales.Arabic }).CountText);
        Assert.Equal("2 Zeilen", new TimelineModel(s, new TimelineOptions { Locale = TimelineLocales.German }).CountText);
    }

    [Fact]
    public void Words_with_forms_have_the_forms_their_language_names()
    {
        int Forms(PluralRule r) => r switch { PluralRule.Single => 1, PluralRule.Arabic => 6, PluralRule.OneFewMany => 4, _ => 2 };
        foreach (var l in TimelineLocales.All)
        {
            var english = l.Name == "en" ? l.Words : TimelineLocale.English.Words.Concat(CalendarWords.English).Concat(AssistantWords.English).Concat(MyWords.English).ToArray();
            for (var i = 0; i < l.Words.Length; i++)
            {
                var forms = l.Words[i].Split('|');
                Assert.True(forms.Length == 1 || forms.Length == Forms(l.Plurals), l.Name + " word " + i + " has " + forms.Length + " forms: " + l.Words[i]);
                foreach (var f in forms)
                {
                    for (var k = 0; k < 4; k++)
                    {
                        var p = "{" + k + "}";
                        Assert.True(!f.Contains(p) || english[i].Contains(p), l.Name + " word " + i + ": " + p + " in “" + f + "”");
                    }
                }
            }
        }
    }

    // Words that may read the same as English: symbols, units, key names and words those languages share with English.
    private static readonly HashSet<string> SameAsEnglish =
    [
        "{0} h", "{0} min", "Q", "W", ".", "{0}", "{0} {1}", "{0}: {1}, {2}", "“{0}”", "“{0}”: {1}", "Histogram (H)", "Start", "Deadline", "Buffers", "buffers", "Planning",
    ];

    [Fact]
    public void No_english_is_left_in_the_other_languages()
    {
        // English words that only a forgotten translation would bring (key names such as Enter, Esc, Ctrl, Shift, Delete,
        // Alt and F2 stay as they are on the keyboard).
        HashSet<string> tell = ["the", "of", "and", "to", "it", "its", "with", "this", "from", "event", "events", "drag", "selected", "moved", "added", "deleted", "linked", "rows", "nothing", "cancel", "waits", "wait", "start", "finish", "work"];
        foreach (var l in TimelineLocales.All.Where(l => l.Name != "en"))
        {
            foreach (var t in Enum.GetValues<TimelineText>())
            {
                var w = l[t];
                var en = TimelineLocale.English[t];
                Assert.False(w == en && !SameAsEnglish.Contains(w), l.Name + " " + t + " is still English: " + w);
                foreach (var word in System.Text.RegularExpressions.Regex.Split(w.ToLowerInvariant(), @"[^\p{L}]+"))
                {
                    Assert.False(tell.Contains(word) && !(word == "of" && l.Name == "nl") && !(word == "start" && l.Name == "sv"), l.Name + " " + t + " has English (" + word + "): " + w);
                }
            }

            // 0.8.0: the calendar's words too.
            foreach (var t in Enum.GetValues<CalendarText>())
            {
                var w = CalendarWords.Of(l, t);
                var en = CalendarWords.English[(int)t];
                Assert.False(w == en && !SameAsEnglish.Contains(w) && !(l.Name == "nl" && w.StartsWith("Week", StringComparison.Ordinal)) && w != "Wk",
                    l.Name + " " + t + " is still English: " + w);
                foreach (var word in System.Text.RegularExpressions.Regex.Split(w.ToLowerInvariant(), @"[^\p{L}]+"))
                {
                    Assert.False(tell.Contains(word) && !(word == "of" && l.Name == "nl") && !(word == "start" && l.Name == "sv"), l.Name + " " + t + " has English (" + word + "): " + w);
                }
            }
        }
    }

    [Fact]
    public void No_english_is_left_in_the_assistant_words()
    {
        HashSet<string> tell = ["the", "of", "and", "to", "it", "its", "with", "this", "from", "event", "events", "moved", "added", "removed", "nothing", "free", "time", "conflicts", "waits", "work", "is", "no"];
        foreach (var l in TimelineLocales.All.Where(l => l.Name != "en"))
        {
            foreach (var t in Enum.GetValues<AssistantText>())
            {
                var w = AssistantWords.Of(l, t);
                Assert.False(w == AssistantWords.English[(int)t] && w != "Conflict: {0}", l.Name + " " + t + " is still English: " + w);
                foreach (var word in System.Text.RegularExpressions.Regex.Split(w.ToLowerInvariant(), @"[^\p{L}]+"))
                {
                    Assert.False(tell.Contains(word) && !(word == "of" && l.Name == "nl") && !(word == "is" && l.Name == "nl") && !(word == "no" && l.Name is "es" or "it" or "pt"),
                        l.Name + " " + t + " has English (" + word + "): " + w);
                }
            }
        }
    }

    [Fact]
    public void A_host_changes_one_word_and_the_messages_use_it()
    {
        var mine = TimelineLocales.German.With(TimelineText.Now, "Gerade jetzt");
        Assert.Equal("Gerade jetzt", mine[TimelineText.Now]);
        Assert.Equal("Jetzt", TimelineLocales.German[TimelineText.Now]);
        Assert.Equal(TimelineLocales.German[TimelineText.Milestone], mine[TimelineText.Milestone]);
        // A host's own locale with only some words: the rest are English.
        var partial = new TimelineLocale { Name = "x-short", Words = ["Quelle"] };
        Assert.Equal("Quelle", partial[TimelineText.Resource]);
        Assert.Equal("Now", partial[TimelineText.Now]);

        var m = Model(TimelineLocales.French, 6);
        Assert.True(m.Pin(0));
        Assert.StartsWith("« Job » fixé au ", m.LastAction.Peek(), StringComparison.Ordinal);
        Assert.Contains("événement modifié", m.LastAction.Peek(), StringComparison.Ordinal);
        m.SetLocale(TimelineLocales.Japanese);
        m.Undo();
        Assert.StartsWith("「", m.LastAction.Peek(), StringComparison.Ordinal);
        Assert.Equal("ここにマイルストーンを追加", m.Locale.ActionName(TouchActions.Milestone));
        Assert.Equal("終了→開始", TimelineLocales.Japanese[TimelineText.FinishToStart]);
        Assert.Equal("finish to start", TimelineModel.TypeName(DependencyType.FinishToStart));
    }

    [Fact]
    public void The_header_and_the_texts_are_in_the_language()
    {
        var m = Model(TimelineLocales.German, 6);
        var ticks = m.VisibleTicks();
        Assert.Contains(ticks, t => t.Major && t.Label.StartsWith("Woche ab ", StringComparison.Ordinal));
        Assert.Contains(ticks, t => !t.Major && t.Label == "Mo 14.");
        Assert.Equal("Mo 14. Dez 08:00", m.When(Monday));
        Assert.Equal("1 Zeile", m.CountText);

        m.SetLocale(TimelineLocales.Japanese);
        Assert.Contains(m.VisibleTicks(), t => !t.Major && t.Label == "14日(月)");
        Assert.Equal("月 12月14日 08:00", m.When(Monday));
    }

    [Fact]
    public void The_week_starts_on_the_locales_first_day_and_the_clock_has_twelve_hours()
    {
        var m = Model(TimelineLocale.English.Copy(firstDay: DayOfWeek.Sunday, clock24: false), 6);
        var week = m.VisibleTicks().First(t => t.Major && t.X > 0);
        Assert.Equal("Week of 20 Dec", week.Label); // Sunday 20 December
        Assert.Equal("Mon 14 Dec 2:30 PM", m.When(Monday.AddHours(6.5)));
        Assert.Equal("12 AM", m.Locale.Hour(Monday.Date));
        m.SetScale(40);
        Assert.Contains(m.VisibleTicks(), t => !t.Major && t.Label == "8 AM");
    }

    [Fact]
    public void A_host_registers_or_overrides_a_locale_and_SetLocale_keeps_the_middle()
    {
        TimelineLocales.RegisterAll();
        Assert.Same(TimelineLocales.French, TimelineLocale.Find("fr"));
        var mine = TimelineLocales.French.With(TimelineText.Now, "Tout de suite");
        TimelineLocale.Register(mine);
        Assert.Same(mine, TimelineLocale.Find("fr"));
        TimelineLocale.Register(TimelineLocales.French);

        var m = Model(null, 6);
        m.OnScroll(900, 0, 1200, 400);
        var centre = m.TimeAt(900 + (1200 - m.GridWidth.Peek()) / 2);
        m.SetLocale(TimelineLocales.Arabic);
        Assert.True(m.IsRtl);
        Assert.Equal(centre, m.TimeAt(900 + (1200 - m.GridWidth.Peek()) / 2));
        Assert.Contains("ص", m.When(Monday)); // 8 in the morning on a 12 hour clock
        m.SetLocale(TimelineLocale.English);
        Assert.False(m.IsRtl);
    }

    [Fact]
    public void No_english_is_left_in_the_my_schedule_words()
    {
        HashSet<string> tell = ["the", "of", "and", "to", "with", "since", "you", "looked", "nothing", "free", "time", "off", "day", "next", "week", "month", "ask", "swap", "seen", "new", "moved", "starts", "ends", "done", "save", "cancel", "close", "send", "reason", "progress", "from", "now", "ended", "today", "not", "allowed", "waiting", "for", "an", "answer"];
        HashSet<string> same = ["Agenda", "{0}: {1}", "Note"];
        foreach (var l in TimelineLocales.All.Where(l => l.Name != "en"))
        {
            Assert.True(MyWords.Complete(l), l.Name + " lacks My schedule words");
            foreach (var t in Enum.GetValues<MyText>())
            {
                var w = MyWords.Of(l, t);
                Assert.False(w == MyWords.English[(int)t] && !same.Contains(w), l.Name + " " + t + " is still English: " + w);
                foreach (var word in System.Text.RegularExpressions.Regex.Split(w.ToLowerInvariant(), @"[^\p{L}]+"))
                {
                    Assert.False(tell.Contains(word) && !(word == "no" && l.Name is "es" or "it" or "pt") && !(word == "an" && l.Name == "de") && !(word == "for" && l.Name == "sv") && !(word is "to" or "week" && l.Name == "nl"),
                        l.Name + " " + t + " has English (" + word + "): " + w);
                }
            }
        }
    }
}
