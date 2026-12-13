using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.analysisDomain.model.entity.pestel;

[Table("tblPestelGroup", Schema = "analysis")]
public class PestelGroup : AnalysisAuditEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("PestelGroupId")]
    public override long Id { get; set; }

    [Required]
    [Column("Title")]
    public string Title { get; set; } = string.Empty;

    [Column("PlanId")]
    public long? PlanId { get; set; }

    [ForeignKey(nameof(PlanId))]
    public PlanPeriod? PlanPeriod { get; set; }
}
