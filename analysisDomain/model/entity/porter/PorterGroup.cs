using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.analysisDomain.model.entity.porter;

[Table("tblPorterGroup", Schema = "analysis")]
public class PorterGroup : AnalysisAuditEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("PorterGroupId")]
    public override long Id { get; set; }

    [Required]
    [Column("Title")]
    public string Title { get; set; } = string.Empty;

    [Column("PlanId")]
    public long? PlanId { get; set; }

    [ForeignKey(nameof(PlanId))]
    public PlanPeriod? PlanPeriod { get; set; }
}
