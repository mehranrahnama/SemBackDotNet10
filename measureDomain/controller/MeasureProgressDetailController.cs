using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.measureDomain.model.dto;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.measureDomain.controller;

[ApiController]
[Authorize]
[Route("api/v1")]
public sealed class MeasureProgressDetailController(ServiceRuntime runtime, TenantContext tenant,
    PlaningLevelUserServiceImpl levels) : ControllerBase
{
    [HttpGet("findMeasureRepositoryInfoByMeasureActPlanId/{measureActPlanId:long}")]
    [CheckAccess]
    public async Task<IActionResult> Get(long measureActPlanId, CancellationToken ct)
    {
        if (measureActPlanId <= 0) return BadRequest();
        if (!tenant.HasTenant) return Forbid();

        var rows = await runtime.Db.Database.SqlQuery<MeasureProgressDetailRow>($"""
            SELECT CAST(ap.dimmeasureactplanid AS bigint) AS Id, r.measurename AS MeasureName,
                   unit.desmeasuref AS MeasureUnitName, CAST(c.measureperiod AS int) AS MeasurePeriod,
                   CAST(c.dimmeasurecatalogid AS bigint) AS MeasureCatalogId,
                   CAST(r.addtosublevels AS bit) AS AddToSubLevel, CAST(m.addtosupremelevel AS bit) AS AddToSupremeLevel,
                   CAST(r.desiredmethod AS int) AS DesiredMethod, ap.planvalue AS PlanValue, ap.monthplanvalue AS MonthPlanValue,
                   CAST(r.measurepayeshtype AS tinyint) AS MeasurePayeshType, CAST(r.measuretype AS tinyint) AS MeasureType,
                   ap.actualvalue AS ActualValue, ap.dailyvalue AS DailyValue, ap.deviation AS Deviation, ap.correction AS Correction,
                   CAST(ap.confirmstatus AS bigint) AS MeasureActConfirmStatus, CAST(l.levelid AS bigint) AS LevelId,
                   CAST(c.tashilgar AS bigint) AS Tashilgar, CAST(c.modir AS bigint) AS Modir,
                   CONCAT(manager.namef, ' ', manager.familyf) AS ModirName, CAST(ap.month AS bigint) AS Month,
                   CONCAT(facilitator.namef, ' ', facilitator.familyf) AS PayeshgarName,
                   ap.correctiondeadlinedate AS CorrectionDeadlineDate, ap.correctionstartdateaction AS CorrectionStartDateAction,
                   CAST(ap.correctionexecuter AS bigint) AS CorrectionExecuter,
                   CONCAT(executer.namef, ' ', executer.familyf) AS ExecuterName,
                   ap.correctionactualvalue AS CorrectionActualValue, ap.taskurl AS TaskUrl, ap.measurepcn AS MeasurePCN,
                   objective.title AS StrategyObjTitle, l.deslevel AS DesLevel, CAST(m.measureid AS bigint) AS MeasureId,
                   CAST(m.planid AS bigint) AS PlanId
            FROM dbo.tbldimmeasureactplan ap
            JOIN dbo.tbldimmeasure m ON m.measureid = ap.dimmeasureid
            JOIN dbo.tbldimmeasurecatalog c ON c.dimmeasurecatalogid = m.dimmeasurecatalogid
            JOIN dbo.tblDimMeasureReporsitory r ON r.dimmeasurerepositoryid = c.dimmeasurecatalogrepositoryid
            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
            LEFT JOIN dbo.tblmeasureunit unit ON unit.measureunitid = r.measureunitid
            LEFT JOIN dbo.tblUser manager ON manager.userid = c.modir
            LEFT JOIN dbo.tblUser facilitator ON facilitator.userid = c.tashilgar
            LEFT JOIN dbo.tblUser executer ON executer.userid = ap.correctionexecuter
            LEFT JOIN dbo.tblstrategyobject objective ON objective.strategyobjectid = m.strategyobjectid
            WHERE ap.dimmeasureactplanid = {measureActPlanId} AND l.tenantid = {tenant.TenantId}
            """).ToListAsync(ct);
        if (rows.Count == 0) return NotFound();
        var row = rows.Single();
        try { await levels.HasAccessInLevelIdAsync(row.LevelId, runtime.User.Id, ct); }
        catch (UnAuthorizedException) { return Forbid(); }

        var result = new MeasureProgressDto
        {
            Id = row.Id, MeasureName = row.MeasureName, MeasureUnitName = row.MeasureUnitName,
            MeasurePeriod = row.MeasurePeriod, MeasureCatalogId = row.MeasureCatalogId,
            AddToSubLevel = row.AddToSubLevel, AddToSupremeLevel = row.AddToSupremeLevel,
            DesiredMethod = row.DesiredMethod, PlanValue = row.PlanValue, MonthPlanValue = row.MonthPlanValue,
            MeasurePayeshType = row.MeasurePayeshType, MeasureType = row.MeasureType,
            ActualValue = row.ActualValue, DailyValue = row.DailyValue, Deviation = row.Deviation,
            Correction = row.Correction, MeasureActConfirmStatus = row.MeasureActConfirmStatus,
            LevelID = row.LevelId, Tashilgar = row.Tashilgar, Modir = row.Modir, ModirName = row.ModirName,
            Month = row.Month, PayeshgarName = row.PayeshgarName, Correctiondeadlinedate = row.CorrectionDeadlineDate,
            Correctionstartdateaction = row.CorrectionStartDateAction, Correctionexecuter = row.CorrectionExecuter,
            ExecuterName = row.ExecuterName, CorrectionActualValue = row.CorrectionActualValue, TaskUrl = row.TaskUrl,
            MeasurePCN = row.MeasurePCN, StrategyObjTitle = row.StrategyObjTitle, DesLevel = row.DesLevel, MeasureId = row.MeasureId
        };

        if ((row.AddToSubLevel || row.AddToSupremeLevel) && row.PlanId.HasValue)
        {
            var names = new Dictionary<long, string?> { [row.MeasureCatalogId] = row.DesLevel };
            var pending = new Queue<long>();
            pending.Enqueue(row.MeasureCatalogId);
            while (pending.TryDequeue(out var current))
            {
                var relations = await runtime.Db.Database.SqlQuery<MeasureProgressRelationRow>($"""
                    SELECT CAST(rel.mainmeasurecatid AS bigint) AS MainId, mainLevel.deslevel AS MainName,
                           CAST(rel.relatedmeasurecatid AS bigint) AS RelatedId, relatedLevel.deslevel AS RelatedName
                    FROM dbo.tbldimmeasurecatalogrelation rel
                    JOIN dbo.tbldimmeasurecatalog mainCatalog ON mainCatalog.dimmeasurecatalogid = rel.mainmeasurecatid
                    JOIN dbo.tblplaninglevel mainLevel ON mainLevel.levelid = mainCatalog.levelid
                    JOIN dbo.tbldimmeasurecatalog relatedCatalog ON relatedCatalog.dimmeasurecatalogid = rel.relatedmeasurecatid
                    JOIN dbo.tblplaninglevel relatedLevel ON relatedLevel.levelid = relatedCatalog.levelid
                    WHERE rel.planid = {row.PlanId} AND (rel.mainmeasurecatid = {current} OR rel.relatedmeasurecatid = {current})
                      AND mainLevel.tenantid = {tenant.TenantId} AND relatedLevel.tenantid = {tenant.TenantId}
                    """).ToListAsync(ct);
                foreach (var relation in relations)
                {
                    if (names.TryAdd(relation.MainId, relation.MainName)) pending.Enqueue(relation.MainId);
                    if (names.TryAdd(relation.RelatedId, relation.RelatedName)) pending.Enqueue(relation.RelatedId);
                }
            }
            result.DesLevel = string.Join("، ", names.Values);
        }
        return Ok(result);
    }
}

public sealed class MeasureProgressDetailRow
{
    public long Id { get; set; }
    public string? MeasureName { get; set; }
    public string? MeasureUnitName { get; set; }
    public int MeasurePeriod { get; set; }
    public long MeasureCatalogId { get; set; }
    public bool AddToSubLevel { get; set; }
    public bool AddToSupremeLevel { get; set; }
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
    public long? PlanId { get; set; }
}

public sealed class MeasureProgressRelationRow
{
    public long MainId { get; set; }
    public string? MainName { get; set; }
    public long RelatedId { get; set; }
    public string? RelatedName { get; set; }
}
