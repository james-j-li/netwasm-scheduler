using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

// 0.9.0: a small JSON reader and writer of the assistant's own, shaped like System.Text.Json's (JsonElement, a writer with
// WriteString and WriteStartObject) so the tool code reads the same. System.Text.Json measured +1.8 MB in the gallery's
// WebAssembly download; this is a few KB. Names and text are written as they are (not \u escapes, which a model reads as
// more tokens); only quotes, backslashes and control characters are escaped.

internal enum JsonValueKind
{
    Undefined,
    Object,
    Array,
    String,
    Number,
    True,
    False,
    Null,
}

internal sealed class JsonException(string message) : Exception(message);

internal readonly struct JsonProperty(string name, JsonElement value)
{
    public string Name { get; } = name;

    public JsonElement Value { get; } = value;
}

/// <summary>A parsed JSON value: an object (its properties in order), an array, a string, a number, true, false or null.</summary>
internal sealed class JsonElement
{
    private readonly string? _text;
    private readonly double _number;
    private readonly List<JsonElement>? _items;
    private readonly List<JsonProperty>? _props;

    private JsonElement(JsonValueKind kind, string? text = null, double number = 0, List<JsonElement>? items = null, List<JsonProperty>? props = null)
    {
        ValueKind = kind;
        _text = text;
        _number = number;
        _items = items;
        _props = props;
    }

    public JsonValueKind ValueKind { get; }

    public string? GetString() => ValueKind == JsonValueKind.String ? _text : ValueKind == JsonValueKind.Null ? null : throw new InvalidOperationException("Not a string.");

    public double GetDouble() => ValueKind == JsonValueKind.Number ? _number : throw new InvalidOperationException("Not a number.");

    public bool TryGetInt32(out int value)
    {
        value = 0;
        if (ValueKind != JsonValueKind.Number || _number != Math.Floor(_number) || _number < int.MinValue || _number > int.MaxValue)
        {
            return false;
        }

        value = (int)_number;
        return true;
    }

    public int GetInt32() => TryGetInt32(out var v) ? v : throw new FormatException("Not a whole number.");

