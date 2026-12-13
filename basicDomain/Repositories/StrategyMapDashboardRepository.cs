using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.basicDomain.Model.Entity;

namespace SemBackDotNet10.basicDomain.Repositories;

public interface IStrategyMapDashboardRepository
{
    Task<List<StrategyMapDashboard>> StrategyMapDashboardReportAsync(long? planId, long? levelId, long? month, CancellationToken ct = default);
}

public sealed class StrategyMapDashboardRepository(DbContext db) : IStrategyMapDashboardRepository
{
    public Task<List<StrategyMapDashboard>> StrategyMapDashboardReportAsync(long? planId, long? levelId, long? month, CancellationToken ct = default)
    {
        var sqlPlanId = checked((int?)planId);
        var sqlLevelId = checked((int?)levelId);
        var sqlMonth = checked((int?)month);
        return db.Database.SqlQuery<StrategyMapDashboard>(
            $"EXEC [dbo].[Report_StrategyMapDashboard] @PlanId = {sqlPlanId}, @LevelId = {sqlLevelId}, @Month = {sqlMonth}")
            .ToListAsync(ct);
    }
}
