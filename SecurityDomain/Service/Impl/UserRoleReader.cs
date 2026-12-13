using SemBackDotNet10.Common.exception;
using SemBackDotNet10.SecurityDomain.Model.Entity;
using SemBackDotNet10.SecurityDomain.Repository;

namespace SemBackDotNet10.SecurityDomain.Service.Impl;

// Read-side dependency for callers that do not administer roles or revoke sessions.
public interface IUserRoleReader
{
    List<string> FindCurrentUserRolesName();
    List<UserRole> FindUserRoles(long userId);
}

internal sealed class UserRoleReader(IUserRoleRepository repository) : IUserRoleReader
{
    public List<string> FindCurrentUserRolesName()
    {
        var userId = SecurityUtils.GetCurrentUserId() ?? throw new UnAuthorizedException();
        return repository.FindRolesNameByUserId(userId);
    }

    public List<UserRole> FindUserRoles(long userId) => repository.FindUserRoles(userId);
}
