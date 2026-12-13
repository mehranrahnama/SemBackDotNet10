using System.Text.Json.Serialization;

namespace SemBackDotNet10.measureDomain.controller.dto.measureActPlanDtos;

/// <summary>Java response contract for editing a deviation.</summary>
public sealed record MeasureActPlanGetDeviationDto(
    [property: JsonPropertyName("id")] long? Id,
    [property: JsonPropertyName("deviation")] string? Deviation);
