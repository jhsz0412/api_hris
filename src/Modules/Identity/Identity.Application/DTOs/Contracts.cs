using System.ComponentModel.DataAnnotations;
using Identity.Domain.Entities;

namespace Identity.Application.DTOs;

public sealed record LoginRequest(
    [Required, MaxLength(100)] string Username,
    [Required, MaxLength(256)] string Password);

public sealed record CreateUserRequest(
    [Required, MaxLength(100)] string Username,
    [Required, StringLength(256, MinimumLength = 12)] string Password,
    Guid? EmployeeId = null, [EmailAddress, MaxLength(254)] string? Email = null, bool MustChangePassword = false);

public sealed record AccountRequest(Guid? EmployeeId, [EmailAddress, MaxLength(254)] string? Email,
    [Required] bool? MustChangePassword, [Required] byte[] RowVersion);

public sealed record PasswordRequest(
    [Required, MaxLength(256)] string CurrentPassword,
    [Required, StringLength(256, MinimumLength = 12)] string NewPassword);

public sealed record NameRequest([Required, MaxLength(64)] string Name);
public sealed record AssignmentRequest([Required, MaxLength(100)] Guid[] Ids, byte[]? RowVersion = null);
public sealed record StatusRequest([Required] bool? IsActive, [MaxLength(500)] string? Reason = null, byte[]? RowVersion = null);
public sealed record PermissionResponse(Guid Id, string Code);
public sealed record RoleResponse(Guid Id, string Name, Guid[] PermissionIds);
public sealed record UserResponse(Guid Id, string Username, bool IsActive, Guid[] RoleIds,
    Guid? EmployeeId, string? Email, bool MustChangePassword, DateTime? LockoutEndAtUtc, byte[] RowVersion);
public sealed record Profile(Guid Id, string Username, string[] Roles, string[] Permissions, bool MustChangePassword, Guid? EmployeeId, Guid? DepartmentId)
{
    public static Profile From(User user, Guid? departmentId = null) => new(user.Id, user.Username,
        user.Roles.Select(r => r.Name).Order().ToArray(),
        user.MustChangePassword ? [] : user.Roles.SelectMany(r => r.Permissions).Select(p => p.Code).Distinct().Order().ToArray(),
        user.MustChangePassword, user.EmployeeId, departmentId);
}

public sealed record LoginResponse(string AccessToken, DateTime ExpiresUtc, Profile User);
