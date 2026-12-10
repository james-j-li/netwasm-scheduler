using Scheduling.Timeline;

namespace Scheduling.Assistant;

public sealed partial class ScheduleTools
{
    private static readonly ChangeKinds[] AllKinds = [ChangeKinds.Created, ChangeKinds.Moved, ChangeKinds.Resized, ChangeKinds.Reassigned, ChangeKinds.Removed, ChangeKinds.Renamed];

    private static readonly string[] Statuses = ["not_started", "in_progress", "done", "late", "at_risk"];

    private const string DateNote = " A date (2026-12-14) or a date and time (2026-12-14T10:00) in the schedule's display time zone.";

    private List<Tool> Tools() =>
    [
        new("find_events", "Finds events in the schedule: by words in their name, notes or resource, by resource, by dates, by status, by conflict, critical path, milestone or repeating, and by length. Answers events with ids, names, resources, times and status, a page at a time.",
            [
                new("text", P.Text, "Words each event must contain (case and accents ignored), e.g. \"design review\"."),
                new("resources", P.Strings, "Resource names or ids: events of any of them."),
                new("from", P.Date, "Events that end after this." + DateNote),
                new("to", P.Date, "Events that start before this." + DateNote),
                new("status", P.Strings, "Any of these statuses.", choices: Statuses),
                new("has_conflict", P.Bool, "Only events that overlap another (true) or do not (false)."),
                new("is_critical", P.Bool, "Only events on the critical path (true) or off it (false)."),
                new("is_milestone", P.Bool, "Only milestones (true) or only events with work (false)."),
                new("repeating", P.Bool, "Only occurrences of a repeating series (true) or one-off events (false)."),
                new("min_hours", P.Number, "At least this many hours from start to end.", min: 0),
                new("max_hours", P.Number, "At most this many hours from start to end.", min: 0),
                new("sort", P.Text, "The order (default start).", choices: ["start", "end", "name", "duration", "slack"]),
                new("descending", P.Bool, "Reverse the order."),
                new("limit", P.Int, "At most this many (default 20).", min: 1, max: 200),
                new("offset", P.Int, "Skip this many (paging: pass next_offset from the last answer).", min: 0),
            ], """{"text":"review","status":["late","at_risk"],"from":"2026-12-14","limit":10}""", FindEvents),
        new("find_free_time", "Finds stretches of free time of at least a length when every resource named is free together, within working time (and optionally within given hours of the day). Answers the soonest slots first.",
            [
                new("resources", P.Strings, "Resource names or ids that must all be free.", required: true),
                new("hours", P.Number, "The least length of a slot, in hours (e.g. 1.5).", required: true, min: 0.05, max: 1000),
                new("from", P.Date, "Look from here (default: now)." + DateNote),
                new("to", P.Date, "Look until here (default: four weeks on)." + DateNote),
                new("working_time_only", P.Bool, "Only inside working time of every resource's calendar (default true)."),
                new("day_from_hour", P.Int, "Only from this hour of the day (0 to 23).", min: 0, max: 23),
                new("day_to_hour", P.Int, "Only until this hour of the day (1 to 24).", min: 1, max: 24),
                new("limit", P.Int, "At most this many slots (default 10).", min: 1, max: 100),
            ], """{"resources":["Ana","Ben"],"hours":2,"from":"2026-12-14","to":"2026-12-19"}""", FindFreeTime),
        new("load_summary", "Booked hours against capacity for each resource in a date range, the days each is booked beyond capacity, team totals, and who is busiest and quietest.",
            [
                new("from", P.Date, "The range's start." + DateNote, required: true),
                new("to", P.Date, "The range's end (not included)." + DateNote, required: true),
                new("resources", P.Strings, "Resource names or ids (default: all)."),
            ], """{"from":"2026-12-01","to":"2027-01-01"}""", LoadSummary),
        new("list_conflicts", "Lists the problems in the schedule: overlaps on a resource, broken dependencies, missed deadlines, date rules that cannot be kept, and work outside the dates allowed. Each has a key (for propose_resolve), its events and a reason.",
            [
                new("from", P.Date, "Only problems after this." + DateNote),
                new("to", P.Date, "Only problems before this." + DateNote),
                new("limit", P.Int, "At most this many (default 20).", min: 1, max: 200),
                new("offset", P.Int, "Skip this many (paging).", min: 0),
            ], """{"from":"2026-12-14","to":"2026-12-21"}""", ListConflicts),
        new("critical_path", "The chain of events that decides when the project ends, with each one's slack, the next events closest to it, and the project end.",
            [new("limit", P.Int, "At most this many events in the chain (default 20).", min: 1, max: 200)], """{}""", CriticalPath),
        new("what_changed", "What was added, moved, resized, reassigned, renamed or removed since a revision or a time, one entry per event with its place before and after.",
            [
                new("since_revision", P.Int, "A revision from an earlier answer (\"revision\").", min: 0),
                new("since_time", P.Date, "A time." + DateNote),
            ], """{"since_time":"2026-12-14T08:00"}""", WhatChanged),
        new("explain_event", "Why an event sits where it does: the link or date rule or pin that holds it, waits for working time, its slack, what it holds up, its deadline and its conflicts.",
            [new("event", P.Int, "The event's id.", required: true, min: 0)], """{"event":3}""", Explain),
        new("propose_move", "Proposes moving an event to start at a time (and optionally on another resource). Nothing changes until the proposal is accepted; the answer lists every change, dependents included, and the conflicts it clears and makes.",
            [
                new("event", P.Int, "The event's id.", required: true, min: 0),
                new("start", P.Date, "The new start." + DateNote, required: true),
                new("resource", P.Text, "Another resource's name or id (default: its own)."),
            ], """{"event":3,"start":"2026-12-18T10:00"}""", ProposeMove),
        new("propose_reassign", "Proposes giving an event to another resource at the same time.",
            [new("event", P.Int, "The event's id.", required: true, min: 0), new("resource", P.Text, "The resource's name or id.", required: true)],
            """{"event":3,"resource":"Ben"}""", ProposeReassign),
        new("propose_resize", "Proposes a new amount of work (working hours) for an event; 0 makes it a milestone.",
            [new("event", P.Int, "The event's id.", required: true, min: 0), new("hours", P.Number, "Working hours.", required: true, min: 0, max: 10000)],
            """{"event":3,"hours":6}""", ProposeResize),
        new("propose_create", "Proposes adding an event for a resource, starting at a time, with an amount of work.",
            [
                new("name", P.Text, "Its name.", required: true),
                new("resource", P.Text, "The resource's name or id.", required: true),
                new("start", P.Date, "When it may start." + DateNote, required: true),
                new("hours", P.Number, "Working hours (0: a milestone).", required: true, min: 0, max: 10000),
            ], """{"name":"Client call","resource":"Ana","start":"2026-12-15T14:00","hours":1}""", ProposeCreate),
        new("propose_remove", "Proposes removing an event (what waited for it is rescheduled).",
            [new("event", P.Int, "The event's id.", required: true, min: 0)], """{"event":3}""", ProposeRemove),
        new("propose_level", "Proposes levelling: delays events until no resource has two at once, keeping dependencies and calendars, for events starting in a range and on some resources.",
            [
                new("from", P.Date, "Only events that start after this." + DateNote),
                new("to", P.Date, "Only events that start before this." + DateNote),
                new("resources", P.Strings, "Only these resources (names or ids)."),
            ], """{"from":"2026-12-14","to":"2026-12-31"}""", ProposeLevel) { RunAsync = ProposeLevelAsync },
        new("propose_resolve", "Proposes the smallest change that clears one problem from list_conflicts.",
            [new("conflict", P.Text, "The problem's key from list_conflicts (e.g. \"overlap:3:7\").", required: true)], """{"conflict":"overlap:3:7"}""", ProposeResolve) { RunAsync = ProposeResolveAsync },
        new("propose_fit", "Proposes moving an event into the soonest free slot long enough for it, for its resource or for resources named.",
            [
                new("event", P.Int, "The event's id.", required: true, min: 0),
                new("resources", P.Strings, "Resources that must be free (default: its own)."),
                new("from", P.Date, "Look from here (default: now)." + DateNote),
                new("to", P.Date, "Look until here (default: four weeks on)." + DateNote),
                new("day_from_hour", P.Int, "Only from this hour of the day.", min: 0, max: 23),
                new("day_to_hour", P.Int, "Only until this hour of the day.", min: 1, max: 24),
            ], """{"event":3,"from":"2026-12-14"}""", ProposeFit) { RunAsync = ProposeFitAsync },
        new("select_events", "Selects events on the person's screen and brings the first into view.",
            [new("events", P.Ints, "Event ids.", required: true)], """{"events":[3,7]}""", SelectEvents),
        new("go_to_date", "Shows a date on the person's screen.", [new("date", P.Date, "The date." + DateNote, required: true)], """{"date":"2026-12-18"}""", GoToDate),
        new("accept_proposal", "Asks to apply a proposal (one undo step). Unless the host allows it, the person accepts it themselves: the answer is then \"waiting_for_person\".",
            [new("proposal", P.Text, "The proposal's id from a propose_ answer.", required: true)], """{"proposal":"p1"}""", AcceptProposal),
        new("reject_proposal", "Drops a proposal; nothing changes.",
            [new("proposal", P.Text, "The proposal's id.", required: true)], """{"proposal":"p1"}""", RejectProposal),
    ];

