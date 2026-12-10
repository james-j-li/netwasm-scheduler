using System.Text;
using System.Text.Json;
using Scheduling.Timeline;

namespace Scheduling.Assistant;

/// <summary>
/// 0.9.0: the words <see cref="QuickAsk"/> reads, for one language: each list holds phrases (lower case, no accents) that
/// mean the same. English is built in; a host adds a language with <see cref="Register"/> (a copy of <see cref="English"/>
/// with its own phrases) and passes it to <see cref="QuickAsk.Parse(string, ScheduleAssistant, QuickAskWords?)"/>.
/// </summary>
public sealed class QuickAskWords
{
    public string Name { get; init; } = "en";

    public string[] Today { get; init; } = ["today", "tonight", "this afternoon", "this morning"];

    public string[] Tomorrow { get; init; } = ["tomorrow"];

    public string[] Yesterday { get; init; } = ["yesterday"];

    public string[] ThisWeek { get; init; } = ["this week", "the week"];

    public string[] NextWeek { get; init; } = ["next week", "the coming week"];

    public string[] LastWeek { get; init; } = ["last week", "past week"];

    public string[] ThisMonth { get; init; } = ["this month"];

    public string[] NextMonth { get; init; } = ["next month"];

    public string[] LastMonth { get; init; } = ["last month"];

    /// <summary>January to December, each "long|short".</summary>
    public string[] Months { get; init; } = ["january|jan", "february|feb", "march|mar", "april|apr", "may|may", "june|jun", "july|jul", "august|aug", "september|sep", "october|oct", "november|nov", "december|dec"];

    /// <summary>Sunday to Saturday, each "long|short".</summary>
    public string[] Days { get; init; } = ["sunday|sun", "monday|mon", "tuesday|tue", "wednesday|wed", "thursday|thu", "friday|fri", "saturday|sat"];

    /// <summary>Zero to twelve in words, then "half".</summary>
    public string[] Numbers { get; init; } = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "half"];

    /// <summary>"a", "an": one.</summary>
    public string[] One { get; init; } = ["a", "an"];

    public string[] HourUnits { get; init; } = ["hours", "hour", "hrs", "hr", "h"];

    public string[] MinuteUnits { get; init; } = ["minutes", "minute", "mins", "min"];

    public string[] DayUnits { get; init; } = ["days", "day"];

    public string[] Am { get; init; } = ["am", "a m"];

    public string[] Pm { get; init; } = ["pm", "p m"];

    public string[] Free { get; init; } = ["free", "available", "time for", "a slot", "find time", "when can", "meet"];

    public string[] Late { get; init; } = ["late", "overdue", "behind", "delayed"];

    public string[] AtRisk { get; init; } = ["at risk", "risky", "in danger"];

    public string[] Done { get; init; } = ["done", "finished", "completed", "complete"];

    public string[] InProgress { get; init; } = ["in progress", "ongoing", "underway", "running"];

    public string[] NotStarted { get; init; } = ["not started", "upcoming", "to do"];

    public string[] Conflicts { get; init; } = ["conflicts", "conflict", "overlaps", "overlap", "clashes", "clash", "double booked", "problems", "issues"];

    public string[] Load { get; init; } = ["overloaded", "overbooked", "over capacity", "busiest", "busy", "workload", "load", "capacity", "utilisation", "utilization"];

    public string[] Critical { get; init; } = ["critical path", "critical", "drives the end", "decides the end"];

    public string[] Changed { get; init; } = ["what changed", "changed", "changes", "what is new", "what's new", "updates"];

    public string[] Why { get; init; } = ["why is", "why does", "why", "explain", "how come"];

    public string[] Move { get; init; } = ["move", "reschedule", "shift", "push", "postpone", "bring forward"];

    public string[] Reassign { get; init; } = ["reassign", "assign", "give", "hand over", "hand"];

    public string[] Resize { get; init; } = ["resize", "make", "extend", "shorten", "change length of"];

    public string[] Remove { get; init; } = ["remove", "delete", "cancel", "drop"];

    public string[] Create { get; init; } = ["add", "create", "book", "plan", "put in"];

    public string[] Level { get; init; } = ["level", "fix overlaps", "fix the overlaps", "even out", "balance", "resolve overlaps"];

    public string[] Milestones { get; init; } = ["milestones", "milestone"];

    public string[] Doing { get; init; } = ["doing", "working on", "schedule", "agenda", "plan for", "on for", "have", "events", "tasks"];

    /// <summary>"to": between an event and where it goes ("move X to Friday").</summary>
    public string[] To { get; init; } = ["to", "until", "onto"];

    /// <summary>"for": before a resource or a length.</summary>
    public string[] For { get; init; } = ["for", "with"];

    /// <summary>Words that join resources ("Ben and Chen").</summary>
    public string[] And { get; init; } = ["and", "plus"];

    /// <summary>The ready questions of <see cref="QuickAsk.Suggestions(ScheduleAssistant)"/>: {0} a person, {1} another, {2} an event, {3} a day.</summary>
    public string[] Examples { get; init; } =
    [
        "What is {0} doing next week",
        "Free two hours for {0} and {1} this week",
        "Late tasks",
        "Conflicts today",
        "Who is overloaded this month",
        "Why is {2} late",
        "Move {2} to {3} 10:00",
    ];

    /// <summary>The phrase list for "not understood", shown above the suggestions.</summary>
    public string NotUnderstood { get; init; } = "I could not read that. Try one of these:";

    public static QuickAskWords English { get; } = new();

    private static readonly List<QuickAskWords> Registered = new();

    /// <summary>Adds (or replaces) a language's words, found by <see cref="For"/>.</summary>
    public static void Register(QuickAskWords words)
    {
        Registered.RemoveAll(w => w.Name == words.Name);
        Registered.Add(words);
    }

    /// <summary>The words registered for a language name (or its main part: "en-GB" finds "en"), else English.</summary>
    public static QuickAskWords Find(string? name)
    {
        if (name is null)
        {
            return English;
        }

        return Registered.FirstOrDefault(w => w.Name == name) ?? Registered.FirstOrDefault(w => name.StartsWith(w.Name + "-", StringComparison.Ordinal)) ?? English;
    }
}

