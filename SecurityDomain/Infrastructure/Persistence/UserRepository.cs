using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Persistence;
using SecurityUser = SemBackDotNet10.SecurityDomain.Model.Entity.User;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Persistence;

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<SecurityUser?> FindByIdAsync(long tenantId, long userId, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(user => user.TenantId == tenantId && user.UserId == userId, cancellationToken);

    public Task<SecurityUser?> FindByUsernameAsync(long tenantId, string username, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(user => user.TenantId == tenantId && user.UserName == username, cancellationToken);

    public async Task<LocalClaimsAccount?> FindExternalClaimsAccountAsync(long tenantId, string subject, string? tokenName,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(subject, out var externalId) || externalId == Guid.Empty)
            return null;

        var accounts = db.UserAccounts.AsNoTracking().Where(account =>
            account.User != null && account.User.TenantId == tenantId && account.User.OldUserId == externalId &&
            account.Provider != null && account.Provider.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(tokenName))
            accounts = accounts.Where(account => account.AccountName == tokenName || account.User!.UserName == tokenName);

        var matches = await accounts.Select(account => new
            { account.Id, account.UserId, account.User!.Retired, account.User.LoginDisabled })
            .Take(2).ToListAsync(cancellationToken);
        if (matches.Count != 1 || matches[0].Retired == true || matches[0].LoginDisabled == true)
            return null;
        return new LocalClaimsAccount(matches[0].Id, matches[0].UserId);
    }
}
