using System.Text.RegularExpressions;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AdministrationService(IIdentityRepository repository, IPasswordService passwords,
    IEmployeeDirectory employees, AccountActionService actions)
{
    public static readonly Guid AdministratorId = new("51bd542d-5a50-4585-9075-7834506adf24");
    public static readonly Guid AdministratorRoleId = new("079fc3bd-b1d7-4948-a81c-ed17bf559443");
    public static readonly string[] InitialPermissions =
        ["identity.users.read", "identity.users.manage", "identity.roles.read", "identity.roles.manage",
         "identity.permissions.read", "identity.grants.manage", "identity.sessions.manage", "identity.audit.read",
         "identity.mfa.manage", "identity.services.manage", "employees.read", "employees.manage", "employees.private",
         "departments.read", "departments.manage", "positions.read", "positions.manage",
         "navigation.menus.read", "navigation.menus.manage", "navigation.sections.manage",
         "navigation.preview.read", "navigation.audit.read"];

    private static UserResponse Describe(User user) =>
        new(user.Id, user.Username, user.IsActive, user.Assignments.Select(r => r.RoleId).ToArray(),
            user.EmployeeId, user.Email, user.Credential?.MustChangePassword == true, user.Credential?.LockoutEndAtUtc, user.RowVersion)
        {
            Assignments = user.Assignments.Select(a => new RoleGrantRequest(a.RoleId,
                a.Scopes.Select(s => new ScopeRequest(s.ScopeType, s.DepartmentId)).ToArray())).ToArray()
        };

    private static RoleResponse Describe(Role role) =>
        new(role.Id, role.Name, role.Permissions.Select(p => p.Id).ToArray(), role.Description,
            role.IsActive, role.IsSystemRole, role.RowVersion);

    public async Task<PageResult<UserResponse>> UsersAsync(CurrentAccess actor, Guid? id, PageQuery page, CancellationToken ct)
    {
        if (!actor.Grants.Any(g => g.Permission == "identity.users.read")) throw new UnauthorizedAccessException();
        var filter = await actor.UserFilterAsync(employees, ct);
        var result = await repository.UsersAsync(filter, id, page, ct);
        return new(result.Items.Select(Describe).ToArray(), result.Total);
    }

    public async Task<RoleResponse[]> RolesAsync(CurrentAccess actor, CancellationToken ct)
    {
        Require(actor, "identity.roles.read");
        return (await repository.RolesAsync(ct)).Select(Describe).ToArray();
    }

    public async Task<PermissionResponse[]> PermissionsAsync(CurrentAccess actor, CancellationToken ct)
    {
        Require(actor, "identity.permissions.read");
        return (await repository.PermissionsAsync(ct)).Select(p =>
            new PermissionResponse(p.Id, p.Code, p.Name, p.Module, p.Description) { IsActive = p.IsActive }).ToArray();
    }

    public async Task<UserResponse> CreateUserAsync(CurrentAccess actor, CreateUserRequest request, CancellationToken ct)
    {
        Require(actor, "identity.users.manage");
        var username = request.Username.Trim();
        if (!Regex.IsMatch(username, @"\A[A-Za-z0-9._@-]{1,100}\z"))
            throw new ArgumentException("Use letters, digits, @, dots, underscores or hyphens.");
        if (request.Invite && (request.Password is not null || string.IsNullOrWhiteSpace(request.Email) || !actions.DeliveryEnabled))
            throw new ArgumentException("Invitations require enabled email delivery, a recipient and no password.");
        var user = new User { Username = username };
        if (request.Password is not null) user.ChangePassword(passwords.Hash(request.Password));
        await ConfigureAsync(user, request.EmployeeId, request.Email, request.MustChangePassword, ct);
        repository.Add(user);
        await repository.SaveAsync(ct);
        if (request.Invite) await InviteCoreAsync(user, ct);
        else if (user.Email is not null && actions.DeliveryEnabled)
            await actions.SendVerificationAsync(user, ct);
        return Describe(user);
    }

    private async Task ConfigureAsync(User user, Guid? employeeId, string? email, bool mustChange, CancellationToken ct)
    {
        if (employeeId is Guid id && await employees.ResolveAsync(id, ct) is null)
            throw new ArgumentException("Employee is unavailable for access.");
        user.Configure(employeeId, email, mustChange);
    }

    private static void Require(CurrentAccess actor, string permission)
    {
        if (!actor.SessionId.HasValue || !actor.HasGlobal(permission)) throw new UnauthorizedAccessException();
    }

    private static void CheckVersion(byte[] current, byte[]? expected)
    {
        if (current.Length > 0 && (expected is null || !expected.SequenceEqual(current))) throw new StaleUserException();
    }

    private async Task<User> TargetAsync(CurrentAccess actor, Guid id, byte[]? version, CancellationToken ct)
    {
        Require(actor, "identity.users.manage");
        if (actor.Id == id || id == AdministratorId) throw new UnauthorizedAccessException();
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        // Controlling credentials or a recovery address gives effective control over every grant on the account.
        foreach (var role in user.Assignments.Select(a => a.Role))
            RequireAuthority(actor, role);
        CheckVersion(user.RowVersion, version);
        return user;
    }

    private static void RequireAuthority(CurrentAccess actor, Role role)
    {
        if (role.IsSystemRole && actor.Id != AdministratorId) throw new UnauthorizedAccessException();
        if (role.Permissions.Any(p => p.IsActive && !actor.HasGlobal(p.Code))) throw new UnauthorizedAccessException();
    }

    public async Task<UserResponse> UpdateAsync(CurrentAccess actor, Guid id, AccountRequest request, CancellationToken ct)
    {
        var user = await TargetAsync(actor, id, request.RowVersion, ct);
        await EnsureOtherAdminAsync(user, ct);
        var previousEmail = user.Email;
        await ConfigureAsync(user, request.EmployeeId, request.Email, request.MustChangePassword!.Value, ct);
        await repository.SaveAsync(ct);
        if (user.Email is not null && user.Email != previousEmail && actions.DeliveryEnabled)
            await actions.SendVerificationAsync(user, ct);
        return Describe(user);
    }

    private async Task EnsureOtherAdminAsync(User user, CancellationToken ct)
    {
        if (user.IsActive && user.Assignments.Any(a => a.RoleId == AdministratorRoleId) &&
            !await repository.HasOtherActiveSystemAdministratorAsync(user.Id, ct))
            throw new InvalidOperationException("Keep an active System Administrator.");
    }

    public async Task SetStatusAsync(CurrentAccess actor, Guid id, StatusRequest request, CancellationToken ct)
    {
        var user = await TargetAsync(actor, id, request.RowVersion, ct);
        if (request.IsActive == false) await EnsureOtherAdminAsync(user, ct);
        user.SetActive(request.IsActive!.Value, request.Reason);
        await repository.SaveAsync(ct);
    }

    public async Task UnlockAsync(CurrentAccess actor, Guid id, byte[] version, CancellationToken ct)
    {
        var user = await TargetAsync(actor, id, version, ct);
        if (user.Credential is null) throw new InvalidOperationException("Account has no local credential.");
        user.Credential.Unlock();
        user.InvalidateSessions();
        repository.Audit("AccountUnlocked", id);
        await repository.SaveAsync(ct);
    }

    private async Task InviteCoreAsync(User user, CancellationToken ct)
    {
        if (!await actions.SendInvitationAsync(user, ct))
            throw new InvalidOperationException("Invitation could not be sent. Retry the invitation on the existing account.");
    }

    public async Task InviteAsync(CurrentAccess actor, Guid id, byte[] version, CancellationToken ct) =>
        await InviteCoreAsync(await TargetAsync(actor, id, version, ct), ct);

    public async Task SetRolesAsync(CurrentAccess actor, Guid id, UserRolesRequest request, CancellationToken ct)
    {
        Require(actor, "identity.grants.manage");
        var user = await TargetAsync(actor, id, request.RowVersion, ct);
        var roles = (await repository.RolesAsync(ct)).ToDictionary(r => r.Id);
        var assignments = request.Assignments;
        if (assignments.Select(g => g.RoleId).Distinct().Count() != assignments.Length)
            throw new ArgumentException("Duplicate role.");
        foreach (var grant in assignments)
        {
            if (!roles.TryGetValue(grant.RoleId, out var role) || !role.IsActive)
                throw new ArgumentException("Role is unavailable.");
            RequireAuthority(actor, role);
            if (grant.Scopes.Length == 0 || grant.Scopes.Distinct().Count() != grant.Scopes.Length)
                throw new ArgumentException("Provide at least one scope and omit duplicates.");
            foreach (var scope in grant.Scopes)
            {
                if (!Enum.IsDefined(scope.ScopeType) || (scope.ScopeType == ScopeType.Department) != scope.DepartmentId.HasValue)
                    throw new ArgumentException("Only department scopes require a department.");
                if (scope.DepartmentId is Guid dept && !await employees.DepartmentExistsAsync(dept, ct))
                    throw new ArgumentException("Unknown department.");
            }
        }
        if (!assignments.Any(g => g.RoleId == AdministratorRoleId && g.Scopes.Any(s => s.ScopeType == ScopeType.Organization)))
            await EnsureOtherAdminAsync(user, ct);
        user.Assignments.RemoveAll(a => !assignments.Any(g => g.RoleId == a.RoleId));
        foreach (var grant in assignments)
        {
            var assignment = user.Assignments.SingleOrDefault(a => a.RoleId == grant.RoleId);
            if (assignment is null)
            {
                assignment = new UserRole { UserId = id, RoleId = grant.RoleId, Role = roles[grant.RoleId], AssignedByUserId = actor.Id };
                user.Assignments.Add(assignment);
            }
            assignment.Scopes.RemoveAll(s => !grant.Scopes.Contains(new ScopeRequest(s.ScopeType, s.DepartmentId)));
            foreach (var scope in grant.Scopes.Where(s => !assignment.Scopes.Any(x => x.ScopeType == s.ScopeType && x.DepartmentId == s.DepartmentId)))
                assignment.Scopes.Add(new UserRoleScope { UserRoleId = assignment.Id, ScopeType = scope.ScopeType,
                    DepartmentId = scope.DepartmentId, CreatedByUserId = actor.Id });
        }
        user.InvalidateSessions();
        repository.Audit("RoleScopesAssigned", id);
        await repository.SaveAsync(ct);
    }

    public async Task<RoleResponse> CreateRoleAsync(CurrentAccess actor, NameRequest request, CancellationToken ct)
    {
        Require(actor, "identity.roles.manage");
        var role = new Role { Name = request.Name, Description = request.Description };
        repository.Add(role);
        await repository.SaveAsync(ct);
        return Describe(role);
    }

    private async Task<Role> EditableRoleAsync(CurrentAccess actor, Guid id, byte[]? version, CancellationToken ct)
    {
        Require(actor, "identity.roles.manage");
        Require(actor, "identity.grants.manage");
        var role = (await repository.RolesAsync(ct)).SingleOrDefault(r => r.Id == id) ?? throw new KeyNotFoundException();
        if (role.IsSystemRole || id == AdministratorRoleId ||
            (await repository.FindAsync(actor.Id, ct))?.Assignments.Any(a => a.RoleId == id) != false)
            throw new UnauthorizedAccessException();
        RequireAuthority(actor, role);
        CheckVersion(role.RowVersion, version);
        return role;
    }

    public async Task<RoleResponse> UpdateRoleAsync(CurrentAccess actor, Guid id, EditRoleRequest request, CancellationToken ct)
    {
        var role = await EditableRoleAsync(actor, id, request.RowVersion, ct);
        role.Name = request.Name;
        role.Description = request.Description;
        role.IsActive = request.IsActive!.Value;
        role.RotateVersion();
        await repository.SaveAsync(ct);
        return Describe(role);
    }

    public async Task SetPermissionsAsync(CurrentAccess actor, Guid id, AssignmentRequest request, CancellationToken ct)
    {
        var role = await EditableRoleAsync(actor, id, request.RowVersion, ct);
        var permissions = (await repository.PermissionsAsync(ct)).Where(p => p.IsActive && request.Ids.Contains(p.Id)).ToArray();
        if (permissions.Length != request.Ids.Length) throw new ArgumentException("Unknown, inactive or duplicate permission.");
        if (permissions.Any(p => !actor.HasGlobal(p.Code))) throw new UnauthorizedAccessException();
        role.ReplacePermissions(permissions);
        await repository.SaveAsync(ct);
    }
}

public sealed class StaleUserException : Exception;
