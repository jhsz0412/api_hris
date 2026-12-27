namespace Organization.Application.Interfaces;

public interface ICompanyContext
{
    Guid? CompanyId { get; }
    bool CanReadCompany(Guid companyId);
    bool CanWriteCompany(Guid companyId);
    bool CanManageEmployment(Guid companyId) => CanWriteCompany(companyId);
    bool CanManageCompany(Guid companyId) => CanWriteCompany(companyId);
}
