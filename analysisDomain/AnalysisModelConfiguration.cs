using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SemBackDotNet10.analysisDomain.model.entity;
using SemBackDotNet10.analysisDomain.util;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.analysisDomain;

public static class AnalysisModelConfiguration
{
    private const string EntityNamespacePrefix = "SemBackDotNet10.analysisDomain.model.entity.";

    internal static void ApplyTimestamps(ChangeTracker changeTracker, DateTime utcNow)
    {
        foreach (var entry in changeTracker.Entries<AnalysisAuditEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedDate ??= utcNow;
                entry.Entity.ModifiedDate ??= utcNow;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(x => x.CreatedDate).IsModified = false;
                entry.Property(x => x.ModifiedDate).CurrentValue = utcNow;
                entry.Property(x => x.ModifiedDate).IsModified = true;
            }
        }
    }

    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlanPeriod>().HasAlternateKey(x => x.PlanId);

        var entityTypes = typeof(AnalysisModelConfiguration).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Namespace != null
                        && t.Namespace.StartsWith(EntityNamespacePrefix, StringComparison.Ordinal)
                        && t.Namespace != EntityNamespacePrefix + "enums"
                        && t.GetCustomAttributes(typeof(TableAttribute), false).Length > 0);

        foreach (var type in entityTypes)
        {
            var builder = modelBuilder.Entity(type);
            if (typeof(AnalysisAuditEntity).IsAssignableFrom(type))
            {
                builder.Property(nameof(AnalysisAuditEntity.Id)).HasConversion<int>();
                builder.Property(nameof(AnalysisAuditEntity.CreatedById)).HasConversion<int>();
                builder.Property(nameof(AnalysisAuditEntity.ModifiedById)).HasConversion<int>();
                if (type.GetProperty("PlanId") != null)
                    builder.Property("PlanId").HasConversion<int>();
            }
            else
            {
                builder.Ignore("CreatedBy");
                builder.Ignore("ModifiedBy");
            }

            if (type.GetProperty("PlanPeriod") != null && type.GetProperty("PlanId") != null)
            {
                builder.HasOne(typeof(PlanPeriod), "PlanPeriod")
                    .WithMany()
                    .HasForeignKey("PlanId")
                    .HasPrincipalKey(nameof(PlanPeriod.PlanId))
                    .OnDelete(DeleteBehavior.NoAction);
            }
        }

        modelBuilder.Entity<model.entity.pestel.Pestel>().Property(x => x.Impact).HasConversion<string>();
        modelBuilder.Entity<model.entity.pestel.Pestel>().Property(x => x.Uncertainty).HasConversion<string>();
        var stakeholder = modelBuilder.Entity<model.entity.stakeHolder.StakeHolder>();
        stakeholder.Property(x => x.StakeHolderGroupId).HasConversion<int>().IsRequired();
        stakeholder.Property(x => x.Power).HasConversion<string>().HasMaxLength(200);
        stakeholder.Property(x => x.Interest).HasConversion<string>().HasMaxLength(200);
        stakeholder.Property(x => x.BehaviorStrategy).HasConversion<string>();
        modelBuilder.Entity<model.entity.stakeHolder.StakeHolderGroup>().Property(x => x.PlanId).IsRequired();
        var needPriority = modelBuilder.Entity<model.entity.stakeHolder.StakeholderNeedsPriority>();
        needPriority.Property(x => x.Id).HasConversion(v => checked((int)v), v => (long)v);
        needPriority.Property(x => x.StakeHolderId).HasConversion(v => checked((int)v), v => (long)v);
        needPriority.Property(x => x.Importance).HasConversion(v => checked((byte)v), v => (long)v).HasColumnType("tinyint");
        // Preserve the integral Java/DTO contract while reading SQL Server float (double).
        needPriority.Property(x => x.Impact).HasConversion(v => (double)v, v => checked((long)v)).HasColumnType("float");
        needPriority.Property(x => x.AnsweringType).HasConversion<string>();
        modelBuilder.Entity<model.entity.porter.Market>().Property(x => x.PlanId).IsRequired();
        var resource = modelBuilder.Entity<model.entity.resource.Resource>();
        resource.Property(x => x.PlanId).IsRequired();
        resource.Property(x => x.IsResource).IsRequired();
        resource.Property(x => x.PlaningLevelId).HasConversion<int>();
        resource.Property(x => x.Power).HasConversion<int>();
        resource.Property(x => x.Importance).HasConversion<int>();
        modelBuilder.Entity<model.entity.porter.ProductThreat>().Property(x => x.Threat).HasConversion(new ThreatConverter());
        modelBuilder.Entity<model.entity.porter.PorterResult>().Property(x => x.Result).HasConversion(new ThreatConverter());
    }
}
