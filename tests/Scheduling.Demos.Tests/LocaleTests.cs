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
        foreach (var l in TimelineLocales.All)
        {
            Assert.Equal(7, l.Days.Length);
            Assert.Equal(7, l.ShortDays.Length);
            Assert.Equal(12, l.Months.Length);
            Assert.Equal(12, l.ShortMonths.Length);
            Assert.Equal(6, l.Drag.Length);
            Assert.Equal(2, l.AmPm.Length);
            Assert.All(new[] { l.Rows, l.WeekOf, l.Starts, l.Ends, l.HoursOfWork, l.Done, l.Repeats, l.OwnCalendar, l.Priority, l.Hours }, w => Assert.Contains("{0}", w));
            Assert.Contains("{1}", l.RowsOf);
            Assert.All(new[] { l.Resource, l.Now, l.Milestone, l.Deadline, l.MissedBy, l.NotMet, l.DragDone, l.WeekShort, l.QuarterShort }, w => Assert.False(string.IsNullOrWhiteSpace(w)));
        }

        Assert.Equal(TimelineDirection.Rtl, TimelineLocales.Arabic.Direction);
        Assert.All(TimelineLocales.All.Where(l => l.Name != "ar"), l => Assert.Equal(TimelineDirection.Ltr, l.Direction));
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
        var mine = new TimelineLocale { Name = "fr", NativeName = "Français (maison)", Now = "Tout de suite" };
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
}
