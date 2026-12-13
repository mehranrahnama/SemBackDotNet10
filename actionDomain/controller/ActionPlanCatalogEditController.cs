using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.mapper;
using SemBackDotNet10.actionDomain.model.dto;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.actionDomain.service.impl;
using SemBackDotNet10.basicDomain.Model.Entity;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize(Policy = "SemRequestUriAccess")]
[Route("api/v1/actionPlanCatalog")]
public sealed class ActionPlanCatalogEditController(ServiceRuntime runtime, TenantContext tenant,
    PlaningLevelUserServiceImpl levels, ActionPlanCatalogInputMapper mapper) : ControllerBase
{
    [HttpPut]
    public async Task<IActionResult> Edit([FromBody] ActionPlanCatalogDto dto, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (dto.Id is not > 0 || dto.LevelId is not > 0 || string.IsNullOrWhiteSpace(dto.Description) ||
            dto.Description.Length > 200 || dto.Code?.Length > 20)
            return BadRequest(new { message = "اطلاعات کاتالوگ اقدام معتبر نیست." });

        try
        {
            ActionCatalogDateValidator.Validate(dto.StartDate, dto.EndDate);
            var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking().Where(item => item.Id == tenant.TenantId)
                .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
            if (tenantInfo is null) return Forbid();
            var isHolding = string.Equals(tenantInfo.TenantName?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tenantInfo.TenantCode?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase);

            await levels.HasAccessInLevelIdAsync(dto.LevelId, runtime.User.Id, ct);
            var strategy = runtime.Db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<IActionResult>(async () =>
            {
                runtime.Db.ChangeTracker.Clear();
                await using var transaction = await runtime.Db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                var locked = await runtime.Db.Database.SqlQuery<long>($"""
                    SELECT CAST(c.actionplancatalogid AS bigint) AS Value
                    FROM dbo.tblactionplancatalog c WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                    WHERE c.actionplancatalogid = {dto.Id} AND l.tenantid = {tenant.TenantId} AND c.isdeleted = 0
                    """).ToListAsync(ct);
                if (locked.Count == 0) return NotFound();
                var catalog = await runtime.Db.Set<ActionPlanCatalog>()
                    .Include(item => item.PlaningLevel).Include(item => item.Payeshgar).Include(item => item.Modir)
                    .SingleAsync(item => item.Id == dto.Id, ct);
                if (catalog.PlaningLevel is null) return Unavailable();
                var levelChanged = catalog.PlaningLevel.Id != dto.LevelId;
                if (levelChanged)
                {
                    await levels.HasAccessInLevelIdAsync(catalog.PlaningLevel.Id, runtime.User.Id, ct);
                    var targetExists = await runtime.Db.Set<PlaningLevel>().AnyAsync(
                        item => item.Id == dto.LevelId && item.FactoryId == tenant.TenantId, ct);
                    if (!targetExists) return BadRequest(new { message = "error.PlaningLevel.idIsNotValid" });
                    var hasRelations = await runtime.Db.Database.SqlQuery<int>($"""
                        SELECT 1 AS Value FROM dbo.tblactionplancatalogrelation relation WITH (UPDLOCK, HOLDLOCK)
                        WHERE relation.mainactionplancatalogid = {dto.Id} OR relation.relatedactionplancatalogid = {dto.Id}
                        """).AnyAsync(ct);
                    if (hasRelations)
                        return BadRequest(new { message = "امکان تغییر سطح برنامه ریزی برای اقدام روابط محاسباتی وجود ندارد." });
                    var duplicate = await runtime.Db.Database.SqlQuery<int>($"""
                        SELECT 1 AS Value FROM dbo.tblactionplancatalog other WITH (UPDLOCK, HOLDLOCK)
                        WHERE other.levelid = {dto.LevelId} AND other.description = {catalog.Description} AND other.isdeleted = 0
                        """).AnyAsync(ct);
                    if (duplicate)
                        return BadRequest(new { message = "کاتالوگ اقدام با کمیته انتخاب شده جدید وجود دارد!" });
                }
                var startPlanId = int.Parse(dto.StartDate![..4]) * 100 + 1;
                var endPlanId = int.Parse(dto.EndDate![..4]) * 100 + 1;
                var plans = await runtime.Db.Database.SqlQuery<EditPlanState>($"""
                    SELECT CAST(ap.actionplanid AS bigint) AS Id, CAST(ap.planid AS bigint) AS PlanId,
                           CAST(ap.addtosupremelevel AS bit) AS AddToSupremeLevel
                    FROM dbo.tblactionplan ap WITH (UPDLOCK, HOLDLOCK)
                    WHERE ap.actionplancatalogid = {dto.Id} AND (ap.isdeleted = 0 OR ap.confirmstatus <> 50)
                    """).ToListAsync(ct);
                var periods = await runtime.Db.Database.SqlQuery<EditActionPeriod>($"""
                    SELECT CAST(act.planid AS bigint) AS PlanId, CAST(act.month AS bigint) AS Month, act.planvalue AS PlanValue
                    FROM dbo.tblactionactplan act WITH (UPDLOCK, HOLDLOCK)
                    WHERE act.actionplancatalogid = {dto.Id} AND act.isdeleted = 0
                    """).ToListAsync(ct);
                var hasValues = periods.Any(item => item.PlanValue is not null);
                var datesChanged = !ActionCatalogDateValidator.AreSameDate(catalog.StartDate, dto.StartDate) ||
                    !ActionCatalogDateValidator.AreSameDate(catalog.EndDate, dto.EndDate);
                IReadOnlyList<(long PlanId, long Month)>? monthsToCreate = null;
                var catalogIdsToCreateMonths = new List<long>();
                var periodsToCreate = new List<long>();
                var ancestors = new List<ActionPlanCatalog>();
                var catalogsToRebuild = new List<long>();
                var annualPlansToCreate = new List<AnnualActionPlanCopy>();
                if (plans.Count == 0 || !hasValues)
                {
                    if (catalog.IsPlanned || catalog.IsReplanned || hasValues)
                        return BadRequest(new { message = "امکان تغییر در اقدام برنامه ریزی شده وجود ندارد." });
                    var requestedMonths = ActionCatalogSchedule.GetMonths(dto.StartDate!, dto.EndDate!);
                    if (requestedMonths is null) return BadRequest(new { message = "بازه زمانی اقدام مجاز نیست." });
                    if (plans.Any(item => item.AddToSupremeLevel is null ||
                            item.PlanId is not null && (item.PlanId < startPlanId || item.PlanId > endPlanId)))
                        return Unavailable();
                    if (plans.Select(item => item.AddToSupremeLevel).Distinct().Count() > 1)
                        return BadRequest(new { message = "داده روابط محاسباتی متناقض می باشد." });
                    if (plans.Any(item => item.AddToSupremeLevel == true))
                    {
                        var seen = new HashSet<long> { dto.Id.Value };
                        var childId = dto.Id.Value;
                        while (true)
                        {
                            var parentIds = await runtime.Db.Database.SqlQuery<long?>($"""
                                SELECT CAST(relation.mainactionplancatalogid AS bigint) AS Value
                                FROM dbo.tblactionplancatalogrelation relation WITH (UPDLOCK, HOLDLOCK)
                                WHERE relation.relatedactionplancatalogid = {childId}
                                """).ToListAsync(ct);
                            if (parentIds.Count == 0) break;
                            if (parentIds.Count != 1 || parentIds[0] is not long parentId ||
                                !seen.Add(parentId) || seen.Count > 100) return Unavailable();
                            var lockedParent = await runtime.Db.Database.SqlQuery<long>($"""
                                SELECT CAST(c.actionplancatalogid AS bigint) AS Value
                                FROM dbo.tblactionplancatalog c WITH (UPDLOCK, HOLDLOCK)
                                JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                                WHERE c.actionplancatalogid = {parentId} AND l.tenantid = {tenant.TenantId} AND c.isdeleted = 0
                                """).ToListAsync(ct);
                            if (lockedParent.Count != 1) return Unavailable();
                            var parent = await runtime.Db.Set<ActionPlanCatalog>().SingleAsync(item => item.Id == parentId, ct);
                            if (parent.IsPlanned || parent.IsReplanned)
                                return BadRequest(new { message = "امکان تغییر در اقدام برنامه ریزی شده وجود ندارد." });
                            var parentPeriods = await runtime.Db.Database.SqlQuery<EditActionPeriod>($"""
                                SELECT CAST(act.planid AS bigint) AS PlanId, CAST(act.month AS bigint) AS Month, act.planvalue AS PlanValue
                                FROM dbo.tblactionactplan act WITH (UPDLOCK, HOLDLOCK)
                                WHERE act.actionplancatalogid = {parentId} AND act.isdeleted = 0
                                """).ToListAsync(ct);
                            if (parentPeriods.Any(item => item.PlanValue is not null))
                                return BadRequest(new { message = "امکان تغییر در اقدام برنامه ریزی شده وجود ندارد." });
                            if (parentPeriods.Count == 0)
                                catalogIdsToCreateMonths.Add(parentId);
                            else if (!ActionCatalogSchedule.IsComplete(dto.StartDate!, dto.EndDate!, parentPeriods))
                            {
                                if (await HasProtectedMonthlyDataAsync(parentId, ct)) return Unavailable();
                                catalogsToRebuild.Add(parentId);
                                catalogIdsToCreateMonths.Add(parentId);
                            }
                            ancestors.Add(parent);
                            childId = parentId;
                        }
                    }
                    if (periods.Count != 0 && !ActionCatalogSchedule.IsComplete(dto.StartDate!, dto.EndDate!, periods))
                    {
                        if (await HasProtectedMonthlyDataAsync(dto.Id.Value, ct)) return Unavailable();
                        catalogsToRebuild.Add(dto.Id.Value);
                    }
                    var invalidObjective = await runtime.Db.Database.SqlQuery<int>($"""
                        SELECT 1 AS Value FROM dbo.tblactionplan ap WITH (UPDLOCK, HOLDLOCK)
                        LEFT JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = ap.strategyobjectid
                        LEFT JOIN dbo.tblplaninglevel level ON level.levelid = objective.levelid
                        WHERE ap.actionplancatalogid = {dto.Id} AND ap.isdeleted = 0
                          AND (objective.title IS NULL OR level.tenantid IS NULL OR level.tenantid <> {tenant.TenantId})
                        """).AnyAsync(ct);
                    if (invalidObjective) return Unavailable();
                    var sourceObjectives = await runtime.Db.Database.SqlQuery<AnnualActionSource>($"""
                        SELECT CAST(MIN(ap.actionplanid) AS bigint) AS SourceId,
                               CAST(objective.levelid AS bigint) AS LevelId, objective.title AS Title
                        FROM dbo.tblactionplan ap WITH (UPDLOCK, HOLDLOCK)
                        JOIN dbo.tblstrategyobject objective WITH (UPDLOCK, HOLDLOCK)
                          ON objective.strategyobjectid = ap.strategyobjectid
                        JOIN dbo.tblplaninglevel level ON level.levelid = objective.levelid
                        WHERE ap.actionplancatalogid = {dto.Id} AND ap.isdeleted = 0 AND level.tenantid = {tenant.TenantId}
                        GROUP BY objective.levelid, objective.title
                        """).ToListAsync(ct);
                    if (plans.Any(item => item.PlanId is null) ||
                        sourceObjectives.GroupBy(item => item.Title, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
                        return Unavailable();
                    for (var planId = startPlanId; sourceObjectives.Count != 0 && planId <= endPlanId; planId += 100)
                    {
                        foreach (var source in sourceObjectives)
                        {
                            var existing = await runtime.Db.Database.SqlQuery<long>($"""
                                SELECT CAST(ap.actionplanid AS bigint) AS Value
                                FROM dbo.tblactionplan ap WITH (UPDLOCK, HOLDLOCK)
                                JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = ap.strategyobjectid
                                WHERE ap.actionplancatalogid = {dto.Id} AND ap.isdeleted = 0
                                  AND ap.planid = {planId} AND objective.title = {source.Title}
                                """).ToListAsync(ct);
                            if (existing.Count > 1) return Unavailable();
                            if (existing.Count == 1) continue;
                            if (!isHolding) return Unavailable();
                            var targets = await runtime.Db.Database.SqlQuery<long>($"""
                                SELECT CAST(objective.strategyobjectid AS bigint) AS Value
                                FROM dbo.tblstrategyobject objective WITH (UPDLOCK, HOLDLOCK)
                                JOIN dbo.tblplaninglevel level ON level.levelid = objective.levelid
                                WHERE objective.levelid = {source.LevelId} AND objective.planid = {planId}
                                  AND objective.title = {source.Title} AND objective.isdeleted = 0
                                  AND level.tenantid = {tenant.TenantId}
                                """).ToListAsync(ct);
                            if (targets.Count > 1) return Unavailable();
                            annualPlansToCreate.Add(new AnnualActionPlanCopy(source.SourceId, targets.Count == 1 ? targets[0] : null, planId));
                        }
                    }
                    if (periods.Count == 0 || catalogsToRebuild.Contains(dto.Id.Value)) catalogIdsToCreateMonths.Add(dto.Id.Value);
                    if (catalogIdsToCreateMonths.Count != 0 || annualPlansToCreate.Count != 0)
                    {
                        var requiredPlanIds = annualPlansToCreate.Select(item => item.PlanId);
                        if (catalogIdsToCreateMonths.Count != 0)
                        {
                            requiredPlanIds = requiredPlanIds.Concat(requestedMonths.Select(item => item.PlanId));
                            monthsToCreate = requestedMonths;
                        }
                        foreach (var planId in requiredPlanIds.Distinct())
                        {
                            var existingPeriods = await runtime.Db.Database.SqlQuery<long>($"""
                                SELECT CAST(period.planid AS bigint) AS Value FROM dbo.tblplanperiod period WITH (UPDLOCK, HOLDLOCK)
                                WHERE period.planid = {planId}
                                """).ToListAsync(ct);
                            if (existingPeriods.Count > 1) return Unavailable();
                            if (existingPeriods.Count == 0) periodsToCreate.Add(planId);
                        }
                    }
                    catalog.StartDate = dto.StartDate!;
                    catalog.EndDate = dto.EndDate!;
                    catalog.TotalBudget = dto.TotalBudget;
                }
                else
                {
                    if (datesChanged)
                        return BadRequest(new { message = isHolding
                            ? "به علت اتصال این اقدام به اهداف سازمان درصورت نیاز به اقدام مشابه لطفا یک اقدام جدید تعریف نمایید."
                            : "به علت اتصال این اقدام به اهداف سازمان برای تغییر تاریخ به فرم تغییر برنامه ریزی مراجعه نمایید" });
                    if (plans.Any(item => item.PlanId is not null && (item.PlanId < startPlanId || item.PlanId > endPlanId)))
                        return Unavailable();
                }

                var input = await mapper.MapAsync(dto, ct);
                if (monthsToCreate is not null || annualPlansToCreate.Count != 0)
                {
                    var actorExists = await runtime.Db.Set<SemBackDotNet10.SecurityDomain.Model.Entity.User>().AnyAsync(
                        user => user.UserId == runtime.User.Id && user.TenantId == tenant.TenantId, ct);
                    if (!actorExists) return Forbid();
                    var now = runtime.Clock.GetUtcNow().UtcDateTime;
                    foreach (var catalogId in catalogsToRebuild)
                    {
                        try
                        {
                            await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                                DECLARE @deletedFiles TABLE (file_id bigint);
                                DELETE attachment
                                OUTPUT deleted.file_id INTO @deletedFiles
                                FROM attach.stored_attachment attachment
                                JOIN dbo.tblactionactplan act
                                  ON attachment.entity_id = CONVERT(varchar(20), act.actionactplanid)
                                WHERE attachment.resource = 'ACTION_ACT_PLAN'
                                  AND act.actionplancatalogid = {catalogId} AND act.isdeleted = 0;
                                DELETE storedFile FROM attach.stored_file storedFile
                                WHERE EXISTS (SELECT 1 FROM @deletedFiles deletedFile WHERE deletedFile.file_id = storedFile.file_id);
                                """, ct);
                            await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                                DELETE FROM dbo.tblactionactplan WHERE actionplancatalogid = {catalogId} AND isdeleted = 0
                                """, ct);
                        }
                        catch (SqlException error) when (error.Number == 547)
                        {
                            return Conflict(new { message = "برنامه‌های ماهانه وابستگی ثبت‌شده دارند و قابل بازسازی نیستند." });
                        }
                    }
                    foreach (var planId in periodsToCreate)
                        await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO dbo.tblplanperiod
                                (planid, statustype, createddate, modifieddate, version, createdby, modifiedby)
                            VALUES ({planId}, {3}, {now}, {now}, {0}, {runtime.User.Id}, {runtime.User.Id})
                            """, ct);
                    foreach (var annual in annualPlansToCreate)
                    {
                        var targetObjectiveId = annual.TargetObjectiveId ??
                            await AnnualObjectiveCopy.FindOrCreateAsync(runtime, tenant.TenantId, annual.SourceId, annual.PlanId, now, ct);
                        if (targetObjectiveId is null) return Unavailable();
                        await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO dbo.tblactionplan
                                (strategyobjectid, planid, actionplancatalogid, weight, payeshgar, modir, priority,
                                 yearstartpcn, yearcompletepcn, yearbudget, type, levelid, dummy_update, sendaction,
                                 datesend, confirmstatus, isdeleted, taskid, taskurl, createddate, modifieddate,
                                 version, createdby, modifiedby, addtosupremelevel, sendtoparentonly)
                            SELECT {targetObjectiveId}, {annual.PlanId}, source.actionplancatalogid, 0,
                                   source.payeshgar, source.modir, source.priority, source.yearstartpcn,
                                   source.yearcompletepcn, source.yearbudget, source.type, target.levelid,
                                   source.dummy_update, source.sendaction, source.datesend, source.confirmstatus,
                                   0, source.taskid, source.taskurl, {now}, {now}, 0, {runtime.User.Id}, {runtime.User.Id},
                                   source.addtosupremelevel, source.sendtoparentonly
                            FROM dbo.tblactionplan source
                            JOIN dbo.tblstrategyobject target ON target.strategyobjectid = {targetObjectiveId}
                            WHERE source.actionplanid = {annual.SourceId} AND source.actionplancatalogid = {dto.Id}
                            """, ct);
                    }
                    foreach (var catalogId in catalogIdsToCreateMonths)
                        foreach (var month in monthsToCreate ?? [])
                            await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                                INSERT INTO dbo.tblactionactplan
                                    (actionplancatalogid, planid, month, planvalue, confirmstatus, isdeleted,
                                     createddate, modifieddate, version, createdby, modifiedby)
                                VALUES ({catalogId}, {month.PlanId}, {month.Month}, NULL, {0}, {false},
                                        {now}, {now}, {0}, {runtime.User.Id}, {runtime.User.Id})
                                """, ct);
                }
                if (levelChanged) catalog.PlaningLevel = input.PlaningLevel;
                if (dto.PayeshgarId is > 0)
                {
                    catalog.Payeshgar = input.Payeshgar;
                    await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.tblactionplan SET payeshgar = {dto.PayeshgarId}
                        WHERE actionplancatalogid = {dto.Id} AND (isdeleted = 0 OR confirmstatus <> 50)
                        """, ct);
                }
                if (dto.ModirId is > 0)
                {
                    catalog.Modir = input.Modir;
                    await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE dbo.tblactionplan SET modir = {dto.ModirId}
                        WHERE actionplancatalogid = {dto.Id} AND (isdeleted = 0 OR confirmstatus <> 50)
                        """, ct);
                }
                if (dto.Code is not null && (string.IsNullOrEmpty(dto.DesThreeChar) || !dto.Code.Contains(dto.DesThreeChar, StringComparison.Ordinal)))
                    catalog.Code = dto.Code;
                catalog.Description = dto.Description;
                foreach (var ancestor in ancestors)
                {
                    ancestor.StartDate = dto.StartDate!;
                    ancestor.EndDate = dto.EndDate!;
                    ancestor.TotalBudget = dto.TotalBudget;
                    ancestor.Description = dto.Description;
                }
                await runtime.Db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return Ok(ActionPlanCatalogOutputMapper.Map(catalog));
            });
        }
        catch (BusinessException error) { return BadRequest(new { message = error.Message }); }
        catch (UnAuthorizedException) { return Forbid(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { message = "error.actionPlanCatalog.duplicate" });
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            return Conflict(new { message = "اطلاعات هم‌زمان تغییر کرده است؛ دوباره تلاش کنید." });
        }
    }

    private Task<bool> HasProtectedMonthlyDataAsync(long catalogId, CancellationToken ct) =>
        runtime.Db.Database.SqlQuery<int>($"""
            SELECT 1 AS Value FROM dbo.tblactionactplan act WITH (UPDLOCK, HOLDLOCK)
            WHERE act.actionplancatalogid = {catalogId} AND act.isdeleted = 0 AND (
                act.actualvalue IS NOT NULL OR act.actionpcn IS NOT NULL OR act.actualbudget IS NOT NULL OR
                COALESCE(act.temporarydelete, 0) <> 0 OR COALESCE(act.dummy_field, 0) <> 0 OR
                act.deviation IS NOT NULL OR act.correction IS NOT NULL OR
                act.correctionstartdateaction IS NOT NULL OR act.correctiondeadlinedate IS NOT NULL OR
                act.correctionexecuter IS NOT NULL OR act.correctionactualvalue IS NOT NULL OR
                act.royalvisionactid IS NOT NULL OR COALESCE(act.confirmstatus, 0) <> 0 OR
                act.evalcomment IS NOT NULL OR act.evalpcn IS NOT NULL OR act.evaldesc IS NOT NULL OR
                act.taskurl IS NOT NULL OR
                EXISTS (SELECT 1 FROM attach.stored_attachment attachment WITH (UPDLOCK, HOLDLOCK)
                    JOIN attach.stored_attachment other WITH (UPDLOCK, HOLDLOCK)
                      ON other.file_id = attachment.file_id AND other.attachment_id <> attachment.attachment_id
                    WHERE attachment.resource = 'ACTION_ACT_PLAN'
                      AND attachment.entity_id = CONVERT(varchar(20), act.actionactplanid)) OR
                EXISTS (SELECT 1 FROM dbo.attachment attachment WITH (UPDLOCK, HOLDLOCK)
                    WHERE attachment.entityname IN ('ACTION_ACT_PLAN', 'ActionActPlan')
                      AND attachment.entityid = act.actionactplanid))
            """).AnyAsync(ct);

    private ObjectResult Unavailable() => StatusCode(503, new { error = "ACTION_CATALOG_EDIT_WORKFLOW_UNAVAILABLE",
        message = "ویرایش این اقدام به گردش کار تکمیلی نیاز دارد که هنوز پیاده‌سازی نشده است." });
}

public sealed class EditPlanState
{
    public long Id { get; set; }
    public long? PlanId { get; set; }
    public bool? AddToSupremeLevel { get; set; }
}

public sealed class AnnualActionSource
{
    public long SourceId { get; set; }
    public long LevelId { get; set; }
    public string Title { get; set; } = string.Empty;
}

public sealed record AnnualActionPlanCopy(long SourceId, long? TargetObjectiveId, long PlanId);

public sealed class EditActionPeriod
{
    public long? PlanId { get; set; }
    public long? Month { get; set; }
    public decimal? PlanValue { get; set; }
}

public static class ActionCatalogSchedule
{
    public static bool IsComplete(string startDate, string endDate, IReadOnlyCollection<EditActionPeriod> periods)
    {
        var months = GetMonths(startDate, endDate);
        if (months is null) return false;
        var expected = months.ToHashSet();
        return periods.Count == expected.Count && periods.All(period => period.PlanId is long planId && period.Month is long month && expected.Remove((planId, month))) && expected.Count == 0;
    }

    public static IReadOnlyList<(long PlanId, long Month)>? GetMonths(string startDate, string endDate)
    {
        var start = startDate.Split('/');
        var end = endDate.Split('/');
        if (start.Length != 3 || end.Length != 3 ||
            !int.TryParse(start[0], out var startYear) || !int.TryParse(start[1], out var startMonth) ||
            !int.TryParse(end[0], out var endYear) || !int.TryParse(end[1], out var endMonth) ||
            startYear is < 1 or > 9999 || endYear is < 1 or > 9999 || endYear - startYear > 100 ||
            startMonth is < 1 or > 12 || endMonth is < 1 or > 12 ||
            (startYear, startMonth).CompareTo((endYear, endMonth)) > 0) return null;
        var months = new List<(long PlanId, long Month)>();
        for (var year = startYear; year <= endYear; year++)
            for (var month = year == startYear ? startMonth : 1; month <= (year == endYear ? endMonth : 12); month++)
                months.Add((year * 100L + 1, month));
        return months;
    }
}
