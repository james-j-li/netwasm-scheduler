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
