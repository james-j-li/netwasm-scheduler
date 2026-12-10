using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scheduling.Assistant;

// 0.9.0: what ScheduleTools.Invoke answers, as plain data that System.Text.Json writes through source generation (no
// reflection, trimming safe). Names are snake_case; nulls are left out, so an answer is as short as it can be.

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

internal sealed class ToolSpecDto
{
    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public JsonElement InputSchema { get; set; }
}

internal sealed class ErrorDto
{
    public ErrorBody Error { get; set; } = new();
}

internal sealed class ErrorBody
{
    public string Code { get; set; } = "";

    public string Message { get; set; } = "";

    public string? Field { get; set; }

    public string[]? Tools { get; set; }
}

internal sealed class EventDto
{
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

internal sealed class PageDto
{
    public string Summary { get; set; } = "";

    public int Total { get; set; }

    public int Offset { get; set; }

    public int? NextOffset { get; set; }

    public bool? Truncated { get; set; }

    public List<EventDto>? Events { get; set; }

    public List<ConflictDto>? Conflicts { get; set; }
}

internal sealed class SlotDto
{
    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public double Hours { get; set; }
}

internal sealed class FreeDto
{
    public string Summary { get; set; } = "";

    public string[] Resources { get; set; } = [];

    public List<SlotDto> Slots { get; set; } = new();
}

internal sealed class LoadLineDto
{
    public string Resource { get; set; } = "";

    public int ResourceId { get; set; }

    public double BookedHours { get; set; }

    public double CapacityHours { get; set; }

    public int Percent { get; set; }

    public string[]? OverloadedDays { get; set; }
}

internal sealed class LoadDto
{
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

internal sealed class ConflictDto
{
    public string Key { get; set; } = "";

    public string Kind { get; set; } = "";

    public int[] Events { get; set; } = [];

    public string? Resource { get; set; }

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public string Reason { get; set; } = "";
}

internal sealed class StepDto
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Start { get; set; } = "";

    public string End { get; set; } = "";

    public double SlackHours { get; set; }
}

internal sealed class CriticalDto
{
    public string Summary { get; set; } = "";

    public string ProjectEnd { get; set; } = "";

    public List<StepDto> Chain { get; set; } = new();

    public List<StepDto> NearlyCritical { get; set; } = new();

    public bool? Truncated { get; set; }
}

internal sealed class PlaceDto
{
    public string Resource { get; set; } = "";

    public string Start { get; set; } = "";

    public string End { get; set; } = "";
}

internal sealed class ChangeDto
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string[]? Kinds { get; set; }

    public string? Kind { get; set; }

    public bool? KnockOn { get; set; }

    public string? Text { get; set; }

    public PlaceDto? Before { get; set; }

    public PlaceDto? After { get; set; }
}

internal sealed class ChangesDto
{
    public string Summary { get; set; } = "";

    public long Revision { get; set; }

    public List<ChangeDto> Changes { get; set; } = new();

    public bool? Truncated { get; set; }
}

internal sealed class FactDto
{
    public string Kind { get; set; } = "";

    public string Text { get; set; } = "";

    public int? Event { get; set; }

    public string? Time { get; set; }
}

internal sealed class ExplainDto
{
    public string Summary { get; set; } = "";

    public int Id { get; set; }

    public string Status { get; set; } = "";

    public int? DrivenBy { get; set; }

    public double SlackHours { get; set; }

    public bool Critical { get; set; }

    public int[] Blocks { get; set; } = [];

    public List<FactDto> Facts { get; set; } = new();
}

internal sealed class ProposalDto
{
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

internal sealed class DoneDto
{
    public string Summary { get; set; } = "";

    public string Status { get; set; } = "";

    public string? Proposal { get; set; }

    public int[]? Events { get; set; }

    public string? Date { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<ToolSpecDto>))]
[JsonSerializable(typeof(ErrorDto))]
[JsonSerializable(typeof(PageDto))]
[JsonSerializable(typeof(FreeDto))]
[JsonSerializable(typeof(LoadDto))]
[JsonSerializable(typeof(CriticalDto))]
[JsonSerializable(typeof(ChangesDto))]
[JsonSerializable(typeof(ExplainDto))]
[JsonSerializable(typeof(ProposalDto))]
[JsonSerializable(typeof(DoneDto))]
internal sealed partial class ToolJsonContext : JsonSerializerContext
{
}