/// <summary>0.9.0: what <see cref="QuickAsk.Parse(string, ScheduleAssistant, QuickAskWords?)"/> read: a tool call, or suggestions.</summary>
public sealed class QuickAskResult
{
    /// <summary>The text was read as a tool call.</summary>
    public bool Understood { get; internal set; }

    /// <summary>The tool's name (see <see cref="ScheduleTools"/>), or null.</summary>
    public string? Tool { get; internal set; }

    /// <summary>The tool's input, as JSON.</summary>
    public string Arguments { get; internal set; } = "{}";

    /// <summary>When the text could not be read: a line to show and ready questions to try.</summary>
    public string? Message { get; internal set; }

    public IReadOnlyList<string> Suggestions { get; internal set; } = Array.Empty<string>();

    public override string ToString() => Tool is null ? "?" : Tool + " " + Arguments;
}

/// <summary>
/// 0.9.0: a small rule-based reader of everyday questions (no model): "what is Ana doing next week", "free two hours for Ben
/// and Chen this week", "late tasks", "conflicts today", "who is overloaded in March", "move Design review to Friday 10:00",
/// "why is Testing late". It finds the schedule's own resource and event names in the text, the dates and lengths, and the
/// kind of question, and gives the <see cref="ScheduleTools"/> call it maps to; <see cref="QuickAskResult.Suggestions"/>
/// when it cannot read it. English is built in; the keyword tables are per language (<see cref="QuickAskWords"/>).
/// </summary>
public static class QuickAsk
{
    /// <summary>Reads <paramref name="text"/> against the assistant's schedule (its names, its clock, its first day of the week).</summary>
    public static QuickAskResult Parse(string text, ScheduleAssistant assistant, QuickAskWords? words = null) => new Reader(text, assistant, words ?? QuickAskWords.Find(assistant.Locale.Name)).Read();

    /// <summary>Reads <paramref name="text"/> and runs the tool it maps to: the tool's JSON answer, or null when it could not be read.</summary>
    public static string? Run(string text, ScheduleTools tools, QuickAskWords? words = null) =>
        Parse(text, tools.Assistant, words) is { Understood: true } r ? tools.Invoke(r.Tool!, r.Arguments) : null;

