using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class DepartmentRequest
{
    [Required, MaxLength(30)] public string Code { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Name { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    public Guid? ParentDepartmentId { get; init; }
    public Guid? DepartmentHeadEmployeeId { get; init; }
    public bool IsActive { get; init; } = true;
    [Range(0, 100000)] public int SortOrder { get; init; }
    public byte[]? RowVersion { get; init; }

    public Department ToCandidate(Guid id) => new()
    {
        Id = id,
        Code = Code,
        Name = Name,
        Description = Description,
        ParentDepartmentId = ParentDepartmentId,
        DepartmentHeadEmployeeId = DepartmentHeadEmployeeId,
        IsActive = IsActive,
        SortOrder = SortOrder
    };
}

public sealed record DepartmentStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record DepartmentResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    Guid? ParentDepartmentId,
    string? ParentDepartmentName,
    Guid? DepartmentHeadEmployeeId,
    string? DepartmentHeadName,
    bool IsActive,
    int SortOrder,
    int EmployeeCount,
    int ChildDepartmentCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);

public sealed record DepartmentUsage(bool HasChildren, bool HasActiveChildren, bool HasAnyEmployees, bool HasActiveEmployees, bool HasAssignments, bool HasActiveAssignments);
