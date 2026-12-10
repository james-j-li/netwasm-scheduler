namespace Scheduling.Assistant;

// 0.9.0: what ScheduleTools.Invoke answers, as plain data that writes itself (JsonWriter: no reflection, trimming safe, a
// few KB). Names are snake_case; nulls are left out, so an answer is as short as it can be.

/// <summary>0.9.0: one tool for a model: its name, a plain description and the JSON Schema of its input.</summary>
public sealed class ToolDefinition
{
    internal ToolDefinition(string name, string description, string schema, string sample)
    {
        Name = name;
        Description = description;
        InputSchema = schema;
        SampleInput = sample;
    }

    public string Name { get; }

    public string Description { get; }

    /// <summary>A JSON Schema (an object with properties, required and additionalProperties false), as JSON text.</summary>
    public string InputSchema { get; }

    /// <summary>An input that the schema accepts, as JSON text (for documentation and tests).</summary>
    public string SampleInput { get; }

    public override string ToString() => Name;
}

internal sealed class ToolSpecDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("name", Name);
        w.WriteString("description", Description);
        w.WriteRaw("input_schema", InputSchema);
    }

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public string InputSchema { get; set; } = "{}";
}

internal sealed class ErrorDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.Obj("error", Error);
    }

    public ErrorBody Error { get; set; } = new();
}

internal sealed class ErrorBody : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("code", Code);
        w.WriteString("message", Message);
        w.Opt("field", Field);
        w.Strings("tools", Tools);
    }

    public string Code { get; set; } = "";

    public string Message { get; set; } = "";

    public string? Field { get; set; }

    public string[]? Tools { get; set; }
}

internal sealed class EventDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteNumber("id", Id);
        w.WriteString("name", Name);
        w.WriteString("resource", Resource);
        w.WriteString("start", Start);
        w.WriteString("end", End);
        w.WriteString("status", Status);
        w.Opt("done", Done);
        w.Opt("conflict", Conflict);
        w.Opt("milestone", Milestone);
    }

    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Resource { get; set; } = "";

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public string Status { get; set; } = "";

    public int? Done { get; set; }

    public bool? Conflict { get; set; }

    public bool? Milestone { get; set; }
}

internal sealed class PageDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteNumber("total", Total);
        w.WriteNumber("offset", Offset);
        w.Opt("next_offset", NextOffset);
        w.Opt("truncated", Truncated);
        w.List("events", Events);
        w.List("conflicts", Conflicts);
    }

    public string Summary { get; set; } = "";

    public int Total { get; set; }

    public int Offset { get; set; }

    public int? NextOffset { get; set; }

    public bool? Truncated { get; set; }

    public List<EventDto>? Events { get; set; }

    public List<ConflictDto>? Conflicts { get; set; }
}

internal sealed class SlotDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("start", Start);
        w.WriteString("end", End);
        w.WriteNumber("hours", Hours);
    }

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public double Hours { get; set; }
}

internal sealed class FreeDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.Strings("resources", Resources);
        w.List("slots", Slots);
    }

    public string Summary { get; set; } = "";

    public string[] Resources { get; set; } = [];

    public List<SlotDto> Slots { get; set; } = new();
}

internal sealed class LoadLineDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("resource", Resource);
        w.WriteNumber("resource_id", ResourceId);
        w.WriteNumber("booked_hours", BookedHours);
        w.WriteNumber("capacity_hours", CapacityHours);
        w.WriteNumber("percent", Percent);
        w.Strings("overloaded_days", OverloadedDays);
    }

    public string Resource { get; set; } = "";

    public int ResourceId { get; set; }

    public double BookedHours { get; set; }

    public double CapacityHours { get; set; }

    public int Percent { get; set; }

    public string[]? OverloadedDays { get; set; }
}

internal sealed class LoadDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteString("from", From);
        w.WriteString("to", To);
        w.WriteNumber("booked_hours", BookedHours);
        w.WriteNumber("capacity_hours", CapacityHours);
        w.WriteNumber("percent", Percent);
        w.Opt("busiest", Busiest);
        w.Opt("quietest", Quietest);
        w.List("resources", Resources);
        w.Opt("truncated", Truncated);
    }

    public string Summary { get; set; } = "";

    public string From { get; set; } = "";

    public string To { get; set; } = "";

    public double BookedHours { get; set; }

    public double CapacityHours { get; set; }

    public int Percent { get; set; }

    public string? Busiest { get; set; }

    public string? Quietest { get; set; }

    public List<LoadLineDto> Resources { get; set; } = new();

    public bool? Truncated { get; set; }
}

