using System.Data;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Tenancy;
using P = SemBackDotNet10.measureDomain.service.impl.MeasureDeviationPropagation;

namespace SemBackDotNet10.measureDomain.service.impl;

// Staged only: no controller/DI hookup. Level membership is a conservative gate,
// not a verified replacement for the production workflow/role policy.
internal static class MeasureDeviationTransaction
{
    private const int MaxAncestors = 128;

    // Use a dedicated context and server-resolved tenant and user, never request identity fields.
    internal static async Task SaveAsync(DbContext db, TenantContext tenant, long userId, long rowId,
        string? deviation, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!tenant.HasTenant || userId is <= 0 or > int.MaxValue || rowId is <= 0 or > int.MaxValue)
            throw Unavailable();
        if (db.Database.CurrentTransaction is not null || System.Transactions.Transaction.Current is not null ||
            db.ChangeTracker.Entries().Any())
            throw new InvalidOperationException("A dedicated context and transaction are required.");

        var tenantId = tenant.TenantId;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var source = await db.Database.SqlQuery<SourceRow>($"""
            SELECT CAST(p.DimMeasureActPlanId AS bigint) AS Id, CAST(m.DimMeasureCatalogId AS bigint) AS CatalogId,
                   CAST(m.PlanId AS bigint) AS PlanId, CAST(p.Month AS bigint) AS Month,
                   m.AddToSupremeLevel AS Propagate, p.Version, p.Correction,
                   p.CorrectionStartDateAction, p.CorrectionDeadLineDate AS CorrectionDeadlineDate,
                   CAST(p.CorrectionExecuter AS bigint) AS CorrectionExecutorId, p.CorrectionActualValue
            FROM dbo.tblDimMeasureActPlan AS p
            JOIN dbo.tblDimMeasure AS m ON m.MeasureId = p.DimMeasureId
            JOIN dbo.tblDimMeasureCatalog AS c ON c.DimMeasureCatalogId = m.DimMeasureCatalogId
            JOIN dbo.tblPlaningLevel AS l ON l.LevelId = c.LevelId
            JOIN dbo.tblTenant AS t ON t.TenantId = l.TenantId
            WHERE p.DimMeasureActPlanId = {rowId} AND l.TenantId = {tenantId}
              AND p.IsDeleted = 0 AND m.IsDeleted = 0 AND c.IsDeleted = 0
              AND EXISTS (
                  SELECT 1 FROM dbo.tblPlaningLevelUser AS membership
                  JOIN dbo.tblUser AS u ON u.UserId = membership.UserId
                  WHERE membership.LevelId = l.LevelId AND u.UserId = {userId}
                    AND (u.TenantId = l.TenantId OR u.TenantId IS NULL)
              )
            """).SingleOrDefaultAsync(ct) ?? throw Unavailable();

        var edges = new List<P.ParentEdge>();
        var targets = new List<TargetRow>();
        if (source.Propagate)
        {
            var visited = new HashSet<long> { source.CatalogId };
            var current = source.CatalogId;
            while (true)
            {
                // Keep broken/foreign links visible instead of filtering them away.
                var parents = await db.Database.SqlQuery<ParentRow>($"""
                    SELECT CAST(r.MainMeasureCatId AS bigint) AS CatalogId, CAST(l.TenantId AS bigint) AS TenantId
                    FROM dbo.tblDimMeasureCatalogRelation AS r
                    LEFT JOIN dbo.tblDimMeasureCatalog AS c ON c.DimMeasureCatalogId = r.MainMeasureCatId AND c.IsDeleted = 0
                    LEFT JOIN dbo.tblPlaningLevel AS l ON l.LevelId = c.LevelId
                    WHERE r.PlanId = {source.PlanId} AND r.RelatedMeasureCatId = {current}
                    """).Take(2).ToListAsync(ct);
                if (parents.Count == 0) break;
                if (parents.Count != 1 || edges.Count >= MaxAncestors || parents[0].TenantId != tenantId ||
                    parents[0].CatalogId <= 0 || !visited.Add(parents[0].CatalogId)) throw Conflict();
                var parent = parents[0];
                edges.Add(new(source.PlanId, current, parent.CatalogId, parent.TenantId));
                current = parent.CatalogId;
            }

            if (source.Month is long month)
                foreach (var edge in edges)
                    targets.AddRange(await db.Database.SqlQuery<TargetRow>($"""
                        SELECT CAST(p.DimMeasureActPlanId AS bigint) AS Id,
                               CAST(m.DimMeasureCatalogId AS bigint) AS CatalogId,
                               p.Version, m.IsDeleted AS MeasureDeleted
                        FROM dbo.tblDimMeasureActPlan AS p
                        JOIN dbo.tblDimMeasure AS m ON m.MeasureId = p.DimMeasureId
                        WHERE m.PlanId = {source.PlanId} AND m.DimMeasureCatalogId = {edge.ParentCatalogId}
                          AND p.Month = {month} AND p.IsDeleted = 0
                        """).ToListAsync(ct));
        }
        if (targets.Any(row => row.MeasureDeleted != false)) throw Conflict();

