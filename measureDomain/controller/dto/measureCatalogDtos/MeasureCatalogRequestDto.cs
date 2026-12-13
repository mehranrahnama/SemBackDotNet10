namespace SemBackDotNet10.measureDomain.controller.dto.measureCatalogDtos;

// Java's primitive byte defaults to zero. The database stores the value as tinyint.
// Filter is accepted for request compatibility; the Java list service does not use it.
public sealed record MeasureCatalogRequestDto(long? LevelId, byte? MeasureType = null, string? Filter = null);
