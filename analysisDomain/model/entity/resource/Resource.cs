using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.analysisDomain.model.entity.resource;

[Table("tblResource", Schema = "analysis")]
public class Resource : AnalysisAuditEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("ResourceId")]
    public override long Id { get; set; }

    [Required]
    [Column("title", TypeName = "nchar(500)")]
    public string Title { get; set; } = string.Empty;

    [Column("LevelId")]
    public long? PlaningLevelId { get; set; }

    [ForeignKey(nameof(PlaningLevelId))]
    public PlaningLevel? PlaningLevel { get; set; }

    // Java property "resource" (a member cannot share its enclosing type's name in C#)
    [Column("Resource")]
    public bool? IsResource { get; set; }

    [Column("ExistanceStatus")]
    public bool ExistenceStatus { get; set; }

    [Column("PlanId")]
    public long? PlanId { get; set; }

    [ForeignKey(nameof(PlanId))]
    public PlanPeriod? PlanPeriod { get; set; }

    [Column("Power")]
    public long Power { get; set; }

    [Column("Importance")]
    public long? Importance { get; set; }

    [Column("Valuable")]
    public bool? Valuable { get; set; }

    [Column("Rare")]
    public bool? Rare { get; set; }

    [Column("CostlyInitiate")]
    public bool? CostlyInitiate { get; set; }

    [Column("Organize")]
    public bool? Organize { get; set; }

    [Column("CompetencyResult")]
    [MaxLength(200)]
    public string? CompetencyResult { get; set; }
}
