namespace SemBackDotNet10.measureDomain.service.impl;

// Pure preview from persisted snapshots. The source must have been independently
// authorized; this code is not write authorization and cannot commit its output.
internal static class MeasureDeviationPropagation
{
    internal sealed record CorrectionFields(string? Deviation, string? Correction, DateTime? CorrectionStartDateAction,
        DateTime? CorrectionDeadlineDate, long? CorrectionExecutorId, decimal? CorrectionActualValue);
    internal sealed record Source(long Id, long CatalogId, long PlanId, long? TenantId, long? Month,
        bool? IsDeleted, bool Propagate, CorrectionFields StoredCorrection);
    internal sealed record ParentEdge(long PlanId, long ChildCatalogId, long ParentCatalogId, long? ParentTenantId);
    internal sealed record Target(long Id, long CatalogId, long PlanId, long? TenantId, long? Month,
        bool? IsDeleted);
    internal sealed record ParentChange(long Id, CorrectionFields Values);
    internal sealed record Preview(long SourceId, string? SourceDeviation, IReadOnlyList<ParentChange> ParentChanges);

    // Edges must include ALL candidate parents for each visited catalog in the source plan,
    // including orphaned or foreign parents. Pre-filtering by tenant hides integrity failures.
    internal static Preview Prepare(long tenantId, Source source, string? deviation,
        IReadOnlyList<ParentEdge> edges, IReadOnlyList<Target> targets)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentNullException.ThrowIfNull(targets);
        if (tenantId <= 0 || source.TenantId != tenantId || source.IsDeleted != false ||
            source.Id <= 0 || source.CatalogId <= 0 || source.PlanId <= 0)
            throw new UnauthorizedAccessException("ردیف مبدأ در دسترس نیست.");

        if (!source.Propagate) return new(source.Id, deviation, []);
        var ancestors = FindAncestors(tenantId, source, edges);
        // JPQL uses equality on month. A NULL source month does not match even NULL targets.
        if (ancestors.Count == 0 || source.Month is null) return new(source.Id, deviation, []);
        if (source.Month is < 1 or > 12) throw Conflict();

        var values = source.StoredCorrection with { Deviation = deviation };
        var changes = new List<ParentChange>();
        var rowIds = new HashSet<long> { source.Id };
        foreach (var target in targets)
        {
            if (target.PlanId != source.PlanId || target.Month != source.Month ||
                target.IsDeleted != false || !ancestors.Contains(target.CatalogId)) continue;
            if (target.TenantId != tenantId || target.Id <= 0 || !rowIds.Add(target.Id)) throw Conflict();
            changes.Add(new(target.Id, values));
        }
        return new(source.Id, deviation, Array.AsReadOnly(changes.OrderBy(c => c.Id).ToArray()));
    }

    private static HashSet<long> FindAncestors(long tenantId, Source source, IReadOnlyList<ParentEdge> edges)
    {
        var byChild = edges.Where(edge => edge.PlanId == source.PlanId).ToLookup(edge => edge.ChildCatalogId);
        var visited = new HashSet<long> { source.CatalogId };
        var current = source.CatalogId;
        while (true)
        {
            var parents = byChild[current].Take(2).ToArray();
            if (parents.Length == 0) break;
            if (parents.Length != 1 || parents[0].ParentCatalogId <= 0 ||
                parents[0].ParentTenantId != tenantId || !visited.Add(parents[0].ParentCatalogId))
                throw Conflict();
            current = parents[0].ParentCatalogId;
        }
        visited.Remove(source.CatalogId);
        return visited;
    }

    private static InvalidOperationException Conflict() => new("ساختار بالادستی شاخص یا ردیف مقصد معتبر نیست.");
}
