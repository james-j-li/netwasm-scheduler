using System.Text.Json;
using JsonElement = System.Text.Json.JsonElement;
using JsonValueKind = System.Text.Json.JsonValueKind;
using JsonException = System.Text.Json.JsonException;
using JsonProperty = System.Text.Json.JsonProperty;
using Scheduling.Assistant;
using Scheduling.Timeline;
using static Scheduling.Demos.Tests.AssistantQueryTests;

namespace Scheduling.Demos.Tests;

/// <summary>0.9.0: ScheduleTools (schemas, validation, answers, paging, accept) and QuickAsk.</summary>
public class AssistantToolTests
{
    internal static (Schedule, TimelineModel, ScheduleAssistant) Team(int extra = 0)
    {
        var s = new Schedule(WorkCalendar.Standard(), Monday);
        foreach (var n in new[] { "Ana", "Ben", "Chen", "Dóra Kovács" })
        {
            s.AddResource(n);
        }

        var design = s.AddEvent("Design review", 0, TimeSpan.FromHours(4), Monday);
        var build = s.AddEvent("Build", 1, TimeSpan.FromHours(16), Monday);
        var test = s.AddEvent("Testing", 0, TimeSpan.FromHours(8));
        s.AddEvent("Write docs", 2, TimeSpan.FromHours(6), Monday.AddDays(1));
        s.AddEvent("Launch", 3, TimeSpan.Zero, Monday.AddDays(9));
        s.AddDependency(build.Id, test.Id);
        s.SetDeadline(test.Id, Monday.AddDays(2));
        s.AddEvent("Client call", 0, TimeSpan.FromHours(2), Monday.AddHours(2));
        for (var i = 0; i < extra; i++)
        {
            s.AddEvent("Task " + i, i % 4, TimeSpan.FromHours(2), Monday.AddDays(i % 20));
        }

        s.ScheduleAll();
        var m = new TimelineModel(s, new TimelineOptions { Now = () => Monday.AddDays(3) });
        return (s, m, new ScheduleAssistant(m));
    }