    /// <summary>A few ready questions built from the schedule's own names.</summary>
    public static IReadOnlyList<string> Suggestions(ScheduleAssistant assistant, QuickAskWords? words = null)
    {
        var w = words ?? QuickAskWords.Find(assistant.Locale.Name);
        var s = assistant.Schedule;
        var people = s.Resources.Where(r => !r.IsRemoved && s.EventsOn(r.Id).Count > 0).Select(r => r.Name).Take(2).ToList();
        if (people.Count == 0)
        {
            people.AddRange(s.Resources.Where(r => !r.IsRemoved).Select(r => r.Name).Take(2));
        }

        var now = assistant.Now;
        var live = s.Events.Where(e => !e.IsRemoved && !e.IsMilestone).ToList();
        var late = live.Where(e => (assistant.StatusOf(e, now) & (EventStatus.Late | EventStatus.AtRisk)) != 0).OrderByDescending(e => e.MissesDeadline).FirstOrDefault();
        var next = live.Where(e => e.Start >= now).OrderBy(e => e.Start).FirstOrDefault() ?? live.FirstOrDefault();
        var day = w.Days[(int)s.ToDisplay(now).AddDays(2).DayOfWeek].Split('|')[0];
        day = char.ToUpperInvariant(day[0]) + day.Substring(1);
        var list = new List<string>();
        foreach (var ex in w.Examples)
        {
            if ((ex.Contains("{0}") && people.Count < 1) || (ex.Contains("{1}") && people.Count < 2) || (ex.Contains("{2}") && next is null))
            {
                continue;
            }

            var eventName = ex.Contains("late", StringComparison.Ordinal) && late is not null ? late.Name : next?.Name ?? "";
            if (ex.Contains("{2}") && ex.Contains(" late") && late is null)
            {
                list.Add(TimelineLocale.Fill(w.Why.Length > 3 ? "Explain {2}" : ex, "", "", eventName));
                continue;
            }

            list.Add(TimelineLocale.Fill(ex, people.Count > 0 ? people[0] : "", people.Count > 1 ? people[1] : "", eventName, day));
        }

        return list;
    }

    /// <summary>Ready questions for a timeline's schedule.</summary>
    public static IReadOnlyList<string> Suggestions(TimelineModel model, QuickAskWords? words = null) => Suggestions(new ScheduleAssistant(model), words);

    // ---- the reader --------------------------------------------------------------------------------------------------------------

    private sealed class Reader
    {
        private readonly ScheduleAssistant _a;
        private readonly QuickAskWords _w;
        private readonly string _raw;
        private string _t; // folded, " a b c "
        private readonly DateTime _today; // the display day
        private readonly DateTime _now; // display time

        public Reader(string text, ScheduleAssistant a, QuickAskWords w)
        {
            _a = a;
            _w = w;
            _raw = text ?? "";
            _t = Words.Fold(_raw.Replace("'s ", " ").Replace("’s ", " "), numbers: true);
            _now = a.Schedule.ToDisplay(a.Now);
            _today = _now.Date;
        }

        private bool Has(string[] phrases) => phrases.Any(p => _t.Contains(" " + p + " "));

        private bool StartsWith(string[] phrases, out string found)
        {
            foreach (var p in phrases.OrderByDescending(p => p.Length))
            {
                var i = _t.IndexOf(" " + p + " ", StringComparison.Ordinal);
                if (i >= 0 && i <= 12)
                {
                    found = p;
                    return true;
                }
            }

            found = "";
            return false;
        }

        // Takes the first phrase found out of the text (so that "march" as a month is not read again as a word of a name).
        private bool Take(string[] phrases)
        {
            foreach (var p in phrases.OrderByDescending(p => p.Length))
            {
                var i = _t.IndexOf(" " + p + " ", StringComparison.Ordinal);
                if (i >= 0)
                {
                    _t = _t.Remove(i, p.Length + 1);
                    return true;
                }
            }

            return false;
        }

