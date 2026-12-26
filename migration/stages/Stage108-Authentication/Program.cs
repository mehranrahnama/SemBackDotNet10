using System.Security.Claims;
using SemBackDotNet10.SecurityDomain.Authentication;
using SemBackDotNet10.SecurityDomain.Infrastructure.Authentication;
using SemBackDotNet10.SecurityDomain.Infrastructure.Security;
using SemBackDotNet10.SecurityDomain.Interfaces;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Providers;
using SemBackDotNet10.SecurityDomain.Tenancy;

var passed = 0;
void Check(string label, bool condition)
{
    if (!condition) throw new Exception(label);
    Console.WriteLine($"PASS {label}");
    passed++;
}
SemAuthenticationSettings Mode(bool development, params (string, string)[] values) =>
    SemAuthenticationSettings.Read(new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Item1, x => (string?)x.Item2)).Build(), development);
bool Denied(Action action)
{
    try { action(); return false; }
    catch (InvalidOperationException) { return true; }
}
const string secret = "sample-only-32-characters-or-more";
const string issuer = "https://sso.example.test/realms/sem";
var localMode = Mode(false, ("sem:jwt:secret", secret));
Check("local works without Keycloak settings", localMode.LocalEnabled && !localMode.KeycloakEnabled && localMode.LocalAudience == "sem-api");
var oidc = Mode(false, ("Authentication:Authority", issuer), ("Authentication:Audience", "api"));
Check("Keycloak works without local key", oidc.KeycloakEnabled && !oidc.LocalEnabled);
var dual = Mode(false, ("Authentication:Authority", issuer), ("Authentication:Audience", "api"), ("sem:jwt:secret", secret), ("Authentication:LocalAudience", "local-api"));
Check("both modes with independent audiences", dual.LocalEnabled && dual.KeycloakEnabled && dual.LocalAudience == "local-api");
Check("explicit disable overrides legacy realm", !Mode(false, ("Authentication:Authority", issuer), ("Authentication:KeycloakEnabled", "false"), ("sem:jwt:secret", secret)).KeycloakEnabled);
Check("legacy audience remains valid", Mode(false, ("Authentication:Audience", "legacy-api"), ("sem:jwt:secret", secret)).LocalAudience == "legacy-api");
Check("short secret rejected", Denied(() => Mode(true, ("sem:jwt:secret", "short"))));
Check("production requires a configured handler", Denied(() => Mode(false)));
Check("explicit Keycloak requires realm", Denied(() => Mode(true, ("Authentication:KeycloakEnabled", "true"))));
Check("remote HTTP rejected even in development", Denied(() => Mode(true, ("Authentication:Authority", issuer.Replace("https:", "http:")), ("Authentication:Audience", "api"), ("Authentication:RequireHttpsMetadata", "false"))));
Check("explicit loopback HTTP development allowed", Mode(true, ("Authentication:Authority", "http://localhost:8081/realms/sem"), ("Authentication:Audience", "api"), ("Authentication:RequireHttpsMetadata", "false")).KeycloakEnabled);

var store = new Store();
var ldap = new FakeLdap();
var authenticator = new ProviderAuthenticationService(store, [ldap], new(store, store, store));
store.Account = new() { User = store.User, Provider = new() { Type = "JDBC" }, Password = "fixture" };
Check("local password never sent to LDAP on successful legacy login", (await authenticator.AuthenticateAsync(new("test", "fixture", 4))).IsAuthenticated && ldap.Calls == 0);
Check("wrong local password does not fall through to LDAP", !(await authenticator.AuthenticateAsync(new("test", "wrong", 4))).IsAuthenticated && ldap.Calls == 0);
store.User.LoginDisabled = true;
Check("disabled local account does not fall through to LDAP", !(await authenticator.AuthenticateAsync(new("test", "fixture", 4))).IsAuthenticated && ldap.Calls == 0);
store.User.LoginDisabled = false;
store.Account = null;
Check("explicit local never falls through to LDAP", !(await authenticator.AuthenticateAsync(new("test", "fixture", 4, "local"))).IsAuthenticated && ldap.Calls == 0);
var jdbcCalls = store.JdbcCalls;
Check("explicit LDAP bypasses JDBC and other tenants", (await authenticator.AuthenticateAsync(new("test", "fixture", 4, "ldap", "staff"))).IsAuthenticated && ldap.Calls == 1 && store.JdbcCalls == jdbcCalls);
Check("unknown LDAP registration denied", !(await authenticator.AuthenticateAsync(new("test", "fixture", 4, "ldap", "unmapped"))).IsAuthenticated && ldap.Calls == 1);
Check("legacy LDAP fallback when no local account", (await authenticator.AuthenticateAsync(new("test", "fixture", 4))).IsAuthenticated && ldap.Calls == 2);

