namespace Organization.Application.Interfaces;

public interface ICompanyContext
{
    Guid? CompanyId { get; }
    IReadOnlyCollection<Guid> ReadCompanyIds => CompanyId is Guid id ? [id] : [];
    bool RequiresExplicitWriteCompany => false;
    bool CanReadCompany(Guid companyId);
    bool CanWriteCompany(Guid companyId);
    bool CanManageEmployment(Guid companyId) => CanWriteCompany(companyId);
    bool CanManageCompany(Guid companyId) => CanWriteCompany(companyId);
}
