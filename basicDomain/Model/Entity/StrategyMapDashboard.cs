using System.ComponentModel.DataAnnotations.Schema;

namespace SemBackDotNet10.basicDomain.Model.Entity;

// Read-only result of dbo.Report_StrategyMapDashboard.
public class StrategyMapDashboard
{
    [Column("strategymapdashboardid")] public int? Id { get; set; }
    [Column("perspectdes")] public string? Perspectdes { get; set; }
    [Column("strategyobjectcounteachperspective")] public int? Strategyobjectcounteachperspective { get; set; }
    [Column("summeasureweightfromeachperspective")] public decimal? Summeasureweightfromeachperspective { get; set; }
    [Column("summeasureweighttoeachperspective")] public decimal? Summeasureweighttoeachperspective { get; set; }
    [Column("summeasureweightkoleachperspective")] public decimal? Summeasureweightkoleachperspective { get; set; }
    [Column("pcneachperspective")] public decimal? Pcneachperspective { get; set; }
    [Column("pcnfrom")] public decimal? Pcnfrom { get; set; }
    [Column("pcnto")] public decimal? Pcnto { get; set; }
    [Column("pcnkol")] public decimal? Pcnkol { get; set; }
    [Column("strategyobjectcountkol")] public int? Strategyobjectcountkol { get; set; }

    // Legacy JSON fields: the procedure in db.sql does not return these columns.
    [NotMapped] public long? Pcnobjectscountbellow70 { get; set; }
    [NotMapped] public long? Pcnobjectscountbetween70to90 { get; set; }
    [NotMapped] public long? Pcnobjectscountbetween90to110 { get; set; }
    [NotMapped] public long? Pcnobjectscountmorethan110 { get; set; }
    [NotMapped] public long? Pcnobjectscountnottimepayesh { get; set; }
}
