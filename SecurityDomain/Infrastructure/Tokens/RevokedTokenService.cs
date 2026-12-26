using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Persistence;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Tokens;

public sealed class RevokedTokenService(AppDbContext db, IConfiguration configuration) : IRevokedTokenService
{
    private readonly bool useLegacyBlacklist = configuration.GetValue<bool>("Authentication:UseLegacyTokenBlacklist");

    public Task<bool> IsRevokedAsync(string token, long tenantId, CancellationToken cancellationToken = default)
    {
        if (useLegacyBlacklist)
        {
            var legacyHash = LegacyRefreshSession.Hash(token);
            return db.Set<BlackListToken>().AnyAsync(entry => entry.Token == legacyHash &&
                entry.Account.User!.TenantId == tenantId && entry.Account.Provider!.TenantId == tenantId &&
                entry.ExpiryDate > DateTime.UtcNow, cancellationToken);
        }

        var hash = Hash(token);
        return db.RevokedTokens.AnyAsync(revoked => revoked.TokenHash == hash &&
            revoked.TenantId == tenantId && revoked.ExpiresAt > DateTimeOffset.UtcNow, cancellationToken);
    }

    public async Task RevokeAsync(string token, long tenantId, long accountId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || expiresAt <= DateTimeOffset.UtcNow)
            return;

        if (useLegacyBlacklist)
        {
            if (await IsRevokedAsync(token, tenantId, cancellationToken))
                return;
            db.Set<BlackListToken>().Add(new BlackListToken
            {
                AccountId = accountId, Token = LegacyRefreshSession.Hash(token), ExpiryDate = expiresAt.UtcDateTime
            });
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var hash = Hash(token);
        var exists = await db.RevokedTokens.AnyAsync(
            revoked => revoked.TokenHash == hash && revoked.TenantId == tenantId,
            cancellationToken);
        if (exists)
            return;

        db.RevokedTokens.Add(new RevokedToken
        {
            TokenHash = hash,
            TenantId = tenantId,
            ExpiresAt = expiresAt,
            RevokedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