    public bool GetBoolean() => ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidOperationException("Not true or false.") };

    public IEnumerable<JsonElement> EnumerateArray() => _items ?? throw new InvalidOperationException("Not an array.");

    public IEnumerable<JsonProperty> EnumerateObject() => _props ?? throw new InvalidOperationException("Not an object.");

    public bool TryGetProperty(string name, out JsonElement value)
    {
        if (_props is not null)
        {
            // The last of a name wins, as in most readers.
            for (var i = _props.Count - 1; i >= 0; i--)
            {
                if (_props[i].Name == name)
                {
                    value = _props[i].Value;
                    return true;
                }
            }
        }

        value = Null;
        return false;
    }

    private static readonly JsonElement Null = new(JsonValueKind.Null);

    // 0.9.2: the same caps as the feed reader (src/Scheduling.Sources/Json.cs, a separate hand-written parser: each assembly
    // stays free of the other and of System.Text.Json). Keep the two in step.
    internal const int MaxDepth = 64;
    internal const int MaxLength = 64 * 1024 * 1024;

    /// <summary>Parses one JSON value (and nothing after it but space); throws <see cref="JsonException"/> with where it failed.</summary>
    public static JsonElement Parse(string text)
    {
        if (text.Length > MaxLength)
        {
            throw new JsonException("The JSON is longer than " + TimeText.Int(MaxLength) + " characters.");
        }

        var at = 0;
        var v = Value(text, ref at, 0);
        Space(text, ref at);
        if (at < text.Length)
        {
            throw Fail("unexpected text after the value", at);
        }

        return v;
    }

    private static JsonException Fail(string what, int at) => new(what + " at character " + TimeText.Int(at) + ".");

    private static void Space(string s, ref int at)
    {
        while (at < s.Length && s[at] is ' ' or '\t' or '\n' or '\r')
        {
            at++;
        }
    }

    private static JsonElement Value(string s, ref int at, int depth)
    {
        if (depth > MaxDepth)
        {
            throw Fail("nested too deep", at);
        }

        Space(s, ref at);
        if (at >= s.Length)
        {
            throw Fail("the JSON ended early", at);
        }

        var c = s[at];
        if (c == '{')
        {
            at++;
            var props = new List<JsonProperty>();
            Space(s, ref at);
            if (at < s.Length && s[at] == '}')
            {
                at++;
                return new JsonElement(JsonValueKind.Object, props: props);
            }

            while (true)
            {
                Space(s, ref at);
                if (at >= s.Length || s[at] != '"')
                {
                    throw Fail("expected a property name", at);
                }

                var name = Str(s, ref at);
                Space(s, ref at);
                if (at >= s.Length || s[at] != ':')
                {
                    throw Fail("expected ':'", at);
                }

                at++;
                props.Add(new JsonProperty(name, Value(s, ref at, depth + 1)));
                Space(s, ref at);
                if (at < s.Length && s[at] == ',')
                {
                    at++;
                    continue;
                }

                if (at < s.Length && s[at] == '}')
                {
                    at++;
                    return new JsonElement(JsonValueKind.Object, props: props);
                }

                throw Fail("expected ',' or '}'", at);
            }
        }

        if (c == '[')
        {
            at++;
            var items = new List<JsonElement>();
            Space(s, ref at);
            if (at < s.Length && s[at] == ']')
            {
                at++;
                return new JsonElement(JsonValueKind.Array, items: items);
            }

            while (true)
            {
                items.Add(Value(s, ref at, depth + 1));
                Space(s, ref at);
                if (at < s.Length && s[at] == ',')
                {
                    at++;
                    continue;
                }

                if (at < s.Length && s[at] == ']')
                {
                    at++;
                    return new JsonElement(JsonValueKind.Array, items: items);
                }

                throw Fail("expected ',' or ']'", at);
            }
        }

        if (c == '"')
        {
            return new JsonElement(JsonValueKind.String, Str(s, ref at));
        }

        if (Word(s, ref at, "true"))
        {
            return new JsonElement(JsonValueKind.True);
        }

        if (Word(s, ref at, "false"))
        {
            return new JsonElement(JsonValueKind.False);
        }

        if (Word(s, ref at, "null"))
        {
            return Null;
        }

        var start = at;
        while (at < s.Length && s[at] is '-' or '+' or '.' or 'e' or 'E' or (>= '0' and <= '9'))
        {
            at++;
        }

        if (at > start && (s[start] is '-' or (>= '0' and <= '9')) && TimeText.TryNum(s.AsSpan(start, at - start), out var n))
        {
            return new JsonElement(JsonValueKind.Number, number: n);
        }

        throw Fail("unexpected '" + c + "'", start);
    }

    private static bool Word(string s, ref int at, string word)
    {
        if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0)
        {
            return false;
        }

        at += word.Length;
        return true;
    }

    private static string Str(string s, ref int at)
    {
        at++; // the opening quote
        var sb = new StringBuilder();
        while (at < s.Length)
        {
            var c = s[at++];
            if (c == '"')
            {
                return sb.ToString();
            }

            if (c < ' ')
            {
                throw Fail("a control character in a string", at - 1);
            }

            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            if (at >= s.Length)
            {
                break;
            }

            var e = s[at++];
            switch (e)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    var code = 0;
                    for (var i = 0; i < 4; i++)
                    {
                        if (at >= s.Length)
                        {
                            throw Fail("a short \\u escape", at);
                        }

                        var h = s[at++];
                        code = code * 16 + (h is >= '0' and <= '9' ? h - '0' : h is >= 'a' and <= 'f' ? h - 'a' + 10 : h is >= 'A' and <= 'F' ? h - 'A' + 10 : throw Fail("a bad \\u escape", at - 1));
                    }

                    sb.Append((char)code);
                    break;
                default:
                    throw Fail("a bad escape", at - 1);
            }
        }

        throw Fail("a string that does not end", at);
    }
}

/// <summary>Writes compact JSON into a string: objects and arrays with their commas, strings escaped as little as JSON allows.</summary>
internal sealed class JsonWriter
{
    private readonly StringBuilder _sb = new();
    private bool _comma;

    public override string ToString() => _sb.ToString();

