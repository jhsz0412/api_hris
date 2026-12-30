using Benefits.Application;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;

namespace HrisSys.Api.Integrations;

internal sealed class BenefitsDirectory(ICompanyContext context, IOrganizationRepository organization,
    IApprovalOrganizationDirectory dates, TimeProvider clock) : IBenefitsDirectory
{
    public async Task<BenefitDirectoryOptions> OptionsAsync(Guid companyId, CancellationToken ct)
    {
        RequireCompany(companyId);
        var departments = (await organization.DepartmentsAsync(ct)).Where(x => x.IsActive)
            .Select(x => new BenefitChoice(x.Id, x.Name, x.Code)).ToArray();
        var positions = (await organization.PositionsListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new BenefitChoice(x.Id, x.Title, x.Code)).ToArray();
        var employmentTypes = (await organization.EmploymentTypesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new BenefitChoice(x.Id, x.Name, x.Code)).ToArray();
        var employmentStatuses = (await organization.EmploymentStatusesListAsync(ct)).Where(x => x.IsActive)
            .Select(x => new BenefitChoice(x.Id, x.Name, x.Code)).ToArray();
        return new(departments, positions, employmentTypes, employmentStatuses);
    }

    public async Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct)
    {
        RequireCompany(companyId);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await dates.TimeZoneAsync(companyId, ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    public async Task<BenefitEmployment[]> EmploymentsAsync(Guid companyId, CancellationToken ct)
    {
        RequireCompany(companyId);
        return await LoadEmploymentsAsync(companyId, true, ct);
    }

    public async Task<BenefitEmployment?> EmploymentAsync(Guid companyId, Guid employeeId, CancellationToken ct)
    {
        RequireCompany(companyId);
        return (await LoadEmploymentsAsync(companyId, true, ct)).FirstOrDefault(x => x.EmployeeId == employeeId);
    }

    public async Task<BenefitProfile?> ProfileAsync(Guid companyId, Guid employeeId, CancellationToken ct)
    {
        RequireCompany(companyId);
        var employment = await EmploymentAsync(companyId, employeeId, ct);
        if (employment is null) return null;
        var profile = await organization.EmployeeProfileReadAsync(employeeId, true, EmployeeReadScope.Global, ct);
        if (profile is null) return null;
        var dependents = profile.FamilyMembers
            .Select(x => new BenefitDependent(x.Id, x.FullName, x.Relationship, x.DateOfBirth, x.SexCode, x.IsDependent))
            .ToArray();
        var governmentIds = profile.GovernmentIdentifications
            .Select(x => new BenefitGovernmentId(x.Id, x.IdType, x.Number, x.IssueDate, x.ExpiryDate))
            .ToArray();
        return new(employeeId, employment, dependents, governmentIds);
    }

    public async Task<BenefitGovernmentId[]> GovernmentIdsAsync(Guid companyId, Guid employeeId, CancellationToken ct)
    {
        RequireCompany(companyId);
        var profile = await organization.EmployeeProfileReadAsync(employeeId, true, EmployeeReadScope.Global, ct);
        if (profile is null) return [];
        return profile.GovernmentIdentifications
            .Select(x => new BenefitGovernmentId(x.Id, x.IdType, x.Number, x.IssueDate, x.ExpiryDate))
            .ToArray();
    }

    private async Task<BenefitEmployment[]> LoadEmploymentsAsync(Guid companyId, bool includeArchived,
        CancellationToken ct)
    {
        var departments = (await organization.DepartmentsAsync(ct)).ToDictionary(x => x.Id, x => x.Name);
        var positions = (await organization.PositionsListAsync(ct)).ToDictionary(x => x.Id, x => x.Title);
        var employmentTypes = (await organization.EmploymentTypesListAsync(ct)).ToDictionary(x => x.Id);
        var statuses = (await organization.EmploymentStatusesListAsync(ct)).ToDictionary(x => x.Id);
        var employees = await organization.EmployeesReadAsync(includeArchived, false, EmployeeReadScope.Global,
            EmployeeReadScope.None, ct);
        return employees.Where(x => x.CompanyId == companyId).Select(x =>
        {
            var type = employmentTypes.GetValueOrDefault(x.EmploymentTypeId);
            var status = statuses.GetValueOrDefault(x.EmploymentStatusId);
            var fullName = string.Join(' ', new[] { x.FirstName, x.MiddleName, x.LastName, x.NameSuffix }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            return new BenefitEmployment(x.Id, x.CompanyId, x.EmployeeNumber, fullName,
                x.DepartmentId, x.DepartmentName ?? departments.GetValueOrDefault(x.DepartmentId, ""),
                x.PositionId, x.PositionName ?? positions.GetValueOrDefault(x.PositionId, ""),
                x.EmploymentTypeId, type?.Code ?? "", type?.Name ?? x.EmploymentTypeName ?? "",
                x.EmploymentStatusId, status?.Name ?? x.EmploymentStatusName ?? "",
                status?.AllowsAccess ?? false, x.OriginalHireDate, x.CurrentEmploymentStartDate,
                x.RegularizationDate, x.IsArchived, x.SeparationDate);
        }).ToArray();
    }

    private void RequireCompany(Guid company)
    {
        if (context.CompanyId != company || context.ReadCompanyIds.Count != 1)
            throw new UnauthorizedAccessException();
    }
}
