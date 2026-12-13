using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SemBackDotNet10.actionDomain.controller.dto;

/// <summary>Transport contract for a request to create or edit an action plan.</summary>
public class RequestActionPlanDto
{
    [JsonPropertyName("id")] public long? Id { get; set; }
    [JsonPropertyName("actionPlanCatalogId")] public long? ActionPlanCatalogId { get; set; }
    [JsonPropertyName("planingLevelId")] public long? PlaningLevelId { get; set; }
    [JsonPropertyName("payeshgarId")] public long? PayeshgarId { get; set; }
    [JsonPropertyName("modirId")] public long? ModirId { get; set; }
    [JsonPropertyName("planPeriodId")] public long? PlanPeriodId { get; set; }
    [JsonPropertyName("type")] public long? Type { get; set; }
    [JsonPropertyName("objectIdList")] public List<long?>? ObjectIdList { get; set; }
    [JsonPropertyName("strategyObjectId")] public long? StrategyObjectId { get; set; }
    [JsonPropertyName("confirmstatus")] public long? Confirmstatus { get; set; }
    [JsonPropertyName("outCome")] public string? OutCome { get; set; }
    [JsonPropertyName("yearStartPcn")] public decimal? YearStartPcn { get; set; }
    [JsonPropertyName("yearCompletePcn")] public decimal? YearCompletePcn { get; set; }
    [JsonPropertyName("coWorkersId")] public List<long?>? CoWorkersId { get; set; }
    [JsonPropertyName("beneficiariesId")] public List<long?>? BeneficiariesId { get; set; }
    [JsonPropertyName("upperLevelStrategyObjectIdByObjectId")]
    public Dictionary<long, long?>? UpperLevelStrategyObjectIdByObjectId { get; set; }
}
