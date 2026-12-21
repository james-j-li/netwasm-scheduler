using Scheduling.Timeline;

namespace Scheduling.Demos.Tests;

/// <summary>
/// 0.9.3: TimelineOptions.InitialViewport. A timeline's first render has rows, header ticks and bars without a report from
/// timeline.mjs (a prerender, a server render), the same as the report of that size would give; the first real report
/// replaces it; without the option nothing changes.
/// </summary>
public class InitialViewportTests
{
    private static readonly DateTime Monday = new(2027, 3, 15, 8, 0, 0);
    private static readonly DateTime Now = new(2027, 3, 16, 10, 0, 0);

    private static TimelineModel Model(TimelineViewport? first) =>
        new(DemoProject.Create(40, 6, start: Monday), new TimelineOptions { InitialViewport = first, Now = () => Now });

    private static List<Bar> Bars(TimelineModel m)
    {
        var bars = new List<Bar>();
        foreach (var row in m.VisibleRows())
        {
            bars.AddRange(m.BarsIn(row));
        }

        return bars;
    }

    private static string Shape(TimelineModel m) =>
        string.Join("|", m.VisibleRows().Select(r => r.Key)) + "#" + string.Join("|", Bars(m).Select(b => $"{b.Key}:{b.X:0.###}:{b.Y}:{b.Width:0.###}:{b.Classes}"))
        // (Today's mark aside: it waits for the measure, see below.)
        + "#" + string.Join("|", m.VisibleTicks().Select(t => $"{t.Key.Replace("|today", "", StringComparison.Ordinal)}:{t.X:0.###}"));

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(1920, 1080)]
    [InlineData(360, 740)]
    public void The_first_render_has_rows_ticks_and_bars_as_a_report_of_that_size_would_give(double width, double height)
    {
        var first = Model(new TimelineViewport(width, height));
        Assert.True(first.ShowsInitialViewport);
        Assert.NotEmpty(first.VisibleRows());
        Assert.NotEmpty(Bars(first));
        Assert.NotEmpty(first.VisibleTicks());

        var reported = Model(null);
        reported.OnScroll(0, 0, width, height);
        Assert.Equal(reported.Rendered.Peek(), first.Rendered.Peek());
        Assert.Equal(Shape(reported), Shape(first));
        Assert.Equal(reported.Compact.Peek(), first.Compact.Peek());
        Assert.Equal(reported.GridWidth.Peek(), first.GridWidth.Peek());
        Assert.Equal(width < 640, first.Compact.Peek());
    }

    [Fact]
    public void Without_it_nothing_is_rendered_before_the_first_report_as_before()
    {
        var m = Model(null);
        Assert.False(m.ShowsInitialViewport);
        Assert.Equal(default, m.Rendered.Peek());
        Assert.Empty(m.VisibleRows());
        Assert.NotNull(m.NowX); // the now line does not wait for anything
        Assert.NotNull(m.TodayColumn);
    }

    [Fact]
    public void The_first_report_of_the_same_size_keeps_every_bar_and_brings_the_now_line()
    {
        var m = Model(new TimelineViewport(1280, 800));
        var window = m.Rendered.Peek();
        var before = Bars(m);
        // Nothing on the clock is drawn yet: a prerender's now is when it was made.
        Assert.Null(m.NowX);
        Assert.Null(m.TodayColumn);
        Assert.DoesNotContain(m.VisibleTicks(), t => t.Today);

        m.OnScrollMessage("0,0,1280,800,1280,800");

        Assert.False(m.ShowsInitialViewport);
        Assert.Equal(window, m.Rendered.Peek());
        var after = Bars(m);
        Assert.Equal(before.Count, after.Count);
        for (var i = 0; i < before.Count; i++)
        {
            Assert.Same(before[i], after[i]); // the same instances: the view keeps the server's elements
        }

        Assert.NotNull(m.NowX);
        Assert.NotNull(m.TodayColumn);
        Assert.Contains(m.VisibleTicks(), t => t.Today);
    }

    [Fact]
    public void A_smaller_screen_reported_first_renders_its_own_window()
    {
        var m = Model(new TimelineViewport(1280, 800));
        m.OnScroll(0, 0, 360, 740);
        var phone = Model(null);
        phone.OnScroll(0, 0, 360, 740);
        Assert.Equal(Shape(phone), Shape(m));
        Assert.True(m.Compact.Peek());
    }

    [Fact]
    public void A_go_to_right_after_mount_aims_with_the_initial_size()
    {
        var m = Model(new TimelineViewport(1280, 800));
        var measured = Model(null);
        measured.OnScroll(0, 0, 1280, 800);
        var day = Monday.AddDays(9);

        measured.GoTo(day);
        var aim = TimelineJs.LastScrollTo;
        m.GoTo(day);
        Assert.Equal(aim, TimelineJs.LastScrollTo);
        Assert.True(aim > 0);
    }

    [Fact]
    public void At_weeks_zoom_the_first_render_has_rows_and_ticks_and_the_bars_for_the_canvas()
    {
        var m = Model(new TimelineViewport(1280, 800));
        m.SetScale(2); // a host's zoom before the page measures: still the initial size
        Assert.True(m.ShowsInitialViewport);
        Assert.True(m.OverviewMode);
        Assert.NotEmpty(m.VisibleRows());
        Assert.NotEmpty(m.VisibleTicks());
        Assert.Empty(Bars(m)); // drawn on the canvas, once the page runs timeline.mjs
        Assert.NotEmpty(m.OverviewRects());
    }
    // ---- 0.10.0: opened on a time (TimelineViewport.Start, Today) ----

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(360, 740)]
    public void Opened_on_a_time_the_first_render_is_the_window_a_report_there_would_give(double width, double height)
    {
        var day = Monday.AddDays(20);
        var m = Model(new TimelineViewport(width, height) { Start = day });
        Assert.True(m.ShowsInitialViewport);
        Assert.NotNull(m.OpeningStyle);
        Assert.Contains("--tl-open:" + TimeText.Num(m.X(day), 2) + "px", m.OpeningStyle, StringComparison.Ordinal);

        // A report scrolled to where GoTo puts that day gives the same rows, bars and ticks.
        var measured = Model(null);
        measured.OnScroll(0, 0, width, height);
        measured.GoTo(day);
        var left = TimelineJs.LastScrollTo;
        Assert.True(left > 0);
        measured.OnScroll(left, 0, width, height);
        Assert.Equal(measured.Rendered.Peek(), m.Rendered.Peek());
        Assert.Equal(Shape(measured), Shape(m));
        Assert.Contains(Bars(m), b => b.X <= m.X(day) + 200 && b.X + b.Width >= m.X(day) - 200);
    }

    [Fact]
    public void The_host_go_to_after_mount_is_a_no_op_once_the_page_has_scrolled_there()
    {
        var day = Monday.AddDays(20);
        var m = Model(new TimelineViewport(1280, 800) { Start = day });
        var measured = Model(null);
        measured.OnScroll(0, 0, 1280, 800);
        measured.GoTo(day);
        var left = TimelineJs.LastScrollTo;

        // timeline.mjs turned the offset into this scroll position and reported it.
        m.OnScroll(left, 0, 1280, 800);
        Assert.Null(m.OpeningStyle);
        var before = TimelineJs.ScrollTos;
        m.GoTo(day);
        Assert.Equal(before, TimelineJs.ScrollTos);

        // Somewhere else, it scrolls as ever.
        m.GoTo(day.AddDays(7));
        Assert.Equal(before + 1, TimelineJs.ScrollTos);

        // Once the view has moved, a GoTo back to the opening time scrolls too.
        m.OnScroll(left + 300, 0, 1280, 800);
        m.GoTo(day);
        Assert.Equal(before + 2, TimelineJs.ScrollTos);
    }

    [Fact]
    public void On_a_phone_the_go_to_after_mount_is_a_no_op_though_the_stylesheet_grid_aimed_a_few_pixels_off()
    {
        var day = Monday.AddDays(20);
        var m = Model(new TimelineViewport(1280, 800) { Start = day });
        var measured = Model(null);
        measured.OnScroll(0, 0, 360, 740);
        measured.GoTo(day);
        // The stylesheet's grid (34vw) is not the measured compact grid: timeline.mjs scrolled a few pixels from GoTo's aim.
        var left = TimelineJs.LastScrollTo + 4;
        m.OnScroll(left, 0, 360, 740);
        var before = TimelineJs.ScrollTos;
        m.GoTo(day);
        Assert.Equal(before, TimelineJs.ScrollTos);
    }

    [Fact]
    public void Opened_on_today_go_to_today_does_nothing_until_the_view_moves()
    {
        var m = Model(new TimelineViewport(1280, 800) { Today = true });
        Assert.NotNull(m.OpeningStyle);
        Assert.Contains("--tl-open:" + TimeText.Num(m.X(Now), 2) + "px", m.OpeningStyle, StringComparison.Ordinal);
        var measured = Model(null);
        measured.OnScroll(0, 0, 1280, 800);
        measured.GoToToday();
        var left = TimelineJs.LastScrollTo;

        m.OnScroll(left, 0, 1280, 800);
        var before = TimelineJs.ScrollTos;
        m.GoToToday();
        Assert.Equal(before, TimelineJs.ScrollTos);
        Assert.NotEqual("", m.LastAction.Peek()); // still says where it is

        m.OnScroll(left + 500, 0, 1280, 800);
        m.GoToToday();
        Assert.Equal(before + 1, TimelineJs.ScrollTos);
    }

    // 0.10.1: a host that zooms in its setup (SetScale before the view mounts) opens on the same time at that scale: the
    // offset the stylesheet draws (--tl-open) and the window rendered around it are both the new scale's. In 0.10.0 the
    // offset stayed the first scale's while the window was zoomed about the box's middle, so the HTML showed another day.
    [Theory]
    [InlineData(1280, 800, 24)]
    [InlineData(360, 740, 24)]
    [InlineData(1280, 800, 1.5)]
    public void A_zoom_before_the_page_measures_opens_on_the_same_time_at_that_scale(double width, double height, double scale)
    {
        var day = Monday.AddDays(20);
        var m = Model(new TimelineViewport(width, height) { Start = day });
        m.SetScale(scale);
        Assert.True(m.ShowsInitialViewport);
        Assert.Equal(scale, m.PxPerHour);
        Assert.NotNull(m.OpeningStyle);
        Assert.Contains("--tl-open:" + TimeText.Num(m.X(day), 2) + "px;", m.OpeningStyle, StringComparison.Ordinal);
        Assert.Contains("--tl-open-end:" + TimeText.Num(m.Width, 2), m.OpeningStyle, StringComparison.Ordinal);

        // The same window as a page measured at that scale and scrolled to the day.
        var measured = Model(null);
        measured.OnScroll(0, 0, width, height);
        measured.SetScale(scale);
        measured.GoTo(day);
        var left = TimelineJs.LastScrollTo;
        measured.OnScroll(left, 0, width, height);
        Assert.Equal(measured.Rendered.Peek(), m.Rendered.Peek());
        Assert.Equal(Shape(measured), Shape(m));

        // timeline.mjs turns that offset into the scroll position: the host's GoTo to the day is then a no-op.
        m.OnScroll(left, 0, width, height);
        var before = TimelineJs.ScrollTos;
        m.GoTo(day);
        Assert.Equal(before, TimelineJs.ScrollTos);
    }

    [Fact]
    public void Without_a_time_nothing_is_offset_as_before()
    {
        var m = Model(new TimelineViewport(1280, 800));
        Assert.Null(m.OpeningStyle);
        Assert.Equal(0, m.Rendered.Peek().X0);
        var start = Model(new TimelineViewport(1280, 800) { Start = Monday.AddHours(-30) });
        Assert.Equal(m.Rendered.Peek(), start.Rendered.Peek()); // before the axis's start: clamped to 0
    }
}
