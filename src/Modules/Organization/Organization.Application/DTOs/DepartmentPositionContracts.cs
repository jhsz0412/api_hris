using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed class DepartmentPositionRequest
{
    public Guid DepartmentId { get; init; }
    public Guid PositionId { get; init; }
    [Range(0, 100000)] public int? AuthorizedHeadcount { get; init; }
    public bool IsActive { get; init; } = true;
    public byte[]? RowVersion { get; init; }

    public DepartmentPosition ToCandidate(Guid id) => new()
    {
        Id = id,
        DepartmentId = DepartmentId,
        PositionId = PositionId,
        AuthorizedHeadcount = AuthorizedHeadcount,
        IsActive = IsActive
    };
}

public sealed record DepartmentPositionStatusRequest([Required] bool? IsActive, [Required] byte[] RowVersion);

public sealed record DepartmentPositionResponse(
    Guid Id,
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    Guid PositionId,
    string PositionCode,
    string PositionTitle,
    int? AuthorizedHeadcount,
    bool IsActive,
    int ActiveEmployeeCount,
    int TotalEmployeeCount,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    byte[] RowVersion);

public sealed record DepartmentPositionUsage(bool HasAnyEmployees, bool HasActiveEmployees);
