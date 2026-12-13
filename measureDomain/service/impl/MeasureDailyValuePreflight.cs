using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Tenancy;

namespace SemBackDotNet10.measureDomain.service.impl;

// Internal read-only preflight. Explicit level membership is required, even for admins.
// This is not workflow write authorization, and its output must never be reused to commit a write.
internal static class MeasureDailyValuePreflight
{
    internal const int MaxEdits = 512;

    // currentUserId must come from the authenticated server identity, not a request DTO.
    internal static async Task<MeasureDailyValueBatch.Plan> PrepareAsync(DbContext db, TenantContext tenant,
        long currentUserId, IReadOnlyList<MeasureDailyValueBatch.Edit> edits, int currentMonth, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ct.ThrowIfCancellationRequested();
        if (!tenant.HasTenant || currentUserId <= 0) throw new UnauthorizedAccessException();
        if (edits.Count > MaxEdits) throw new ArgumentOutOfRangeException(nameof(edits));
        if (currentMonth is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(currentMonth));

        var batch = edits.ToArray();
        var ids = batch.Select(edit => edit.Id).Where(id => id is > 0 and <= int.MaxValue)
            .Select(id => (int)id).Distinct().ToArray();
        if (ids.Length == 0) return Unavailable(batch);

        var rows = await Query(db, tenant.TenantId, currentUserId, ids).ToListAsync(ct);
        if (rows.Count == 0) return Unavailable(batch);
        var tenantCode = rows[0].TenantCode.Trim();
        if (tenantCode.Length == 0) return Unavailable(batch);

        var sources = rows.GroupBy(row => row.MeasureId).Select(group =>
        {
            var first = group.First();
            // A persisted planning level satisfies Java's committee condition. Catalogs with
            // no verifiable level are outside this preflight's scope (including for IRISA).
            return new MeasureDailyValueBatch.Source(first.MeasureId, first.Name, first.EvaluationType,
                HasCommittee: true, Propagate: first.Propagate, Months: group.Select(row =>
                    new MeasureProgressInput(row.Id, row.Month ?? 0, row.Active, row.DailyValue)).ToArray());
        }).ToArray();
        return MeasureDailyValueBatch.Prepare(batch, sources, tenantCode, currentMonth);
    }

    private static MeasureDailyValueBatch.Plan Unavailable(IEnumerable<MeasureDailyValueBatch.Edit> edits) =>
        new([], edits.Select(edit => MeasureDailyValueBatch.Unavailable(edit.Id)).ToArray());

    private static IQueryable<Row> Query(DbContext db, long tenantId, long currentUserId, int[] ids)
    {
        // A single read statement scopes both seed and sibling rows. Include inactive months;
        // Java clears/copies them during recalculation. IsDeleted NULL is not false.
        var eligible = db.Database.SqlQuery<Row>($"""
            SELECT p.DimMeasureActPlanId AS Id, m.MeasureId, CAST(p.Month AS int) AS Month,
                   p.Active, p.DailyValue, r.MeasureName AS Name,
                   CAST(r.MeasurePayeshType AS int) AS EvaluationType,
                   m.AddToSupremeLevel AS Propagate, t.TenantCode
            FROM dbo.tblDimMeasureActPlan AS p
            JOIN dbo.tblDimMeasure AS m ON m.MeasureId = p.DimMeasureId
            JOIN dbo.tblDimMeasureCatalog AS c ON c.DimMeasureCatalogId = m.DimMeasureCatalogId
            JOIN dbo.tblDimMeasureReporsitory AS r ON r.DimMeasureRepositoryId = c.DimMeasureCatalogRepositoryId
            JOIN dbo.tblPlaningLevel AS l ON l.LevelId = c.LevelId
            JOIN dbo.tblTenant AS t ON t.TenantId = l.TenantId
            WHERE l.TenantId = {tenantId} AND p.IsDeleted = 0 AND m.IsDeleted = 0
              AND c.IsDeleted = 0 AND r.IsDeleted = 0
              AND EXISTS (
                  SELECT 1 FROM dbo.tblPlaningLevelUser AS membership
                  JOIN dbo.tblUser AS u ON u.UserId = membership.UserId
                  WHERE membership.LevelId = l.LevelId AND u.UserId = {currentUserId}
                    AND (u.TenantId = l.TenantId OR u.TenantId IS NULL)
              )
            """);
        var requestedMeasures = eligible.Where(row => ids.Contains(row.Id)).Select(row => row.MeasureId);
        return eligible.Where(row => requestedMeasures.Contains(row.MeasureId));
    }

    private sealed class Row
    {
        public int Id { get; set; }
        public int MeasureId { get; set; }
        public int? Month { get; set; }
        public bool Active { get; set; }
        public decimal? DailyValue { get; set; }
        public string Name { get; set; } = null!;
        public int EvaluationType { get; set; }
        public bool Propagate { get; set; }
        public string TenantCode { get; set; } = null!;
    }
}
