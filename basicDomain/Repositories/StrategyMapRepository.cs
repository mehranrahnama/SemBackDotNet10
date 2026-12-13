using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.basicDomain.Repositories;

public interface IStrategyMapRepository
{
    Task<List<StrategyMap>> StrategyMapReportAsync(long? planId, long? levelId, long? month, CancellationToken ct = default);
}

public sealed class StrategyMapRepository(DbContext db) : IStrategyMapRepository
{
    public Task<List<StrategyMap>> StrategyMapReportAsync(long? planId, long? levelId, long? month, CancellationToken ct = default)
    {
        // The procedure accepts SQL int; preserve optional inputs without truncating oversized values.
        var sqlPlanId = checked((int?)planId);
        var sqlLevelId = checked((int?)levelId);
        var sqlMonth = checked((int?)month);
        return db.Database.SqlQuery<StrategyMap>(
            $"EXEC [dbo].[Report_StrategyMap] @planId = {sqlPlanId}, @levelId = {sqlLevelId}, @month = {sqlMonth}")
            .ToListAsync(ct);
    }
}
