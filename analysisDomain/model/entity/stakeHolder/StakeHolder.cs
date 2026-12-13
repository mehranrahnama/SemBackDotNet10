using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using SemBackDotNet10.analysisDomain.model.entity.enums;

namespace SemBackDotNet10.analysisDomain.model.entity.stakeHolder;

[Table("tblStakeHolder", Schema = "analysis")]
public class StakeHolder : AnalysisAuditEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("StakeHolderId")]
    public override long Id { get; set; }

    [Column("StakeHolderGroupId")]
    public long? StakeHolderGroupId { get; set; }

    [ForeignKey(nameof(StakeHolderGroupId))]
    public StakeHolderGroup? StakeHolderGroup { get; set; }

    [Required]
    [Column("StakeHolderTitle")]
    public string StakeHolderTitle { get; set; } = string.Empty;

    [Column("Power")]
    public double? Power { get; set; }

    [Column("Interest")]
    public double? Interest { get; set; }

    [Column("BehaviorStrategy")]
    public BehaviorStrategy? BehaviorStrategy { get; set; }
}
