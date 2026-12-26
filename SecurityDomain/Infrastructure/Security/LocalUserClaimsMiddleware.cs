using System.Security.Claims;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Tenancy;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Security;

public sealed class LocalUserClaimsMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        TenantContext tenantContext,
        IUserRepository userRepository,
        IUserAccountRepository accountRepository,
        IRoleRepository roleRepository)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        if (!tenantContext.HasTenant)
        {
            await RejectAsync(context, "TENANT_NOT_FOUND");
            return;
        }

        var subject = context.User.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(subject))
        {
            await RejectAsync(context, "LOCAL_USER_MAPPING_REQUIRED");
            return;
        }

        var isLocal = context.User.FindFirstValue("iss") == SemBackDotNet10.SecurityDomain.Infrastructure.Authentication.LocalTokenService.Issuer;
        LocalClaimsAccount? account;
        if (isLocal)
        {
            var user = long.TryParse(subject, out var localUserId)
                ? await userRepository.FindByIdAsync(tenantContext.TenantId, localUserId, context.RequestAborted)
                : null;
            account = user is null ? null : await accountRepository.FindLocalClaimsAccountAsync(
                tenantContext.TenantId, context.User.FindFirstValue("username") ?? "", context.RequestAborted);
            if (user is null || user.Retired == true || user.LoginDisabled == true ||
                account?.UserId != user.UserId || context.User.FindFirstValue("account_id") != account.Id.ToString())
                account = null;
        }
        else
        {
            var tokenName = context.User.FindFirstValue("preferred_username") ?? context.User.FindFirstValue("username");
            account = await userRepository.FindExternalClaimsAccountAsync(
                tenantContext.TenantId, subject, tokenName, context.RequestAborted);
        }

        if (account?.UserId is not long userId)
        {
            await RejectAsync(context, "LOCAL_USER_ACCESS_DENIED");
            return;
        }

        var roles = await roleRepository.GetForUserAsync(
            tenantContext.TenantId,
            userId,
            context.RequestAborted);
        var identity = context.User.Identity as ClaimsIdentity;
        if (identity is null)
        {
            await RejectAsync(context, "INVALID_AUTHENTICATED_IDENTITY");
            return;
        }

        // Tenant/account/roles used by SEM are derived from the local mapping, not
        // accepted from an external token. Token tenant was already checked.
        identity.Actor = null;
        foreach (var claim in identity.Claims.Where(claim =>
            claim.Type is "tenant_id" or "user_id" or "account_id" or "role_id" or "permission" or "is_switch_user" ||
            claim.Type == identity.RoleClaimType || claim.Type == ClaimTypes.Role).ToArray())
            identity.RemoveClaim(claim);
        identity.AddClaim(new Claim("tenant_id", tenantContext.TenantId.ToString()));
        identity.AddClaim(new Claim("user_id", userId.ToString()));
        identity.AddClaim(new Claim("account_id", account.Id.ToString()));
        foreach (var role in roles)
        {
            identity.AddClaim(new Claim(identity.RoleClaimType, role.Name));
            identity.AddClaim(new Claim("role_id", role.Id.ToString()));
        }

        await next(context);
    }

    private static async Task RejectAsync(HttpContext context, string code)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { code, message = "Local authorization failed." });
    }
}