        public QuickAskResult Read()
        {
            // Names first: a name may hold a word the rules below read ("Design review" holds no date, "March plan" does).
            var events = Events();
            var eventId = events.Count > 0 ? events[0] : (int?)null;
            if (eventId is int found)
            {
                var name = Words.Fold(_a.Schedule.Events[found].Name).Trim();
                var at = _t.IndexOf(" " + name + " ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    _t = _t.Remove(at, name.Length + 1);
                }
            }

            var resources = Resources();
            var length = Length();
            var clock = Clock();
            var (from, to, day) = Range();

            var w = _w;
            if (StartsWith(w.Move, out _) && eventId is int mv)
            {
                var start = day ?? (from is DateTime f ? f : null);
                if (start is DateTime d)
                {
                    var when = clock is TimeSpan c ? d.Date + c : d.TimeOfDay == TimeSpan.Zero ? d.Date + TimeSpan.FromHours(_a.Schedule.ToDisplay(_a.Schedule.Events[mv].Start).Hour) : d;
                    return Call("propose_move", j =>
                    {
                        j.WriteNumber("event", mv);
                        j.WriteString("start", Words.Iso(when));
                        if (resources.Count > 0 && resources[0] != _a.Schedule.Events[mv].ResourceId)
                        {
                            j.WriteString("resource", _a.ResourceName(resources[0]));
                        }
                    });
                }

                if (resources.Count > 0)
                {
                    return Call("propose_reassign", j => { j.WriteNumber("event", mv); j.WriteString("resource", _a.ResourceName(resources[0])); });
                }
            }

            if (StartsWith(w.Reassign, out _) && eventId is int ra && resources.Count > 0)
            {
                return Call("propose_reassign", j => { j.WriteNumber("event", ra); j.WriteString("resource", _a.ResourceName(resources[0])); });
            }

            if (StartsWith(w.Remove, out _) && eventId is int rm)
            {
                return Call("propose_remove", j => j.WriteNumber("event", rm));
            }

            if (StartsWith(w.Resize, out _) && eventId is int rs && length is TimeSpan len)
            {
                return Call("propose_resize", j => { j.WriteNumber("event", rs); j.WriteNumber("hours", Math.Round(len.TotalHours * 100) / 100); });
            }

            if (StartsWith(w.Create, out var verb) && resources.Count > 0 && (day ?? from) is DateTime cd)
            {
                var name = NewName(verb);
                var when = clock is TimeSpan c2 ? cd.Date + c2 : cd.Date.AddHours(9);
                return Call("propose_create", j =>
                {
                    j.WriteString("name", name);
                    j.WriteString("resource", _a.ResourceName(resources[0]));
                    j.WriteString("start", Words.Iso(when));
                    j.WriteNumber("hours", Math.Round((length ?? TimeSpan.FromHours(1)).TotalHours * 100) / 100);
                });
            }

            if (Has(w.Level))
            {
                return Call("propose_level", j =>
                {
                    Dates(j, from, to);
                    Names(j, "resources", resources);
                });
            }

            if (Has(w.Why) && eventId is int why)
            {
                return Call("explain_event", j => j.WriteNumber("event", why));
            }

            if (Has(w.Critical))
            {
                return Call("critical_path", _ => { });
            }

            if (Has(w.Changed))
            {
                return Call("what_changed", j => j.WriteString("since_time", Words.Iso(from ?? _today)));
            }

            if (Has(w.Free) && resources.Count > 0)
            {
                var start = from is DateTime ff && ff > _now ? ff : _now;
                if (from is null && to is null)
                {
                    (_, to, _) = Week(0);
                }

                return Call("find_free_time", j =>
                {
                    Names(j, "resources", resources);
                    j.WriteNumber("hours", Math.Round((length ?? TimeSpan.FromHours(1)).TotalHours * 100) / 100);
                    Dates(j, start.AddSeconds(-start.Second), to);
                });
            }

            if (Has(w.Conflicts))
            {
                return Call("list_conflicts", j => Dates(j, from, to));
            }

            if (Has(w.Load))
            {
                if (from is null)
                {
                    (from, to, _) = Week(0);
                }

                return Call("load_summary", j =>
                {
                    Dates(j, from, to);
                    Names(j, "resources", resources);
                });
            }

            var status = new List<string>();
            if (Has(w.AtRisk))
            {
                status.Add("at_risk");
            }
            else if (Has(w.Late))
            {
                status.Add("late");
            }

            if (Has(w.NotStarted))
            {
                status.Add("not_started");
            }
            else if (Has(w.InProgress))
            {
                status.Add("in_progress");
            }
            else if (Has(w.Done))
            {
                status.Add("done");
            }

            var milestones = Has(w.Milestones);
            if (status.Count > 0 || milestones || resources.Count > 0 || eventId is not null || (from is not null && Has(w.Doing)))
            {
                return Call("find_events", j =>
                {
                    if (eventId is int ev && resources.Count == 0 && status.Count == 0)
                    {
                        j.WriteString("text", _a.Schedule.Events[ev].Name);
                    }

                    Names(j, "resources", resources);
                    Dates(j, from, to);
                    if (status.Count > 0)
                    {
                        j.WriteStartArray("status");
                        foreach (var s in status)
                        {
                            j.WriteStringValue(s);
                        }

                        j.WriteEndArray();
                    }

                    if (milestones)
                    {
                        j.WriteBoolean("is_milestone", true);
                    }
                });
            }

            // Words of an event's name, or nothing to go on.
            var left = _t.Trim();
            if (left.Length >= 3 && _a.FindEvents(new EventQuery { Text = left, Limit = 1 }).Total > 0)
            {
                return Call("find_events", j => j.WriteString("text", left));
            }

            return new QuickAskResult { Message = w.NotUnderstood, Suggestions = Suggestions(_a, w) };
        }

