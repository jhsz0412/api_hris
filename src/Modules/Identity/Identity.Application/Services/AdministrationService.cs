using System.Text.RegularExpressions;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class AdministrationService(IIdentityRepository repository, IPasswordService passwords,
    IEmployeeDirectory employees, AccountActionService actions, IPermissionReferenceDirectory permissionReferences)
{
    public static readonly Guid AdministratorId = new("51bd542d-5a50-4585-9075-7834506adf24");
    public static readonly Guid AdministratorRoleId = new("079fc3bd-b1d7-4948-a81c-ed17bf559443");
    public static readonly string[] InitialPermissions =
        ["identity.users.read", "identity.users.manage", "identity.roles.read", "identity.roles.manage",
         "identity.permissions.read", "identity.permissions.manage", "identity.grants.manage", "identity.sessions.manage",
         "identity.audit.read", "identity.audit.manage", "identity.mfa.manage", "identity.services.manage",
         "employees.read", "employees.manage", "employees.private", "employees.identifiers.read",
         "employees.history.read", "employees.documents.read", "employees.documents.manage",
         "employees.documents.verify",
         "employees.documents.requirements.manage",
         "employees.documents.self.read", "employees.documents.self.manage",
         "departments.read", "departments.manage", "positions.read", "positions.manage",
         "approvals.workflows.read", "approvals.workflows.manage", "approvals.inbox.read", "approvals.tasks.decide", "approvals.requests.cancel",
         "leave.policies.read", "leave.policies.manage", "leave.calendar.read", "leave.calendar.manage",
         "leave.balances.read", "leave.balances.manage",
         "leave.applications.read", "leave.applications.manage", "leave.applications.apply-for-others",
         "leave.applications.cancel", "leave.administration.read", "leave.administration.sensitive", "leave.administration.cancel",
         "scheduling.shifts.read", "scheduling.shifts.manage",
         "scheduling.patterns.read", "scheduling.patterns.manage",
         "scheduling.schedules.read", "scheduling.schedules.manage", "scheduling.mine.read",
         "scheduling.changes.read", "scheduling.changes.manage", "scheduling.changes.cancel",
         "scheduling.changes.apply-for-others", "scheduling.overrides.manage",
         "timekeeping.attendance.read",
         "timekeeping.applications.read", "timekeeping.applications.mine", "timekeeping.applications.manage", "timekeeping.applications.review",
         "personnel.contracts.read", "personnel.contracts.manage",
         "personnel.movements.read", "personnel.movements.manage",
         "personnel.overview.read", "personnel.history.read",
         "personnel.contract-types.read", "personnel.contract-types.manage",
         "personnel.movement-types.read", "personnel.movement-types.manage",
         "employee-relations.references.read", "employee-relations.references.manage",
         "employee-relations.policies.read", "employee-relations.policies.manage",
         "employee-relations.incidents.read", "employee-relations.incidents.manage", "employee-relations.incidents.assess",
         "employee-relations.cases.read", "employee-relations.cases.manage", "employee-relations.cases.assign", "employee-relations.cases.confidential-read",
         "employee-relations.notices.read", "employee-relations.notices.manage", "employee-relations.notices.issue", "employee-relations.notices.my",
         "employee-relations.investigations.read", "employee-relations.investigations.manage",
         "employee-relations.decisions.read", "employee-relations.decisions.manage", "employee-relations.decisions.issue",
         "employee-relations.actions.read", "employee-relations.actions.manage", "employee-relations.actions.execute",
         "employee-relations.overview.read", "employee-relations.history.read",
         "recruitment.settings.read", "recruitment.settings.manage",
         "onboarding.templates.read", "onboarding.templates.manage",
         "offboarding.templates.read", "offboarding.templates.manage",
         "performance.templates.read", "performance.templates.manage",
         "performance.periods.read", "performance.periods.manage", "performance.evaluations.read", "performance.evaluations.manage",
         "performance.self.own",
         "performance.final.manage",
         "performance.plans.read", "performance.plans.manage",
         "performance.overview.read", "performance.history.read",
         "benefits.plans.read", "benefits.plans.manage",
         "benefits.providers.read", "benefits.providers.manage",
         "benefits.employees.read", "benefits.employees.manage",
         "benefits.memberships.read", "benefits.memberships.manage",
         "benefits.enrollments.read", "benefits.enrollments.manage",
         "benefits.entitlements.read", "benefits.entitlements.manage",
         "benefits.requests.read", "benefits.requests.manage", "benefits.settlement.manage",
         "benefits.overview.read", "benefits.handoffs.read", "benefits.handoffs.manage",
         "benefits.sensitive.read", "benefits.self.own",
         "overtime.policies.read", "overtime.policies.manage",
         "overtime.requests.read", "overtime.requests.manage", "overtime.exceptions.manage",
         "overtime.requests.review",
         "overtime.verification.read", "overtime.verification.manage", "overtime.verification.review",
         "overtime.compensation.read", "overtime.compensation.manage", "overtime.payroll.manage", "overtime.cto.reconcile",
         "overtime.self.own",
         "overtime.overview.read", "overtime.history.read",
         "offboarding.requests.read", "offboarding.requests.manage", "offboarding.confidential", "offboarding.self.own",
         "offboarding.employees.read", "offboarding.employees.manage", "offboarding.tasks.act",
         "onboarding.employees.read", "onboarding.employees.manage", "onboarding.tasks.act", "onboarding.self.own",
         "recruitment.manpower.own", "recruitment.manpower.read", "recruitment.manpower.manage",
         "recruitment.compensation.read", "recruitment.compensation.manage",
         "recruitment.vacancies.read", "recruitment.vacancies.manage", "recruitment.postings.read", "recruitment.postings.manage",
         "recruitment.candidates.read", "recruitment.candidates.manage", "recruitment.candidates.merge", "recruitment.candidates.privacy",
         "recruitment.candidate-notes.read", "recruitment.candidate-notes.manage",
         "recruitment.pipeline.read", "recruitment.pipeline.manage",
         "recruitment.interviews.read", "recruitment.interviews.manage", "recruitment.interviews.own",
         "recruitment.interviews.evaluations.read",
         "recruitment.assessments.read", "recruitment.assessments.manage", "recruitment.assessments.sensitive",
         "recruitment.verifications.read", "recruitment.verifications.manage", "recruitment.verifications.sensitive",
         "recruitment.selections.read", "recruitment.selections.manage",
         "recruitment.offers.read", "recruitment.offers.manage",
         "recruitment.opportunities.own",
         "employment.read", "employment.manage", "companies.read", "companies.manage",
         "navigation.menus.read", "navigation.menus.manage", "navigation.sections.manage",
         "navigation.preview.read", "navigation.audit.read", "identity.group.read", "identity.group.write"];

    private static readonly Regex PermissionCodePattern =
        new(@"\A[a-z0-9]+(?:[._-][a-z0-9]+)*\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static bool IsSystemPermission(string code) =>
        InitialPermissions.Contains(code, StringComparer.Ordinal);

    private static PermissionResponse Describe(Permission permission) =>
        new(permission.Id, permission.Code, permission.Name, permission.Module, permission.Description,
            permission.IsActive, IsSystemPermission(permission.Code), permission.RowVersion);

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
        var companyIds = actor.SelectedCompanyIds.Length > 0 ? actor.SelectedCompanyIds : actor.CompanyId is Guid company ? [company] : [];
        return (await repository.RolesAsync(ct)).Where(r => companyIds.Contains(r.CompanyId)).Select(Describe).ToArray();
    }

    public async Task<PermissionResponse[]> PermissionsAsync(CurrentAccess actor, CancellationToken ct)
    {
        Require(actor, "identity.permissions.read");
        return (await repository.PermissionsAsync(ct)).Select(Describe).ToArray();
    }

    public async Task<PermissionResponse> CreatePermissionAsync(CurrentAccess actor, CreatePermissionRequest request, CancellationToken ct)
    {
        Require(actor, "identity.permissions.manage");
        var code = NormalizePermissionCode(request.Code);
        var name = NormalizeRequired(request.Name, 128, "Name");
        var module = NormalizeRequired(request.Module, 64, "Module");
        var description = NormalizeOptional(request.Description, 500, "Description");
        if (await repository.PermissionCodeExistsAsync(code, ct))
            throw new InvalidOperationException("A permission with this code already exists.");

        var permission = new Permission
        {
            Code = code,
            Name = name,
            Module = module,
            Description = description,
            IsActive = request.IsActive
        };
        var administratorRole = (await repository.RolesAsync(ct)).SingleOrDefault(r => r.Id == AdministratorRoleId)
            ?? throw new InvalidOperationException("System Administrator role is missing.");
        repository.Add(permission);
        administratorRole.Permissions.Add(permission);
        await repository.SaveAsync(ct);
        return Describe(permission);
    }

    public async Task<PermissionResponse> UpdatePermissionAsync(CurrentAccess actor, Guid id, UpdatePermissionRequest request, CancellationToken ct)
    {
        Require(actor, "identity.permissions.manage");
        var permission = await repository.FindPermissionAsync(id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(permission.RowVersion, request.RowVersion);
        var isActive = request.IsActive!.Value;
        if (IsSystemPermission(permission.Code) && !isActive)
            throw new InvalidOperationException("System permissions cannot be deactivated.");
        permission.Name = NormalizeRequired(request.Name, 128, "Name");
        permission.Module = NormalizeRequired(request.Module, 64, "Module");
        permission.Description = NormalizeOptional(request.Description, 500, "Description");
        permission.IsActive = isActive;
        await repository.SaveAsync(ct);
        return Describe(permission);
    }

    public async Task DeletePermissionAsync(CurrentAccess actor, Guid id, CancellationToken ct)
    {
        Require(actor, "identity.permissions.manage");
        var permission = await repository.FindPermissionAsync(id, ct) ?? throw new KeyNotFoundException();
        if (IsSystemPermission(permission.Code))
            throw new InvalidOperationException("System permissions cannot be deleted.");
        if (permission.IsActive)
            throw new InvalidOperationException("Deactivate the permission before deleting it.");
        if (await repository.PermissionAssignedAsync(id, AdministratorRoleId, ct))
            throw new InvalidOperationException("Remove this permission from roles and service accounts before deleting it.");
        if (await permissionReferences.IsReferencedByNavigationAsync(permission.Code, ct))
            throw new InvalidOperationException("Remove this permission code from navigation menus before deleting it.");
        var administratorRole = (await repository.RolesAsync(ct)).SingleOrDefault(r => r.Id == AdministratorRoleId);
        administratorRole?.Permissions.Remove(permission);
        repository.Remove(permission);
        await repository.SaveAsync(ct);
    }

    private static string NormalizePermissionCode(string? code)
    {
        var value = code?.Trim().ToLowerInvariant() ?? "";
        if (value.Length is < 1 or > 64 || !PermissionCodePattern.IsMatch(value))
            throw new ArgumentException("Code must be 1 to 64 lowercase letters, digits, dots, underscores or hyphens.");
        return value;
    }

    private static string NormalizeRequired(string? value, int maxLength, string field)
    {
        var normalized = value?.Trim() ?? "";
        if (normalized.Length is < 1 || normalized.Length > maxLength)
            throw new ArgumentException($"{field} is required and must be at most {maxLength} characters.");
        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength)
            throw new ArgumentException($"{field} must be at most {maxLength} characters.");
        return normalized;
    }

    public async Task<UserResponse> CreateUserAsync(CurrentAccess actor, CreateUserRequest request, CancellationToken ct)
    {
        Require(actor, "identity.users.manage");
        var username = request.Username.Trim();
        if (!Regex.IsMatch(username, @"\A[A-Za-z0-9._@-]{1,100}\z"))
            throw new ArgumentException("Use letters, digits, @, dots, underscores or hyphens.");
        if (await repository.UsernameExistsAsync(username.ToUpperInvariant(), ct))
            throw new InvalidOperationException("A user with this username already exists.");
        if (!string.IsNullOrWhiteSpace(request.Email) &&
            await repository.EmailExistsAsync(request.Email.Trim().ToUpperInvariant(), null, ct))
            throw new InvalidOperationException("A user with this email address already exists.");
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
        if (!string.IsNullOrWhiteSpace(request.Email) &&
            await repository.EmailExistsAsync(request.Email.Trim().ToUpperInvariant(), id, ct))
            throw new InvalidOperationException("A user with this email address already exists.");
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

    public async Task DeleteUserAsync(CurrentAccess actor, Guid id, CancellationToken ct)
    {
        Require(actor, "identity.users.manage");
        if (actor.Id == id || id == AdministratorId) throw new UnauthorizedAccessException();
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        foreach (var role in user.Assignments.Select(a => a.Role)) RequireAuthority(actor, role);
        await EnsureOtherAdminAsync(user, ct);
        if (await repository.UserOwnsServiceAccountAsync(id, ct))
            throw new InvalidOperationException("Reassign or delete this user's service accounts before deleting the user.");
        await repository.DeleteUserAsync(id, ct);
        repository.Audit("UserDeleted", id);
        await repository.SaveAsync(ct);
    }

    public async Task InviteAsync(CurrentAccess actor, Guid id, byte[] version, CancellationToken ct) =>
        await InviteCoreAsync(await TargetAsync(actor, id, version, ct), ct);

    public async Task SetRolesAsync(CurrentAccess actor, Guid id, UserRolesRequest request, CancellationToken ct)
    {
        Require(actor, "identity.grants.manage");
        Require(actor, "identity.users.manage");
        var company = actor.CompanyId ?? throw new UnauthorizedAccessException();
        if (actor.Id == id || id == AdministratorId) throw new UnauthorizedAccessException();
        if (!await repository.HasCompanyMembershipAsync(id, company, ct)) throw new KeyNotFoundException();
        var user = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException();
        CheckVersion(user.RowVersion, request.RowVersion);
        foreach (var existing in user.Assignments.Where(a => a.CompanyId == company)) RequireAuthority(actor, existing.Role);
        var roles = (await repository.RolesAsync(ct)).Where(r => r.CompanyId == company).ToDictionary(r => r.Id);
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
        user.Assignments.RemoveAll(a => a.CompanyId == company && !assignments.Any(g => g.RoleId == a.RoleId));
        foreach (var grant in assignments)
        {
            var assignment = user.Assignments.SingleOrDefault(a => a.RoleId == grant.RoleId && a.CompanyId == company);
            if (assignment is null)
            {
                assignment = new UserRole { CompanyId = company, UserId = id, RoleId = grant.RoleId, Role = roles[grant.RoleId], AssignedByUserId = actor.Id };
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
        var name = NormalizeRequired(request.Name, 64, "Name");
        var description = NormalizeOptional(request.Description, 500, "Description");
        if (await repository.RoleNameExistsAsync(name, null, ct))
            throw new InvalidOperationException("A role with this name already exists.");
        var role = new Role { Name = name, Description = description, CompanyId = actor.CompanyId ?? throw new UnauthorizedAccessException() };
        repository.Add(role);
        repository.Audit("RoleCreated", null);
        await repository.SaveAsync(ct);
        return Describe(role);
    }

    private async Task<Role> EditableRoleAsync(CurrentAccess actor, Guid id, byte[]? version, CancellationToken ct)
    {
        Require(actor, "identity.roles.manage");
        Require(actor, "identity.grants.manage");
        var role = await repository.FindRoleAsync(id, ct) ?? throw new KeyNotFoundException();
        if (role.CompanyId != actor.CompanyId) throw new KeyNotFoundException();
        if (role.IsSystemRole || id == AdministratorRoleId)
            throw new UnauthorizedAccessException();
        if ((await repository.FindAsync(actor.Id, ct))?.Assignments.Any(a => a.RoleId == id) != false)
            throw new UnauthorizedAccessException();
        RequireAuthority(actor, role);
        if (version is not null) CheckVersion(role.RowVersion, version);
        return role;
    }

    public async Task<RoleResponse> UpdateRoleAsync(CurrentAccess actor, Guid id, EditRoleRequest request, CancellationToken ct)
    {
        var role = await EditableRoleAsync(actor, id, request.RowVersion, ct);
        var name = NormalizeRequired(request.Name, 64, "Name");
        var description = NormalizeOptional(request.Description, 500, "Description");
        if (await repository.RoleNameExistsAsync(name, id, ct))
            throw new InvalidOperationException("A role with this name already exists.");
        role.Name = name;
        role.Description = description;
        role.IsActive = request.IsActive!.Value;
        role.RotateVersion();
        repository.Audit("RoleUpdated", null);
        await repository.SaveAsync(ct);
        return Describe(role);
    }

    public async Task DeleteRoleAsync(CurrentAccess actor, Guid id, CancellationToken ct)
    {
        var role = await EditableRoleAsync(actor, id, null, ct);
        if (await repository.RoleAssignedAsync(id, ct))
            throw new InvalidOperationException("Remove this role from users before deleting it.");
        repository.Remove(role);
        repository.Audit("RoleDeleted", null);
        await repository.SaveAsync(ct);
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
