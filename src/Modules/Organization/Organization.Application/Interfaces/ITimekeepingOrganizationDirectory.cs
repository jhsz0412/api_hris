namespace Organization.Application.Interfaces;

public sealed record TimekeepingOrganizationEmployee(Guid Id, string EmployeeNumber, string Name,
    string? BiometricsId, Guid? DepartmentId = null, string? DepartmentName = null);

public sealed record TimekeepingOrganizationCompany(string Name, string TimeZoneId);

public interface ITimekeepingOrganizationDirectory
{
    Task<string> TimeZoneAsync(Guid companyId, CancellationToken ct);
    Task<TimekeepingOrganizationCompany> CompanyAsync(Guid companyId, CancellationToken ct);
    Task<Dictionary<string, Guid>> ResolveBiometricEmployeesAsync(Guid companyId, string[] biometricsIds,
        CancellationToken ct);
    Task<Guid[]> VisibleEmployeeIdsAsync(Guid companyId, EmployeeReadScope scope, CancellationToken ct);
    Task<TimekeepingOrganizationEmployee[]> VisibleEmployeesAsync(Guid companyId, EmployeeReadScope scope,
        CancellationToken ct);
    Task<Dictionary<Guid, TimekeepingOrganizationEmployee>> EmployeesByIdsAsync(Guid companyId,
        Guid[] employeeIds, CancellationToken ct);
}
