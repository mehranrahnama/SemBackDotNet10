using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using global::Common.enums;
using SemBackDotNet10.actionDomain.controller.dto;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.domain;

internal sealed record ActionPlanCreateScope(long TenantId, long UserId, long CatalogId, long PlanningLevelId,
    long PlanId, UpperLevelsSendMode SendMode, IReadOnlyList<long> TargetIds, IReadOnlyDictionary<long, long> ExplicitUpperTargets);

internal interface IActionPlanCreateAccessPolicy
{
    /// <summary>Check create permission and tenant ownership for the entire scope (including target levels and upper-target relationships). Return the canonical tenant name only on approval; return null on denial.</summary>
    ValueTask<string?> GetAuthorizedTenantNameAsync(ActionPlanCreateScope scope, CancellationToken cancellationToken);
}

internal interface IActionPlanCreateSnapshotReader
{
    /// <summary>For an authorized scope, read the complete tenant-scoped catalog snapshot, including every period and deletion state. Return null when the scoped catalog is unavailable.</summary>
    ValueTask<ActionPlanCreateCatalogSnapshot?> ReadAsync(ActionPlanCreateScope authorizedScope, CancellationToken cancellationToken);
}

/// <summary>Read-only preflight coordinator. Not registered in DI and not a write authorization token.</summary>
internal sealed class ActionPlanCreatePreflightCoordinator(
    ICurrentUser currentUser, TenantContext tenantContext, IActionPlanCreateAccessPolicy accessPolicy,
    IActionPlanCreateSnapshotReader snapshotReader)
{
    public async ValueTask<(int StartYear, int EndYear, int CurrentYear)> ValidateAsync(
        RequestActionPlanDto request, IReadOnlyList<ActionPlanActivity> activities, UpperLevelsSendMode sendMode,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(activities);
        cancellationToken.ThrowIfCancellationRequested();
        if (!tenantContext.HasTenant || currentUser.Id is not (> 0 and var userId))
            throw AccessDenied();

        // Capture only inputs used by this read-only validation before crossing an async boundary.
        var input = new RequestActionPlanDto
        {
            ActionPlanCatalogId = request.ActionPlanCatalogId,
            PlaningLevelId = request.PlaningLevelId,
            PlanPeriodId = request.PlanPeriodId,
            YearCompletePcn = request.YearCompletePcn,
            ObjectIdList = request.ObjectIdList?.ToList(),
            UpperLevelStrategyObjectIdByObjectId = request.UpperLevelStrategyObjectIdByObjectId is { } map ? new(map) : null
        };
        var capturedActivities = activities.Select(static activity => activity is null
            ? null! : new ActionPlanActivity { DateStart = activity.DateStart, DateEnd = activity.DateEnd }).ToArray();
        if (!Enum.IsDefined(sendMode) || input.ActionPlanCatalogId is not > 0 || input.PlaningLevelId is not > 0 ||
            input.PlanPeriodId is not > 0 || input.ObjectIdList is not { Count: > 0 })
            throw new BusinessException("اطلاعات درخواست ایجاد برنامهٔ اقدام معتبر نیست.");

        var targets = new HashSet<long>();
        foreach (var id in input.ObjectIdList)
            if (id is not > 0 || !targets.Add(id.Value))
                throw new BusinessException("شناسهٔ هدف نامعتبر یا تکراری است.");

        var explicitTargets = new Dictionary<long, long>();
        if (input.UpperLevelStrategyObjectIdByObjectId is { } mapping)
            foreach (var pair in mapping)
            {
                if (pair.Value is null) continue;
                if (!targets.Contains(pair.Key) || pair.Value <= 0 || sendMode == UpperLevelsSendMode.NONE)
                    throw new BusinessException("نگاشت هدف به سطح بالاتر معتبر نیست.");
                explicitTargets.Add(pair.Key, pair.Value.Value);
            }

        var scope = new ActionPlanCreateScope(tenantContext.TenantId, userId, input.ActionPlanCatalogId.Value,
            input.PlaningLevelId.Value, input.PlanPeriodId.Value, sendMode, Array.AsReadOnly(targets.ToArray()),
            new ReadOnlyDictionary<long, long>(explicitTargets));

        var tenantName = await accessPolicy.GetAuthorizedTenantNameAsync(scope, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(tenantName)) throw AccessDenied();
        ActionPlanCreatePreflight.ValidateCreateSelection(input, tenantName, sendMode);

        var catalog = await snapshotReader.ReadAsync(scope, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (catalog is null) throw AccessDenied();
        return ActionPlanCreatePreflight.ValidateForCreate(input, capturedActivities, tenantName, sendMode, catalog);
    }

    private static UnauthorizedAccessException AccessDenied() => new("Action plan creation has not been authorized.");
}
