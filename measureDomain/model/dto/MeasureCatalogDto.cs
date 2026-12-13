using System.Text.Json.Serialization;
using Common.utils.deserializer;

namespace SemBackDotNet10.measureDomain.model.dto;

/// <summary>معادل MeasureCatalogDto.java — lombok @Getter/@Setter/@NoArgsConstructor در C# به property عمومی تبدیل شد.</summary>
public class MeasureCatalogDto
{
    public long? Id { get; set; }
    public decimal? WorstMin { get; set; }
    public string? TargetTheory { get; set; }
    public bool ZeroTarget { get; set; }
    public bool ZeroInitial { get; set; }
    public Byte? DataType { get; set; }
    public int? MeasurePeriod { get; set; }
    public int? ParentId { get; set; }
    [JsonPropertyName("deleted")]
    public bool IsDeleted { get; set; }
    public long? MeasureConfirmStatus { get; set; }
    public decimal? MeasureMaxValue { get; set; }
    public int? MeasureStatus { get; set; }
    public int? OriginId { get; set; }
    public long? PlaningLevelId { get; set; }
    public long? MeasureRepositoryId { get; set; }
    public long? ModirId { get; set; }
    [JsonConverter(typeof(OptionalLongDeserializer))]
    public long? TashilgarId { get; set; }
    public long? TashilgarHamkarId { get; set; }
    public bool AddToSupremeCom { get; set; }
    public string? TaskUrl { get; set; }
    public string? OutCome { get; set; }
    public string? MeasureName { get; set; }
    // TODO(ctor): سازنده‌ی چندآرگومانی جاوا — به‌صورت object initializer یا سازنده‌ی صریح منتقل شود:
    // 
}