        private static QuickAskResult Call(string tool, Action<Utf8JsonWriter> args)
        {
            using var ms = new MemoryStream();
            using (var j = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                j.WriteStartObject();
                args(j);
                j.WriteEndObject();
            }

            return new QuickAskResult { Understood = true, Tool = tool, Arguments = Encoding.UTF8.GetString(ms.ToArray()) };
        }

        private void Dates(Utf8JsonWriter j, DateTime? from, DateTime? to)
        {
            if (from is DateTime f)
            {
                j.WriteString("from", Words.Iso(f));
            }

            if (to is DateTime t)
            {
                j.WriteString("to", Words.Iso(t));
            }
        }

        private void Names(Utf8JsonWriter j, string name, List<int> resources)
        {
            if (resources.Count == 0)
            {
                return;
            }

            j.WriteStartArray(name);
            foreach (var r in resources)
            {
                j.WriteStringValue(_a.ResourceName(r));
            }

            j.WriteEndArray();
        }

        // The name of a new event: the original words after the verb, up to "for" (or the first resource).
        private string NewName(string verb)
        {
            var raw = _raw.Trim();
            var i = Words.Fold(raw).IndexOf(" " + verb + " ", StringComparison.Ordinal);
            var rest = i >= 0 && i + verb.Length + 1 <= raw.Length ? raw.Substring(Math.Min(raw.Length, i + verb.Length)).Trim() : raw;
            foreach (var f in _w.For)
            {
                var k = Words.Fold(rest).IndexOf(" " + f + " ", StringComparison.Ordinal);
                if (k > 0)
                {
                    rest = rest.Substring(0, Math.Min(rest.Length, k - 1)).Trim();
                    break;
                }
            }

            return rest.Length == 0 ? _a.Locale[TimelineText.NewEvent] : char.ToUpperInvariant(rest[0]) + rest.Substring(1);
        }

        // Resources named in the text, in the order they appear (whole names first, then a first name alone if it is unique).
        private List<int> Resources()
        {
            var s = _a.Schedule;
            var found = new List<(int At, int Id)>();
            var firsts = new Dictionary<string, List<int>>();
            for (var r = 0; r < s.Resources.Count; r++)
            {
                if (!_a.LiveResource(r))
                {
                    continue;
                }

                var name = Words.Fold(s.Resources[r].Name).Trim();
                var at = _t.IndexOf(" " + name + " ", StringComparison.Ordinal);
                if (at >= 0)
                {
                    found.Add((at, r));
                    continue;
                }

                var first = name.Split(' ')[0];
                if (first.Length >= 2)
                {
                    (firsts.TryGetValue(first, out var l) ? l : firsts[first] = new List<int>()).Add(r);
                }
            }

            foreach (var (first, ids) in firsts)
            {
                var at = _t.IndexOf(" " + first + " ", StringComparison.Ordinal);
                if (ids.Count == 1 && at >= 0 && !found.Any(f => f.Id == ids[0]))
                {
                    found.Add((at, ids[0]));
                }
            }

            foreach (var (at, id) in found.OrderByDescending(f => f.At))
            {
                var name = Words.Fold(s.Resources[id].Name).Trim();
                var i = _t.IndexOf(" " + name + " ", StringComparison.Ordinal);
                var len = i >= 0 ? name.Length : name.Split(' ')[0].Length;
                i = i >= 0 ? i : _t.IndexOf(" " + name.Split(' ')[0] + " ", StringComparison.Ordinal);
                if (i >= 0)
                {
                    _t = _t.Remove(i, len + 1);
                }
            }

            return found.OrderBy(f => f.At).Select(f => f.Id).ToList();
        }

