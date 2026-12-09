using NetWasm.UI.Reactive;

namespace Scheduling.Timeline;

// 0.7.0 part 3: the timeline's language, week, clock and direction (TimelineLocale).
public sealed partial class TimelineModel
{
    private TimelineLocale? _locale;
    private readonly Signal<int> _localeVersion = new(0);

    /// <summary>The locale now: <see cref="TimelineOptions.Locale"/>, or what <see cref="SetLocale"/> set; English by default.</summary>
    public TimelineLocale Locale => _locale ??= Options.Locale ?? TimelineLocale.English;

    /// <summary>Goes up with each <see cref="SetLocale"/> (what reads the locale's words reads this).</summary>
    public Signal<int> LocaleRevision => _localeVersion;

    /// <summary>Right to left now (the viewport is mirrored).</summary>
    public bool IsRtl => _localeVersion.Value >= 0 && Locale.Direction == TimelineDirection.Rtl;

    /// <summary>
    /// Changes the language, the week's first day, the clock and the direction while the timeline runs: the header, the
    /// cards and the flags are drawn again in it, and the time in the middle of the screen stays where it is.
    /// </summary>
    public void SetLocale(TimelineLocale locale)
    {
        _locale = locale ?? TimelineLocale.English;
        _localeVersion.Value = _localeVersion.Peek() + 1;
        ZoneChanged();
    }

    /// <summary>The drag pill's words and the locale for the browser's own date text (timeline.mjs), as one attribute.</summary>
    internal string DragWords => _localeVersion.Value >= 0
        ? Locale.Name + "|" + (Locale.Clock24 ? "24" : "12") + "|" + string.Join("|", Locale.Drag)
        : "";
}
