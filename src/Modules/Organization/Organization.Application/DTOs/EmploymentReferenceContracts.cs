using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class EmploymentTypeRequest
{
    [Required, MaxLength(30)] public string Code { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Name { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    public bool IsActive { get; init; } = true;
    [Range(0, 100000)] public int SortOrder { get; init; }
    public byte[]? RowVersion { get; init; }

    public EmploymentType ToCandidate(Guid id) => new()
    {
        Id = id,
        Code = Code,
        Name = Name,
        Description = Description,
        IsActive = IsActive,
        SortOrder = SortOrder
    };
}

public sealed record EmploymentTypeStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record EmploymentTypeResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool IsActive,
    int SortOrder,
    int ActiveEmployeeCount,
    int EmployeeCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);

public sealed class EmploymentStatusRequest
{
    [Required, MaxLength(30)] public string Code { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Name { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    public bool AllowsAccess { get; init; }
    public bool IsActive { get; init; } = true;
    [Range(0, 100000)] public int SortOrder { get; init; }
    public Guid[] AllowedTransitionIds { get; init; } = [];
    public byte[]? RowVersion { get; init; }

    public EmploymentStatus ToCandidate(Guid id) => new()
    {
        Id = id,
        Code = Code,
        Name = Name,
        Description = Description,
        AllowsAccess = AllowsAccess,
        IsActive = IsActive,
        SortOrder = SortOrder
    };
}

public sealed record EmploymentStatusStateRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record EmploymentStatusResponse(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    bool AllowsAccess,
    bool IsActive,
    int SortOrder,
    Guid[] AllowedTransitionIds,
    int EmployeeCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);
