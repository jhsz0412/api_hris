namespace Organization.Application.Interfaces;

public sealed record LeaveOrganizationEmploymentType(Guid Id, string Code, string Name, bool IsActive);

public sealed record LeaveOrganizationEmployment(Guid EmployeeId, Guid PersonId, Guid? DepartmentId,
    Guid EmploymentTypeId, string EmployeeNumber, string Name, bool IsEligible);

public interface ILeaveOrganizationDirectory
{
    Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct);
    Task<LeaveOrganizationEmploymentType[]> EmploymentTypesAsync(Guid companyId, CancellationToken ct);
    Task<LeaveOrganizationEmployment[]> EmploymentsAsync(Guid companyId, DateOnly date, Guid[]? employeeIds, CancellationToken ct);
}
