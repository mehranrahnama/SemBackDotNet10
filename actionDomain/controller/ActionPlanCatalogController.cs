using Common.model.entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize(Policy = "SemRequestUriAccess")]
[Route("api/v1")]
public sealed class ActionPlanCatalogController(ServiceRuntime runtime, TenantContext tenant, IConfiguration configuration) : ControllerBase
{
    [HttpGet("expireActionPlanCatalogTasks")]
    public async Task<IActionResult> ExpireActionPlanCatalogTasks([FromHeader(Name = "factoryid")] string? factoryId, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (!long.TryParse(factoryId, out var tenantId) || tenantId <= 0)
            return BadRequest(new { message = "هدر factoryid ارسال نشده یا مقدار آن معتبر نیست." });
        if (tenantId != tenant.TenantId) return Forbid();

        var taskUrl = configuration["ExternalServices:TaskRouter:Url"];
        if (!Uri.TryCreate(taskUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return StatusCode(503, new { error = "TASK_ROUTER_UNAVAILABLE", message = "نشانی کارتابل پیکربندی نشده است." });

        var strategy = runtime.Db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            runtime.Db.ChangeTracker.Clear();
            await using var transaction = await runtime.Db.Database.BeginTransactionAsync(ct);
            var setting = await runtime.Db.Set<Setting>().AsNoTracking()
                .Where(item => item.TenantId == tenantId && item.SettingKey == "max.expired.date")
                .Select(item => item.SettingValue).SingleOrDefaultAsync(ct);
            var now = runtime.Clock.GetLocalNow().DateTime;
            if (!int.TryParse(setting, out var days) || days < 0 || days > (now - DateTime.MinValue).TotalDays)
                return (IActionResult)Conflict(new { error = "EXPIRATION_SETTING_INVALID", message = "تنظیم تعداد روز انقضای تسک معتبر نیست." });
            var cutoff = now.AddDays(-days);
            var actor = await runtime.Db.Set<User>().SingleOrDefaultAsync(
                user => user.UserId == runtime.User.Id && user.TenantId == tenantId, ct);
            if (actor is null) return Forbid();

            var catalogs = await runtime.Db.Set<ActionPlanCatalog>().FromSqlInterpolated($"""
                SELECT c.* FROM dbo.tblactionplancatalog c WITH (UPDLOCK, HOLDLOCK)
                JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                WHERE l.tenantid = {tenantId} AND c.modifieddate < {cutoff} AND c.confirmstatus NOT IN (20, 50)
                """).ToListAsync(ct);
            var statuses = await runtime.Db.Set<CartableStatus>().AsNoTracking()
                .Where(item => item.EntityName == "ActionPlanCatalog" && item.OutCome == "confirm")
                .Select(item => new { item.OldStatus, item.NewStatus }).ToListAsync(ct);
            foreach (var catalog in catalogs)
            {
                var transitions = statuses.Where(item => item.OldStatus == catalog.Confirmstatus).ToList();
                if (transitions.Count != 1 || transitions[0].NewStatus is null)
                    return Conflict(new { error = "CARTABLE_STATUS_INVALID", message = "انتقال وضعیت کارتابل برای کاتالوگ منقضی معتبر نیست.", id = catalog.Id });
                var previousStatus = catalog.Confirmstatus;
                var newStatus = transitions[0].NewStatus!.Value;
                catalog.Confirmstatus = newStatus;
                catalog.TaskUrl = taskUrl + "Action/ActionsCatalog/ActionsCatalogCartable&entityId=" + catalog.Id +
                    "&oldStatus=" + previousStatus + "&newStatus=" + newStatus;
                catalog.Modifiedby = actor;
                catalog.Modifieddate = now;
                await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.tblHistory
                        (EntityName, EntityId, Status, OutCome, DeleteFirstStatus, createdDate, modifiedDate, createdBy, modifiedBy)
                    VALUES ({"ActionPlanCatalog"}, {catalog.Id}, {newStatus}, {"expired"}, {0}, {now}, {now}, {runtime.User.Id}, {runtime.User.Id});
                    UPDATE dbo.tblcomment SET [lock] = 1, modifieddate = {now}, modifiedby = {runtime.User.Id}
                    WHERE entityname = {"ActionPlanCatalog"} AND entityid = {catalog.Id};
                    """, ct);
            }
            await runtime.Db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Ok();
        });
    }
}
