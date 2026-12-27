namespace Organization.Application.Interfaces;

public sealed record ApprovalOrganizationEmployment(Guid EmployeeId, Guid PersonId, Guid? DepartmentId,
    string EmployeeNumber, string Name, bool IsEligible);

public sealed record ApprovalOrganizationDepartment(Guid Id, string Code, string Name);

public interface IApprovalOrganizationDirectory
{
    Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct);
    Task<ApprovalOrganizationEmployment[]> EmploymentsAsync(Guid companyId, DateOnly date, Guid[]? employeeIds, CancellationToken ct);
    Task<ApprovalOrganizationDepartment[]> DepartmentsAsync(Guid companyId, Guid[]? departmentIds, CancellationToken ct);
}
