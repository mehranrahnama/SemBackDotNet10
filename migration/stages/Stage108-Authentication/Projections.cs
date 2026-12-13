namespace SemBackDotNet10.SecurityDomain.Model.Entity
{
    // Narrow projections used by the linked-code checks, not EF entities.
    public sealed class User
    {
        public long UserId { get; set; } = 7;
        public string? NameF { get; set; }
        public string? FamilyF { get; set; }
        public bool? LoginDisabled { get; set; }
        public bool? Retired { get; set; }
    }
    public sealed class UserAccount
    {
        public long Id { get; set; } = 9;
        public long UserId { get; set; } = 7;
        public string AccountName { get; set; } = "test";
        public string? Password { get; set; }
        public User? User { get; set; }
        public AuthProviderEntity? Provider { get; set; }
    }
}

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Persistence { }
namespace SemBackDotNet10.SecurityDomain.Infrastructure.Authentication
{
    public static class LocalTokenService { public const string Issuer = "sem-local"; }
}
