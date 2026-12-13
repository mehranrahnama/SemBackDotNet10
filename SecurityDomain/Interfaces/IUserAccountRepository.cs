using SemBackDotNet10.SecurityDomain.Model.Entity;

namespace SemBackDotNet10.SecurityDomain.Interfaces;

public interface IUserAccountRepository
{
    Task<UserAccount?> FindJdbcAccountAsync(long tenantId, string username, CancellationToken cancellationToken = default);

    Task<UserAccount?> FindByUsernameAsync(long tenantId, string username, CancellationToken cancellationToken = default);

    Task<LocalClaimsAccount?> FindLocalClaimsAccountAsync(long tenantId, string username, CancellationToken cancellationToken = default);

    Task<LdapAccountIdentity?> FindLdapIdentityAsync(long tenantId, long providerId, string accountName, CancellationToken cancellationToken = default);

    Task<UserAccount?> FindByUserIdAsync(long tenantId, long userId, CancellationToken cancellationToken = default);

    Task AddAsync(UserAccount account, CancellationToken cancellationToken = default);
}

public sealed record LocalClaimsAccount(long Id, long? UserId);

public sealed record LdapAccountIdentity(long AccountId, string AccountName, long UserId,
    string? FirstName, string? LastName, bool? LoginDisabled, bool? Retired);