    private void Next()
    {
        if (_comma)
        {
            _sb.Append(',');
        }

        _comma = true;
    }

    private void Name(string name)
    {
        Next();
        Quote(name);
        _sb.Append(':');
        _comma = false;
    }

    private void Quote(string s)
    {
        _sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': _sb.Append("\\\""); break;
                case '\\': _sb.Append("\\\\"); break;
                case '\n': _sb.Append("\\n"); break;
                case '\r': _sb.Append("\\r"); break;
                case '\t': _sb.Append("\\t"); break;
                default:
                    if (c < ' ' || c is (char)0x2028 or (char)0x2029)
                    {
                        _sb.Append("\\u").Append(Hex[c >> 12]).Append(Hex[(c >> 8) & 15]).Append(Hex[(c >> 4) & 15]).Append(Hex[c & 15]);
                    }
                    else
                    {
                        _sb.Append(c);
                    }

                    break;
            }
        }

        _sb.Append('"');
    }

    private const string Hex = "0123456789abcdef";

    public void WriteStartObject()
    {
        Next();
        _sb.Append('{');
        _comma = false;
    }

    public void WriteStartObject(string name)
    {
        Name(name);
        WriteStartObject();
    }

    public void WriteEndObject()
    {
        _sb.Append('}');
        _comma = true;
    }

    public void WriteStartArray()
    {
        Next();
        _sb.Append('[');
        _comma = false;
    }

    public void WriteStartArray(string name)
    {
        Name(name);
        WriteStartArray();
    }

    public void WriteEndArray()
    {
        _sb.Append(']');
        _comma = true;
    }

    public void WriteStringValue(string value)
    {
        Next();
        Quote(value);
    }

    public void WriteNumberValue(double value)
    {
        Next();
        _sb.Append(TimeText.Num(value, 6));
    }

    public void WriteString(string name, string value)
    {
        Name(name);
        WriteStringValue(value);
    }

    public void WriteNumber(string name, double value)
    {
        Name(name);
        WriteNumberValue(value);
    }

    public void WriteBoolean(string name, bool value)
    {
        Name(name);
        Next();
        _sb.Append(value ? "true" : "false");
    }

    /// <summary>Already-written JSON (a schema) as a property's value.</summary>
    public void WriteRaw(string name, string json)
    {
        Name(name);
        Next();
        _sb.Append(json);
    }

    // The leave-out-null helpers the answers use (an absent property is shorter than a null).
    public void Opt(string name, string? value)
    {
        if (value is not null)
        {
            WriteString(name, value);
        }
    }

    public void Opt(string name, double? value)
    {
        if (value is double v)
        {
            WriteNumber(name, v);
        }
    }

    public void Opt(string name, bool? value)
    {
        if (value is bool v)
        {
            WriteBoolean(name, v);
        }
    }

    public void Strings(string name, IEnumerable<string>? values)
    {
        if (values is null)
        {
            return;
        }

        WriteStartArray(name);
        foreach (var v in values)
        {
            WriteStringValue(v);
        }

        WriteEndArray();
    }

    public void Ints(string name, IEnumerable<int>? values)
    {
        if (values is null)
        {
            return;
        }

        WriteStartArray(name);
        foreach (var v in values)
        {
            WriteNumberValue(v);
        }

        WriteEndArray();
    }

    public void List<T>(string name, List<T>? items)
        where T : IJsonWritable
    {
        if (items is null)
        {
            return;
        }

        WriteStartArray(name);
        foreach (var i in items)
        {
            WriteStartObject();
            i.Write(this);
            WriteEndObject();
        }

        WriteEndArray();
    }

    public void Obj(string name, IJsonWritable? item)
    {
        if (item is null)
        {
            return;
        }

        WriteStartObject(name);
        item.Write(this);
        WriteEndObject();
    }

    /// <summary>A whole answer: one object.</summary>
    public static string Of(IJsonWritable dto)
    {
        var w = new JsonWriter();
        w.WriteStartObject();
        dto.Write(w);
        w.WriteEndObject();
        return w.ToString();
    }
}

/// <summary>An answer object that writes its own properties (snake_case, nulls left out).</summary>
internal interface IJsonWritable
{
    void Write(JsonWriter w);
}
