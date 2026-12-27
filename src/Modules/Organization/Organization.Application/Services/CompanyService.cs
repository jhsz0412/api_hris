using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class CompanyService(ICompanyRepository repository, ICompanyContext context)
{
    public async Task<List<CompanyResponse>> AvailableAsync(CancellationToken ct) =>
        (await repository.DiscoverAsync(true, ct)).Where(c => context.CanReadCompany(c.Id)).Select(CompanyResponse.From).ToList();
    public async Task<List<CompanyResponse>> ListAsync(CancellationToken ct) =>
        (await repository.DiscoverAsync(false, ct)).Where(c => context.CanReadCompany(c.Id)).Select(CompanyResponse.From).ToList();
    public async Task<CompanyResponse> GetAsync(Guid id, CancellationToken ct)
    {
        if (!context.CanReadCompany(id)) throw new UnauthorizedAccessException("Company access denied.");
        return CompanyResponse.From(await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found."));
    }
    public async Task<CompanyResponse> SaveAsync(Guid? id, CompanyRequest request, CancellationToken ct)
    {
        var key = id ?? Guid.NewGuid();
        if (!context.CanManageCompany(key)) throw new UnauthorizedAccessException("Company management access denied.");
        var company = id.HasValue ? await repository.FindAsync(key, ct) ?? throw new KeyNotFoundException("Company not found.") : new Company { Id = key };
        if (id.HasValue && (request.RowVersion is null || !company.RowVersion.SequenceEqual(request.RowVersion))) throw new StaleRecordException();
        company.Code = request.Code; company.LegalName = request.LegalName; company.DisplayName = request.DisplayName;
        company.Address = request.Address; company.Country = request.Country; company.Currency = request.Currency;
        company.TimeZone = request.TimeZone; company.IsActive = request.IsActive;
        company.Validate();
        if (await repository.CodeExistsAsync(company.NormalizedCode, id, ct)) throw new InvalidOperationException("Company code already exists.");
        if (!id.HasValue) repository.Add(company);
        await repository.SaveAsync(ct);
        return CompanyResponse.From(company);
    }
    public async Task<CompanyResponse> SetStatusAsync(Guid id, CompanyStatusRequest request, CancellationToken ct)
    {
        if (!context.CanManageCompany(id)) throw new UnauthorizedAccessException("Company management access denied.");
        var company = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found.");
        if (request.RowVersion is null || !company.RowVersion.SequenceEqual(request.RowVersion)) throw new StaleRecordException();
        company.IsActive = request.IsActive;
        await repository.SaveAsync(ct);
        return CompanyResponse.From(company);
    }
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        if (!context.CanManageCompany(id)) throw new UnauthorizedAccessException("Company management access denied.");
        var company = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found.");
        if (await repository.IsReferencedAsync(id, ct)) throw new InvalidOperationException("Referenced companies cannot be deleted; deactivate the company instead.");
        repository.Remove(company); await repository.SaveAsync(ct);
    }
}
