namespace Benefits.Application;

public sealed record BenefitChoice(Guid Id, string Name, string? Code = null);
public sealed record BenefitDirectoryOptions(BenefitChoice[] Departments, BenefitChoice[] Positions,
    BenefitChoice[] EmploymentTypes, BenefitChoice[] EmploymentStatuses);
public sealed record BenefitEmployment(Guid EmployeeId, Guid CompanyId, string EmployeeNumber, string FullName,
    Guid DepartmentId, string DepartmentName, Guid PositionId, string PositionName,
    Guid EmploymentTypeId, string EmploymentTypeCode, string EmploymentTypeName,
    Guid EmploymentStatusId, string EmploymentStatusName, bool StatusAllowsAccess,
    DateOnly OriginalHireDate, DateOnly CurrentEmploymentStartDate, DateOnly? RegularizationDate,
    bool IsArchived, DateOnly? SeparationDate);
public sealed record BenefitDependent(Guid Id, string FullName, string Relationship, DateOnly? DateOfBirth,
    string? SexCode, bool IsDependent);
public sealed record BenefitGovernmentId(Guid Id, string IdType, string Number, DateOnly? IssueDate,
    DateOnly? ExpiryDate);
public sealed record BenefitProfile(Guid EmployeeId, BenefitEmployment Employment, BenefitDependent[] Dependents,
    BenefitGovernmentId[] GovernmentIds);

public interface IBenefitsDirectory
{
    Task<BenefitDirectoryOptions> OptionsAsync(Guid companyId, CancellationToken ct);
    Task<DateOnly> TodayAsync(Guid companyId, CancellationToken ct);
    Task<BenefitEmployment[]> EmploymentsAsync(Guid companyId, CancellationToken ct);
    Task<BenefitEmployment?> EmploymentAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<BenefitProfile?> ProfileAsync(Guid companyId, Guid employeeId, CancellationToken ct);
    Task<BenefitGovernmentId[]> GovernmentIdsAsync(Guid companyId, Guid employeeId, CancellationToken ct);
}
