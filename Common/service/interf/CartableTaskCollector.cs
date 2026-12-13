using Common.model.entity;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Data;
namespace Common.service.interf;

// Partial extraction of CartableService.getTaskList only. Not a replacement for CartableService.
public enum CartableBranch
{
    MeasureCatalog, DeletedMeasureCatalog, Measure, MeasureReplan, DeletedMeasure,
    MeasureProgress, EvaluationMeasure, ActionPlanCatalog, ActionReplan,
    DeletedActionPlanCatalog, ActionPlan, DeletedActionPlan, ActionProgress,
    EvaluationAction, EvaluationFeedback
}
public interface ICartableTaskQueries
{
    // Implementations must preserve Java filtering, authorization, mapping and ordering.
    // No default empty implementation is supplied: missing integration must fail explicitly.
    Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long? planId, string entityName,
        long? userId, string? filter, bool? completed, CancellationToken cancellationToken);
}
public sealed class CartableTaskCollector(SemDbContext db, ICartableTaskQueries queries)
{
    public async Task<List<Cartable>> GetTaskListAsync(long? planId, long? userId, string? filter,
        bool? completed, string? orderBy, string? sortDirection, CancellationToken cancellationToken)
    {
        // Java accepts but does not use orderBy/sortDirection in this method.
        var result = new List<Cartable>();
        var entities = await db.Set<CartableStatus>().AsNoTracking()
            .Where(status => status.EntityName != null)
            .Select(status => status.EntityName!).Distinct().ToListAsync(cancellationToken);
        foreach (var entity in entities)
        {
            CartableBranch[] branches = entity switch
            {
                "MeasureCatalog" => [CartableBranch.MeasureCatalog, CartableBranch.DeletedMeasureCatalog],
                "Measure" => [CartableBranch.Measure, CartableBranch.MeasureReplan, CartableBranch.DeletedMeasure],
                "MeasureActPlan" => [CartableBranch.MeasureProgress],
                "EvaluationMeasure" => [CartableBranch.EvaluationMeasure],
                "ActionPlanCatalog" => [CartableBranch.ActionPlanCatalog, CartableBranch.ActionReplan, CartableBranch.DeletedActionPlanCatalog],
                "ActionPlan" => [CartableBranch.ActionPlan, CartableBranch.DeletedActionPlan],
                "ActionActPlan" => [CartableBranch.ActionProgress],
                "EvaluationAction" => [CartableBranch.EvaluationAction],
                "EvaluationFeedback" => [CartableBranch.EvaluationFeedback],
                _ => []
            };
            foreach (var branch in branches)
                result.AddRange(await queries.QueryAsync(branch, planId, entity, userId, filter, completed, cancellationToken));
        }
        return result;
    }
}
