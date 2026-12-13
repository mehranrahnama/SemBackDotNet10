using System.Text.Json.Serialization;
using Common.controller.dto.response;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.model.dto;
using SemBackDotNet10.basicDomain.Model.Dto;
using SemBackDotNet10.basicDomain.Model.Entity;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize]
[Route("api/v1/actionActPlan/page/progress")]
public sealed class ActionProgressPageController(ServiceRuntime runtime, TenantContext tenant,
    PlaningLevelUserServiceImpl levels) : ControllerBase
{
    public sealed class Input
    {
        [JsonConverter(typeof(EmptyStringNullableLongConverter))] public long? LevelId { get; set; }
        [JsonConverter(typeof(EmptyStringNullableLongConverter))] public long? PlanId { get; set; }
        [JsonConverter(typeof(EmptyStringNullableLongConverter))] public long? Month { get; set; }
        [JsonConverter(typeof(EmptyStringNullableLongConverter))] public long? Status { get; set; }
        [JsonConverter(typeof(EmptyStringNullableLongConverter))] public long? ModirId { get; set; }
        public string? Filter { get; set; }
        public bool ModirView { get; set; }
    }

    [HttpPost]
    [CheckAccess]
    public async Task<IActionResult> Page([FromBody] Input input, int page, int size, string? orderBy,
        string? direction, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (input.LevelId is not > 0 || input.PlanId is <= 0 || input.Month is < 1 or > 12 ||
            page < 0 || size <= 0 || (long)page * Math.Min(size, 200) > int.MaxValue ||
            (!string.IsNullOrWhiteSpace(direction) && !direction.Equals("ASC", StringComparison.OrdinalIgnoreCase) && !direction.Equals("DESC", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { message = "فیلتر یا اطلاعات صفحه‌بندی معتبر نیست." });
        var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking().Where(item => item.Id == tenant.TenantId)
            .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
        if (tenantInfo is null) return Forbid();
        if (!string.Equals(tenantInfo.TenantName?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(tenantInfo.TenantCode?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase))
            return StatusCode(503, new { error = "ACTION_PROGRESS_UNAVAILABLE", message = "گزارش پیشرفت برای این سازمان هنوز پیاده‌سازی نشده است." });

        await levels.HasAccessInLevelIdAsync(input.LevelId, runtime.User.Id, ct);
        var includeChildren = input.ModirView && (runtime.User.IsAdmin || User.IsInRole("Modiriat"));
        var sanaye = input.Status == 40 && User.IsInRole("SanayeUser");
        var unrestrictedStatus = input.Status is not (0 or 20 or 30 or 70) && !sanaye;
        var userId = runtime.User.Id;
        var isAdmin = runtime.User.IsAdmin;
        var pattern = input.Filter is null ? null : $"%{input.Filter}%";
        var query = runtime.Db.Database.SqlQuery<ActionProgressRow>($"""
            SELECT CAST(act.actionactplanid AS bigint) AS ActionActPlanId, CAST(cat.actionplancatalogid AS bigint) AS ActionPlanCatalogId,
                   CAST(ap.actionplanid AS bigint) AS ActionPlanId, CAST(act.planid AS bigint) AS PlanId,
                   cat.description AS ActionPlanCatalogDescription, objective.title AS HadafName,
                   CONCAT(observer.namef, ' ', observer.familyf) AS PayeshgarName, act.planvalue AS PlanValue,
                   act.actualvalue AS ActualValue, CAST(act.actualbudget AS bigint) AS ActualBudget,
                   act.deviation AS Deviation, act.correction AS Correction, CAST(act.confirmstatus AS bigint) AS ActionActPlanConfirmStatus,
                   CAST(ap.modir AS bigint) AS ModirId, CONCAT(manager.namef, ' ', manager.familyf) AS ModirName,
                   CAST(ap.payeshgar AS bigint) AS PayeshgarId, CAST(l.levelid AS bigint) AS LevelId, CAST(act.month AS bigint) AS Month,
                   act.correctionstartdateaction AS CorrectionStartDateAction, act.correctiondeadlinedate AS CorrectionDeadlineDate,
                   CAST(cat.payeshgar AS bigint) AS CorrectionExecuter, CONCAT(catalogUser.namef, ' ', catalogUser.familyf) AS ExecuterName,
                   cat.enddate AS EndDate, cat.startdate AS StartDate, act.correctionactualvalue AS CorrectionActualValue, act.actionpcn AS ActionPCN,
                   CAST(CASE WHEN l.parentid IS NULL AND EXISTS (SELECT 1 FROM dbo.tblactionplancatalogrelation rel
                       WHERE rel.mainactionplancatalogid = cat.actionplancatalogid) THEN 1 ELSE 0 END AS bit) AS IsRoot,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM attach.stored_attachment attachment WHERE attachment.resource = N'ACTION_ACT_PLAN'
                       AND attachment.entity_id = CONVERT(nvarchar(50), act.actionactplanid) AND attachment.file_id IS NOT NULL)
                       THEN 1 ELSE 0 END AS bit) AS HasUploadedFile
            FROM dbo.tblactionplan ap
            JOIN dbo.tblactionplancatalog cat ON cat.actionplancatalogid = ap.actionplancatalogid
            JOIN dbo.tblactionactplan act ON act.actionplancatalogid = cat.actionplancatalogid
            JOIN dbo.tblplaninglevel l ON l.levelid = ap.levelid
            LEFT JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = ap.strategyobjectid
            LEFT JOIN dbo.tblUser observer ON observer.userid = ap.payeshgar
            LEFT JOIN dbo.tblUser manager ON manager.userid = ap.modir
            LEFT JOIN dbo.tblUser catalogUser ON catalogUser.userid = cat.payeshgar
            WHERE l.tenantid = {tenant.TenantId} AND (l.levelid = {input.LevelId} OR ({includeChildren} = 1 AND l.parentid = {input.LevelId}))
              AND act.planvalue IS NOT NULL AND ap.isdeleted = 0 AND act.isdeleted = 0
              AND ({input.PlanId} IS NULL OR (ap.planid = {input.PlanId} AND act.planid = {input.PlanId}))
              AND ({input.Month} IS NULL OR act.month = {input.Month}) AND ({input.Status} IS NULL OR act.confirmstatus = {input.Status})
              AND (({isAdmin} = 1 AND ({input.ModirId} IS NULL OR ap.modir = {input.ModirId}))
                   OR (ap.payeshgar = {userId} AND ({input.Status} = 0 OR {unrestrictedStatus} = 1))
                   OR (ap.modir = {userId} AND ({input.Status} = 20 OR {unrestrictedStatus} = 1))
                   OR (l.facilitator = {userId} AND ({input.Status} = 30 OR {unrestrictedStatus} = 1))
                   OR (l.responsibleid = {userId} AND ({input.Status} = 70 OR {unrestrictedStatus} = 1)) OR {sanaye} = 1)
              AND ({pattern} IS NULL OR objective.title LIKE {pattern} OR cat.description LIKE {pattern}
                   OR CONCAT(observer.namef, ' ', observer.familyf) LIKE {pattern} OR CONCAT(manager.namef, ' ', manager.familyf) LIKE {pattern})
            """);
        var ordered = input.Filter is not null ? query.OrderBy(row => row.Month).ThenBy(row => row.ActionActPlanId).ThenBy(row => row.ActionPlanId)
            : input.Month is null ? query.OrderBy(row => row.ActionPlanCatalogDescription).ThenBy(row => row.ActionActPlanId).ThenBy(row => row.ActionPlanId)
            : query.OrderBy(row => row.ActionActPlanId).ThenBy(row => row.ActionPlanId);
        var all = await ordered.ToListAsync(ct);
        var distinct = all.DistinctBy(row => row.ActionActPlanId).ToArray();
        var limit = Math.Min(size, 200);
        var selected = distinct.Skip(page * limit).Take(limit).ToArray();
        var activitiesByCatalog = new Dictionary<long, List<ActionPlanActivityDto>>();
        var titlesByCatalogAndPlan = new Dictionary<(long, long?), string>();
        var content = new List<ActionProgressDto>();
        foreach (var row in selected)
        {
            var titleKey = (row.ActionPlanCatalogId, row.PlanId);
            if (!titlesByCatalogAndPlan.TryGetValue(titleKey, out var titles))
            {
                var objectiveTitles = await runtime.Db.Database.SqlQuery<string>($"""
                    SELECT objective.title AS Value FROM dbo.tblactionplan ap
                    JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = ap.strategyobjectid
                    WHERE ap.actionplancatalogid = {row.ActionPlanCatalogId} AND ap.planid = {row.PlanId} AND ap.isdeleted = 0
                    """).ToListAsync(ct);
                titles = string.Join("-", objectiveTitles);
                titlesByCatalogAndPlan[titleKey] = titles;
            }
            if (!activitiesByCatalog.TryGetValue(row.ActionPlanCatalogId, out var activities))
            {
                var activityRows = await runtime.Db.Database.SqlQuery<ActionProgressActivityRow>($"""
                    SELECT CAST(a.actionplanactivityid AS bigint) AS Id, a.activityname AS ActivityName,
                           a.datestart AS DateStart, a.dateend AS DateEnd, CAST(a.accountable AS bigint) AS AccountableId,
                           CONCAT(accountable.namef, ' ', accountable.familyf) AS AccountableName,
                           CAST(a.weight AS real) AS Weight, a.entityid AS EntityId
                    FROM dbo.tblactionplanactivity a LEFT JOIN dbo.tblUser accountable ON accountable.userid = a.accountable
                    WHERE a.actionplancatalogid = {row.ActionPlanCatalogId}
                    """).ToListAsync(ct);
                activities = new List<ActionPlanActivityDto>();
                foreach (var activity in activityRows)
                {
                    var attachments = activity.EntityId is null ? new List<StoredAttachmentResDto>() :
                        await runtime.Db.Database.SqlQuery<StoredAttachmentResDto>($"""
                            SELECT CAST(a.attachment_id AS bigint) AS Id, a.entity_id AS EntityId, a.file_name AS FileName,
                                   a.file_type AS FileType, CAST(a.file_size AS bigint) AS FileSize, a.description AS Description,
                                   CAST(NULL AS nvarchar(max)) AS DownloadUrl, CAST(a.created_by AS bigint) AS CreatedBy,
                                   CAST(a.modified_by AS bigint) AS ModifiedBy
                            FROM attach.stored_attachment a WHERE a.resource = N'ACTION_PLAN_ACTIVITY' AND a.entity_id = {activity.EntityId}
                            """).ToListAsync(ct);
                    activities.Add(new ActionPlanActivityDto { Id = activity.Id, ActivityName = activity.ActivityName,
                        DateStart = activity.DateStart, DateEnd = activity.DateEnd, AccountableId = activity.AccountableId,
                        AccountableName = activity.AccountableName, Weight = activity.Weight, EntityId = activity.EntityId,
                        ActionPlanCatalogId = row.ActionPlanCatalogId, Attachments = attachments, HasUploadedFile = attachments.Count != 0 });
                }
                activitiesByCatalog[row.ActionPlanCatalogId] = activities;
            }
            content.Add(new ActionProgressDto { ActionActPlanId = row.ActionActPlanId, ActionPlanCatalogId = row.ActionPlanCatalogId,
                ActionPlanCatalogDescription = row.ActionPlanCatalogDescription, HadafName = titles, PayeshgarName = row.PayeshgarName,
                PlanValue = row.PlanValue, ActualValue = row.ActualValue, ActualBudget = row.ActualBudget, Deviation = row.Deviation,
                Correction = row.Correction, ActionActPlanConfirmStatus = row.ActionActPlanConfirmStatus, ModirId = row.ModirId,
                ModirName = row.ModirName, PayeshgarId = row.PayeshgarId, LevelId = row.LevelId, Month = row.Month,
                CorrectionStartDateAction = row.CorrectionStartDateAction, CorrectionDeadlineDate = row.CorrectionDeadlineDate,
                CorrectionExecuter = row.CorrectionExecuter, ExecuterName = row.ExecuterName, EndDate = row.EndDate,
                StartDate = row.StartDate, CorrectionActualValue = row.CorrectionActualValue, ActionPCN = row.ActionPCN,
                IsRoot = row.IsRoot, HasUploadedFile = row.HasUploadedFile, Activities = activities });
        }
        return Ok(new ServicePage<ActionProgressDto>(content, distinct.LongLength, page, limit));
    }
}

public sealed class ActionProgressRow
{
    public long ActionActPlanId { get; set; }
    public long ActionPlanCatalogId { get; set; }
    public long ActionPlanId { get; set; }
    public long? PlanId { get; set; }
    public string? ActionPlanCatalogDescription { get; set; }
    public string? HadafName { get; set; }
    public string? PayeshgarName { get; set; }
    public decimal? PlanValue { get; set; }
    public decimal? ActualValue { get; set; }
    public long? ActualBudget { get; set; }
    public string? Deviation { get; set; }
    public string? Correction { get; set; }
    public long? ActionActPlanConfirmStatus { get; set; }
    public long? ModirId { get; set; }
    public string? ModirName { get; set; }
    public long? PayeshgarId { get; set; }
    public long LevelId { get; set; }
    public long? Month { get; set; }
    public DateTime? CorrectionStartDateAction { get; set; }
    public DateTime? CorrectionDeadlineDate { get; set; }
    public long? CorrectionExecuter { get; set; }
    public string? ExecuterName { get; set; }
    public string? EndDate { get; set; }
    public string? StartDate { get; set; }
    public decimal? CorrectionActualValue { get; set; }
    public decimal? ActionPCN { get; set; }
    public bool IsRoot { get; set; }
    public bool HasUploadedFile { get; set; }
}

public sealed class ActionProgressActivityRow
{
    public long Id { get; set; }
    public string? ActivityName { get; set; }
    public string? DateStart { get; set; }
    public string? DateEnd { get; set; }
    public long? AccountableId { get; set; }
    public string? AccountableName { get; set; }
    public float? Weight { get; set; }
    public string? EntityId { get; set; }
}
