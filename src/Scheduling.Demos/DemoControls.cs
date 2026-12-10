namespace Scheduling.Demos;

/// <summary>
/// A switch a demo offers, described without any UI library: the host renders each kind in its own style
/// (a button, a checkbox or a switch, a select or a segmented group, a text box, a slider, a link).
/// <c>Get</c> functions read signals: call them inside reactive lambdas.
/// </summary>
public abstract class DemoControl(string label)
{
    public string Label { get; } = label;

    /// <summary>A stable id from the label ("Read-only" is "read-only"), for element ids and tests.</summary>
    public string Key { get; } = Slug(label);

    /// <summary>A hint for a tooltip.</summary>
    public string? Title { get; init; }

    public override string ToString() => Label;

    internal static string Slug(string text)
    {
        var chars = new char[text.Length];
        var n = 0;
        var dash = false;
        foreach (var c in text)
        {
            // ASCII only: the Unicode tables would cost download size.
            var lower = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (dash && n > 0)
                {
                    chars[n++] = '-';
                }

                chars[n++] = lower;
                dash = false;
            }
            else
            {
                dash = true;
            }
        }

        return new string(chars, 0, n);
    }
}

/// <summary>On or off.</summary>
public sealed class DemoToggle(string label, Func<bool> get, Action<bool> set) : DemoControl(label)
{
    public Func<bool> Get { get; } = get;

    public Action<bool> Set { get; } = set;
}

/// <summary>One of a few options (render as a segmented group or a select).</summary>
public sealed class DemoChoice(string label, IReadOnlyList<string> options, Func<string> get, Action<string> set) : DemoControl(label)
{
    public IReadOnlyList<string> Options { get; } = options;

    public Func<string> Get { get; } = get;

    public Action<string> Set { get; } = set;
}

/// <summary>A button.</summary>
public sealed class DemoAction(string label, Action run) : DemoControl(label)
{
    public Action Run { get; } = run;

    /// <summary>Null: always enabled.</summary>
    public Func<bool>? Enabled { get; init; }
}

/// <summary>A text box; Enter calls <see cref="Submit"/>.</summary>
public sealed class DemoText(string label, Func<string> get, Action<string> set) : DemoControl(label)
{
    public Func<string> Get { get; } = get;

    public Action<string> Set { get; } = set;

    public Action? Submit { get; init; }

    public string? Placeholder { get; init; }

    /// <summary>0.7.0 part 2: more than 1 is a text area of this many lines (for pasting a file); Enter then makes a new line.</summary>
    public int Lines { get; init; } = 1;
}

/// <summary>
/// 0.7.0 part 2: a button that opens the browser's file picker; the host reads the file picked as text and hands it to
/// <see cref="Load"/> with its name.
/// </summary>
public sealed class DemoFile(string label, string accept, Action<string, string> load) : DemoControl(label)
{
    /// <summary>The picker's accept attribute (".ics,text/calendar").</summary>
    public string Accept { get; } = accept;

    /// <summary>Called with the file's name and its text.</summary>
    public Action<string, string> Load { get; } = load;
}

/// <summary>
/// 0.7.0 part 2: a button that saves a file the demo writes: the host asks <see cref="Make"/> for the name, the media type and
/// the text, and has the browser download it.
/// </summary>
public sealed class DemoDownload(string label, Func<DemoFileContent> make) : DemoControl(label)
{
    public Func<DemoFileContent> Make { get; } = make;
}

/// <summary>0.7.0 part 2: a file a demo hands its host to download.</summary>
public sealed class DemoFileContent(string fileName, string mediaType, string text)
{
    public string FileName { get; } = fileName;

    public string MediaType { get; } = mediaType;

    public string Text { get; } = text;
}

/// <summary>A slider over [<see cref="Min"/>, <see cref="Max"/>].</summary>
public sealed class DemoSlider(string label, double min, double max, double step, Func<double> get, Action<double> set) : DemoControl(label)
{
    public double Min { get; } = min;

    public double Max { get; } = max;

    public double Step { get; } = step;

    public Func<double> Get { get; } = get;

    public Action<double> Set { get; } = set;

    /// <summary>The value as the host should show it beside the slider.</summary>
    public Func<string>? Text { get; init; }
}

/// <summary>A link to somewhere else (absolute URL).</summary>
public sealed class DemoLink(string label, string href) : DemoControl(label)
{
    public string Href { get; } = href;
}

/// <summary>
/// 0.9.0: one line of a demo's result list (<see cref="DemoInstance.Results"/>): a text, a quieter detail, whether it is the
/// picked one, and what picking it does (select events, show a slot). The host draws the list with its own plain buttons.
/// </summary>
public sealed class DemoResult(string key, string text, string detail = "", Action? pick = null)
{
    public string Key { get; } = key;

    public string Text { get; } = text;

    public string Detail { get; } = detail;

    public Action? Pick { get; } = pick;

    /// <summary>Shown as picked (the host marks it).</summary>
    public bool Picked { get; init; }

    /// <summary>A tone for its mark: "" (plain), "warn" (a conflict, a late event) or "ok".</summary>
    public string Tone { get; init; } = "";

    public override string ToString() => Key;
}