        var preview = P.Prepare(tenantId, new(source.Id, source.CatalogId, source.PlanId, tenantId, source.Month,
            false, source.Propagate, new(null, source.Correction, source.CorrectionStartDateAction,
                source.CorrectionDeadlineDate, source.CorrectionExecutorId, source.CorrectionActualValue)),
            deviation, edges, targets.Select(row => new P.Target(row.Id, row.CatalogId, source.PlanId,
                tenantId, source.Month, false)).ToArray());
        // Do not copy a foreign or unresolved executor reference into another row.
        if (preview.ParentChanges.Count != 0 && source.CorrectionExecutorId is long executorId &&
            !await db.Database.SqlQuery<long>($"""
                SELECT CAST(u.UserId AS bigint) AS Value FROM dbo.tblUser AS u
                WHERE u.UserId = {executorId} AND u.TenantId = {tenantId}
                """).AnyAsync(ct)) throw Conflict();

        var now = DateTime.UtcNow;
        await Update($"""
            UPDATE dbo.tblDimMeasureActPlan
            SET Deviation = {preview.SourceDeviation}, ModifiedDate = {now}, ModifiedBy = {userId},
                Version = COALESCE(Version, 0) + 1
            WHERE DimMeasureActPlanId = {source.Id} AND IsDeleted = 0
              AND (Version = {source.Version} OR (Version IS NULL AND {source.Version} IS NULL))
            """);
        var versions = targets.ToDictionary(row => row.Id, row => row.Version);
        foreach (var change in preview.ParentChanges)
        {
            var fields = change.Values;
            var version = versions[change.Id];
            await Update($"""
                UPDATE dbo.tblDimMeasureActPlan
                SET Deviation = {fields.Deviation}, Correction = {fields.Correction},
                    CorrectionStartDateAction = {fields.CorrectionStartDateAction},
                    CorrectionDeadLineDate = {fields.CorrectionDeadlineDate}, CorrectionExecuter = {fields.CorrectionExecutorId},
                    CorrectionActualValue = {fields.CorrectionActualValue}, ModifiedDate = {now}, ModifiedBy = {userId},
                    Version = COALESCE(Version, 0) + 1
                WHERE DimMeasureActPlanId = {change.Id} AND IsDeleted = 0
                  AND (Version = {version} OR (Version IS NULL AND {version} IS NULL))
                """);
        }
        ct.ThrowIfCancellationRequested();
        await transaction.CommitAsync(ct);

        async Task Update(FormattableString command)
        {
            if (await db.Database.ExecuteSqlInterpolatedAsync(command, ct) != 1)
                throw new DbUpdateConcurrencyException("ردیف شاخص در زمان ذخیره تغییر کرده است.");
        }
    }

    private static UnauthorizedAccessException Unavailable() => new("ردیف شاخص در دسترس نیست.");
    private static InvalidOperationException Conflict() => new("ساختار بالادستی شاخص یا ردیف مقصد معتبر نیست.");

    private sealed class SourceRow
    {
        public long Id { get; set; }
        public long CatalogId { get; set; }
        public long PlanId { get; set; }
        public long? Month { get; set; }
        public bool Propagate { get; set; }
        public long? Version { get; set; }
        public string? Correction { get; set; }
        public DateTime? CorrectionStartDateAction { get; set; }
        public DateTime? CorrectionDeadlineDate { get; set; }
        public long? CorrectionExecutorId { get; set; }
        public decimal? CorrectionActualValue { get; set; }
    }

    private sealed class ParentRow
    {
        public long CatalogId { get; set; }
        public long? TenantId { get; set; }
    }

    private sealed class TargetRow
    {
        public long Id { get; set; }
        public long CatalogId { get; set; }
        public long? Version { get; set; }
        public bool? MeasureDeleted { get; set; }
    }
}
