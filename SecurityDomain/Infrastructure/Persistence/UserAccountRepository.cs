using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Persistence;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Persistence;

public sealed class UserAccountRepository(AppDbContext db) : IUserAccountRepository
{
    public Task<UserAccount?> FindJdbcAccountAsync(long tenantId, string username, CancellationToken cancellationToken = default) =>
        db.UserAccounts
            .Include(account => account.User)
            .Include(account => account.Provider)
            .Where(account => account.AccountName == username && account.Provider != null && account.Provider.TenantId == tenantId
                && account.User != null && account.User.TenantId == tenantId)
            .Where(account => account.Provider!.Type == "JDBC" || account.Provider.Type == "DAO")
            .SingleOrDefaultAsync(cancellationToken);

    public Task<UserAccount?> FindByUsernameAsync(long tenantId, string username, CancellationToken cancellationToken = default) =>
        db.UserAccounts
            .Include(account => account.User)
            .Include(account => account.Provider)
            .Where(account => account.AccountName == username &&
                              account.Provider != null &&
                              account.Provider.TenantId == tenantId)
            .OrderBy(account => account.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<LocalClaimsAccount?> FindLocalClaimsAccountAsync(long tenantId, string username, CancellationToken cancellationToken = default) =>
        db.UserAccounts.AsNoTracking()
            .Where(account => account.AccountName == username && account.Provider != null && account.Provider.TenantId == tenantId)
            .OrderBy(account => account.Id)
            .Select(account => new LocalClaimsAccount(account.Id, account.UserId))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<LdapAccountIdentity?> FindLdapIdentityAsync(long tenantId, long providerId, string accountName, CancellationToken cancellationToken = default) =>
        db.UserAccounts.AsNoTracking()
            .Where(account => account.ProviderId == providerId && account.Provider != null &&
                              account.Provider.TenantId == tenantId &&
                              account.User != null && account.User.TenantId == tenantId &&
                              account.AccountName.ToUpper() == accountName.ToUpper())
            // LDAP only needs identity and status. Legacy audit columns may be NULL
            // even though the shared audit base maps them to non-nullable CLR types.
            .Select(account => new LdapAccountIdentity(account.Id, account.AccountName, account.User!.UserId,
                account.User.NameF, account.User.FamilyF, account.User.LoginDisabled, account.User.Retired))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<UserAccount?> FindByUserIdAsync(long tenantId, long userId, CancellationToken cancellationToken = default) =>
        db.UserAccounts
            .Include(account => account.User)
            .Include(account => account.Provider)
            .Where(account => account.UserId == userId && account.User != null && account.User.TenantId == tenantId &&
                              account.Provider != null && account.Provider.TenantId == tenantId)
            .OrderBy(account => account.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(UserAccount account, CancellationToken cancellationToken = default)
    {
        db.UserAccounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
    }
}