internal sealed class ConflictDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("key", Key);
        w.WriteString("kind", Kind);
        w.Ints("events", Events);
        w.Opt("resource", Resource);
        w.WriteString("start", Start);
        w.WriteString("end", End);
        w.WriteString("reason", Reason);
    }

    public string Key { get; set; } = "";

    public string Kind { get; set; } = "";

    public int[] Events { get; set; } = [];

    public string? Resource { get; set; }

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public string Reason { get; set; } = "";
}

internal sealed class StepDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteNumber("id", Id);
        w.WriteString("name", Name);
        w.WriteString("start", Start);
        w.WriteString("end", End);
        w.WriteNumber("slack_hours", SlackHours);
    }

    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public double SlackHours { get; set; }
}

internal sealed class CriticalDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteString("project_end", ProjectEnd);
        w.List("chain", Chain);
        w.List("nearly_critical", NearlyCritical);
        w.Opt("truncated", Truncated);
    }

    public string Summary { get; set; } = "";

    public string ProjectEnd { get; set; } = "";

    public List<StepDto> Chain { get; set; } = new();

    public List<StepDto> NearlyCritical { get; set; } = new();

    public bool? Truncated { get; set; }
}

internal sealed class PlaceDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("resource", Resource);
        w.WriteString("start", Start);
        w.WriteString("end", End);
    }

    public string Resource { get; set; } = "";

    public string Start { get; set; } = "";

    public string End { get; set; } = "";
}

internal sealed class ChangeDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteNumber("id", Id);
        w.WriteString("name", Name);
        w.Strings("kinds", Kinds);
        w.Opt("kind", Kind);
        w.Opt("knock_on", KnockOn);
        w.Opt("text", Text);
        w.Obj("before", Before);
        w.Obj("after", After);
    }

    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string[]? Kinds { get; set; }

    public string? Kind { get; set; }

    public bool? KnockOn { get; set; }

    public string? Text { get; set; }

    public PlaceDto? Before { get; set; }

    public PlaceDto? After { get; set; }
}

internal sealed class ChangesDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteNumber("revision", Revision);
        w.List("changes", Changes);
        w.Opt("truncated", Truncated);
    }

    public string Summary { get; set; } = "";

    public long Revision { get; set; }

    public List<ChangeDto> Changes { get; set; } = new();

    public bool? Truncated { get; set; }
}

internal sealed class FactDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("kind", Kind);
        w.WriteString("text", Text);
        w.Opt("event", Event);
        w.Opt("time", Time);
    }

    public string Kind { get; set; } = "";

    public string Text { get; set; } = "";

    public int? Event { get; set; }

    public string? Time { get; set; }
}

internal sealed class ExplainDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteNumber("id", Id);
        w.WriteString("status", Status);
        w.Opt("driven_by", DrivenBy);
        w.WriteNumber("slack_hours", SlackHours);
        w.WriteBoolean("critical", Critical);
        w.Ints("blocks", Blocks);
        w.List("facts", Facts);
    }

    public string Summary { get; set; } = "";

    public int Id { get; set; }

    public string Status { get; set; } = "";

    public int? DrivenBy { get; set; }

    public double SlackHours { get; set; }

    public bool Critical { get; set; }

    public int[] Blocks { get; set; } = [];

    public List<FactDto> Facts { get; set; } = new();
}

internal sealed class ProposalDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("proposal", Proposal);
        w.WriteString("summary", Summary);
        w.Opt("refused", Refused);
        w.Opt("reason", Reason);
        w.List("changes", Changes);
        w.Opt("more_changes", MoreChanges);
        w.Strings("clears", Clears);
        w.Strings("makes", Makes);
        w.Opt("project_end_before", ProjectEndBefore);
        w.Opt("project_end_after", ProjectEndAfter);
        w.Opt("next", Next);
    }

    public string Proposal { get; set; } = "";

    public string Summary { get; set; } = "";

    public bool? Refused { get; set; }

    public string? Reason { get; set; }

    public List<ChangeDto>? Changes { get; set; }

    public int? MoreChanges { get; set; }

    public string[]? Clears { get; set; }

    public string[]? Makes { get; set; }

    public string? ProjectEndBefore { get; set; }

    public string? ProjectEndAfter { get; set; }

    public string? Next { get; set; }
}

internal sealed class DoneDto : IJsonWritable
{
    public void Write(JsonWriter w)
    {
        w.WriteString("summary", Summary);
        w.WriteString("status", Status);
        w.Opt("proposal", Proposal);
        w.Ints("events", Events);
        w.Opt("date", Date);
    }

    public string Summary { get; set; } = "";

    public string Status { get; set; } = "";

    public string? Proposal { get; set; }

    public int[]? Events { get; set; }

    public string? Date { get; set; }
}
