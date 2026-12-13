using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.actionDomain.repository;
using SemBackDotNet10.Controllers;
using SemBackDotNet10.Data;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SemBackDotNet10.service.impl;

namespace SemBackDotNet10.actionDomain.controller;

[ApiController]
[Authorize]
[Route("api/v1/actionActPlan/replan")]
public sealed class ActionActPlanReplanController(SemDbContext db, TenantContext tenant,
    ServiceRuntime runtime, PlaningLevelUserServiceImpl levels) : ControllerBase
{
    [HttpGet("{catalogId:long}")]
    [CheckAccess]
    public async Task<IActionResult> Get(long catalogId, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (catalogId <= 0) return BadRequest();
        var levelId = await db.Set<ActionPlanCatalog>().AsNoTracking()
            .Where(item => item.Id == catalogId && item.DeleteStatus == false &&
                           item.PlaningLevel != null && item.PlaningLevel.FactoryId == tenant.TenantId)
            .Select(item => (long?)item.PlaningLevel!.Id).SingleOrDefaultAsync(ct);
        if (levelId is null) return NotFound();
        await levels.HasAccessInLevelIdAsync(levelId, runtime.User.Id, ct);
        var repository = new ActionActPlanRepository(db);
        var result = repository.FindCatalogReplanData(catalogId);
        if (result is null) return NotFound();
        result.ActionActPlanList = repository.FindActionActPlanReplanData(catalogId);
        return Ok(result);
    }
}
