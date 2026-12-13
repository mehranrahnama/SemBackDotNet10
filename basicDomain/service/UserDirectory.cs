using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.Common.exception;
using SemBackDotNet10.basicDomain.Model.Dto;
using SemBackDotNet10.Data;
using SemBackDotNet10.SecurityDomain.Tenancy;
using SecurityUserRole = SemBackDotNet10.SecurityDomain.Model.Entity.UserRole;

namespace SemBackDotNet10.service.impl;

// Synchronous callers use synchronous EF queries; there is no sync-over-async bridge.
public interface IUserDirectory
{
    User RequireUser(long userId, long? levelId);
    bool HasRole(long userId, string role, long? levelId);
    Task<ServicePage<UserDto>> PageByRoleAsync(string role, string? filter, ServicePageRequest page, CancellationToken ct);
}

internal sealed class UserDirectory(SemDbContext db, TenantContext tenant) : IUserDirectory
{
    private IQueryable<User> VisibleUsers(long? levelId)
    {
        if (!tenant.HasTenant) throw new UnauthorizedAccessException("No tenant has been resolved.");
        var tenantId = tenant.TenantId;
        return db.Users.Where(user => user.TenantId == tenantId ||
            (user.TenantId == null && levelId.HasValue && db.PlaningLevelUsers.Any(link =>
                link.UserId == user.UserId && link.LevelId == levelId &&
                link.Level != null && link.Level.FactoryId == tenantId)));
    }

    // Return the tracked entity from the same unit of work as ActionActPlan.
    public User RequireUser(long userId, long? levelId)
        => userId is > 0 and <= int.MaxValue
            ? VisibleUsers(levelId).SingleOrDefault(user => user.UserId == userId)
                ?? throw new BusinessException("error.user.idIsNotValid")
            : throw new BusinessException("error.user.idIsNotValid");

    private IQueryable<User> WithRole(string role, long? levelId)
        => VisibleUsers(levelId).Where(user => db.Set<SecurityUserRole>().Any(link =>
            link.UserId == user.UserId && link.Role.RoleName == role));

    public bool HasRole(long userId, string role, long? levelId)
        => userId is > 0 and <= int.MaxValue && WithRole(role, levelId).Any(user => user.UserId == userId);

    public async Task<ServicePage<UserDto>> PageByRoleAsync(string role, string? filter, ServicePageRequest page, CancellationToken ct)
    {
        var offset = page.Offset;
        var users = WithRole(role, null).AsNoTracking();
        if (filter is not null)
        {
            var pattern = "%" + filter + "%";
            users = users.Where(user => EF.Functions.Like((user.NameF ?? "") + " " + (user.FamilyF ?? ""), pattern));
        }

        var desc = page.Direction == SortDirection.Descending;
        var ordered = page.OrderBy.ToLowerInvariant() switch
        {
            "id" or "userid" => desc ? users.OrderByDescending(user => user.UserId) : users.OrderBy(user => user.UserId),
            "namef" => desc ? users.OrderByDescending(user => user.NameF).ThenBy(user => user.UserId) : users.OrderBy(user => user.NameF).ThenBy(user => user.UserId),
            "familyf" => desc ? users.OrderByDescending(user => user.FamilyF).ThenBy(user => user.UserId) : users.OrderBy(user => user.FamilyF).ThenBy(user => user.UserId),
            "username" => desc ? users.OrderByDescending(user => user.UserName).ThenBy(user => user.UserId) : users.OrderBy(user => user.UserName).ThenBy(user => user.UserId),
            _ => throw new ArgumentException("Unknown sort property.", nameof(page))
        };
        var count = await users.LongCountAsync(ct);
        var items = await ordered.Skip(offset).Take(page.Size)
            .Select(user => new UserDto(user.UserId, user.NameF, user.FamilyF)).ToListAsync(ct);
        return new(items, count, page.Page, page.Size);
    }
}
