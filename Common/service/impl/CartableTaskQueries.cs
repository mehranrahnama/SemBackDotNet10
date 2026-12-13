using Common.model.entity;
using Common.service.interf;
using SemBackDotNet10.SecurityDomain.Infrastructure.Security;

namespace Common.service.impl;

public sealed class CartableTaskQueries(CartableMeasureCatalogQueries measureCatalogs, CartableMeasureQueries measures,
    CartableMeasureProgressQueries progress, CartableEvaluationMeasureQueries evaluationMeasure,
    CartableActionCatalogQueries actionCatalogs, CartableActionPlanQueries actionPlans,
    CartableActionProgressQueries actionProgress, CartableEvaluationActionQueries evaluationAction,
    CartableEvaluationFeedbackQueries evaluationFeedback, UserContext current) : ICartableTaskQueries
{
    public Task<IReadOnlyList<Cartable>> QueryAsync(CartableBranch branch, long? planId, string entityName,
        long? userId, string? filter, bool? completed, CancellationToken cancellationToken)
    {
        return branch switch
        {
            CartableBranch.MeasureCatalog or CartableBranch.DeletedMeasureCatalog =>
                measureCatalogs.QueryAsync(branch, current.TenantId, userId, filter, completed, cancellationToken),
            CartableBranch.Measure or CartableBranch.MeasureReplan or CartableBranch.DeletedMeasure =>
                measures.QueryAsync(branch, current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.MeasureProgress =>
                progress.QueryAsync(current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.EvaluationMeasure =>
                evaluationMeasure.QueryAsync(current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.ActionPlanCatalog or CartableBranch.DeletedActionPlanCatalog or CartableBranch.ActionReplan =>
                actionCatalogs.QueryAsync(branch, current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.ActionPlan or CartableBranch.DeletedActionPlan =>
                actionPlans.QueryAsync(branch, current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.ActionProgress =>
                actionProgress.QueryAsync(current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.EvaluationAction =>
                evaluationAction.QueryAsync(current.TenantId, userId, planId, filter, completed, cancellationToken),
            CartableBranch.EvaluationFeedback =>
                evaluationFeedback.QueryAsync(current.TenantId, userId, planId, filter, completed, cancellationToken),
            _ => throw new CartableQueriesUnavailableException()
        };
    }
}