    // ---- arguments ------------------------------------------------------------------------------------------------------------

    internal sealed class Args(ScheduleTools tools, JsonElement input)
    {
        public bool Has(string name) => input.TryGetProperty(name, out _);

        public string? Str(string name) => input.TryGetProperty(name, out var v) ? v.GetString() : null;

        public int? Int(string name) => input.TryGetProperty(name, out var v) ? v.GetInt32() : null;

        public double? Num(string name) => input.TryGetProperty(name, out var v) ? v.GetDouble() : null;

        public bool? Bool(string name) => input.TryGetProperty(name, out var v) ? v.GetBoolean() : null;

        public string[]? Strs(string name) => input.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetString()!).ToArray() : null;

        public int[]? Ints(string name) => input.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetInt32()).ToArray() : null;

        /// <summary>A date argument, in the schedule's own time (from the display zone).</summary>
        public DateTime? Date(string name) => Str(name) is { } s && TryDate(s, out var t) ? tools._a.Schedule.FromDisplay(t) : null;

        public int Event(string name = "event")
        {
            var id = Int(name) ?? -1;
            return tools._a.Live(id) ? id : throw new ToolError("not_found", "There is no event " + TimeText.Int(id) + ". Use find_events for ids.", name);
        }

        public int Resource(string text, string field) => tools.FindResource(text) ?? throw new ToolError("not_found",
            "There is no resource “" + text + "”. Resources: " + string.Join(", ", tools._a.Schedule.Resources.Where(r => !r.IsRemoved).Take(30).Select(r => r.Name)) + ".", field);

        public int[]? Resources(string name) => Strs(name)?.Select(r => Resource(r, name)).ToArray();
    }

    /// <summary>A resource by id ("3") or name (case and accents ignored; a unique start of a name will do), or null.</summary>
    public int? FindResource(string text)
    {
        var s = _a.Schedule;
        if (TimeText.TryInt(text.AsSpan().Trim(), out var id) && _a.LiveResource(id))
        {
            return id;
        }

        var want = Words.Fold(text);
        int? starts = null;
        var count = 0;
        for (var r = 0; r < s.Resources.Count; r++)
        {
            if (!_a.LiveResource(r))
            {
                continue;
            }

            var name = Words.Fold(s.Resources[r].Name);
            if (name == want)
            {
                return r;
            }

            if (name.StartsWith(want.TrimEnd(), StringComparison.Ordinal))
            {
                starts = r;
                count++;
            }
        }

        return count == 1 ? starts : null;
    }

    // ---- answers --------------------------------------------------------------------------------------------------------------

    private string Iso(DateTime t) => Words.Iso(_a.Schedule.ToDisplay(t));

    private static double H(TimeSpan d) => Math.Round(d.TotalHours * 100) / 100;

    private int Limit(Args a, int fallback) => Math.Min(a.Int("limit") ?? fallback, 200);

    // Serializes, dropping items from the end of the list until the answer fits MaxChars.
    private string Fit<T>(T dto, Func<T, int> count, Action<T> dropLast, Action<T> mark)
        where T : IJsonWritable
    {
        var json = JsonWriter.Of(dto);
        var marked = false;
        while (json.Length > _o.MaxChars && count(dto) > 0)
        {
            dropLast(dto);
            if (!marked)
            {
                mark(dto);
                marked = true;
            }

            json = JsonWriter.Of(dto);
        }

        return json;
    }

    private string Page(PageDto dto, int offset) => Fit(dto,
        d => d.Events?.Count ?? d.Conflicts?.Count ?? 0,
        d =>
        {
            if (d.Events is { Count: > 0 } e)
            {
                e.RemoveAt(e.Count - 1);
            }
            else if (d.Conflicts is { Count: > 0 } c)
            {
                c.RemoveAt(c.Count - 1);
            }

            d.NextOffset = offset + (d.Events?.Count ?? d.Conflicts?.Count ?? 0);
        },
        d => d.Truncated = true);

    private EventDto Event(EventMatch m) => new()
    {
        Id = m.EventId, Name = m.Name, Resource = m.Resource, Start = Iso(m.Start), End = Iso(m.End), Status = StatusName(m.Status),
        Done = m.PercentDone > 0 ? (int)Math.Round(m.PercentDone * 100) : null, Conflict = m.Conflict ? true : null, Milestone = m.IsMilestone ? true : null,
    };

    private static string StatusName(EventStatus s) =>
        (s & EventStatus.Late) != 0 ? "late" : (s & EventStatus.AtRisk) != 0 ? "at_risk" : (s & EventStatus.Done) != 0 ? "done"
        : (s & EventStatus.InProgress) != 0 ? "in_progress" : "not_started";

    private static EventStatus StatusOf(string s) => s switch
    {
        "late" => EventStatus.Late, "at_risk" => EventStatus.AtRisk, "done" => EventStatus.Done, "in_progress" => EventStatus.InProgress, _ => EventStatus.NotStarted,
    };

    private string FindEvents(Args a)
    {
        var limit = Math.Min(Limit(a, _o.MaxItems), 200);
        var offset = a.Int("offset") ?? 0;
        var status = EventStatus.None;
        foreach (var s in a.Strs("status") ?? [])
        {
            status |= StatusOf(s);
        }

        var r = Keep(_a.FindEvents(new EventQuery
        {
            Text = a.Str("text"), ResourceIds = a.Resources("resources"), From = a.Date("from"), To = a.Date("to"), Status = status,
            HasConflict = a.Bool("has_conflict"), IsCritical = a.Bool("is_critical"), IsMilestone = a.Bool("is_milestone"), Repeating = a.Bool("repeating"),
            MinDuration = a.Num("min_hours") is double mn ? TimeSpan.FromHours(mn) : null, MaxDuration = a.Num("max_hours") is double mx ? TimeSpan.FromHours(mx) : null,
            Sort = a.Str("sort") switch { "end" => EventSort.End, "name" => EventSort.Name, "duration" => EventSort.Duration, "slack" => EventSort.Slack, _ => EventSort.Start },
            Descending = a.Bool("descending") ?? false, Limit = limit, Offset = offset,
        }));
        var dto = new PageDto
        {
            Summary = r.Summary, Total = r.Total, Offset = offset, Events = r.Events.Select(Event).ToList(),
            NextOffset = offset + r.Events.Count < r.Total ? offset + r.Events.Count : null,
        };
        return Page(dto, offset);
    }

    private string FindFreeTime(Args a)
    {
        var ids = a.Resources("resources")!;
        HourRange? hours = null;
        if (a.Int("day_from_hour") is int hf || a.Int("day_to_hour") is int)
        {
            var from = a.Int("day_from_hour") ?? 0;
            var to = a.Int("day_to_hour") ?? 24;
            if (to <= from)
            {
                throw new ToolError("bad_input", "“day_to_hour” must be after “day_from_hour”.", "day_to_hour");
            }

            hours = new HourRange(from, to);
        }

        var r = Keep(_a.FindFreeTime(new FreeTimeQuery
        {
            ResourceIds = ids, Duration = TimeSpan.FromHours(a.Num("hours")!.Value), From = a.Date("from"), To = a.Date("to"),
            WorkingTimeOnly = a.Bool("working_time_only") ?? true, Hours = hours, Limit = Math.Min(a.Int("limit") ?? 10, 100),
        }));
        var dto = new FreeDto
        {
            Summary = r.Summary, Resources = ids.Select(_a.ResourceName).ToArray(),
            Slots = r.Slots.Select(s => new SlotDto { Start = Iso(s.Start), End = Iso(s.End), Hours = H(s.Length) }).ToList(),
        };
        return Fit(dto, d => d.Slots.Count, d => d.Slots.RemoveAt(d.Slots.Count - 1), _ => { });
    }

    private string LoadSummary(Args a)
    {
        var from = a.Date("from")!.Value;
        var to = a.Date("to")!.Value;
        if (to <= from)
        {
            throw new ToolError("bad_input", "“to” must be after “from”.", "to");
        }

        if (to - from > TimeSpan.FromDays(400))
        {
            throw new ToolError("bad_input", "The range may be at most 400 days.", "to");
        }

        var r = Keep(_a.LoadSummary(from, to, a.Resources("resources")));
        var lines = r.Resources.OrderByDescending(l => l.Percent).ToList();
        var dto = new LoadDto
        {
            Summary = r.Summary, From = Iso(from), To = Iso(to), BookedHours = H(r.TotalBooked), CapacityHours = H(r.TotalCapacity), Percent = r.TotalPercent,
            Busiest = r.Busiest?.Name, Quietest = r.Quietest?.Name,
            Resources = lines.Take(Math.Max(_o.MaxItems, 1) * 2).Select(l => new LoadLineDto
            {
                Resource = l.Name, ResourceId = l.ResourceId, BookedHours = H(l.Booked), CapacityHours = H(l.Capacity), Percent = l.Percent,
                OverloadedDays = l.OverloadedDays.Count == 0 ? null : l.OverloadedDays.Take(31).Select(TimeText.Iso).ToArray(),
            }).ToList(),
        };
        if (dto.Resources.Count < lines.Count)
        {
            dto.Truncated = true;
        }

        return Fit(dto, d => d.Resources.Count, d => d.Resources.RemoveAt(d.Resources.Count - 1), d => d.Truncated = true);
    }

    private ConflictDto Conflict(ScheduleConflict c) => new()
    {
        Key = c.Key, Kind = c.Kind switch
        {
            ScheduleConflictKind.Overlap => "overlap", ScheduleConflictKind.BrokenLink => "broken_link", ScheduleConflictKind.MissedDeadline => "missed_deadline",
            ScheduleConflictKind.Constraint => "date_rule", _ => "outside_range",
        },
        Events = c.EventIds.ToArray(), Resource = c.ResourceId is int r ? _a.ResourceName(r) : null, Start = Iso(c.Start), End = Iso(c.End), Reason = c.Reason,
    };

    private string ListConflicts(Args a)
    {
        var r = Keep(_a.Conflicts(a.Date("from"), a.Date("to")));
        var offset = a.Int("offset") ?? 0;
        var limit = Limit(a, _o.MaxItems);
        var page = r.Conflicts.Skip(offset).Take(limit).Select(Conflict).ToList();
        var dto = new PageDto
        {
            Summary = r.Summary, Total = r.Conflicts.Count, Offset = offset, Conflicts = page,
            NextOffset = offset + page.Count < r.Conflicts.Count ? offset + page.Count : null,
        };
        return Page(dto, offset);
    }

    private StepDto Step(CriticalStep s) => new() { Id = s.EventId, Name = s.Name, Start = Iso(s.Start), End = Iso(s.End), SlackHours = H(s.Slack) };

    private string CriticalPath(Args a)
    {
        var r = Keep(_a.CriticalPath());
        var limit = Limit(a, _o.MaxItems);
        var dto = new CriticalDto
        {
            Summary = r.Summary, ProjectEnd = Iso(r.ProjectEnd), Chain = r.Chain.Take(limit).Select(Step).ToList(),
            NearlyCritical = r.NearlyCritical.Take(5).Select(Step).ToList(), Truncated = r.Chain.Count > limit ? true : null,
        };
        return Fit(dto, d => d.Chain.Count, d => d.Chain.RemoveAt(d.Chain.Count - 1), d => d.Truncated = true);
    }

    private PlaceDto Place(EventState s) => new() { Resource = _a.ResourceName(s.ResourceId), Start = Iso(s.Start), End = Iso(s.End) };

    private string WhatChanged(Args a)
    {
        var r = Keep(a.Int("since_revision") is int rev ? _a.WhatChanged(rev) : a.Date("since_time") is DateTime t ? _a.WhatChanged(t)
            : throw new ToolError("bad_input", "Give “since_revision” or “since_time”.", "since_time"));
        var dto = new ChangesDto
        {
            Summary = r.Summary, Revision = r.Revision,
            Changes = r.Changes.Take(_o.MaxItems).Select(c => new ChangeDto
            {
                Id = c.EventId, Name = c.Name, Text = c.Text,
                Kinds = AllKinds.Where(k => (c.Kinds & k) != 0).Select(KindName).ToArray(),
                Before = c.Before is { } b ? Place(b) : null, After = c.After is { } af ? Place(af) : null,
            }).ToList(),
            Truncated = r.Changes.Count > _o.MaxItems ? true : null,
        };
        return Fit(dto, d => d.Changes.Count, d => d.Changes.RemoveAt(d.Changes.Count - 1), d => d.Truncated = true);
    }

    // Names written out (an enum's ToString needs type names, which the download leaves out).
    private static string FactName(FactKind k) => k switch
    {
        FactKind.When => "when", FactKind.NotBefore => "not_before", FactKind.DateRule => "date_rule", FactKind.Pinned => "pinned", FactKind.WaitsFor => "waits_for",
        FactKind.ProjectStart => "project_start", FactKind.CalendarGap => "calendar_gap", FactKind.Span => "span", FactKind.Slack => "slack",
        FactKind.Critical => "critical", FactKind.Blocks => "blocks", FactKind.Deadline => "deadline", FactKind.Conflict => "conflict", _ => "progress",
    };

    private static string ChangeName(ProposalKind k) => k switch
    {
        ProposalKind.Move => "move", ProposalKind.Reassign => "reassign", ProposalKind.Resize => "resize", ProposalKind.Create => "create",
        ProposalKind.Remove => "remove", _ => "level",
    };

    private static string KindName(ChangeKinds k) => k switch
    {
        ChangeKinds.Created => "created", ChangeKinds.Moved => "moved", ChangeKinds.Resized => "resized", ChangeKinds.Reassigned => "reassigned",
        ChangeKinds.Removed => "removed", _ => "renamed",
    };

    private string Explain(Args a)
    {
        var r = Keep(_a.Explain(a.Event()));
        var dto = new ExplainDto
        {
            Summary = r.Summary, Id = r.EventId, Status = StatusName(r.Status), DrivenBy = r.DrivenBy, SlackHours = H(r.Slack), Critical = r.Critical,
            Blocks = r.Blocks.ToArray(),
            Facts = r.Facts.Select(f => new FactDto
            {
                Kind = FactName(f.Kind), Text = f.Sentence, Event = f.EventId,
                Time = f.Time is DateTime t ? Iso(t) : null,
            }).ToList(),
        };
        return Fit(dto, d => d.Facts.Count, d => d.Facts.RemoveAt(d.Facts.Count - 1), _ => { });
    }

    // ---- proposals --------------------------------------------------------------------------------------------------------------

    private T Keep<T>(T result)
        where T : AssistantResult
    {
        LastResult = result;
        return result;
    }

    private string Answer(Proposal p)
    {
        Keep(p);
        var dto = new ProposalDto { Proposal = p.Id, Summary = p.Summary };
        if (p.Refused)
        {
            dto.Refused = true;
            dto.Reason = p.Reason;
            return JsonWriter.Of(dto);
        }

        dto.Changes = p.Changes.Take(_o.MaxItems).Select(c => new ChangeDto
        {
            Id = c.EventId, Name = c.Name, Kind = ChangeName(c.Kind), KnockOn = c.KnockOn ? true : null,
            Before = c.Before is { } b ? Place(b) : null, After = c.After is { } af ? Place(af) : null,
        }).ToList();
        dto.MoreChanges = p.Changes.Count > dto.Changes.Count ? p.Changes.Count - dto.Changes.Count : null;
        dto.Clears = p.Removes.Count > 0 ? p.Removes.Take(_o.MaxItems).Select(c => c.Key).ToArray() : null;
        dto.Makes = p.Creates.Count > 0 ? p.Creates.Take(_o.MaxItems).Select(c => c.Key).ToArray() : null;
        if (p.EndAfter != p.EndBefore)
        {
            dto.ProjectEndBefore = Iso(p.EndBefore);
            dto.ProjectEndAfter = Iso(p.EndAfter);
        }

        dto.Next = "Nothing has changed yet. Show it to the person; accept_proposal with \"" + p.Id + "\" applies it" + (_o.RequireHumanAccept ? " once the person agrees." : ".");
        return Fit(dto, d => d.Changes!.Count, d =>
        {
            d.Changes!.RemoveAt(d.Changes.Count - 1);
            d.MoreChanges = (d.MoreChanges ?? 0) + 1;
        }, _ => { });
    }

    private string ProposeMove(Args a) => Answer(_a.ProposeMove(a.Event(), a.Date("start")!.Value, a.Str("resource") is { } r ? a.Resource(r, "resource") : null));

    private string ProposeReassign(Args a) => Answer(_a.ProposeReassign(a.Event(), a.Resource(a.Str("resource")!, "resource")));

    private string ProposeResize(Args a) => Answer(_a.ProposeResize(a.Event(), TimeSpan.FromHours(a.Num("hours")!.Value)));

    private string ProposeCreate(Args a) => Answer(_a.ProposeCreate(a.Str("name")!, a.Resource(a.Str("resource")!, "resource"), a.Date("start")!.Value, TimeSpan.FromHours(a.Num("hours")!.Value)));

    private string ProposeRemove(Args a) => Answer(_a.ProposeRemove(a.Event()));

    private string ProposeLevel(Args a) => Answer(_a.ProposeLevel(a.Date("from"), a.Date("to"), a.Resources("resources")));

    private async Task<string> ProposeLevelAsync(Args a, CancellationToken cancel) =>
        Answer(await _a.ProposeLevelAsync(a.Date("from"), a.Date("to"), a.Resources("resources"), null, cancel));

    private string ProposeResolve(Args a) => Answer(_a.ProposeResolve(ConflictKey(a)));

    private async Task<string> ProposeResolveAsync(Args a, CancellationToken cancel) => Answer(await _a.ProposeResolveAsync(ConflictKey(a), null, cancel));

    private string ConflictKey(Args a)
    {
        var key = a.Str("conflict")!;
        if (!_a.Conflicts().Conflicts.Any(c => c.Key == key))
        {
            throw new ToolError("not_found", "There is no problem “" + key + "” now. Use list_conflicts for keys.", "conflict");
        }

        return key;
    }

    private string ProposeFit(Args a) => Answer(_a.ProposeFit(a.Event(), FitQuery(a)));

    private async Task<string> ProposeFitAsync(Args a, CancellationToken cancel) => Answer(await _a.ProposeFitAsync(a.Event(), FitQuery(a), null, cancel));

    private static FreeTimeQuery FitQuery(Args a)
    {
        HourRange? hours = a.Int("day_from_hour") is not null || a.Int("day_to_hour") is not null
            ? (a.Int("day_to_hour") ?? 24) > (a.Int("day_from_hour") ?? 0) ? new HourRange(a.Int("day_from_hour") ?? 0, a.Int("day_to_hour") ?? 24)
                : throw new ToolError("bad_input", "“day_to_hour” must be after “day_from_hour”.", "day_to_hour")
            : null;
        return new FreeTimeQuery
        {
            ResourceIds = a.Resources("resources") ?? Array.Empty<int>(), From = a.Date("from"), To = a.Date("to"), Hours = hours,
        };
    }

    private Proposal Proposal(Args a) => _a.FindProposal(a.Str("proposal")!)
        ?? throw new ToolError("not_found", "There is no open proposal “" + a.Str("proposal") + "”.", "proposal");

    private string AcceptProposal(Args a)
    {
        var p = Proposal(a);
        if (p.Refused)
        {
            throw new ToolError("refused", p.Summary, "proposal");
        }

        if (_o.RequireHumanAccept)
        {
            _o.OnAcceptRequested?.Invoke(new ProposalArgs(p, false));
            return JsonWriter.Of(new DoneDto { Summary = _a.W(AssistantText.WaitingForPerson), Status = "waiting_for_person", Proposal = p.Id });
        }

        var done = ProposalPreview.Current is { } preview && preview.Proposal == p ? preview.Accept() : _a.Accept(p);
        return done
            ? JsonWriter.Of(new DoneDto { Summary = _a.F(AssistantText.Accepted, p.Label), Status = "accepted", Proposal = p.Id, Events = p.EventIds.ToArray() })
            : throw new ToolError("refused", _a.W(AssistantText.RefusedReadOnly), "proposal");
    }

    private string RejectProposal(Args a)
    {
        var p = Proposal(a);
        _a.Reject(p);
        return JsonWriter.Of(new DoneDto { Summary = _a.F(AssistantText.Rejected, p.Label), Status = "rejected", Proposal = p.Id });
    }

    private string SelectEvents(Args a)
    {
        var ids = a.Ints("events")!.Where(_a.Live).Distinct().ToArray();
        if (ids.Length == 0)
        {
            throw new ToolError("not_found", "None of these events is there.", "events");
        }

        if (_a.Model is { } m)
        {
            m.SelectMany(ids);
            m.GoTo(_a.Schedule.Events[ids[0]].Start);
        }

        if (_o.Calendar is { } c)
        {
            c.GoTo(_a.Schedule.ToDisplay(_a.Schedule.Events[ids[0]].Start).Date);
        }

        _o.OnSelect?.Invoke(ids);
        return JsonWriter.Of(new DoneDto { Summary = _a.P(AssistantText.FoundMany, ids.Length, TimeText.Int(ids.Length)), Status = "selected", Events = ids });
    }

    private string GoToDate(Args a)
    {
        var t = a.Date("date")!.Value;
        _a.Model?.GoTo(t);
        _o.Calendar?.GoTo(_a.Schedule.ToDisplay(t).Date);
        _o.OnGoToDate?.Invoke(t);
        return JsonWriter.Of(new DoneDto { Summary = _a.When(t), Status = "shown", Date = Iso(t) });
    }
}
