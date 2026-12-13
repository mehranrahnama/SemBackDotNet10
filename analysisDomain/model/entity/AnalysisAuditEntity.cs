using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using SemBackDotNet10.Base.Model.Entity;

namespace SemBackDotNet10.analysisDomain.model.entity;

/// <summary>Audit fields for the legacy analysis tables with nullable timestamps and version.</summary>
public abstract class AnalysisAuditEntity : IIdentityCapable<long>
{
    public abstract long Id { get; set; }

    [JsonIgnore, Column("createdDate", TypeName = "datetime")]
    public DateTime? CreatedDate { get; set; }

    [JsonIgnore, Column("modifiedDate", TypeName = "datetime")]
    public DateTime? ModifiedDate { get; set; }

    [JsonIgnore, ConcurrencyCheck, Column("version")]
    public long? Version { get; set; } = 0;

    [Column("createdBy")]
    public long? CreatedById { get; set; }

    [Column("modifiedBy")]
    public long? ModifiedById { get; set; }
}
