using System.ComponentModel.DataAnnotations;

namespace Organization.Application.DTOs;

public sealed class EmployeeAssignmentRequest
{
    public Guid DepartmentId { get; init; }
    public Guid PositionId { get; init; }
    public Guid? SupervisorEmployeeId { get; init; }
    public Guid EmploymentTypeId { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;

    // Integration boundary reserved for a future Personnel Actions approval reference.
    public Guid? PersonnelActionId { get; init; }
    public byte[]? RowVersion { get; init; }
}

public sealed record EmployeeAssignmentResponse(
    Guid Id,
    Guid EmployeeId,
    Guid DepartmentId,
    string? DepartmentName,
    Guid PositionId,
    string? PositionName,
    Guid? SupervisorEmployeeId,
    string? SupervisorName,
    Guid EmploymentTypeId,
    string? EmploymentTypeName,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    bool IsCurrent,
    string Reason,
    Guid? ChangedByUserId,
    Guid? PersonnelActionId,
    DateTime CreatedAtUtc,
    byte[] RowVersion, bool IsPrimary = true);

public sealed class EmploymentStatusChangeRequest
{
    public Guid EmploymentStatusId { get; init; }
    public DateOnly EffectiveDate { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;

    // Integration boundary reserved for a future Personnel Actions approval reference.
    public Guid? PersonnelActionId { get; init; }
    public byte[]? RowVersion { get; init; }
}

public sealed record EmployeeEmploymentHistoryResponse(
    Guid Id,
    Guid EmployeeId,
    Guid? PreviousStatusId,
    string? PreviousStatusName,
    Guid NewStatusId,
    string? NewStatusName,
    DateOnly EffectiveDate,
    string Reason,
    Guid? ChangedByUserId,
    Guid? PersonnelActionId,
    DateTime CreatedAtUtc,
    byte[] RowVersion);
