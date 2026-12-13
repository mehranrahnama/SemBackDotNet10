using System.Collections.Generic;

namespace SemBackDotNet10.actionDomain.domain;

/// <summary>Server-side authorized catalog and all links across periods and deletion states. Never bind from HTTP.</summary>
public sealed record ActionPlanCreateCatalogSnapshot(
    long CatalogId, string? StartDate, string? EndDate, bool IsPlanned,
    IReadOnlyList<ActionPlanCreateCatalogLink> Links);

/// <param name="PlanId">Business value PlanPeriod.PlanId, not the period row key or the year.</param>
public sealed record ActionPlanCreateCatalogLink(
    long PlanId, long StrategyObjectId, bool IsDeleted, bool IsDeletionPending,
    decimal? YearStartPcn, decimal? YearCompletePcn);
