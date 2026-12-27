using System.ComponentModel.DataAnnotations;

namespace Organization.Application.DTOs;

public sealed class CrossCompanyEmploymentRequest
{
    public Guid TargetCompanyId { get; init; }
    [Required, MaxLength(50)] public string EmployeeNumber { get; init; } = string.Empty;
    public Guid DepartmentId { get; init; }
    public Guid PositionId { get; init; }
    public Guid EmploymentTypeId { get; init; }
    public Guid EmploymentStatusId { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    // Required for transfer; belongs to the source company and must deny access.
    public Guid? SourceEndStatusId { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
    [Required] public byte[] RowVersion { get; init; } = [];
}
public sealed class AdditionalAssignmentRequest
{
    public Guid DepartmentId { get; init; }
    public Guid PositionId { get; init; }
    public Guid EmploymentTypeId { get; init; }
    public Guid? SupervisorEmployeeId { get; init; }
    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
    [Required] public byte[] RowVersion { get; init; } = [];
}
public sealed record CompanyEmploymentResponse(Guid EmployeeId, Guid CompanyId, Guid PersonId, string EmployeeNumber,
    DateOnly StartDate, DateOnly? EndDate, byte[] RowVersion);
