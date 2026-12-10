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
        var hint = LastAction.Peek() == T(TimelineText.MouseHint);
        _locale = locale ?? TimelineLocale.English;
        if (hint)
        {
            LastAction.Value = T(TimelineText.MouseHint);
        }

        // The rows' titles and labels are made again in the new words.
        _rowsBuiltFor = -2;
        _localeVersion.Value = _localeVersion.Peek() + 1;
        ZoneChanged();
    }

    /// <summary>A word of the locale.</summary>
    internal string T(TimelineText text) => Locale[text];

    /// <summary>A word of the locale with {0} to {3} filled in.</summary>
    internal string F(TimelineText text, string a, string b = "", string c = "", string d = "") => TimelineLocale.Fill(Locale[text], a, b, c, d);

    /// <summary>0.9.1: <see cref="F"/> of a word with plural forms, in the form for <paramref name="count"/>.</summary>
    internal string P(TimelineText text, double count, string a, string b = "")
    {
        var l = Locale;
        return TimelineLocale.Fill(l[text], l.FormOf(count), a, b);
    }

    /// <summary>A word of the locale, read again after <see cref="SetLocale"/> (for the view's lambdas).</summary>
    internal string Word(TimelineText text) => _localeVersion.Value >= 0 ? Locale[text] : "";

    /// <summary>
    /// For timeline.mjs and the CSS, one attribute: the display zone (an IANA id the browser knows, or ""), the header's
    /// height, "rtl" or "ltr", the language, "24" or "12", and the drag pill's words.
    /// </summary>
    internal string LocAttr
    {
        get
        {
            _ = _localeVersion.Value;
            _ = _zoneVersion.Value;
            var z = DisplayZone?.Id ?? "";
            return string.Concat(
                z == "UTC" || z.IndexOf('/') > 0 ? z : "", "|", TimeText.Int(HeadHeight), "|", Locale.Direction == TimelineDirection.Rtl ? "rtl" : "ltr", "|",
                Locale.Name, "|", Locale.Clock24 ? "24" : "12", JsWords());
        }
    }

    // The words timeline.mjs draws itself (the drag pill, the link handles and guide, the rename box, the minimap), in order.
    private string JsWords()
    {
        var sb = new System.Text.StringBuilder();
        for (var t = TimelineText.DragNotBefore; t <= TimelineText.MinimapLabel; t++)
        {
            sb.Append('|').Append(Locale[t]);
        }

        // export.mjs: the picture's alternative text.
        return sb.Append('|').Append(Locale[TimelineText.ChartPicture]).Append('|').Append(Locale[TimelineText.ChartPicturePart])
            .Append('|').Append(Locale[TimelineText.PageOf]).ToString();
    }
}
