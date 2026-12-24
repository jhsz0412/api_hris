using Identity.Domain.Entities;

namespace HrisSys.UnitTests;

public sealed class AccessVersionTests
{
    private readonly User user = new() { Username = "TEST" };

    [Fact]
    public void ReactivationDoesNotRestoreAnOldSession()
    {
        var before = user.AccessVersion();
        user.SetActive(false);
        user.SetActive(true);
        Assert.NotEqual(before, user.AccessVersion());
    }

    [Fact]
    public void SharedRoleChangesAffectMembersOnly()
    {
        var role = new Role { Name = "Reader" };
        var other = new User { Username = "OTHER" };
        user.Assignments.Add(new UserRole { Role = role, RoleId = role.Id, UserId = user.Id });
        var before = user.AccessVersion();
        var unchanged = other.AccessVersion();
        role.ReplacePermissions([new Permission { Code = "identity.users.read" }]);
        Assert.NotEqual(before, user.AccessVersion());
        Assert.Equal(unchanged, other.AccessVersion());
    }
}
