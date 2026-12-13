using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.mapper;
using SemBackDotNet10.actionDomain.model.dto;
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
public sealed class ActionPlanCatalogCreateController(
    ServiceRuntime runtime, TenantContext tenant, PlaningLevelUserServiceImpl levels,
    ActionPlanCatalogInputMapper mapper) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ActionPlanCatalogDto dto, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Forbid();
        if (dto.Id is not (null or 0) || dto.LevelId is null or <= 0 ||
            string.IsNullOrWhiteSpace(dto.Description) || dto.Description.Length > 200 ||
            dto.Code?.Length > 20 || dto.OutCome?.Length > 50)
            return BadRequest(new { message = "اطلاعات کاتالوگ اقدام معتبر نیست." });

        try
        {
            ActionCatalogDateValidator.Validate(dto.StartDate, dto.EndDate);
            var tenantInfo = await runtime.Db.Set<Tenant>().AsNoTracking()
                .Where(item => item.Id == tenant.TenantId)
                .Select(item => new { item.TenantName, item.TenantCode }).SingleOrDefaultAsync(ct);
            if (tenantInfo is null) return Forbid();
            if (!string.Equals(tenantInfo.TenantName?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(tenantInfo.TenantCode?.Trim(), "MSCHOLDING", StringComparison.OrdinalIgnoreCase))
                return StatusCode(503, new { error = "ACTION_CATALOG_WORKFLOW_UNAVAILABLE", message = "گردش کار ایجاد کاتالوگ برای این سازمان هنوز پیکربندی نشده است." });

            await levels.HasAccessInLevelIdAsync(dto.LevelId, runtime.User.Id, ct);
            var strategy = runtime.Db.Database.CreateExecutionStrategy();
            var catalog = await strategy.ExecuteAsync(async () =>
            {
                runtime.Db.ChangeTracker.Clear();
                await using var transaction = await runtime.Db.Database.BeginTransactionAsync(ct);
                var entity = await mapper.MapAsync(dto, ct);
                var actor = await runtime.Db.Set<User>().SingleOrDefaultAsync(
                    user => user.UserId == runtime.User.Id && user.TenantId == tenant.TenantId, ct)
                    ?? throw new UnauthorizedAccessException("The current user was not found in the tenant.");
                var now = DateTime.UtcNow;
                entity.Confirmstatus = 20;
                entity.Createdby = actor;
                entity.Modifiedby = actor;
                entity.Createddate = now;
                entity.Modifieddate = now;
                runtime.Db.Add(entity);
                await runtime.Db.SaveChangesAsync(ct);
                await runtime.Db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO dbo.tblHistory
                        (EntityName, EntityId, Status, OutCome, DeleteFirstStatus, createdDate, modifiedDate, createdBy, modifiedBy)
                    VALUES ({"ActionPlanCatalog"}, {entity.Id}, {entity.Confirmstatus}, {dto.OutCome}, {0}, {now}, {now}, {runtime.User.Id}, {runtime.User.Id})
                    """, ct);
                await transaction.CommitAsync(ct);
                return entity;
            });
            return Ok(ActionPlanCatalogOutputMapper.Map(catalog));
        }
        catch (BusinessException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (UnAuthorizedException)
        {
            return Forbid();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { message = "error.actionPlanCatalog.duplicate" });
        }
    }
}
