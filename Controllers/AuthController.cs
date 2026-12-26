using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SemBackDotNet10.SecurityDomain.Authentication;
using SemBackDotNet10.SecurityDomain.Infrastructure.Authentication;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.dto.jwt;
using SemBackDotNet10.SecurityDomain.Persistence;
using SemBackDotNet10.SecurityDomain.Tenancy;

namespace SemBackDotNet10.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthenticationService authentication, LocalTokenService tokens, TenantContext tenant, SemAuthenticationSettings settings) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("SemPasswordLogin")]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] JwtRequest request, CancellationToken cancellationToken)
    {
        if (!settings.LocalEnabled)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "AUTHENTICATION_NOT_CONFIGURED" });
        var method = request.Method?.Trim().ToLowerInvariant();
        if (method is not (null or "local" or "ldap") ||
            (request.RegistrationId is not null && (method != "ldap" || string.IsNullOrWhiteSpace(request.RegistrationId))))
            return BadRequest(new { error = "INVALID_LOGIN_METHOD" });
        if (!tenant.HasTenant || (request.CurrentTenant.HasValue && request.CurrentTenant != tenant.TenantId))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "TENANT_NOT_FOUND", message = "Tenant could not be resolved." });
        var result = await authentication.AuthenticateAsync(new AuthenticationRequest(request.Username, request.Password, tenant.TenantId,
            method, request.RegistrationId?.Trim()), cancellationToken);
        if (!result.IsAuthenticated || result.TenantId != tenant.TenantId || result.UserId is null || result.AccountId is null)
            return Unauthorized(new { error = "INVALID_CREDENTIALS", message = "Invalid username or password." });
        var issued = await tokens.CreateAsync(result, cancellationToken);
        SetSessionCookie(issued);
        return Ok(new JwtResponse(issued.RefreshMilliseconds, tenant.TenantId, issued.AccessToken, issued.RefreshToken));
    }

    [Authorize]
    [HttpPost("SynchronizeWithAvand")]
    public async Task<IActionResult> SynchronizeWithAvand(
        [FromQuery, Required, StringLength(256)] string username,
        [FromServices] AppDbContext db, CancellationToken cancellationToken)
    {
        if (settings.Keycloak is not { } keycloak || User.FindFirstValue("iss") != keycloak.Authority ||
            !tenant.HasTenant || !Guid.TryParse(User.FindFirstValue("sub"), out var subject) ||
            !long.TryParse(User.FindFirstValue("user_id"), out var userId) ||
            !long.TryParse(User.FindFirstValue("account_id"), out var accountId))
            return Forbid();

        var tokenName = User.FindFirstValue("preferred_username") ?? User.FindFirstValue("username");
        var sessionId = User.FindFirstValue("sid") ?? User.FindFirstValue("jti");
        if (string.IsNullOrWhiteSpace(tokenName) || string.IsNullOrWhiteSpace(sessionId) ||
            !long.TryParse(User.FindFirstValue("exp"), out var expiration))
            return Forbid();

        var lifetime = DateTimeOffset.FromUnixTimeSeconds(expiration) - DateTimeOffset.UtcNow;
        if (lifetime <= TimeSpan.Zero)
            return Unauthorized();

        var tenantId = tenant.TenantId;
        var requestedName = username.Trim();
        var now = DateTime.UtcNow;
        var updated = await db.Users
            .Where(user => user.TenantId == tenantId && user.UserId == userId && user.OldUserId == subject &&
                user.Retired != true && user.LoginDisabled != true &&
                user.Accounts.Any(account => account.Id == accountId && account.Provider != null &&
                    account.Provider.TenantId == tenantId &&
                    (account.AccountName == requestedName || user.UserName == requestedName) &&
                    (account.AccountName == tokenName || user.UserName == tokenName)))
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.LastSuccessfulLoginAttempt, now), cancellationToken);
        if (updated != 1)
            return Forbid();

        SetSessionCookie(sessionId, tokenName, lifetime);
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("refreshtoken")]
    public async Task<IActionResult> Refresh([FromBody] JwtRefreshRequest request, CancellationToken cancellationToken)
    {
        if (!settings.LocalEnabled)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "AUTHENTICATION_NOT_CONFIGURED" });
        if (!tenant.HasTenant || (request.CurOrgan.HasValue && request.CurOrgan != tenant.TenantId))
            return Unauthorized();
        var issued = await tokens.RotateAsync(request.RefreshToken, tenant.TenantId, cancellationToken);
        if (issued is null) return Unauthorized(new { error = "INVALID_REFRESH_TOKEN" });
        SetSessionCookie(issued);
        return Ok(new JwtRefreshResponse(new SemBackDotNet10.SecurityDomain.Model.SemUserDetail.Token(
            issued.AccessToken, issued.AccessMilliseconds, issued.AccessExpiresAt), issued.RefreshToken));
    }

    [Authorize]
    [HttpGet("logoff")]
    public async Task<IActionResult> Logoff([FromServices] IRevokedTokenService revocations, CancellationToken cancellationToken)
    {
        var header = Request.Headers.Authorization.ToString();
        if (long.TryParse(User.FindFirstValue("account_id"), out var accountId) && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = header[7..].Trim();
            if (User.FindFirstValue("iss") == LocalTokenService.Issuer)
                await tokens.RevokeAsync(token, accountId, cancellationToken);
            else if (tenant.HasTenant && long.TryParse(User.FindFirstValue("exp"), out var expiration))
                await revocations.RevokeAsync(token, tenant.TenantId, accountId, DateTimeOffset.FromUnixTimeSeconds(expiration), cancellationToken);
        }
        Response.Cookies.Delete("sessionKey", new CookieOptions { Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/" });
        return Ok();
    }

    private void SetSessionCookie(IssuedSession issued) =>
        SetSessionCookie(issued.JwtId, issued.Subject, TimeSpan.FromMilliseconds(issued.RefreshMilliseconds));

    private void SetSessionCookie(string sessionId, string subject, TimeSpan lifetime)
    {
        var value = Convert.ToBase64String(SHA512.HashData(Encoding.UTF8.GetBytes($"{sessionId}:{subject}")));
        Response.Cookies.Append("sessionKey", value, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax,
            MaxAge = lifetime, Path = Request.PathBase.HasValue ? Request.PathBase.Value : "/"
        });
    }
}
