using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Common.model.entity;
using Common.utils.userRoles;
using SemBackDotNet10.actionDomain.mapper;
using SemBackDotNet10.actionDomain.model.dto;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize(Policy = "SemRequestUriAccess")]
[Route("api/v1/actionPlanCatalog/delete-status")]
public sealed class ActionPlanCatalogDeleteStatusController(
    ServiceRuntime runtime, TenantContext tenant, PlaningLevelUserServiceImpl levels,
    IConfiguration configuration, UserRolesHelpers userRoles) : ControllerBase
{
    [HttpPut]
    public async Task<IActionResult> Edit([FromBody] ActionPlanCatalogDto dto, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (dto.Id is not > 0 || dto.OutCome?.Length > 50)
            return BadRequest(new { message = "اطلاعات کاتالوگ اقدام معتبر نیست." });
        var taskUrl = configuration["ExternalServices:TaskRouter:Url"];
        if (!Uri.TryCreate(taskUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return StatusCode(503, new { error = "TASK_ROUTER_UNAVAILABLE", message = "نشانی کارتابل پیکربندی نشده است." });

        try
        {
            var strategy = runtime.Db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                runtime.Db.ChangeTracker.Clear();
                await using var transaction = await runtime.Db.Database.BeginTransactionAsync(ct);
                var levelId = await runtime.Db.Database.SqlQuery<long?>($"""
                    SELECT CAST(c.levelid AS bigint) AS Value
                    FROM dbo.tblactionplancatalog c WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                    WHERE c.actionplancatalogid = {dto.Id} AND l.tenantid = {tenant.TenantId}
                    """).SingleOrDefaultAsync(ct);
                if (levelId is null) return (IActionResult)NotFound();
                await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct);

                var catalog = await runtime.Db.Set<ActionPlanCatalog>()
                    .Include(item => item.PlaningLevel).Include(item => item.Payeshgar).Include(item => item.Modir)
                    .SingleAsync(item => item.Id == dto.Id, ct);
                if (catalog.DeleteStatus == true)
                    return Conflict(new { message = "این کاتالوگ پیش‌تر حذف شده است." });
                var previousDeleted = await runtime.Db.Database.SqlQuery<long>($"""
                    SELECT CAST(c.actionplancatalogid AS bigint) AS Value FROM dbo.tblactionplancatalog c WITH (UPDLOCK, HOLDLOCK)
                    WHERE c.levelid = {levelId} AND c.description = {catalog.Description} AND c.isdeleted = 1
                    """).Take(2).ToListAsync(ct);
                if (previousDeleted.Count > 1)
                    return Conflict(new { error = "ACTION_CATALOG_PREVIOUS_DELETION", message = "کاتالوگ حذف‌شدهٔ هم‌نام نیاز به بررسی وابستگی‌ها دارد." });

                var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking()
                    .Where(item => item.Id == tenant.TenantId)
                    .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
                if (tenantInfo is null) return Forbid();
                var immediate = new[] { tenantInfo.TenantName, tenantInfo.TenantCode }
                    .Any(value => string.Equals(value?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(value?.Trim(), "IRISA", StringComparison.OrdinalIgnoreCase));
                var previousStatus = catalog.Confirmstatus;
                var newStatus = 50L;
                if (!immediate && previousStatus != 0)
                {
                    if (dto.OutCome is not ("confirm" or "reject"))
                        return BadRequest(new { message = "نتیجهٔ گردش حذف معتبر نیست." });
                    if (runtime.User.IsAdmin)
                        newStatus = dto.OutCome == "confirm" ? 50 : 20;
                    else
                    {
                        var roleNames = userRoles.GetUserRoleNames().ToArray();
                        var status = await runtime.Db.Set<CartableStatus>().AsNoTracking()
                            .Where(item => item.EntityName == "ActionPlanCatalog" &&
                                (item.OperationType == "delete" || item.OperationType == null) &&
                                item.OutCome == dto.OutCome &&
                                ((item.FromRole == null || item.FromRole.RoleName == null)
                                    ? item.OldStatus == 30 : roleNames.Contains(item.FromRole.RoleName)))
                            .MaxAsync(item => item.NewStatus, ct);
                        if (status is null) return Forbid();
                        newStatus = dto.OutCome == "reject" && status == 30 ? 20 : status.Value;
                    }
                }

                var actor = await runtime.Db.Set<User>().SingleOrDefaultAsync(
                    user => user.UserId == runtime.User.Id && user.TenantId == tenant.TenantId, ct);
                if (actor is null) return Forbid();
                if (previousDeleted.Count == 1)
                {
                    var oldId = previousDeleted[0];
                    var hasChildAttachments = await runtime.Db.Database.SqlQuery<int>($"""
                        SELECT CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.tblactionplancatalog c
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND l.tenantid = {tenant.TenantId}
                              AND (
                                EXISTS (SELECT 1 FROM dbo.tblactionactplan p
                                    JOIN dbo.attachment a WITH (UPDLOCK, HOLDLOCK) ON a.entityid = p.actionactplanid
                                    WHERE p.actionplancatalogid = c.actionplancatalogid AND p.isdeleted = 1
                                      AND a.entityname IN ('ActionActPlan', 'ACTION_ACT_PLAN'))
                                OR EXISTS (SELECT 1 FROM dbo.tblactionactplan p
                                    JOIN attach.stored_attachment a WITH (UPDLOCK, HOLDLOCK)
                                      ON a.entity_id = CONVERT(nvarchar(50), p.actionactplanid)
                                    WHERE p.actionplancatalogid = c.actionplancatalogid AND p.isdeleted = 1
                                      AND a.resource = 'ACTION_ACT_PLAN')
                                OR EXISTS (SELECT 1 FROM dbo.tblactionactplan p
                                    JOIN eval.tblevaluationaction e ON e.actionactplanid = p.actionactplanid
                                    JOIN dbo.attachment a WITH (UPDLOCK, HOLDLOCK) ON a.entityid = e.evaluationactionid
                                    WHERE p.actionplancatalogid = c.actionplancatalogid AND p.isdeleted = 1
                                      AND a.entityname IN ('Evaluation_action_Details', 'EvaluationAction', 'EVALUATION_ACTION'))
                                OR EXISTS (SELECT 1 FROM dbo.tblactionplan p
                                    JOIN dbo.attachment a WITH (UPDLOCK, HOLDLOCK) ON a.entityid = p.actionplanid
                                    WHERE p.actionplancatalogid = c.actionplancatalogid AND p.isdeleted = 1
                                      AND a.entityname IN ('ActionPlan', 'ACTION_PLAN'))
                              )
                        ) THEN 1 ELSE 0 END AS Value
                        """).SingleAsync(ct);
                    if (hasChildAttachments != 0)
                        return Conflict(new { error = "ACTION_CATALOG_PREVIOUS_DELETION", message = "اطلاعات وابسته به کاتالوگ حذف‌شده پیوست دارد." });
                    var actionReferences = await runtime.Db.Database.SqlQuery<int>($"""
                        SELECT CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.tblactionplan p
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            JOIN dbo.tbldashboard d WITH (UPDLOCK, HOLDLOCK) ON d.actionplanid = p.actionplanid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND p.isdeleted = 1 AND l.tenantid = {tenant.TenantId}
                        ) THEN 1 ELSE 0 END + CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.tblactionplan p
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            JOIN dbo.tblactionplanstrategyobject s WITH (UPDLOCK, HOLDLOCK) ON s.actionplanid = p.actionplanid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND p.isdeleted = 1 AND l.tenantid = {tenant.TenantId}
                        ) THEN 2 ELSE 0 END AS Value
                        """).SingleAsync(ct);
                    if (actionReferences != 0)
                        return Conflict(new
                        {
                            error = "ACTION_CATALOG_ACTION_REFERENCES",
                            message = "اقدام حذف‌شدهٔ کاتالوگ در داشبورد یا ارتباط هدف استفاده شده است.",
                            hasDashboardReferences = (actionReferences & 1) != 0,
                            hasStrategyReferences = (actionReferences & 2) != 0
                        });
                    int removed;
                    try
                    {
                        await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            DELETE log FROM dbo.tblactionactplanlog log
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = log.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND l.tenantid = {tenant.TenantId}
                            """, ct);
                        await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            DELETE e FROM eval.tblevaluationaction e
                            JOIN dbo.tblactionactplan p ON p.actionactplanid = e.actionactplanid AND p.isdeleted = 1
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND l.tenantid = {tenant.TenantId};
                            DELETE p FROM dbo.tblactionactplan p
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND p.isdeleted = 1 AND l.tenantid = {tenant.TenantId};
                            DELETE w FROM dbo.tblactionplancoworker w
                            JOIN dbo.tblactionplan p ON p.actionplanid = w.actionplanid
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND p.isdeleted = 1 AND l.tenantid = {tenant.TenantId};
                            DELETE p FROM dbo.tblactionplan p
                            JOIN dbo.tblactionplancatalog c ON c.actionplancatalogid = p.actionplancatalogid
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND p.isdeleted = 1 AND l.tenantid = {tenant.TenantId};
                            """, ct);
                        removed = await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                            DELETE c FROM dbo.tblactionplancatalog c
                            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                            WHERE c.actionplancatalogid = {oldId} AND c.levelid = {levelId}
                              AND c.isdeleted = 1 AND l.tenantid = {tenant.TenantId}
                              AND NOT EXISTS (
                                  SELECT 1 FROM dbo.attachment a WITH (UPDLOCK, HOLDLOCK)
                                  WHERE a.entityid = c.actionplancatalogid
                                    AND a.entityname IN ('Connect_Action_To_Goal', 'ActionPlanCatalog', 'ACTION_PLAN_CATALOG')
                              )
                            """, ct);
                    }
                    catch (SqlException error) when (error.Number == 547)
                    {
                        return Conflict(new { error = "ACTION_CATALOG_PREVIOUS_DELETION", message = "کاتالوگ حذف‌شدهٔ هم‌نام اطلاعات وابسته دارد." });
                    }
                    if (removed == 0)
                        return Conflict(new { error = "ACTION_CATALOG_PREVIOUS_DELETION", message = "کاتالوگ حذف‌شدهٔ هم‌نام پیوست دارد یا تغییر کرده است." });
                }
                var now = runtime.Clock.GetUtcNow().UtcDateTime;
                catalog.Confirmstatus = newStatus;
                catalog.DeleteStatus = dto.OutCome != "reject" || newStatus != 20 || immediate || previousStatus == 0;
                catalog.TaskUrl = taskUrl + "Action/ActionsCatalog/ActionsCatalogCartable&entityId=" + catalog.Id + "&oldStatus=30&newStatus=" + newStatus;
                catalog.OutCome = dto.OutCome;
                catalog.Modifiedby = actor;
                catalog.Modifieddate = now;
                await runtime.Db.SaveChangesAsync(ct);
                await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.tblHistory
                        (EntityName, EntityId, Status, OutCome, DeleteFirstStatus, createdDate, modifiedDate, createdBy, modifiedBy)
                    VALUES ({"ActionPlanCatalog"}, {catalog.Id}, {newStatus}, {dto.OutCome}, {(newStatus == 30 ? previousStatus : 0)}, {now}, {now}, {runtime.User.Id}, {runtime.User.Id});
                    UPDATE dbo.tblcomment SET [lock] = 1, modifieddate = {now}, modifiedby = {runtime.User.Id}
                    WHERE entityname = {"ActionPlanCatalog"} AND entityid = {catalog.Id};
                    """, ct);
                await transaction.CommitAsync(ct);
                return Ok(ActionPlanCatalogOutputMapper.Map(catalog));
            });
        }
        catch (UnAuthorizedException) { return Forbid(); }
    }
}
