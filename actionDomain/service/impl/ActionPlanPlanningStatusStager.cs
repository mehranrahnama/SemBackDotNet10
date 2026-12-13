using Common.service.impl;
using SemBackDotNet10.actionDomain.domain;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.actionDomain.persistence;
using SemBackDotNet10.actionDomain.repository;
using SemBackDotNet10.Common.exception;
using static Common.utils.cartable.CartableStatusConstants;

namespace SemBackDotNet10.actionDomain.service.impl;

/// <summary>Write-only capability for the planning workflow; not registered in the host.</summary>
public sealed class ActionPlanPlanningStatusStager(
    ActionPlanPlanningWriter writer, CartableStatusServiceImpl statuses, ActionTaskUrlBuilder taskUrls)
{
    internal void EnsurePlanningContext(ActionPlanningUnitOfWork unitOfWork)
    {
        if (!writer.UsesUnitOfWork(unitOfWork))
            throw new InvalidOperationException("The planning status writer must share the planning unit of work context.");
    }

    internal void Stage(long? actionPlanCatalogId, long? strategyObjectId)
    {
        try
        {
            var pair = statuses.FindCartableStatusPair(
                nameof(ActionPlan), OUTCOME_CONFIRM, START_CREATION_CONFIRMATION_STATUS, ACTION_CREATE);
            writer.StageConfirmStatusAndTaskUrlAfterPlanning(
                actionPlanCatalogId, strategyObjectId, pair.NewStatus, pair.OldStatus, OUTCOME_CONFIRM, taskUrls);
            // The surrounding planning transaction owns the final flush and commit.
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new BusinessException("خطایی در ارسال مقادیر برنامه ریزی به کمیته بالاتر پیش آمد!");
        }
    }
}
