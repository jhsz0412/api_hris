namespace Organization.Application.Interfaces;

public record CareersCompany(Guid Id, string Code, string DisplayName, string TimeZone);
public record CareersLabels(string? Department, string? EmploymentType, string? Location);

public interface ICareersOrganizationDirectory
{
    Task<CareersCompany?> ActiveCompanyAsync(string normalizedCode, CancellationToken ct);
    Task<CareersCompany?> ActiveCompanyAsync(Guid id, CancellationToken ct);
    Task<CareersLabels> LabelsAsync(Guid companyId, Guid departmentId, Guid employmentTypeId, Guid? locationId, CancellationToken ct);
}
