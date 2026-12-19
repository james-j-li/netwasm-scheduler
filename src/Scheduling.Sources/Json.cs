using System.Text;
using Scheduling.Timeline;

namespace Scheduling.Sources;

/// <summary>
/// A small JSON reader and writer for the feed's shape (objects, arrays, strings, numbers, true, false, null) and ISO dates:
/// System.Text.Json would be several times the size of this assembly in the WebAssembly download.
/// </summary>
internal static class Json
{
    /// <summary>Parses <paramref name="text"/>: a Dictionary for an object, a List for an array, string, double, bool or null.</summary>
    public static object? Parse(string text)
    {
        if (text.Length > MaxLength)
        {
            throw new FormatException("The JSON is longer than " + TimeText.Int(MaxLength) + " characters.");
        }

        var at = 0;
        var value = Value(text, ref at, 0);
        Space(text, ref at);
        if (at < text.Length)
        {
            throw new FormatException("Unexpected text after the JSON value at " + TimeText.Int(at) + ".");
        }

        return value;
    }

    // 0.9.2: nesting deeper than this is refused (a feed is a few levels deep; a hostile one could overflow the stack).
    private const int MaxDepth = 64;

    // 0.9.2: as sources.mjs's MAX_FEED (64 MiB), for text that did not come through its fetch (a test, a server-side cache).
    // The assistant's tool arguments have their own reader (src/Scheduling.Assistant/Json.cs) with the same two caps: keep
    // them in step.
    private const int MaxLength = 64 * 1024 * 1024;

    private static object? Value(string s, ref int at, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException("The JSON is nested more than " + TimeText.Int(MaxDepth) + " levels deep.");
        }

        Space(s, ref at);
        if (at >= s.Length)
        {
            throw new FormatException("The JSON ended early.");
        }

        switch (s[at])
        {
            case '{':
                {
                    at++;
                    var o = new Dictionary<string, object?>(StringComparer.Ordinal);
                    Space(s, ref at);
                    if (at < s.Length && s[at] == '}')
                    {
                        at++;
                        return o;
                    }

                    while (true)
                    {
                        Space(s, ref at);
                        var key = Str(s, ref at);
                        Space(s, ref at);
                        Expect(s, ref at, ':');
                        o[key] = Value(s, ref at, depth + 1);
                        Space(s, ref at);
                        if (at < s.Length && s[at] == ',')
                        {
                            at++;
                            continue;
                        }

                        Expect(s, ref at, '}');
                        return o;
                    }
                }

            case '[':
                {
                    at++;
                    var list = new List<object?>();
                    Space(s, ref at);
                    if (at < s.Length && s[at] == ']')
                    {
                        at++;
                        return list;
                    }

                    while (true)
                    {
                        list.Add(Value(s, ref at, depth + 1));
                        Space(s, ref at);
                        if (at < s.Length && s[at] == ',')
                        {
                            at++;
                            continue;
                        }

                        Expect(s, ref at, ']');
                        return list;
                    }
                }

            case '"':
                return Str(s, ref at);
            case 't' when string.CompareOrdinal(s, at, "true", 0, 4) == 0:
                at += 4;
                return true;
            case 'f' when string.CompareOrdinal(s, at, "false", 0, 5) == 0:
                at += 5;
                return false;
            case 'n' when string.CompareOrdinal(s, at, "null", 0, 4) == 0:
                at += 4;
                return null;
            default:
                {
                    var start = at;
                    while (at < s.Length && (char.IsDigit(s[at]) || s[at] is '-' or '+' or '.' or 'e' or 'E'))
                    {
                        at++;
                    }

                    if (start == at || !TimeText.TryNum(s.AsSpan(start, at - start), out var v))
                    {
                        throw new FormatException("Not a JSON value at " + TimeText.Int(start) + ".");
                    }

                    return v;
                }
        }
    }

    private static string Str(string s, ref int at)
    {
        Expect(s, ref at, '"');
        var sb = new StringBuilder();
        while (at < s.Length)
        {
            var c = s[at++];
            if (c == '"')
            {
                return sb.ToString();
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
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u' when at + 4 <= s.Length:
                    var code = 0;
                    for (var i = 0; i < 4; i++)
                    {
                        var h = s[at++];
                        code = code * 16 + (h is >= '0' and <= '9' ? h - '0' : h is >= 'a' and <= 'f' ? h - 'a' + 10 : h is >= 'A' and <= 'F' ? h - 'A' + 10 : 0);
                    }

                    sb.Append((char)code);
                    break;
                default: sb.Append(e); break;
            }
        }

        throw new FormatException("A JSON string did not end.");
    }

    private static void Space(string s, ref int at)
    {
        while (at < s.Length && s[at] is ' ' or '\n' or '\r' or '\t')
        {
            at++;
        }
    }

    private static void Expect(string s, ref int at, char c)
    {
        if (at >= s.Length || s[at] != c)
        {
            throw new FormatException("Expected '" + c + "' at " + TimeText.Int(at) + ".");
        }

        at++;
    }

    public static void String(StringBuilder sb, string value)
    {
        sb.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ')
                    {
                        sb.Append("\\u00").Append("0123456789abcdef"[c >> 4]).Append("0123456789abcdef"[c & 15]);
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        sb.Append('"');
    }

    /// <summary>"2027-03-15T08:00:00": a wall-clock time, no zone.</summary>
    public static string Iso(DateTime t) =>
        TimeText.Iso(t) + "T" + TimeText.Two(t.Hour) + ":" + TimeText.Two(t.Minute) + ":" + TimeText.Two(t.Second);

    /// <summary>
    /// Reads "2027-03-15", "2027-03-15T08:00", "…:00", "…:00.000" with an optional "Z" or offset (dropped: the feed's times are
    /// the schedule's wall-clock times).
    /// </summary>
    public static bool TryDate(string s, out DateTime value)
    {
        value = default;
        if (s.Length < 10 || s[4] != '-' || s[7] != '-')
        {
            return false;
        }

        if (!Digits(s, 0, 4, out var y) || !Digits(s, 5, 2, out var mo) || !Digits(s, 8, 2, out var d) || y < 1 || mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo))
        {
            return false;
        }

        int h = 0, mi = 0, sec = 0;
        if (s.Length >= 16 && s[10] is 'T' or ' ')
        {
            if (!Digits(s, 11, 2, out h) || s[13] != ':' || !Digits(s, 14, 2, out mi) || h > 23 || mi > 59)
            {
                return false;
            }

            if (s.Length >= 19 && s[16] == ':' && (!Digits(s, 17, 2, out sec) || sec > 59))
            {
                return false;
            }
        }

        value = new DateTime(y, mo, d, h, mi, sec);
        return true;
    }

    private static bool Digits(string s, int at, int n, out int value)
    {
        value = 0;
        if (at + n > s.Length)
        {
            return false;
        }

        for (var i = at; i < at + n; i++)
        {
            if (s[i] is < '0' or > '9')
            {
                return false;
            }

            value = value * 10 + (s[i] - '0');
        }

        return true;
    }

    public static string? Text(Dictionary<string, object?> o, string key) => o.TryGetValue(key, out var v) ? v switch
    {
        string s => s,
        double d => d == Math.Floor(d) && Math.Abs(d) < 1e15 ? SourceEvent.LongText((long)d) : TimeText.Num(d, 6),
        _ => null,
    } : null;

    public static double Number(Dictionary<string, object?> o, string key, double fallback = 0) => o.TryGetValue(key, out var v) && v is double d ? d : fallback;
}