        // Events whose whole name is in the text: the longest name first, then the soonest from now.
        private List<int> Events()
        {
            var s = _a.Schedule;
            var hits = new List<(int Length, int Id, DateTime Start)>();
            var now = _a.Now;
            foreach (var e in s.Events)
            {
                if (e.IsRemoved)
                {
                    continue;
                }

                var name = Words.Fold(e.Name).Trim();
                if (name.Length >= 2 && _t.Contains(" " + name + " "))
                {
                    hits.Add((name.Length, e.Id, e.Start));
                }
            }

            return hits.OrderByDescending(h => h.Length).ThenBy(h => h.Start >= now ? 0 : 1).ThenBy(h => h.Start >= now ? h.Start.Ticks : -h.Start.Ticks)
                .Select(h => h.Id).ToList();
        }

        // A number in digits or words ("2", "1.5", "two", "half").
        private double? Number(string word)
        {
            if (TimeText.TryNum(word.AsSpan(), out var v))
            {
                return v;
            }

            var i = Array.IndexOf(_w.Numbers, word);
            if (i >= 0)
            {
                return i == _w.Numbers.Length - 1 ? 0.5 : i;
            }

            return Array.IndexOf(_w.One, word) >= 0 ? 1 : null;
        }

        // "two hours", "2h", "90 minutes", "an hour", "half an hour", "1.5 hours", "a day".
        private TimeSpan? Length()
        {
            var words = _t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                var unit = Array.IndexOf(_w.HourUnits, words[i]) >= 0 ? 60.0 : Array.IndexOf(_w.MinuteUnits, words[i]) >= 0 ? 1.0
                    : Array.IndexOf(_w.DayUnits, words[i]) >= 0 && i > 0 && Number(words[i - 1]) is not null ? 480.0 : 0;
                double? n = null;
                var taken = 1;
                if (unit > 0 && i > 0)
                {
                    n = Number(words[i - 1]);
                    taken = 2;
                    // "half an hour".
                    if (i > 1 && words[i - 2] == _w.Numbers[^1] && n == 1)
                    {
                        n = 0.5;
                        taken = 3;
                    }
                }
                else if (words[i].Length > 1 && (words[i].EndsWith("h", StringComparison.Ordinal) || words[i].EndsWith("m", StringComparison.Ordinal))
                    && TimeText.TryNum(words[i].AsSpan(0, words[i].Length - 1), out var d))
                {
                    n = d;
                    unit = words[i].EndsWith("h", StringComparison.Ordinal) ? 60 : 1;
                    taken = 1;
                    i++;
                }

                if (n is double v && v > 0)
                {
                    var phrase = " " + string.Join(" ", words, i - taken + (taken == 1 ? 0 : 1), taken) + " ";
                    var at = _t.IndexOf(phrase, StringComparison.Ordinal);
                    if (at >= 0)
                    {
                        _t = _t.Remove(at, phrase.Length - 1);
                    }

                    return TimeSpan.FromMinutes(Math.Round(v * unit));
                }
            }

            return null;
        }

        // "10:00", "9.30", "10am", "2 pm", "at 10".
        private TimeSpan? Clock()
        {
            var words = _t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                var w = words[i];
                int h = -1, m = 0;
                var used = 1;
                var colon = w.IndexOf(':');
                if (colon > 0 && TimeText.TryInt(w.AsSpan(0, colon), out var hh) && TimeText.TryInt(w.AsSpan(colon + 1), out var mm) && hh < 24 && mm < 60)
                {
                    (h, m) = (hh, mm);
                }
                else if ((w.EndsWith("am", StringComparison.Ordinal) || w.EndsWith("pm", StringComparison.Ordinal)) && TimeText.TryInt(w.AsSpan(0, w.Length - 2), out var ap) && ap is >= 1 and <= 12)
                {
                    h = ap % 12 + (w.EndsWith("pm", StringComparison.Ordinal) ? 12 : 0);
                }
                else if (i + 1 < words.Length && TimeText.TryInt(w.AsSpan(), out var n) && n is >= 1 and <= 12 && (Array.IndexOf(_w.Am, words[i + 1]) >= 0 || Array.IndexOf(_w.Pm, words[i + 1]) >= 0))
                {
                    h = n % 12 + (Array.IndexOf(_w.Pm, words[i + 1]) >= 0 ? 12 : 0);
                    used = 2;
                }
                else if (i > 0 && words[i - 1] == "at" && TimeText.TryInt(w.AsSpan(), out var at) && at is >= 0 and < 24)
                {
                    h = at < 7 ? at + 12 : at;
                }

                if (h >= 0)
                {
                    var phrase = " " + string.Join(" ", words, i, used) + " ";
                    var p = _t.IndexOf(phrase, StringComparison.Ordinal);
                    if (p >= 0)
                    {
                        _t = _t.Remove(p, phrase.Length - 1);
                    }

                    return new TimeSpan(h, m, 0);
                }
            }

