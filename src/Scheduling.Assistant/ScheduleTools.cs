using Scheduling.Calendar;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>0.9.0: what <see cref="ScheduleTools"/> may do and how big its answers may be.</summary>
public sealed class ScheduleToolsOptions
{
    /// <summary>
    /// accept_proposal does not apply a proposal itself but answers "waiting for the person" and raises
    /// <see cref="OnAcceptRequested"/>, so a person approves every edit (default true).
    /// </summary>
    public bool RequireHumanAccept { get; init; } = true;

    /// <summary>A model asked to accept a proposal (with <see cref="RequireHumanAccept"/>): show it and let the person decide.</summary>
    public Action<ProposalArgs>? OnAcceptRequested { get; init; }

    /// <summary>The most items a list in an answer holds (the rest by paging: <c>offset</c>, <c>next_offset</c>). Default 20.</summary>
    public int MaxItems { get; init; } = 20;

    /// <summary>The most characters an answer has (items are dropped from its list until it fits, <c>truncated</c> set). Default 8,000.</summary>
    public int MaxChars { get; init; } = 8000;

    /// <summary>A calendar that go_to_date and select_events move as well as the timeline (or instead, when the assistant has none).</summary>
    public CalendarModel? Calendar { get; init; }

    /// <summary>The host's own select (when there is no timeline, or to do more): the ids select_events was given.</summary>
    public Action<IReadOnlyList<int>>? OnSelect { get; init; }

    /// <summary>The host's own go to a date.</summary>
    public Action<DateTime>? OnGoToDate { get; init; }
}

/// <summary>
/// 0.9.0: the assistant as tools for a model: <see cref="Describe"/> gives each tool's name, a plain description and the JSON
/// Schema of its input (plain JSON Schema: an object of typed properties, which the common model APIs take for tool use);
/// <see cref="Invoke"/> checks the input against that schema, runs it and answers compact JSON (ids, names, ISO times in the
/// display zone, the summary), with paging and a size limit so an answer fits a model's context. An unknown tool or bad
/// input is answered with <c>{"error": {"code", "message", "field"}}</c>; it never throws. Nothing is edited except through
/// accept_proposal, which with <see cref="ScheduleToolsOptions.RequireHumanAccept"/> (the default) waits for the person.
/// No model is called here: a host passes <see cref="DescribeJson"/> to its model and each call back to <see cref="Invoke"/>.
/// </summary>
public sealed partial class ScheduleTools
{
    private readonly ScheduleAssistant _a;
    private readonly ScheduleToolsOptions _o;
    private readonly List<Tool> _tools;

    public ScheduleTools(ScheduleAssistant assistant, ScheduleToolsOptions? options = null)
    {
        _a = assistant ?? throw new ArgumentNullException(nameof(assistant));
        _o = options ?? new ScheduleToolsOptions();
        _tools = Tools();
    }

    public ScheduleAssistant Assistant => _a;

    public ScheduleToolsOptions Options => _o;

    /// <summary>The typed answer of the last <see cref="Invoke"/> that ran a query or a proposal (null after an error): its ids, for a host to select or list.</summary>
    public AssistantResult? LastResult { get; private set; }

    /// <summary>Every tool, in a stable order.</summary>
    public IReadOnlyList<ToolDefinition> Describe() => _tools.Select(t => t.Definition).ToArray();

