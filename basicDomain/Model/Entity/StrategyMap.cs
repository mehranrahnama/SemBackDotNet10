using System.ComponentModel.DataAnnotations.Schema;

namespace SemBackDotNet10.basicDomain.Model.Entity;

// Read-only result of dbo.Report_StrategyMap, not an EF-tracked table entity.
public class StrategyMap
{
    [Column("strategymapid")] public int? Id { get; set; }
    [Column("perspectid")] public int? Perspectid { get; set; }
    [Column("desperspectf")] public string? Desperspectf { get; set; }
    [Column("parentid")] public int? ParentId { get; set; }
    [Column("strategyobjectname")] public string? StrategyObjectName { get; set; }
    [Column("strategyobjectpcn")] public decimal? StrategyObjectPcn { get; set; }
}