            return null;
        }

        private (DateTime? From, DateTime? To, DateTime? Day) Week(int shift)
        {
            var start = _today.AddDays(-_a.Locale.DayIndex(_today.DayOfWeek) + 7 * shift);
            return (start, start.AddDays(7), null);
        }

        // A range or a day: today, tomorrow, this/next/last week or month, a month's name, a weekday, "14 december", an ISO date.
        private (DateTime? From, DateTime? To, DateTime? Day) Range()
        {
            var w = _w;
            if (Take(w.Today))
            {
                return (_today, _today.AddDays(1), _today);
            }

            if (Take(w.Tomorrow))
            {
                return (_today.AddDays(1), _today.AddDays(2), _today.AddDays(1));
            }

            if (Take(w.Yesterday))
            {
                return (_today.AddDays(-1), _today, _today.AddDays(-1));
            }

            if (Take(w.NextWeek))
            {
                return Week(1);
            }

            if (Take(w.LastWeek))
            {
                return Week(-1);
            }

            if (Take(w.ThisWeek))
            {
                return Week(0);
            }

            var month = new DateTime(_today.Year, _today.Month, 1);
            if (Take(w.NextMonth))
            {
                return (month.AddMonths(1), month.AddMonths(2), null);
            }

            if (Take(w.LastMonth))
            {
                return (month.AddMonths(-1), month, null);
            }

            if (Take(w.ThisMonth))
            {
                return (month, month.AddMonths(1), null);
            }

            var words = _t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                // An ISO date.
                if (ScheduleTools.TryDate(words[i], out var iso))
                {
                    Cut(words[i]);
                    return (iso, iso.AddDays(1), iso);
                }

                // A month: with a day ("14 december", "december 14") or alone ("in march").
                var mi = Index(w.Months, words[i]);
                if (mi >= 0)
                {
                    var dayNum = i > 0 && TimeText.TryInt(Ordinal(words[i - 1]).AsSpan(), out var d1) ? d1 : i + 1 < words.Length && TimeText.TryInt(Ordinal(words[i + 1]).AsSpan(), out var d2) ? d2 : 0;
                    var year = mi + 1 >= _today.Month ? _today.Year : _today.Year + 1;
                    if (dayNum >= 1 && dayNum <= DateTime.DaysInMonth(year, mi + 1))
                    {
                        var date = new DateTime(year, mi + 1, dayNum);
                        if (date < _today)
                        {
                            date = date.AddYears(1);
                        }

                        Cut(words[i]);
                        return (date, date.AddDays(1), date);
                    }

                    if (words[i] == "may" && !(i > 0 && words[i - 1] == "in"))
                    {
                        continue;
                    }

                    Cut(words[i]);
                    var first = new DateTime(year, mi + 1, 1);
                    return (first, first.AddMonths(1), null);
                }

                // A weekday: the next one (today if it is that day).
                var di = Index(w.Days, words[i]);
                if (di >= 0)
                {
                    var ahead = (di - (int)_today.DayOfWeek + 7) % 7;
                    var date = _today.AddDays(ahead);
                    Cut(words[i]);
                    return (date, date.AddDays(1), date);
                }
            }

            return (null, null, null);
        }

        private void Cut(string word)
        {
            var at = _t.IndexOf(" " + word + " ", StringComparison.Ordinal);
            if (at >= 0)
            {
                _t = _t.Remove(at, word.Length + 1);
            }
        }

        private static string Ordinal(string w) => w.Length > 2 && (w.EndsWith("st", StringComparison.Ordinal) || w.EndsWith("nd", StringComparison.Ordinal) || w.EndsWith("rd", StringComparison.Ordinal) || w.EndsWith("th", StringComparison.Ordinal)) ? w.Substring(0, w.Length - 2) : w;

        private static int Index(string[] table, string word)
        {
            for (var i = 0; i < table.Length; i++)
            {
                foreach (var p in table[i].Split('|'))
                {
                    if (p == word)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }
    }
}
