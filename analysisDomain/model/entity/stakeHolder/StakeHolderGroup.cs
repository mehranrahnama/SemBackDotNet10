using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.analysisDomain.model.entity.stakeHolder;

[Table("tblStakeHolderGroup", Schema = "analysis")]
public class StakeHolderGroup : AnalysisAuditEntity
{
    public StakeHolderGroup()
    {
    }

    public StakeHolderGroup(string stakeHolderGroupTitle)
    {
        StakeHolderGroupTitle = stakeHolderGroupTitle;
    }

    public StakeHolderGroup(string stakeHolderGroupTitle, PlanPeriod? planPeriod)
    {
        StakeHolderGroupTitle = stakeHolderGroupTitle;
        PlanPeriod = planPeriod;
    }

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("StakeHolderGroupId")]
    public override long Id { get; set; }

    [Required]
    [Column("StakeHolderGroupTitle")]
    public string StakeHolderGroupTitle { get; set; } = string.Empty;

    [Column("PlanId")]
    public long? PlanId { get; set; }

    [ForeignKey(nameof(PlanId))]
    public PlanPeriod? PlanPeriod { get; set; }
}
