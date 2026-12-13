using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize(Policy = "SemRequestUriAccess")]
[Route("api/v1/actionPlanCatalog")]
public sealed class ActionPlanCatalogDeleteController(
    ServiceRuntime runtime, PlaningLevelUserServiceImpl levels, TenantContext tenant) : ControllerBase
{
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (id <= 0) return BadRequest(new { message = "شناسهٔ کاتالوگ اقدام معتبر نیست." });

        var levelId = await runtime.Db.Database.SqlQuery<long?>($"""
            SELECT CAST(c.levelid AS bigint) AS Value
            FROM dbo.tblactionplancatalog c
            JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
            WHERE c.actionplancatalogid = {id} AND l.tenantid = {tenant.TenantId}
            """).SingleOrDefaultAsync(ct);
        if (levelId is null) return NotFound();

        try
        {
            await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct);
            var affected = await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE c FROM dbo.tblactionplancatalog c
                JOIN dbo.tblplaninglevel l ON l.levelid = c.levelid
                WHERE c.actionplancatalogid = {id} AND c.levelid = {levelId}
                  AND l.tenantid = {tenant.TenantId}
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.attachment a WITH (UPDLOCK, HOLDLOCK)
                      WHERE a.entityid = c.actionplancatalogid
                        AND a.entityname IN ('Connect_Action_To_Goal', 'ActionPlanCatalog', 'ACTION_PLAN_CATALOG')
                  )
                """, ct);
            return affected == 0
                ? Conflict(new { message = "کاتالوگ اقدام پیوست دارد یا هم‌زمان تغییر کرده است." })
                : Ok();
        }
        catch (UnAuthorizedException)
        {
            return Forbid();
        }
        catch (SqlException error) when (error.Number == 547)
        {
            return Conflict(new { message = "کاتالوگ اقدام دارای اطلاعات وابسته است و قابل حذف نیست." });
        }
    }
}