    /// <summary>Every tool as a JSON array of <c>{"name", "description", "input_schema"}</c>, for a host to hand to its model (renaming the keys its API wants).</summary>
    public string DescribeJson()
    {
        var w = new JsonWriter();
        w.WriteStartArray();
        foreach (var t in _tools)
        {
            w.WriteStartObject();
            new ToolSpecDto { Name = t.Name, Description = t.Definition.Description, InputSchema = t.Definition.InputSchema }.Write(w);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        return w.ToString();
    }

    /// <summary>Runs a tool with its input (a JSON object; empty or null: no arguments) and answers JSON. Never throws.</summary>
    public string Invoke(string name, string? jsonArguments)
    {
        if (Prepare(name, jsonArguments, out var tool, out var root) is { } error)
        {
            return error;
        }

        try
        {
            return tool!.Run(new Args(this, root));
        }
        catch (ToolError e)
        {
            return Error(e.Code, e.Message, e.Field);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {
            return Error("failed", e.Message, null);
        }
    }

    /// <summary>
    /// 0.9.1: <see cref="Invoke"/> without holding up the page: propose_level, propose_resolve and propose_fit are worked out a
    /// slice a frame (<see cref="ScheduleAssistant.ProposeLevelAsync"/>); the other tools answer at once. The same answers as
    /// <see cref="Invoke"/>. Never throws: a cancelled call answers <c>{"error":{"code":"cancelled",…}}</c>.
    /// </summary>
    public async Task<string> InvokeAsync(string name, string? jsonArguments, CancellationToken cancel = default)
    {
        if (Prepare(name, jsonArguments, out var tool, out var root) is { } error)
        {
            return error;
        }

        if (tool!.RunAsync is null)
        {
            return Invoke(name, jsonArguments);
        }

        try
        {
            cancel.ThrowIfCancellationRequested();
            return await tool.RunAsync(new Args(this, root), cancel);
        }
        catch (ToolError e)
        {
            return Error(e.Code, e.Message, e.Field);
        }
        catch (OperationCanceledException)
        {
            return Error("cancelled", "The call was cancelled before it finished; nothing has changed.", null);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {
            return Error("failed", e.Message, null);
        }
    }

    // The tool and its input, or the error to answer.
    private string? Prepare(string name, string? jsonArguments, out Tool? tool, out JsonElement root)
    {
        LastResult = null;
        root = null!;
        tool = _tools.FirstOrDefault(t => t.Name == name);
        if (tool is null)
        {
            return Error("unknown_tool", "There is no tool named “" + name + "”.", null, _tools.Select(t => t.Name).ToArray());
        }

        try
        {
            root = JsonElement.Parse(string.IsNullOrWhiteSpace(jsonArguments) ? "{}" : jsonArguments!);
        }
        catch (JsonException ex)
        {
            return Error("bad_json", "The input is not JSON: " + ex.Message, null);
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return Error("bad_input", "The input must be a JSON object.", null);
        }

        return Validate(tool, root) is { } bad ? Error("bad_input", bad.Message, bad.Field) : null;
    }

    internal static string Error(string code, string message, string? field, string[]? tools = null) =>
        JsonWriter.Of(new ErrorDto { Error = new ErrorBody { Code = code, Message = message, Field = field, Tools = tools } });

    // ---- the tools and their schemas -----------------------------------------------------------------------------------------

    internal enum P
    {
        Text,
        Int,
        Number,
        Bool,
        Date,
        Strings,
        Ints,
    }

    internal sealed class Param(string name, P type, string description, bool required = false, string[]? choices = null, double? min = null, double? max = null)
    {
        public string Name { get; } = name;

        public P Type { get; } = type;

        public string Description { get; } = description;

        public bool Required { get; } = required;

        public string[]? Choices { get; } = choices;

        public double? Min { get; } = min;

        public double? Max { get; } = max;
    }

    internal sealed class Tool
    {
        public Tool(string name, string description, Param[] ps, string sample, Func<Args, string> run)
        {
            Name = name;
            Params = ps;
            Run = run;
            Definition = new ToolDefinition(name, description, Schema(ps), sample);
        }

        public string Name { get; }

        public Param[] Params { get; }

        public Func<Args, string> Run { get; }

        // 0.9.1: the asynchronous form, for a tool whose work can take more than a frame (InvokeAsync).
        public Func<Args, CancellationToken, Task<string>>? RunAsync { get; init; }

        public ToolDefinition Definition { get; }
    }

    private static string Schema(Param[] ps)
    {
        var w = new JsonWriter();
        {
            w.WriteStartObject();
            w.WriteString("type", "object");
            w.WriteStartObject("properties");
            foreach (var p in ps)
            {
                w.WriteStartObject(p.Name);
                switch (p.Type)
                {
                    case P.Strings:
                    case P.Ints:
                        w.WriteString("type", "array");
                        w.WriteStartObject("items");
                        w.WriteString("type", p.Type == P.Ints ? "integer" : "string");
                        if (p.Choices is { } items)
                        {
                            w.WriteStartArray("enum");
                            foreach (var c in items)
                            {
                                w.WriteStringValue(c);
                            }

                            w.WriteEndArray();
                        }

                        w.WriteEndObject();
                        break;
                    default:
                        w.WriteString("type", p.Type switch { P.Int => "integer", P.Number => "number", P.Bool => "boolean", _ => "string" });
                        if (p.Choices is { } choices)
                        {
                            w.WriteStartArray("enum");
                            foreach (var c in choices)
                            {
                                w.WriteStringValue(c);
                            }

                            w.WriteEndArray();
                        }

                        break;
                }

                if (p.Min is double min)
                {
                    w.WriteNumber("minimum", min);
                }

                if (p.Max is double max)
                {
                    w.WriteNumber("maximum", max);
                }

                w.WriteString("description", p.Description);
                w.WriteEndObject();
            }

            w.WriteEndObject();
            var required = ps.Where(p => p.Required).ToArray();
            if (required.Length > 0)
            {
                w.WriteStartArray("required");
                foreach (var p in required)
                {
                    w.WriteStringValue(p.Name);
                }

                w.WriteEndArray();
            }

            w.WriteBoolean("additionalProperties", false);
            w.WriteEndObject();
        }

        return w.ToString();
    }

    // The input against the tool's own parameters: no unknown property, each of its type (and enum, and range), the required ones there.
    private static (string Message, string? Field)? Validate(Tool tool, JsonElement input)
    {
        foreach (var prop in input.EnumerateObject())
        {
            var p = tool.Params.FirstOrDefault(x => x.Name == prop.Name);
            if (p is null)
            {
                return ("Unknown property “" + prop.Name + "”. Known: " + string.Join(", ", tool.Params.Select(x => x.Name)) + ".", prop.Name);
            }

            var v = prop.Value;
            var ok = p.Type switch
            {
                P.Text or P.Date => v.ValueKind == JsonValueKind.String,
                P.Int => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out _),
                P.Number => v.ValueKind == JsonValueKind.Number,
                P.Bool => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
                P.Strings => v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String),
                _ => v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)),
            };
            if (!ok)
            {
                var want = p.Type switch
                {
                    P.Text => "a string", P.Date => "a date as a string (2026-12-14 or 2026-12-14T10:00)", P.Int => "a whole number", P.Number => "a number",
                    P.Bool => "true or false", P.Strings => "an array of strings", _ => "an array of whole numbers",
                };
                return ("“" + p.Name + "” must be " + want + ".", p.Name);
            }

            if (p.Choices is { } choices)
            {
                var values = v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString()!).ToArray() : new[] { v.GetString()! };
                foreach (var s in values)
                {
                    if (!choices.Contains(s))
                    {
                        return ("“" + p.Name + "” must be one of " + string.Join(", ", choices) + ", not “" + s + "”.", p.Name);
                    }
                }
            }

