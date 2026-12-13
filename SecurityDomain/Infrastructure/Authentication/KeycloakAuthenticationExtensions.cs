using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SemBackDotNet10.SecurityDomain.Handler;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Persistence;
using SemBackDotNet10.SecurityDomain.Tenancy;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Authentication;

public static class KeycloakAuthenticationExtensions
{
    public static IServiceCollection AddSemAuthentication(this IServiceCollection services, SemAuthenticationSettings settings)
    {
        services.AddSingleton(settings);
        var authentication = services.AddAuthentication(settings switch
        {
            { LocalEnabled: true, KeycloakEnabled: true } => "SemBearer",
            { LocalEnabled: true } => "SemLocal",
            { KeycloakEnabled: true } => JwtBearerDefaults.AuthenticationScheme,
            _ => "SemDisabled"
        });
        if (!settings.LocalEnabled && !settings.KeycloakEnabled)
            authentication.AddScheme<AuthenticationSchemeOptions, DisabledAuthenticationHandler>("SemDisabled", _ => { });

        if (settings.LocalEnabled && settings.KeycloakEnabled)
            authentication.AddPolicyScheme("SemBearer", null, options => options.ForwardDefaultSelector = context =>
            {
                // This unverified value selects a handler only; that handler still verifies the JWT.
                var token = ReadBearer(context.Request);
                try
                {
                    var handler = new JwtSecurityTokenHandler();
                    if (handler.CanReadToken(token) && handler.ReadJwtToken(token).Issuer == LocalTokenService.Issuer)
                        return "SemLocal";
                }
                catch (Exception exception) when (exception is ArgumentException or SecurityTokenException) { }
                return JwtBearerDefaults.AuthenticationScheme;
            });

        if (settings.LocalSecret is { } secret)
            authentication.AddJwtBearer("SemLocal", options =>
            {
                options.MapInboundClaims = false;
                options.SaveToken = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = LocalTokenService.Issuer,
                    ValidateAudience = true, ValidAudience = settings.LocalAudience,
                    ValidateLifetime = true, ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero, NameClaimType = "username", RoleClaimType = "role"
                };
                AuthenticationErrorHandler.Configure(options);
                options.Events.OnTokenValidated = async context =>
                {
                    var tenant = context.HttpContext.RequestServices.GetRequiredService<TenantContext>();
                    var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                    var raw = ReadBearer(context.Request);
                    var accountClaim = context.Principal?.FindFirst("account_id")?.Value;
                    var tenantClaim = context.Principal?.FindFirst("tenant_id")?.Value;
                    if (!tenant.HasTenant || !long.TryParse(tenantClaim, out var tokenTenant) || tokenTenant != tenant.TenantId ||
                        !long.TryParse(accountClaim, out var accountId) || string.IsNullOrEmpty(raw) ||
                        !await db.Set<LegacyRefreshSession>().AnyAsync(session => session.AccountId == accountId &&
                            session.AccessTokenHash == LegacyRefreshSession.Hash(raw) && session.ExpiresAt > DateTimeOffset.UtcNow,
                            context.HttpContext.RequestAborted))
                        context.Fail("The session is invalid or expired.");
                };
            });

        if (settings.Keycloak is { } keycloak)
            authentication.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.Authority = keycloak.Authority;
                options.Audience = keycloak.Audience;
                options.RequireHttpsMetadata = keycloak.RequireHttpsMetadata;
                options.MapInboundClaims = false;
                options.SaveToken = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = keycloak.Authority,
                    ValidateAudience = true, ValidAudience = keycloak.Audience,
                    ValidateLifetime = true, ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = TimeSpan.FromSeconds(Math.Clamp(keycloak.ClockSkewSeconds, 0, 300)),
                    NameClaimType = "preferred_username", RoleClaimType = "role"
                };
                AuthenticationErrorHandler.Configure(options);
                options.Events.OnChallenge = context => context.HttpContext.RequestServices
                    .GetRequiredService<UnAuthorizedHandler>().OnChallengeAsync(context);
                options.Events.OnTokenValidated = async context =>
                {
                    var tenant = context.HttpContext.RequestServices.GetRequiredService<TenantContext>();
                    var tenantClaims = context.Principal?.FindAll("tenant_id").ToArray();
                    var rawToken = context.SecurityToken switch
                    {
                        JsonWebToken token => token.EncodedToken,
                        JwtSecurityToken token => token.RawData,
                        _ => null
                    };
                    if (!tenant.HasTenant || tenantClaims is not { Length: 1 } ||
                        !long.TryParse(tenantClaims[0].Value, out var tokenTenant) || tokenTenant != tenant.TenantId ||
                        context.Principal?.FindFirst("typ")?.Value != "Bearer" || string.IsNullOrWhiteSpace(rawToken))
                    {
                        context.Fail("The Keycloak access token is invalid for this tenant.");
                        return;
                    }
                    var revocation = context.HttpContext.RequestServices.GetRequiredService<IRevokedTokenService>();
                    if (await revocation.IsRevokedAsync(rawToken, tenant.TenantId, context.HttpContext.RequestAborted))
                        context.Fail("The access token has been revoked.");
                };
            });
        return services;
    }

    private static string ReadBearer(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : "";
    }
}

internal sealed class DisabledAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
