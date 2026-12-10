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
        Assert.Equal("1 Zeilen", m.CountText);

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
