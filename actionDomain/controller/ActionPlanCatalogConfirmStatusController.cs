using Common.model.entity;
using Common.utils.userRoles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize(Policy = "SemRequestUriAccess")]
[Route("api/v1/actionPlanCatalog/ConfirmStatus/edit")]
public sealed class ActionPlanCatalogConfirmStatusController(
    ServiceRuntime runtime, TenantContext tenant, PlaningLevelUserServiceImpl levels,
    IConfiguration configuration, UserRolesHelpers userRoles) : ControllerBase
{
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Edit(long id, [FromQuery] string? outCome, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (id <= 0 || string.IsNullOrWhiteSpace(outCome) || outCome.Length > 50)
            return BadRequest(new { message = "شناسه یا نتیجهٔ گردش معتبر نیست." });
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
                    WHERE c.actionplancatalogid = {id} AND l.tenantid = {tenant.TenantId}
                    """).SingleOrDefaultAsync(ct);
                if (levelId is null) return (IActionResult)NotFound();
                await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct);
                var catalog = await runtime.Db.Set<ActionPlanCatalog>().SingleAsync(item => item.Id == id, ct);
                var previousStatus = catalog.Confirmstatus;
                var operation = previousStatus is >= 0 and <= 20 ? "create" :
                    previousStatus is >= 30 and <= 50 ? "delete" : null;
                if (operation is null) return Conflict(new { message = "وضعیت کنونی کاتالوگ معتبر نیست." });

                var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking().Where(item => item.Id == tenant.TenantId)
                    .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
                if (tenantInfo is null) return Forbid();
                var holding = new[] { tenantInfo.TenantName, tenantInfo.TenantCode }
                    .Any(value => string.Equals(value?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase));
                long newStatus;
                if (holding) newStatus = operation == "create" ? 20 : 50;
                else if (runtime.User.IsAdmin)
                    newStatus = operation == "create"
                        ? outCome is "confirm" or "replanConfirm" ? 20 : 0
                        : outCome == "confirm" ? 50 : 30;
                else
                {
                    var roleNames = userRoles.GetUserRoleNames().ToArray();
                    var status = await runtime.Db.Set<CartableStatus>().AsNoTracking()
                        .Where(item => item.EntityName == "ActionPlanCatalog" &&
                            (item.OperationType == operation || item.OperationType == null) && item.OutCome == outCome &&
                            ((item.FromRole == null || item.FromRole.RoleName == null)
                                ? item.OldStatus == previousStatus : roleNames.Contains(item.FromRole.RoleName)))
                        .MaxAsync(item => item.NewStatus, ct);
                    if (status is null) return Forbid();
                    newStatus = status.Value;
                }
                if (operation == "delete" && outCome == "reject" && newStatus == 30) newStatus = 20;
                var actor = await runtime.Db.Set<User>().SingleOrDefaultAsync(
                    user => user.UserId == runtime.User.Id && user.TenantId == tenant.TenantId, ct);
                if (actor is null) return Forbid();
                catalog.Confirmstatus = newStatus;
                catalog.DeleteStatus = newStatus > 20;
                catalog.TaskUrl = taskUrl + "Action/ActionsCatalog/ActionsCatalogCartable&entityId=" + id +
                    "&oldStatus=" + previousStatus + "&newStatus=" + newStatus;
                catalog.Modifiedby = actor;
                catalog.Modifieddate = runtime.Clock.GetUtcNow().UtcDateTime;
                await runtime.Db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return Ok();
            });
        }
        catch (UnAuthorizedException) { return Forbid(); }
    }
}
