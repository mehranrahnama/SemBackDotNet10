using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.basicDomain.Model.Entity;
using SemBackDotNet10.basicDomain.Model.Dto;
using SemBackDotNet10.measureDomain.model.dto;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.measureDomain.controller;

[ApiController]
[Authorize]
[Route("api/v1/measureActPlan/measure-progress/page")]
public sealed class MeasureProgressPageController(ServiceRuntime runtime, TenantContext tenant,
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
        if (input.LevelId is not > 0 || input.PlanId is not > 0 || input.Month is < 1 or > 12 ||
            page < 0 || size <= 0 || (long)page * Math.Min(size, 200) > int.MaxValue ||
            (!string.IsNullOrWhiteSpace(direction) && !direction.Equals("ASC", StringComparison.OrdinalIgnoreCase) && !direction.Equals("DESC", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { message = "فیلتر یا اطلاعات صفحه‌بندی معتبر نیست." });
        var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking().Where(item => item.Id == tenant.TenantId)
            .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
        if (tenantInfo is null) return Forbid();
        if (!string.Equals(tenantInfo.TenantName?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(tenantInfo.TenantCode?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase))
            return StatusCode(503, new { error = "MEASURE_PROGRESS_UNAVAILABLE", message = "گزارش پیشرفت برای این سازمان هنوز پیاده‌سازی نشده است." });

        try { await levels.HasAccessInLevelIdAsync(input.LevelId, runtime.User.Id, ct); }
        catch (UnAuthorizedException) { return Forbid(); }
        var includeChildren = input.ModirView && (runtime.User.IsAdmin || User.IsInRole("Modiriat"));
        var sanaye = input.Status == 40 && User.IsInRole("SanayeUser");
        var unrestrictedStatus = input.Status is not (0 or 20 or 30 or 70) && !sanaye;
        var userId = runtime.User.Id;
        var isAdmin = runtime.User.IsAdmin;
        var pattern = input.Filter is null ? null : $"%{input.Filter}%";
        var query = runtime.Db.Database.SqlQuery<MeasureProgressRow>($"""
            SELECT CAST(ap.dimmeasureactplanid AS bigint) AS Id, r.measurename AS MeasureName, unit.desmeasuref AS MeasureUnitName,
                   CAST(c.measureperiod AS int) AS MeasurePeriod, CAST(r.desiredmethod AS int) AS DesiredMethod,
                   ap.planvalue AS PlanValue, ap.monthplanvalue AS MonthPlanValue,
                   CAST(r.measurepayeshtype AS tinyint) AS MeasurePayeshType, CAST(r.measuretype AS tinyint) AS MeasureType,
                   ap.actualvalue AS ActualValue, ap.dailyvalue AS DailyValue, ap.deviation AS Deviation, ap.correction AS Correction,
                   CAST(ap.confirmstatus AS bigint) AS MeasureActConfirmStatus, CAST(l.levelid AS bigint) AS LevelId,
                   CAST(m.tashilgar AS bigint) AS Tashilgar, CAST(m.modir AS bigint) AS Modir,
                   CAST(m.confirmstatus AS bigint) AS MeasureConfirmStatus, manager.namef AS ManagerFirstName,
                   CONCAT(manager.namef, ' ', manager.familyf) AS ModirName, CAST(ap.month AS bigint) AS Month,
                   CONCAT(facilitator.namef, ' ', facilitator.familyf) AS PayeshgarName,
                   ap.correctiondeadlinedate AS CorrectionDeadlineDate, ap.correctionstartdateaction AS CorrectionStartDateAction,
                   CAST(c.tashilgar AS bigint) AS CorrectionExecuter, CONCAT(catalogUser.namef, ' ', catalogUser.familyf) AS ExecuterName,
                   ap.correctionactualvalue AS CorrectionActualValue, ap.taskurl AS TaskUrl, ap.measurepcn AS MeasurePCN,
                   objective.title AS StrategyObjTitle, l.deslevel AS DesLevel, CAST(m.measureid AS bigint) AS MeasureId,
                   CAST(CASE WHEN l.parentid IS NULL AND EXISTS (SELECT 1 FROM dbo.tbldimmeasurecatalogrelation rel
                       WHERE rel.mainmeasurecatid = c.dimmeasurecatalogid) THEN 1 ELSE 0 END AS bit) AS IsRoot,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM attach.stored_attachment a WHERE a.resource = N'MEASURE_ACT_PLAN'
                       AND a.entity_id = CONVERT(nvarchar(50), ap.dimmeasureactplanid) AND a.file_id IS NOT NULL)
                       THEN 1 ELSE 0 END AS bit) AS HasUploadedFile
            FROM dbo.tbldimmeasureactplan ap
            JOIN dbo.tbldimmeasure m ON m.measureid = ap.dimmeasureid
            JOIN dbo.tbldimmeasurecatalog c ON c.dimmeasurecatalogid = m.dimmeasurecatalogid
            JOIN dbo.tblDimMeasureReporsitory r ON r.dimmeasurerepositoryid = c.dimmeasurecatalogrepositoryid
            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
            LEFT JOIN dbo.tblmeasureunit unit ON unit.measureunitid = r.measureunitid
            LEFT JOIN dbo.tblUser manager ON manager.userid = m.modir
            LEFT JOIN dbo.tblUser facilitator ON facilitator.userid = m.tashilgar
            LEFT JOIN dbo.tblUser catalogUser ON catalogUser.userid = c.tashilgar
            LEFT JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = m.strategyobjectid
            WHERE l.tenantid = {tenant.TenantId} AND (l.levelid = {input.LevelId} OR ({includeChildren} = 1 AND l.parentid = {input.LevelId}))
              AND m.planid = {input.PlanId} AND ap.planvalue IS NOT NULL AND ap.active = 1 AND ap.isdeleted = 0 AND m.isplanned = 1
              AND (m.confirmstatus = 20 OR l.parentid IS NULL)
              AND ({input.Month} IS NULL OR ap.month = {input.Month}) AND ({input.Status} IS NULL OR ap.confirmstatus = {input.Status})
              AND (({isAdmin} = 1 AND ({input.ModirId} IS NULL OR m.modir = {input.ModirId}))
                   OR (m.tashilgar = {userId} AND ({input.Status} = 0 OR {unrestrictedStatus} = 1))
                   OR (m.modir = {userId} AND ({input.Status} = 20 OR {unrestrictedStatus} = 1))
                   OR (l.facilitator = {userId} AND ({input.Status} = 30 OR {unrestrictedStatus} = 1))
                   OR (l.responsibleid = {userId} AND ({input.Status} = 70 OR {unrestrictedStatus} = 1)) OR {sanaye} = 1)
              AND ({pattern} IS NULL OR r.measurename LIKE {pattern} OR CONCAT(manager.namef, ' ', manager.familyf) LIKE {pattern})
            """);
        var total = await query.LongCountAsync(ct);
        var ordered = query.OrderBy(row => row.MeasureName).ThenBy(row => row.Month);
        var descending = string.Equals(direction, "DESC", StringComparison.OrdinalIgnoreCase);
        ordered = (orderBy?.ToLowerInvariant(), descending) switch
        {
            ("measurename", true) => ordered.ThenByDescending(row => row.MeasureName),
            ("measurename", false) => ordered.ThenBy(row => row.MeasureName),
            ("modirname", true) => ordered.ThenByDescending(row => row.ManagerFirstName),
            ("modirname", false) => ordered.ThenBy(row => row.ManagerFirstName),
            ("measureactconfirmstatus", true) => ordered.ThenByDescending(row => row.MeasureConfirmStatus),
            ("measureactconfirmstatus", false) => ordered.ThenBy(row => row.MeasureConfirmStatus),
            (_, true) => ordered.ThenByDescending(row => row.Id),
            _ => ordered.ThenBy(row => row.Id)
        };
        var limit = Math.Min(size, 200);
        var rows = await ordered.Skip(page * limit).Take(limit).ToListAsync(ct);
        var content = rows.Select(row => new MeasureProgressDto
        {
            Id = row.Id, MeasureName = row.MeasureName, MeasureUnitName = row.MeasureUnitName,
            MeasurePeriod = row.MeasurePeriod, DesiredMethod = row.DesiredMethod, PlanValue = row.PlanValue,
            MonthPlanValue = row.MonthPlanValue, MeasurePayeshType = row.MeasurePayeshType, MeasureType = row.MeasureType,
            ActualValue = row.ActualValue, DailyValue = row.DailyValue, Deviation = row.Deviation, Correction = row.Correction,
            MeasureActConfirmStatus = row.MeasureActConfirmStatus, LevelID = row.LevelId, Tashilgar = row.Tashilgar,
            Modir = row.Modir, ModirName = row.ModirName, Month = row.Month, PayeshgarName = row.PayeshgarName,
            Correctiondeadlinedate = row.CorrectionDeadlineDate, Correctionstartdateaction = row.CorrectionStartDateAction,
            Correctionexecuter = row.CorrectionExecuter, ExecuterName = row.ExecuterName, CorrectionActualValue = row.CorrectionActualValue,
            TaskUrl = row.TaskUrl, MeasurePCN = row.MeasurePCN, StrategyObjTitle = row.StrategyObjTitle,
            DesLevel = row.DesLevel, MeasureId = row.MeasureId, IsRoot = row.IsRoot, HasUploadedFile = row.HasUploadedFile
        }).ToArray();
        return Ok(new ServicePage<MeasureProgressDto>(content, total, page, limit));
    }
}

public sealed class MeasureProgressRow
{
    public long Id { get; set; }
    public string? MeasureName { get; set; }
    public string? MeasureUnitName { get; set; }
    public int MeasurePeriod { get; set; }
    public int DesiredMethod { get; set; }
    public decimal? PlanValue { get; set; }
    public decimal? MonthPlanValue { get; set; }
    public byte MeasurePayeshType { get; set; }
    public byte MeasureType { get; set; }
    public decimal? ActualValue { get; set; }
    public decimal? DailyValue { get; set; }
    public string? Deviation { get; set; }
    public string? Correction { get; set; }
    public long? MeasureActConfirmStatus { get; set; }
    public long LevelId { get; set; }
    public long? Tashilgar { get; set; }
    public long? Modir { get; set; }
    public long? MeasureConfirmStatus { get; set; }
    public string? ManagerFirstName { get; set; }
    public string? ModirName { get; set; }
    public long? Month { get; set; }
    public string? PayeshgarName { get; set; }
    public DateTime? CorrectionDeadlineDate { get; set; }
    public DateTime? CorrectionStartDateAction { get; set; }
    public long? CorrectionExecuter { get; set; }
    public string? ExecuterName { get; set; }
    public decimal? CorrectionActualValue { get; set; }
    public string? TaskUrl { get; set; }
    public decimal? MeasurePCN { get; set; }
    public string? StrategyObjTitle { get; set; }
    public string? DesLevel { get; set; }
    public long MeasureId { get; set; }
    public bool IsRoot { get; set; }
    public bool HasUploadedFile { get; set; }
}
