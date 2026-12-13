using System;
using System.Collections.Generic;
using System.Globalization;
using global::Common.enums;
using global::Common.utils;
using SemBackDotNet10.actionDomain.controller.dto;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.Common.exception;
using static global::Common.messages.BusinessMessages;

namespace SemBackDotNet10.actionDomain.domain;

/// <summary>Validates a create request and an authorized catalog before any side effects.</summary>
public static class ActionPlanCreatePreflight
{
    public static (int StartYear, int EndYear, int CurrentYear) ValidateForCreate(
        RequestActionPlanDto request, IReadOnlyList<ActionPlanActivity> activities,
        string tenantName, UpperLevelsSendMode sendMode, ActionPlanCreateCatalogSnapshot catalog)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(catalog.Links);
        var targets = ValidateCreateSelection(request, tenantName, sendMode);
        if (catalog.CatalogId != request.ActionPlanCatalogId)
            throw new InvalidOperationException("Catalog snapshot does not match the requested catalog.");

        var years = ValidateCatalogAndYear(request, catalog.StartDate, catalog.EndDate);
        var byPeriod = new Dictionary<long, (decimal? Start, decimal? End)>();
        foreach (var link in catalog.Links)
        {
            if (link.IsDeletionPending)
                throw new BusinessException("این اقدام در اتصال دیگری در فرآیند حذف قرار دارد.");
            if (link.IsDeleted)
            {
                if (targets.Contains(link.StrategyObjectId))
                    throw new BusinessException("اتصال حذف‌شده برای هدف مورد نظر وجود دارد و باید بررسی شود.");
                continue;
            }
            if (link.PlanId == request.PlanPeriodId && targets.Contains(link.StrategyObjectId))
                throw new BusinessException($"اتصال اقدام و هدف مورد نظر در دوره برنامه ریزی {link.PlanId} تکراری است.");
            if (catalog.IsPlanned)
            {
                var pcn = (link.YearStartPcn, link.YearCompletePcn);
                if (!byPeriod.TryAdd(link.PlanId, pcn) && byPeriod[link.PlanId] != pcn)
                    throw new BusinessException(INCONSISTENT_YEAR_PLAN_DATA);
            }
        }

        ValidateActivities(activities, catalog.StartDate, catalog.EndDate);
        return years;
    }

    internal static HashSet<long> ValidateCreateSelection(
        RequestActionPlanDto request, string tenantName, UpperLevelsSendMode sendMode)
    {
        if (string.IsNullOrWhiteSpace(tenantName))
            throw new InvalidOperationException("Tenant name was not resolved by the server.");
        var tenant = tenantName.Trim().ToUpperInvariant();
        if (!Enum.IsDefined(sendMode))
            throw new BusinessException("حالت ارسال به سطوح بالاتر معتبر نیست.");
        if (sendMode == UpperLevelsSendMode.PARENT_ONLY && !TenantNameConstants.IsParentOnlyTenant(tenant))
            throw new BusinessException("ارسال فقط به یک سطح بالاتر در این سازمان فعال نیست.");
        if (request.ActionPlanCatalogId is not > 0)
            throw new BusinessException("شناسهٔ کاتالوگ اقدام معتبر نیست.");
        if (request.PlanPeriodId is not > 0)
            throw new BusinessException(INCONSISTENT_YEAR_PLAN_DATA);
        if (request.ObjectIdList is not { Count: > 0 })
            throw new BusinessException("حداقل یک هدف باید انتخاب شود.");

        var targets = new HashSet<long>();
        foreach (var id in request.ObjectIdList)
            if (id is not > 0 || !targets.Add(id.Value))
                throw new BusinessException("شناسهٔ هدف نامعتبر یا تکراری است.");
        if (TenantNameConstants.IsSingleStrategyObjTenant(tenant))
        {
            if (targets.Count > 1)
                throw new BusinessException("این سازمان امکان اتصال بیش از یک هدف به یک اقدام را ندارد.");
        }
        else if (request.UpperLevelStrategyObjectIdByObjectId is { } explicitTargets)
        {
            foreach (var id in explicitTargets.Values)
                if (id.HasValue)
                    throw new BusinessException("این سازمان امکان انتخاب هدف متفاوت برای سطوح بالاتر را ندارد.");
        }
        return targets;
    }

    public static (int StartYear, int EndYear, int CurrentYear) ValidateCatalogAndYear(
        RequestActionPlanDto request, string? catalogStartDate, string? catalogEndDate)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (start, end) = ParseCatalogRange(catalogStartDate, catalogEndDate);
        long? currentYear = request.PlanPeriodId / 100L;
        if (currentYear is null || currentYear.Value < start.Year || currentYear.Value > end.Year)
            throw new BusinessException(INCONSISTENT_YEAR_PLAN_DATA);

        if (start.Year < end.Year)
        {
            if (request.YearCompletePcn is null)
                throw new BusinessException(INCONSISTENT_YEAR_PLAN_DATA);
            if (currentYear.Value != end.Year && request.YearCompletePcn == 100m)
                throw new BusinessException(YEAR_TARGET_NOT_VALID);
        }

        return (start.Year, end.Year, (int)currentYear.Value);
    }

    public static void ValidateActivities(
        IReadOnlyList<ActionPlanActivity> activities, string? catalogStartDate, string? catalogEndDate)
    {
        ArgumentNullException.ThrowIfNull(activities);
        if (activities.Count == 0) return; // create_V2 skips this check for an empty list.

        var (start, end) = ParseCatalogRange(catalogStartDate, catalogEndDate);
        bool hasCatalogStart = false;
        bool hasCatalogEnd = false;
        foreach (var activity in activities)
        {
            if (!TryParseDate(activity?.DateStart, out var activityStart) || activityStart.CompareTo(start) < 0)
                throw new BusinessException("activityStartDate.idIsNotValid");
            if (!TryParseDate(activity!.DateEnd, out var activityEnd) || activityEnd.CompareTo(end) > 0)
                throw new BusinessException("activityEndDate.idIsNotValid");

            // Java compares bounds numerically, then uses exact List<String>.contains for boundary coverage.
            hasCatalogStart |= string.Equals(activity.DateStart, catalogStartDate, StringComparison.Ordinal);
            hasCatalogEnd |= string.Equals(activity.DateEnd, catalogEndDate, StringComparison.Ordinal);
        }

        if (!hasCatalogStart || !hasCatalogEnd)
            throw new BusinessException("تاریخ شروع و پایان فعالیت ها با تاریخ شروع و پایان اقدام منطبق نیست");
    }

    private static ((int Year, int Month, int Day) Start, (int Year, int Month, int Day) End)
        ParseCatalogRange(string? startDate, string? endDate)
    {
        if (!TryParseDate(startDate, out var start) || !TryParseDate(endDate, out var end))
            throw new BusinessException("بازه زمانی اقدام مجاز نیست.");
        if (start.CompareTo(end) > 0)
            throw new BusinessException("تاریخ شروع اقدام باید قبل از تاریخ پایان باشد.");
        return (start, end);
    }

    private static bool TryParseDate(string? text, out (int Year, int Month, int Day) date)
    {
        date = default;
        if (text is null || text.Length is < 8 or > 10) return false;
        var parts = text.Split('/');
        if (parts.Length != 3 || parts[0].Length != 4 ||
            parts[1].Length is < 1 or > 2 || parts[2].Length is < 1 or > 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var day))
            return false;
        try
        {
            _ = new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        date = (year, month, day);
        return true;
    }
}
