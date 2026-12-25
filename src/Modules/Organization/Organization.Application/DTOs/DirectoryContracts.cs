using System.ComponentModel.DataAnnotations;
using Organization.Domain.Entities;

namespace Organization.Application.DTOs;

public sealed record DirectoryItem(Guid Id, string Name, byte[] RowVersion);
public sealed record ArchiveRequest([Required] byte[] RowVersion);

public sealed class EmployeeRequest
{
    [Required, MaxLength(50)] public string EmployeeNumber { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string FirstName { get; init; } = string.Empty;
    [MaxLength(100)] public string? MiddleName { get; init; }
    [Required, MaxLength(100)] public string LastName { get; init; } = string.Empty;
    [MaxLength(20)] public string? NameSuffix { get; init; }
    [MaxLength(100)] public string? PreferredName { get; init; }
    public DateOnly? DateOfBirth { get; init; }
    [MaxLength(30)] public string? SexCode { get; init; }
    [MaxLength(30)] public string? CivilStatusCode { get; init; }
    [MaxLength(3)] public string? NationalityCode { get; init; }
    [EmailAddress, MaxLength(254)] public string? WorkEmail { get; init; }
    [MaxLength(30)] public string? WorkPhone { get; init; }
    [MaxLength(10)] public string? WorkPhoneExtension { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid PositionId { get; init; }
    public Guid? ReportsToEmployeeId { get; init; }
    public Guid? WorkLocationId { get; init; }
    public Guid EmploymentTypeId { get; init; }
    public Guid EmploymentStatusId { get; init; }
    public DateOnly OriginalHireDate { get; init; }
    public DateOnly CurrentEmploymentStartDate { get; init; }
    public DateOnly? RegularizationDate { get; init; }
    public DateOnly? SeparationDate { get; init; }
    public Guid? SeparationReasonId { get; init; }
    public byte[]? RowVersion { get; init; }

    public void Apply(Employee employee)
    {
        employee.EmployeeNumber = EmployeeNumber.Trim();
        employee.FirstName = FirstName.Trim();
        employee.MiddleName = MiddleName?.Trim();
        employee.LastName = LastName.Trim();
        employee.NameSuffix = NameSuffix?.Trim();
        employee.PreferredName = PreferredName?.Trim();
        employee.DateOfBirth = DateOfBirth;
        employee.SexCode = SexCode?.Trim();
        employee.CivilStatusCode = CivilStatusCode?.Trim();
        employee.NationalityCode = NationalityCode?.Trim();
        employee.WorkEmail = WorkEmail?.Trim();
        employee.WorkPhone = WorkPhone?.Trim();
        employee.WorkPhoneExtension = WorkPhoneExtension?.Trim();
        employee.DepartmentId = DepartmentId;
        employee.PositionId = PositionId;
        employee.ReportsToEmployeeId = ReportsToEmployeeId;
        employee.WorkLocationId = WorkLocationId;
        employee.EmploymentTypeId = EmploymentTypeId;
        employee.EmploymentStatusId = EmploymentStatusId;
        employee.OriginalHireDate = OriginalHireDate;
        employee.CurrentEmploymentStartDate = CurrentEmploymentStartDate;
        employee.RegularizationDate = RegularizationDate;
        employee.SeparationDate = SeparationDate;
        employee.SeparationReasonId = SeparationReasonId;
        employee.Validate();
    }
}

public sealed record EmployeeResponse(Guid Id,
    string EmployeeNumber,
    string FirstName,
    string? MiddleName,
    string LastName,
    string? NameSuffix,
    string? PreferredName,
    DateOnly? DateOfBirth,
    string? SexCode,
    string? CivilStatusCode,
    string? NationalityCode,
    string? WorkEmail,
    string? WorkPhone,
    string? WorkPhoneExtension,
    Guid DepartmentId,
    Guid PositionId,
    Guid? ReportsToEmployeeId,
    Guid? WorkLocationId,
    Guid EmploymentTypeId,
    Guid EmploymentStatusId,
    DateOnly OriginalHireDate,
    DateOnly CurrentEmploymentStartDate,
    DateOnly? RegularizationDate,
    DateOnly? SeparationDate,
    Guid? SeparationReasonId,
    string? EmploymentTypeName,
    string? EmploymentStatusName,
    bool IsArchived, byte[] RowVersion)
{
    public static EmployeeResponse From(Employee e, bool privateAccess,
        string? employmentTypeName = null, string? employmentStatusName = null) => new(e.Id,
        e.EmployeeNumber,
        e.FirstName,
        e.MiddleName,
        e.LastName,
        e.NameSuffix,
        e.PreferredName,
        privateAccess ? e.DateOfBirth : null,
        privateAccess ? e.SexCode : null,
        privateAccess ? e.CivilStatusCode : null,
        privateAccess ? e.NationalityCode : null,
        e.WorkEmail,
        e.WorkPhone,
        e.WorkPhoneExtension,
        e.DepartmentId,
        e.PositionId,
        e.ReportsToEmployeeId,
        e.WorkLocationId,
        e.EmploymentTypeId,
        e.EmploymentStatusId,
        e.OriginalHireDate,
        e.CurrentEmploymentStartDate,
        e.RegularizationDate,
        e.SeparationDate,
        e.SeparationReasonId,
        employmentTypeName,
        employmentStatusName,
        e.IsArchived, e.RowVersion);
}
