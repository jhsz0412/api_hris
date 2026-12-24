using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;

namespace HrisSys.UnitTests;

public sealed class IdentityDomainAndPolicyTests
{
    [Fact]
    public void SsoLinkPolicyEnforcesExplicitLinkingAndCleanProvisioningRules()
    {
        var actor = Guid.NewGuid();
        var target = new User { Username = "external.user" };

        Assert.False(SsoLinkPolicy.CanAttach(target, Guid.Empty, false, false, false, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, actor, false, false, false, false, false));
        Assert.True(SsoLinkPolicy.CanAttach(target, target.Id, false, true, true, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, target.Id, false, false, false, false, true));

        Assert.True(SsoLinkPolicy.CanAttach(target, actor, true, false, false, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, target.Id, true, false, false, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, actor, true, true, false, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, actor, true, false, true, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, actor, true, false, false, true, false));

        var bootstrap = new User { Id = AdministrationService.AdministratorId, Username = "ADMINISTRATOR" };
        Assert.False(SsoLinkPolicy.CanAttach(bootstrap, actor, true, false, false, false, false));

        target.SetActive(false, "Disabled");
        Assert.False(SsoLinkPolicy.CanAttach(target, target.Id, false, false, false, false, false));
        Assert.False(SsoLinkPolicy.CanAttach(target, actor, true, false, false, false, false));
    }

    [Fact]
    public void OrganizationScopeOnOneRoleDoesNotExpandPermissionsOnAnotherRole()
    {
        var departmentId = Guid.NewGuid();
        var user = new User { Username = "scoped" };

        var orgRole = new Role { Name = "OrgEmployees" };
        orgRole.ReplacePermissions([new Permission { Code = "employees.read" }]);
        var orgAssignment = new UserRole { UserId = user.Id, RoleId = orgRole.Id, Role = orgRole };
        orgAssignment.Scopes.Add(new UserRoleScope { UserRoleId = orgAssignment.Id, ScopeType = ScopeType.Organization });

        var deptRole = new Role { Name = "DeptIdentityReader" };
        deptRole.ReplacePermissions([new Permission { Code = "identity.users.read" }]);
        var deptAssignment = new UserRole { UserId = user.Id, RoleId = deptRole.Id, Role = deptRole };
        deptAssignment.Scopes.Add(new UserRoleScope
        {
            UserRoleId = deptAssignment.Id,
            ScopeType = ScopeType.Department,
            DepartmentId = departmentId
        });

        user.Assignments.Add(orgAssignment);
        user.Assignments.Add(deptAssignment);

        var profile = Profile.From(user, departmentId);
        var access = new CurrentAccess { Id = user.Id, Grants = profile.Grants };

        Assert.True(access.HasGlobal("employees.read"));
        Assert.False(access.HasGlobal("identity.users.read"));
        var userGrant = Assert.Single(profile.Grants, g => g.Permission == "identity.users.read");
        Assert.Equal(ScopeType.Department, userGrant.ScopeType);
        Assert.Equal(departmentId, userGrant.DepartmentId);
    }
}