            if (p.Type is P.Int or P.Number && (p.Min is double min && v.GetDouble() < min || p.Max is double max && v.GetDouble() > max))
            {
                return ("“" + p.Name + "” must be between " + TimeText.Num(p.Min ?? double.MinValue) + " and " + TimeText.Num(p.Max ?? double.MaxValue) + ".", p.Name);
            }

            if (p.Type == P.Date && !TryDate(v.GetString()!, out _))
            {
                return ("“" + p.Name + "” is not a date: use 2026-12-14 or 2026-12-14T10:00.", p.Name);
            }
        }

        foreach (var p in tool.Params)
        {
            if (p.Required && !input.TryGetProperty(p.Name, out _))
            {
                return ("“" + p.Name + "” is required.", p.Name);
            }
        }

        return null;
    }

    /// <summary>yyyy-MM-dd, yyyy-MM-ddTHH:mm or yyyy-MM-ddTHH:mm:ss (a trailing Z or offset is not taken: times are in the display zone).</summary>
    internal static bool TryDate(string s, out DateTime t)
    {
        t = default;
        s = s.Trim();
        if (s.Length < 10 || s[4] != '-' || s[7] != '-')
        {
            return false;
        }

        if (!TimeText.TryInt(s.AsSpan(0, 4), out var y) || !TimeText.TryInt(s.AsSpan(5, 2), out var mo) || !TimeText.TryInt(s.AsSpan(8, 2), out var d)
            || y < 1 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo))
        {
            return false;
        }

        int h = 0, mi = 0, se = 0;
        if (s.Length > 10)
        {
            if ((s[10] != 'T' && s[10] != ' ') || s.Length < 16 || s[13] != ':' || !TimeText.TryInt(s.AsSpan(11, 2), out h) || !TimeText.TryInt(s.AsSpan(14, 2), out mi)
                || h > 23 || mi > 59)
            {
                return false;
            }

            if (s.Length > 16 && (s.Length != 19 || s[16] != ':' || !TimeText.TryInt(s.AsSpan(17, 2), out se) || se > 59))
            {
                return false;
            }
        }

        t = new DateTime(y, mo, d, h, mi, se);
        return true;
    }

    /// <summary>A failure a tool answers with (not found, refused): turned into the error object.</summary>
    internal sealed class ToolError(string code, string message, string? field = null) : Exception(message)
    {
        public string Code { get; } = code;

        public string? Field { get; } = field;
    }
}
