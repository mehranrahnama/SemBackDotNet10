using System.Text;
using SemBackDotNet10.SecurityDomain.Model.Entity;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Authentication;

// One startup snapshot for token issuance and validation. Restart to rotate keys.
public sealed class SemAuthenticationSettings
{
    private SemAuthenticationSettings(string? secret, string localAudience, KeycloakOptions? keycloak)
    {
        LocalSecret = secret;
        LocalAudience = localAudience;
        Keycloak = keycloak;
    }

    internal string? LocalSecret { get; }
    internal string LocalAudience { get; }
    internal KeycloakOptions? Keycloak { get; }
    public bool LocalEnabled => LocalSecret is not null;
    public bool KeycloakEnabled => Keycloak is not null;

    public static SemAuthenticationSettings Read(IConfiguration configuration, bool development)
    {
        static string? NonBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        var secret = NonBlank(configuration["sem:jwt:secret"]);
        if (secret is not null && Encoding.UTF8.GetByteCount(secret) < 32)
            throw new InvalidOperationException("sem:jwt:secret must contain at least 32 UTF-8 bytes.");

        var authority = NonBlank(configuration["Authentication:Authority"])?.Trim();
        var audience = NonBlank(configuration["Authentication:Audience"])?.Trim();
        KeycloakOptions? keycloak = null;
        var enabled = configuration.GetValue<bool?>("Authentication:KeycloakEnabled") ?? (authority is not null);
        if (enabled && authority is null)
            throw new InvalidOperationException("Authentication:Authority is required when enabling Keycloak.");
        // An explicit false allows local-only operation even with legacy appsettings.
        if (enabled && authority is not null)
        {
            var requireHttps = configuration.GetValue("Authentication:RequireHttpsMetadata", true);
            if (!Uri.TryCreate(authority, UriKind.Absolute, out var issuer) || string.IsNullOrEmpty(issuer.Host) ||
                !string.IsNullOrEmpty(issuer.UserInfo) || !string.IsNullOrEmpty(issuer.Query) || !string.IsNullOrEmpty(issuer.Fragment) ||
                (issuer.Scheme != "https" && !(development && !requireHttps && issuer.Scheme == "http" && issuer.IsLoopback)))
                throw new InvalidOperationException("Authentication:Authority must be an HTTPS realm URL (HTTP only for explicit loopback Development).");
            if (audience is null)
                throw new InvalidOperationException("Authentication:Audience is required when configuring Keycloak.");
            keycloak = new KeycloakOptions
            {
                Authority = authority.TrimEnd('/'), Audience = audience,
                RequireHttpsMetadata = issuer.Scheme == "https", ClockSkewSeconds = configuration.GetValue("Authentication:ClockSkewSeconds", 30)
            };
        }
        if (secret is null && keycloak is null && !development)
            throw new InvalidOperationException("Configure local authentication or Keycloak before starting outside Development.");

        return new SemAuthenticationSettings(secret,
            NonBlank(configuration["Authentication:LocalAudience"])?.Trim() ?? audience ?? "sem-api", keycloak);
    }
}
