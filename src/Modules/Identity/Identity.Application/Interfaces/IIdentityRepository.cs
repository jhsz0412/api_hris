using Identity.Application.DTOs;
using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IIdentityRepository
{
    Task<bool> HasActiveEmployeeAccountAsync(Guid companyId, Guid employeeId, CancellationToken ct) => Task.FromResult(false);
    Task<int> DeactivateCompanyMembershipsAsync(Guid companyId, Guid employeeId, CancellationToken ct) => Task.FromResult(0);
    Task<bool> HasCompanyMembershipAsync(Guid userId, Guid companyId, CancellationToken ct) => Task.FromResult(false);
    Task<User?> FindAsync(string username, CancellationToken ct);
    Task<User?> FindAsync(Guid id, CancellationToken ct);
    Task<PageResult<User>> UsersAsync(Guid[]? employeeIds, Guid? id, PageQuery page, CancellationToken ct);
    Task<UserSession?> SessionAsync(Guid id, CancellationToken ct);
    Task<RefreshToken?> RefreshAsync(string digest, CancellationToken ct);
    Task RevokeAsync(Guid sessionId, Guid? actor, string reason, CancellationToken ct);
    Task<PageResult<SessionInfo>> SessionsAsync(Guid userId, PageQuery page, CancellationToken ct);
    Task<PageResult<AuditInfo>> AuditAsync(PageQuery page, CancellationToken ct);
    Task<AuthenticationAuditLog?> FindAuditEntryAsync(Guid id, CancellationToken ct);
    Task<int> PurgeAuditAsync(DateTime? cutoffUtc, bool all, CancellationToken ct);
    Task<AuditRetentionPolicy?> AuditRetentionPolicyAsync(CancellationToken ct);
    Task<bool> HasOtherActiveSystemAdministratorAsync(Guid excludeUserId, CancellationToken ct);
    Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken ct);
    Task<bool> EmailExistsAsync(string normalizedEmail, Guid? excludedUserId, CancellationToken ct);
    Task<bool> UserOwnsServiceAccountAsync(Guid userId, CancellationToken ct);
    Task DeleteUserAsync(Guid userId, CancellationToken ct);
    Task<bool> TryRotateAsync(CancellationToken ct);
    Task TouchAsync(UserSession session, CancellationToken ct);
    Task<int> ScrubExpiredClientMetadataAsync(DateTime cutoffUtc, CancellationToken ct);
    Task RevokeAllAsync(Guid userId, Guid? actor, string reason, CancellationToken ct);
    Task<List<Role>> RolesAsync(CancellationToken ct);
    Task<Role?> FindRoleAsync(Guid id, CancellationToken ct);
    Task<bool> RoleNameExistsAsync(string name, Guid? excludedId, CancellationToken ct);
    Task<bool> RoleAssignedAsync(Guid roleId, CancellationToken ct);
    Task<List<Permission>> PermissionsAsync(CancellationToken ct);
    Task<Permission?> FindPermissionAsync(Guid id, CancellationToken ct);
    Task<bool> PermissionCodeExistsAsync(string code, CancellationToken ct);
    Task<bool> PermissionAssignedAsync(Guid permissionId, Guid excludedRoleId, CancellationToken ct);
    void Audit(string action, Guid? userId, string? metadata = null);
    void Add<T>(T entity) where T : class;
    void Remove<T>(T entity) where T : class;
    Task SaveAsync(CancellationToken ct);
}
