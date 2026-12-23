using System.Text.RegularExpressions;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AdministrationService(IIdentityRepository repository, IPasswordService passwords, IEmployeeDirectory employees)
{
    public static readonly Guid AdministratorId = new("51bd542d-5a50-4585-9075-7834506adf24");
    public static readonly Guid AdministratorRoleId = new("079fc3bd-b1d7-4948-a81c-ed17bf559443");
    public static readonly string[] InitialPermissions =
        ["users.read", "users.manage", "roles.read", "roles.manage", "permissions.read", "permissions.manage",
         "employees.read", "employees.manage", "employees.private", "departments.read", "departments.manage",
         "positions.read", "positions.manage"];

    private static UserResponse Describe(User user) =>
        new(user.Id, user.Username, user.IsActive, user.Roles.Select(r => r.Id).ToArray(),
            user.EmployeeId, user.Email, user.MustChangePassword, user.LockoutEndAtUtc, user.RowVersion);

    private static RoleResponse Describe(Role role) =>
        new(role.Id, role.Name, role.Permissions.Select(p => p.Id).ToArray());

    public async Task<IEnumerable<UserResponse>> UsersAsync(CancellationToken ct) =>
        (await repository.UsersAsync(ct)).Select(Describe);

    public async Task<IEnumerable<RoleResponse>> RolesAsync(CancellationToken ct) =>
        (await repository.RolesAsync(ct)).Select(Describe);

    public async Task<IEnumerable<PermissionResponse>> PermissionsAsync(CancellationToken ct) =>
        (await repository.PermissionsAsync(ct)).Select(p => new PermissionResponse(p.Id, p.Code));

    public async Task<UserResponse> CreateUserAsync(CreateUserRequest request, CancellationToken ct)
    {
        var username = request.Username.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(username, @"\A[A-Z0-9._@-]{1,100}\z"))
            throw new ArgumentException("Use letters, digits, @, dots, underscores or hyphens.");
        var user = new User { Username = request.Username.Trim(), PasswordHash = passwords.Hash(request.Password) };
        await ConfigureAsync(user, request.EmployeeId, request.Email, request.MustChangePassword, ct);
        repository.Add(user);
        await repository.SaveAsync(ct);
        return Describe(user);
    }

    private async Task ConfigureAsync(User user, Guid? employeeId, string? email, bool mustChange, CancellationToken ct)
    {
        if (employeeId is Guid id)
        {
            if (user.Id == AdministratorId) throw new ArgumentException("The bootstrap administrator must remain independent.");
            if (await employees.ResolveAsync(id, ct) is null) throw new ArgumentException("Employee is unavailable for access.");
        }
        user.Configure(employeeId, email, mustChange);
    }

    public async Task<UserResponse> UpdateAsync(Guid id, AccountRequest request, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(user, request.RowVersion);
        await ConfigureAsync(user, request.EmployeeId, request.Email, request.MustChangePassword!.Value, ct);
        await repository.SaveAsync(ct);
        return Describe(user);
    }

    private static void CheckVersion(User user, byte[]? version)
    {
        if (user.RowVersion.Length > 0 && (version is null || !version.SequenceEqual(user.RowVersion)))
            throw new StaleUserException();
    }

    public async Task<RoleResponse> CreateRoleAsync(string name, CancellationToken ct)
    {
        var role = new Role { Name = name.Trim() };
        repository.Add(role);
        await repository.SaveAsync(ct);
        return Describe(role);
    }

    public async Task<PermissionResponse> CreatePermissionAsync(string name, CancellationToken ct)
    {
        var code = name.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(code, @"\A[a-z][a-z0-9]*(\.[a-z][a-z0-9]*)+\z"))
            throw new ArgumentException("Use a dotted permission code such as users.read.");
        var permission = new Permission { Code = code };
        repository.Add(permission);
        await repository.SaveAsync(ct);
        return new(permission.Id, code);
    }

    public async Task SetStatusAsync(Guid id, bool active, string? reason, byte[]? version, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        if (!active && id == AdministratorId)
            throw new ArgumentException("The bootstrap administrator must remain active.");
        CheckVersion(user, version);
        user.SetActive(active, reason);
        await repository.SaveAsync(ct);
    }

    public async Task SetRolesAsync(Guid id, Guid[] ids, byte[]? version, CancellationToken ct)
    {
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        var roles = (await repository.RolesAsync(ct)).Where(r => ids.Contains(r.Id)).ToArray();
        if (roles.Length != ids.Length) throw new ArgumentException("Unknown or duplicate role.");
        if (id == AdministratorId && !ids.Contains(AdministratorRoleId))
            throw new ArgumentException("Keep the System Administrator role on the bootstrap account.");
        CheckVersion(user, version);
        user.ReplaceRoles(roles);
        await repository.SaveAsync(ct);
    }

    public async Task SetPermissionsAsync(Guid id, Guid[] ids, CancellationToken ct)
    {
        var role = (await repository.RolesAsync(ct)).SingleOrDefault(r => r.Id == id)
            ?? throw new KeyNotFoundException();
        var permissions = (await repository.PermissionsAsync(ct)).Where(p => ids.Contains(p.Id)).ToArray();
        if (permissions.Length != ids.Length) throw new ArgumentException("Unknown or duplicate permission.");
        if (id == AdministratorRoleId && InitialPermissions.Except(permissions.Select(p => p.Code)).Any())
            throw new ArgumentException("The System Administrator role requires all initial grants.");
        role.ReplacePermissions(permissions);
        await repository.SaveAsync(ct);
    }
}

public sealed class StaleUserException : Exception;