var tenant = new TenantContext();
tenant.SetTenant(4);
var continued = false;
var claimsMiddleware = new LocalUserClaimsMiddleware(_ => { continued = true; return Task.CompletedTask; });
var context = new DefaultHttpContext { User = External("4") };
context.Response.Body = new MemoryStream();
store.Account = new() { User = store.User };
await new TenantJwtValidationMiddleware(ctx => claimsMiddleware.InvokeAsync(ctx, tenant, store, store, store)).InvokeAsync(context, tenant);
Check("external identities receive only SEM roles and account IDs", continued && context.User.IsInRole("Reader") && !context.User.IsInRole("Administrators") && !context.User.HasClaim(c => c.Type is "permission" or "is_switch_user") && context.User.FindFirst("account_id")?.Value == "9");
continued = false;
var unrelated = new DefaultHttpContext { User = External("4", "unrelated") };
unrelated.Request.QueryString = new QueryString("?username=test");
unrelated.Response.Body = new MemoryStream();
await claimsMiddleware.InvokeAsync(unrelated, tenant, store, store, store);
Check("a query username cannot replace the signed identity", !continued && unrelated.Response.StatusCode == 403);
var wrong = new DefaultHttpContext { User = External("5") };
wrong.Response.Body = new MemoryStream();
await new TenantJwtValidationMiddleware(ctx => claimsMiddleware.InvokeAsync(ctx, tenant, store, store, store)).InvokeAsync(wrong, tenant);
Check("other tenants rejected before claim enrichment", !continued && wrong.Response.StatusCode == 403);
var local = new DefaultHttpContext { User = new(new ClaimsIdentity([new("iss", LocalTokenService.Issuer), new("sub", "7"), new("account_id", "9"), new("username", "test")], "fixture")) };
local.Response.Body = new MemoryStream();
await claimsMiddleware.InvokeAsync(local, tenant, store, store, store);
Check("local account matched by tenant, user and account IDs", continued && store.LocalLookup == (4, "test"));
continued = false;
((ClaimsIdentity)local.User.Identity!).RemoveClaim(local.User.FindFirst("account_id")!);
((ClaimsIdentity)local.User.Identity!).AddClaim(new("account_id", "10"));
await claimsMiddleware.InvokeAsync(local, tenant, store, store, store);
Check("mismatched account ID is denied", !continued && local.Response.StatusCode == 403);
Console.WriteLine($"{passed} checks passed (no network/database).");

static ClaimsPrincipal External(string tenant, string tokenName = "test") => new(new ClaimsIdentity([
    new("preferred_username", tokenName),
    new("iss", "https://sso.example.test/realms/sem"), new("sub", "external"), new("tenant_id", tenant),
    new("role", "Administrators"), new("role_id", "666"), new("permission", "security.impersonate"), new("account_id", "666"), new("is_switch_user", "true")
], "fixture", "preferred_username", "role"));

sealed class FakeLdap : IAuthenticationProvider
{
    public string Type => "LDAP";
    public int Calls { get; private set; }
    public Task<AuthenticationResult> AuthenticateAsync(AuthProviderEntity provider, AuthenticationRequest request, CancellationToken ct = default)
    {
        if (provider.TenantId != request.TenantId) throw new Exception("cross-tenant provider selected");
        Calls++;
        return Task.FromResult(AuthenticationResult.Success(request.TenantId, request.Username, null, Type, 7, 9));
    }
}
sealed class Store : IAuthProviderRepository, IUserAccountRepository, IUserRepository, IRoleRepository, IPasswordVerifier
{
    public User User { get; } = new();
    public UserAccount? Account { get; set; }
    public int JdbcCalls { get; private set; }
    public (long, string) LocalLookup { get; private set; }
    public bool Verify(string? hash, string clear) => hash == clear;
    public Task<IReadOnlyList<AuthProviderEntity>> GetProvidersByTenantAsync(long tenant, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuthProviderEntity>>([
        new() { TenantId = tenant + 1, Type = "LDAP", RegistrationId = "staff" }, new() { TenantId = tenant, Type = "LDAP", RegistrationId = "staff" }
    ]);
    public Task<UserAccount?> FindJdbcAccountAsync(long tenant, string username, CancellationToken ct = default) { JdbcCalls++; return Task.FromResult(Account); }
    Task<UserAccount?> IUserAccountRepository.FindByUsernameAsync(long tenant, string name, CancellationToken ct) => throw new NotSupportedException();
    Task<User?> IUserRepository.FindByUsernameAsync(long tenant, string name, CancellationToken ct) => throw new NotSupportedException();
    public Task<LocalClaimsAccount?> FindLocalClaimsAccountAsync(long tenant, string name, CancellationToken ct = default)
    {
        LocalLookup = (tenant, name);
        return Task.FromResult<LocalClaimsAccount?>(LocalLookup == (4, "test") ? new(9, 7) : null);
    }
    public Task<LdapAccountIdentity?> FindLdapIdentityAsync(long tenant, long provider, string name, CancellationToken ct = default) => Task.FromResult<LdapAccountIdentity?>(null);
    public Task<UserAccount?> FindByUserIdAsync(long tenant, long user, CancellationToken ct = default) => Task.FromResult(Account);
    public Task<User?> FindByIdAsync(long tenant, long user, CancellationToken ct = default) => Task.FromResult<User?>(User);
    public Task<LocalClaimsAccount?> FindExternalClaimsAccountAsync(long tenant, string sub, string? name, CancellationToken ct = default) =>
        Task.FromResult<LocalClaimsAccount?>(tenant == 4 && sub == "external" && name == "test" ? new(9, 7) : null);
    public Task AddAsync(UserAccount account, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<(long, string)>> GetForUserAsync(long tenant, long user, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<(long, string)>>([(1, "Reader")]);
}