    // A small JSON Schema check of its own: object, properties, required, additionalProperties, type, enum, items, minimum, maximum.
    private static string? Check(JsonElement schema, JsonElement value, string path = "")
    {
        var type = schema.GetProperty("type").GetString();
        switch (type)
        {
            case "object":
                if (value.ValueKind != JsonValueKind.Object) return path + " not an object";
                var props = schema.GetProperty("properties");
                foreach (var p in value.EnumerateObject())
                {
                    if (!props.TryGetProperty(p.Name, out var sub))
                    {
                        if (schema.TryGetProperty("additionalProperties", out var ap) && ap.ValueKind == JsonValueKind.False) return path + "." + p.Name + " not allowed";
                        continue;
                    }

                    if (Check(sub, p.Value, path + "." + p.Name) is { } e) return e;
                }

                if (schema.TryGetProperty("required", out var req))
                {
                    foreach (var r in req.EnumerateArray())
                    {
                        if (!value.TryGetProperty(r.GetString()!, out _)) return path + "." + r.GetString() + " missing";
                    }
                }

                return null;
            case "array":
                if (value.ValueKind != JsonValueKind.Array) return path + " not an array";
                foreach (var item in value.EnumerateArray())
                {
                    if (Check(schema.GetProperty("items"), item, path + "[]") is { } e) return e;
                }

                return null;
            case "string":
                if (value.ValueKind != JsonValueKind.String) return path + " not a string";
                break;
            case "integer":
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out _)) return path + " not an integer";
                break;
            case "number":
                if (value.ValueKind != JsonValueKind.Number) return path + " not a number";
                break;
            case "boolean":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return path + " not a boolean";
                break;
            default:
                return path + " unknown type " + type;
        }

        if (schema.TryGetProperty("enum", out var en) && !en.EnumerateArray().Any(x => x.GetString() == value.GetString())) return path + " not in enum";
        if (schema.TryGetProperty("minimum", out var min) && value.GetDouble() < min.GetDouble()) return path + " below minimum";
        if (schema.TryGetProperty("maximum", out var max) && value.GetDouble() > max.GetDouble()) return path + " above maximum";
        return null;
    }

    [Fact]
    public void The_own_json_reader_and_writer_agree_with_System_Text_Json()
    {
        // The assistant writes and reads JSON with its own small code (System.Text.Json costs 1.8 MB of WebAssembly): every
        // answer and schema parses with System.Text.Json, and strings with quotes, escapes, control characters and non-Latin
        // text come back the same.
        var text = "Dóra \"Q\" \\ tab\t line\n \u0001 東京 مرحبا 😀";
        var w = new Scheduling.Assistant.JsonWriter();
        w.WriteStartObject();
        w.WriteString("s", text);
        w.WriteNumber("n", -12.25);
        w.WriteNumber("i", 3);
        w.WriteBoolean("b", true);
        w.Ints("a", [1, 2]);
        w.WriteRaw("r", "{\"x\":[]}");
        w.WriteEndObject();
        var json = w.ToString();
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(text, doc.RootElement.GetProperty("s").GetString());
        Assert.Equal(-12.25, doc.RootElement.GetProperty("n").GetDouble());
        Assert.Equal(3, doc.RootElement.GetProperty("i").GetInt32());
        Assert.Contains("東京", json);
        var back = Scheduling.Assistant.JsonElement.Parse(json);
        Assert.True(back.TryGetProperty("s", out var s));
        Assert.Equal(text, s.GetString());
        Assert.True(back.TryGetProperty("n", out var n));
        Assert.Equal(-12.25, n.GetDouble());
        Assert.True(back.TryGetProperty("a", out var a));
        Assert.Equal([1, 2], a.EnumerateArray().Select(x => x.GetInt32()));
        // \u escapes, with a surrogate pair, read back.
        var esc = Scheduling.Assistant.JsonElement.Parse("[\"\\u00f3\\ud83d\\ude00\", 1e2, false, null, {}]");
        var items = esc.EnumerateArray().ToList();
        Assert.Equal("ó😀", items[0].GetString());
        Assert.Equal(100, items[1].GetDouble());
        foreach (var bad in new[] { "{", "[1,]", "{\"a\" 1}", "\"x", "tru", "01x", "{\"a\":1} x", "" })
        {
            Assert.Throws<Scheduling.Assistant.JsonException>(() => Scheduling.Assistant.JsonElement.Parse(bad));
        }
    }

    [Fact]
    public void Every_tool_has_a_plain_schema_that_takes_its_own_sample()
    {
        var (_, _, a) = Team();
        var tools = new ScheduleTools(a);
        var all = tools.Describe();
        Assert.Equal(
        [
            "find_events", "find_free_time", "load_summary", "list_conflicts", "critical_path", "what_changed", "explain_event", "propose_move",
            "propose_reassign", "propose_resize", "propose_create", "propose_remove", "propose_level", "propose_resolve", "propose_fit",
            "select_events", "go_to_date", "accept_proposal", "reject_proposal",
        ], all.Select(t => t.Name));
        foreach (var t in all)
        {
            Assert.Matches("^[a-z_]+$", t.Name);
            Assert.True(t.Description.Length > 20, t.Name);
            using var schema = JsonDocument.Parse(t.InputSchema);
            using var sample = JsonDocument.Parse(t.SampleInput);
            Assert.Null(Check(schema.RootElement, sample.RootElement));
            // Plain JSON Schema: no $ref, oneOf, anyOf, or type lists.
            Assert.DoesNotContain("$ref", t.InputSchema);
            Assert.DoesNotContain("anyOf", t.InputSchema);
            Assert.DoesNotContain("oneOf", t.InputSchema);
            Assert.DoesNotContain("\"type\":[", t.InputSchema);
            foreach (var p in schema.RootElement.GetProperty("properties").EnumerateObject())
            {
                Assert.True(p.Value.TryGetProperty("description", out _), t.Name + "." + p.Name);
            }

            // The sample runs: never a bad input (an id may not exist here).
            var answer = tools.Invoke(t.Name, t.SampleInput);
            using var doc = JsonDocument.Parse(answer);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                Assert.NotEqual("bad_input", err.GetProperty("code").GetString());
            }
        }

        using var described = JsonDocument.Parse(tools.DescribeJson());
        Assert.Equal(19, described.RootElement.GetArrayLength());
        Assert.Equal("object", described.RootElement[0].GetProperty("input_schema").GetProperty("type").GetString());
    }

    private static (string Code, string? Field) Err(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement.GetProperty("error");
        return (e.GetProperty("code").GetString()!, e.TryGetProperty("field", out var f) ? f.GetString() : null);
    }

    [Fact]
    public void Bad_input_gives_structured_errors_and_never_throws()
    {
        var (_, _, a) = Team();
        var tools = new ScheduleTools(a);
        Assert.Equal(("unknown_tool", null), Err(tools.Invoke("delete_everything", "{}")));
        Assert.Equal(("bad_json", null), Err(tools.Invoke("find_events", "{nope")));
        Assert.Equal(("bad_input", null), Err(tools.Invoke("find_events", "[1,2]")));
        Assert.Equal(("bad_input", "colour"), Err(tools.Invoke("find_events", """{"colour":"red"}""")));
        Assert.Equal(("bad_input", "limit"), Err(tools.Invoke("find_events", """{"limit":"ten"}""")));
        Assert.Equal(("bad_input", "limit"), Err(tools.Invoke("find_events", """{"limit":0}""")));
        Assert.Equal(("bad_input", "status"), Err(tools.Invoke("find_events", """{"status":["soon"]}""")));
        Assert.Equal(("bad_input", "from"), Err(tools.Invoke("find_events", """{"from":"next tuesday"}""")));
        Assert.Equal(("bad_input", "from"), Err(tools.Invoke("find_events", """{"from":"2027-02-30"}""")));
        Assert.Equal(("bad_input", "resources"), Err(tools.Invoke("find_free_time", """{"hours":2}""")));
        Assert.Equal(("bad_input", "event"), Err(tools.Invoke("explain_event", """{"event":1.5}""")));
        Assert.Equal(("not_found", "event"), Err(tools.Invoke("explain_event", """{"event":99}""")));
        Assert.Equal(("not_found", "resource"), Err(tools.Invoke("propose_reassign", """{"event":0,"resource":"Zed"}""")));
        Assert.Equal(("not_found", "proposal"), Err(tools.Invoke("accept_proposal", """{"proposal":"p99"}""")));
        Assert.Equal(("bad_input", "to"), Err(tools.Invoke("load_summary", """{"from":"2027-01-10","to":"2027-01-01"}""")));
        Assert.Equal(("bad_input", "since_time"), Err(tools.Invoke("what_changed", "{}")));

        // Fuzz: random input to every tool answers JSON, never throws.
        var rng = new Random(5);
        var pieces = new[] { "{", "}", "\"event\"", ":", "1", "-3", "\"x\"", ",", "[", "]", "true", "null", "\"from\"", "\"2027-01-05\"", "\"resources\"", "1e999", "\"hours\"" };
        foreach (var t in tools.Describe())
        {
            for (var i = 0; i < 60; i++)
            {
                var text = string.Concat(Enumerable.Range(0, rng.Next(1, 9)).Select(_ => pieces[rng.Next(pieces.Length)]));
                using var doc = JsonDocument.Parse(tools.Invoke(t.Name, text));
            }
        }
    }

    [Fact]
    public void Answers_are_compact_json_with_ids_names_display_times_and_paging()
    {
        var (s, m, a) = Team(extra: 120);
        var tools = new ScheduleTools(a, new ScheduleToolsOptions { MaxItems = 20, MaxChars = 2500 });
        using (var doc = JsonDocument.Parse(tools.Invoke("find_events", """{"text":"task","limit":50}""")))
        {
            var r = doc.RootElement;
            Assert.Equal(120, r.GetProperty("total").GetInt32());
            Assert.True(r.GetProperty("truncated").GetBoolean());
            var n = r.GetProperty("events").GetArrayLength();
            Assert.True(n is > 0 and < 50);
            Assert.Equal(n, r.GetProperty("next_offset").GetInt32());
            Assert.True(r.GetRawText().Length <= 2500);
            var e = r.GetProperty("events")[0];
            Assert.Equal("2027-01-04T08:00", e.GetProperty("start").GetString());
            Assert.Equal("Ana", e.GetProperty("resource").GetString());
            Assert.False(e.TryGetProperty("conflict", out _) && e.GetProperty("conflict").ValueKind == JsonValueKind.Null);
        }

        using (var doc = JsonDocument.Parse(tools.Invoke("find_free_time", """{"resources":["ben","Chen"],"hours":2,"from":"2027-01-04","to":"2027-01-09"}""")))
        {
            Assert.Equal(["Ben", "Chen"], doc.RootElement.GetProperty("resources").EnumerateArray().Select(x => x.GetString()));
            Assert.True(doc.RootElement.GetProperty("slots").GetArrayLength() > 0);
        }

        // A zone: times in the display zone.
        s.TimeKind = TimeKind.Utc;
        s.DisplayTimeZone = TimeZoneRules.Fixed(TimeSpan.FromHours(2), "+02");
        using (var doc = JsonDocument.Parse(tools.Invoke("explain_event", """{"event":0}""")))
        {
            var when = doc.RootElement.GetProperty("facts").EnumerateArray().First(f => f.GetProperty("kind").GetString() == "when");
            Assert.Equal("2027-01-04T10:00", when.GetProperty("time").GetString());
        }
    }

    [Fact]
    public void Accept_waits_for_the_person_unless_the_host_allows_it()
    {
        var (s, m, a) = Team();
        var asked = new List<string>();
        var tools = new ScheduleTools(a, new ScheduleToolsOptions { OnAcceptRequested = p => asked.Add(p.Proposal.Id) });
        using var p = JsonDocument.Parse(tools.Invoke("propose_move", """{"event":3,"start":"2027-01-08T10:00"}"""));
        var id = p.RootElement.GetProperty("proposal").GetString()!;
        Assert.Contains("Nothing has changed yet", p.RootElement.GetProperty("next").GetString());
        var before = s.Events[3].Start;
        using (var w = JsonDocument.Parse(tools.Invoke("accept_proposal", "{\"proposal\":\"" + id + "\"}")))
        {
            Assert.Equal("waiting_for_person", w.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal([id], asked);
        Assert.Equal(before, s.Events[3].Start);

        var direct = new ScheduleTools(a, new ScheduleToolsOptions { RequireHumanAccept = false });
        using (var w = JsonDocument.Parse(direct.Invoke("accept_proposal", "{\"proposal\":\"" + id + "\"}")))
        {
            Assert.Equal("accepted", w.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(new DateTime(2027, 1, 8, 10, 0, 0), s.Events[3].Start);
        Assert.Equal(("not_found", "proposal"), Err(direct.Invoke("accept_proposal", "{\"proposal\":\"" + id + "\"}")));
        m.Undo();
        Assert.Equal(before, s.Events[3].Start);

        using var q = JsonDocument.Parse(tools.Invoke("propose_remove", """{"event":1}"""));
        var rid = q.RootElement.GetProperty("proposal").GetString()!;
        using (var r = JsonDocument.Parse(tools.Invoke("reject_proposal", "{\"proposal\":\"" + rid + "\"}")))
        {
            Assert.Equal("rejected", r.RootElement.GetProperty("status").GetString());
        }

        using (var sel = JsonDocument.Parse(tools.Invoke("select_events", """{"events":[0,2]}""")))
        {
            Assert.Equal("selected", sel.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(2, m.SelectionCount);
    }

    public static IEnumerable<object[]> Phrasings() =>
    [
        // what someone is doing
        ["what is Ana doing next week", "find_events", """{"resources":["Ana"],"from":"2027-01-11T00:00","to":"2027-01-18T00:00"}"""],
        ["What's Ben doing today?", "find_events", """{"resources":["Ben"],"from":"2027-01-07T00:00","to":"2027-01-08T00:00"}"""],
        ["Chen's schedule this week", "find_events", """{"resources":["Chen"],"from":"2027-01-04T00:00","to":"2027-01-11T00:00"}"""],
        ["show me dora tomorrow", "find_events", """{"resources":["Dóra Kovács"],"from":"2027-01-08T00:00","to":"2027-01-09T00:00"}"""],
        ["what does Ana have on Friday", "find_events", """{"resources":["Ana"],"from":"2027-01-08T00:00","to":"2027-01-09T00:00"}"""],
        ["Ben", "find_events", """{"resources":["Ben"]}"""],
        ["agenda for ana and ben this month", "find_events", """{"resources":["Ana","Ben"],"from":"2027-01-01T00:00","to":"2027-02-01T00:00"}"""],
        // free time
        ["free two hours for Ben and Chen this week", "find_free_time", """{"resources":["Ben","Chen"],"hours":2,"from":"2027-01-07T08:00","to":"2027-01-11T00:00"}"""],
        ["when are Ana and Dóra free next week", "find_free_time", """{"resources":["Ana","Dóra Kovács"],"hours":1,"from":"2027-01-11T00:00","to":"2027-01-18T00:00"}"""],
        ["find time for Chen, 30 minutes, tomorrow", "find_free_time", """{"resources":["Chen"],"hours":0.5,"from":"2027-01-08T00:00","to":"2027-01-09T00:00"}"""],
        ["is Ben available for an hour on Monday", "find_free_time", """{"resources":["Ben"],"hours":1,"from":"2027-01-11T00:00","to":"2027-01-12T00:00"}"""],
        ["half an hour free for ana", "find_free_time", """{"resources":["Ana"],"hours":0.5,"from":"2027-01-07T08:00","to":"2027-01-11T00:00"}"""],
        ["free 1.5h for ben and chen", "find_free_time", """{"resources":["Ben","Chen"],"hours":1.5,"from":"2027-01-07T08:00","to":"2027-01-11T00:00"}"""],
        // status
        ["late tasks", "find_events", """{"status":["late"]}"""],
        ["What is overdue?", "find_events", """{"status":["late"]}"""],
        ["anything at risk this week", "find_events", """{"from":"2027-01-04T00:00","to":"2027-01-11T00:00","status":["at_risk"]}"""],
        ["what is in progress", "find_events", """{"status":["in_progress"]}"""],
        ["finished tasks last week", "find_events", """{"from":"2026-12-28T00:00","to":"2027-01-04T00:00","status":["done"]}"""],
        ["Ana's late tasks", "find_events", """{"resources":["Ana"],"status":["late"]}"""],
        ["not started yet", "find_events", """{"status":["not_started"]}"""],
        ["milestones in February", "find_events", """{"from":"2027-02-01T00:00","to":"2027-03-01T00:00","is_milestone":true}"""],
        // conflicts
        ["conflicts today", "list_conflicts", """{"from":"2027-01-07T00:00","to":"2027-01-08T00:00"}"""],
        ["any overlaps next week?", "list_conflicts", """{"from":"2027-01-11T00:00","to":"2027-01-18T00:00"}"""],
        ["who is double booked", "list_conflicts", "{}"],
        ["show problems", "list_conflicts", "{}"],
        // load
        ["who is overloaded in March", "load_summary", """{"from":"2027-03-01T00:00","to":"2027-04-01T00:00"}"""],
        ["how busy is Ben next week", "load_summary", """{"from":"2027-01-11T00:00","to":"2027-01-18T00:00","resources":["Ben"]}"""],
        ["workload this month", "load_summary", """{"from":"2027-01-01T00:00","to":"2027-02-01T00:00"}"""],
        ["who is busiest", "load_summary", """{"from":"2027-01-04T00:00","to":"2027-01-11T00:00"}"""],
        // proposals
        ["move Design review to Friday 10:00", "propose_move", """{"event":0,"start":"2027-01-08T10:00"}"""],
        ["Move the design review to 12 January at 2pm", "propose_move", """{"event":0,"start":"2027-01-12T14:00"}"""],
        ["reschedule Testing to tomorrow 9am", "propose_move", """{"event":2,"start":"2027-01-08T09:00"}"""],
        ["push Write docs to next week", "propose_move", """{"event":3,"start":"2027-01-11T08:00"}"""],
        ["move testing to Ben", "propose_reassign", """{"event":2,"resource":"Ben"}"""],
        ["give Write docs to Ana", "propose_reassign", """{"event":3,"resource":"Ana"}"""],
        ["delete Client call", "propose_remove", """{"event":5}"""],
        ["make Testing 6 hours", "propose_resize", """{"event":2,"hours":6}"""],
        ["add Kickoff for Chen on Monday at 10 for 2 hours", "propose_create", """{"name":"Kickoff","resource":"Chen","start":"2027-01-11T10:00","hours":2}"""],
        ["level next week", "propose_level", """{"from":"2027-01-11T00:00","to":"2027-01-18T00:00"}"""],
        // why, critical, changes
        ["why is Testing late", "explain_event", """{"event":2}"""],
        ["explain Build", "explain_event", """{"event":1}"""],
        ["what is the critical path", "critical_path", "{}"],
        ["what changed today", "what_changed", """{"since_time":"2027-01-07T00:00"}"""],
        ["any changes since yesterday", "what_changed", """{"since_time":"2027-01-06T00:00"}"""],
        // names alone
        ["design review", "find_events", """{"text":"Design review"}"""],
        ["docs", "find_events", """{"text":"docs"}"""],
    ];

    [Theory]
    [MemberData(nameof(Phrasings))]
    public void Quick_ask_reads_everyday_questions(string text, string tool, string arguments)
    {
        var (_, _, a) = Team();
        var r = QuickAsk.Parse(text, a);
        Assert.True(r.Understood, text + ": " + r.Message);
        Assert.Equal(tool, r.Tool);
        Assert.Equal(arguments, r.Arguments);
        // Every reading runs as a tool without a bad input.
        var answer = new ScheduleTools(a).Invoke(r.Tool!, r.Arguments);
        Assert.DoesNotContain("\"bad_input\"", answer);
    }

    [Fact]
    public void Quick_ask_offers_ready_questions_from_the_schedule_when_it_cannot_read()
    {
        var (_, m, a) = Team();
        Assert.True(Phrasings().Count() >= 40);
        var r = QuickAsk.Parse("bake me a cake", a);
        Assert.False(r.Understood);
        Assert.Null(r.Tool);
        Assert.Equal("I could not read that. Try one of these:", r.Message);
        Assert.Contains("What is Ana doing this week", r.Suggestions);
        Assert.Contains("Free two hours for Ana and Ben this week", r.Suggestions);
        Assert.Contains(r.Suggestions, s => s.StartsWith("Why is Testing late", StringComparison.Ordinal));
        // Each suggestion reads.
        foreach (var s in QuickAsk.Suggestions(m))
        {
            Assert.True(QuickAsk.Parse(s, a).Understood, s);
        }
    }
}
