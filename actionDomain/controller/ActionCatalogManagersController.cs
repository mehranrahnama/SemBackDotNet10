using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;
using PageDirection = SemBackDotNet10.service.impl.SortDirection;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Route("api/v1/actionPlanCatalog/modir")]
public sealed class ActionCatalogManagersController(
    ServiceRuntime runtime, PlaningLevelUserServiceImpl levels, TenantContext tenant, UserPageReader users) : ControllerBase
{
    [HttpGet("{levelId:long}")]
    [CheckAccess]
    public async Task<IActionResult> Read(long levelId, [FromQuery] int page, [FromQuery] int size,
        [FromQuery] string? orderBy, [FromQuery] string? direction, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        var effectiveSize = Math.Min(size, 200);
        if (levelId <= 0 || page < 0 || size <= 0 || (long)page * effectiveSize > int.MaxValue)
            return BadRequest(new { message = "سطح یا اطلاعات صفحه‌بندی معتبر نیست." });
        var sort = string.IsNullOrWhiteSpace(orderBy) ? "id" : orderBy.ToLowerInvariant();
        if (sort is not ("id" or "userid" or "username" or "namef" or "familyf") ||
            (!string.IsNullOrWhiteSpace(direction) && !direction.Equals("ASC", StringComparison.OrdinalIgnoreCase) &&
             !direction.Equals("DESC", StringComparison.OrdinalIgnoreCase)))
            return BadRequest(new { message = "مرتب‌سازی درخواستی معتبر نیست." });
        if (!await runtime.Db.Set<SemBackDotNet10.basicDomain.Model.Entity.PlaningLevel>()
            .AnyAsync(level => level.Id == levelId && level.FactoryId == tenant.TenantId, ct))
            return NotFound();
        try { await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct); }
        catch (UnAuthorizedException) { return Forbid(); }
        var paging = new ServicePageRequest(page, effectiveSize, sort,
            string.Equals(direction, "DESC", StringComparison.OrdinalIgnoreCase) ? PageDirection.Descending : PageDirection.Ascending);
        return Ok(await users.FindCatalogManagersAsync(levelId, paging, ct));
    }
}
