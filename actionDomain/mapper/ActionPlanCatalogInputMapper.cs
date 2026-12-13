using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.actionDomain.model.dto;
using SemBackDotNet10.actionDomain.model.entity;
using SemBackDotNet10.basicDomain.Model.Entity;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.Data;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Tenancy;

namespace SemBackDotNet10.actionDomain.mapper;

public sealed class ActionPlanCatalogInputMapper(SemDbContext db, TenantContext tenant)
{
    public async Task<ActionPlanCatalog> MapAsync(ActionPlanCatalogDto dto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (!tenant.HasTenant) throw new UnauthorizedAccessException("Tenant has not been resolved.");

        var level = await db.Set<PlaningLevel>().SingleOrDefaultAsync(
            item => item.Id == dto.LevelId && item.FactoryId == tenant.TenantId, ct)
            ?? throw new BusinessException("error.PlaningLevel.idIsNotValid");
        var payeshgar = await FindUserAsync(dto.PayeshgarId, level.Id, ct);
        var modir = await FindUserAsync(dto.ModirId, level.Id, ct);
        return new ActionPlanCatalog
        {
            Id = dto.Id ?? 0,
            Code = dto.Code,
            Description = dto.Description!,
            StartDate = dto.StartDate!,
            EndDate = dto.EndDate!,
            TotalBudget = dto.TotalBudget,
            PlaningLevel = level,
            Payeshgar = payeshgar,
            Modir = modir,
            Confirmstatus = dto.ActionConfirmStatus ?? 0,
            OutCome = dto.OutCome
        };
    }

    private async Task<User?> FindUserAsync(long? id, long levelId, CancellationToken ct)
    {
        if (id is null or 0) return null;
        // Match the catalog manager list: legacy users need explicit membership of this level.
        return await db.Set<User>().SingleOrDefaultAsync(user => user.UserId == id &&
            (user.TenantId == tenant.TenantId || (user.TenantId == null &&
                db.PlaningLevelUsers.Any(link => link.UserId == user.UserId && link.LevelId == levelId))), ct)
            ?? throw new BusinessException("error.user.idIsNotValid");
    }
}
