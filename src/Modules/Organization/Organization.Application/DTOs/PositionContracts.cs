using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class PositionRequest
{
    [Required, MaxLength(30)] public string Code { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string Title { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    [MaxLength(60)] public string? JobLevel { get; init; }
    [MaxLength(60)] public string? JobClassification { get; init; }
    public bool IsActive { get; init; } = true;
    public byte[]? RowVersion { get; init; }

    public Position ToCandidate(Guid id) => new()
    {
        Id = id,
        Code = Code,
        Title = Title,
        Description = Description,
        JobLevel = JobLevel,
        JobClassification = JobClassification,
        IsActive = IsActive
    };
}

public sealed record PositionStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record PositionResponse(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    string? JobLevel,
    string? JobClassification,
    bool IsActive,
    int ActiveAssignmentCount,
    int DepartmentAssignmentCount,
    int ActiveEmployeeCount,
    int EmployeeCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);

public sealed record PositionUsage(bool HasAssignments, bool HasActiveAssignments, bool HasAnyEmployees, bool HasActiveEmployees);
