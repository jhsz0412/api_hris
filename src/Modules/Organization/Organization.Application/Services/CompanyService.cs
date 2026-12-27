using Organization.Application.DTOs;
using Organization.Application.Interfaces;
using Organization.Domain.Entities;

namespace Organization.Application.Services;

public sealed class CompanyService(ICompanyRepository repository, ICompanyContext context, IFileStorage storage)
{
    public const int MaxLogoSizeBytes = 2 * 1024 * 1024;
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
        var logoKey = company.LogoUrl;
        repository.Remove(company); await repository.SaveAsync(ct);
        if (logoKey is not null) await storage.DeleteAsync(logoKey, ct);
    }

    public async Task UploadLogoAsync(Guid id, string? fileName, byte[] content, CancellationToken ct)
    {
        if (!context.CanManageCompany(id)) throw new UnauthorizedAccessException("Company management access denied.");
        if (content.Length is 0 or > MaxLogoSizeBytes) throw new ArgumentException("Company logos must be between 1 byte and 2 MB.");
        var extension = GetLogoExtension(content, fileName);
        var company = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found.");
        var previousKey = company.LogoUrl;
        var storageKey = $"companies/{id:N}/logos/{Guid.NewGuid():N}{extension}";
        await storage.SaveAsync(storageKey, new MemoryStream(content, writable: false), ct);
        try
        {
            company.LogoUrl = storageKey;
            await repository.SaveAsync(ct);
        }
        catch
        {
            await storage.DeleteAsync(storageKey, CancellationToken.None);
            throw;
        }
        if (previousKey is not null) await storage.DeleteAsync(previousKey, ct);
    }

    public async Task<(Stream Content, string ContentType)?> OpenLogoAsync(Guid id, CancellationToken ct)
    {
        if (!context.CanReadCompany(id)) throw new UnauthorizedAccessException("Company access denied.");
        var company = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found.");
        if (company.LogoUrl is null) return null;
        var content = await storage.OpenReadAsync(company.LogoUrl, ct);
        return content is null ? null : (content, company.LogoUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
    }

    public async Task RemoveLogoAsync(Guid id, CancellationToken ct)
    {
        if (!context.CanManageCompany(id)) throw new UnauthorizedAccessException("Company management access denied.");
        var company = await repository.FindAsync(id, ct) ?? throw new KeyNotFoundException("Company not found.");
        var previousKey = company.LogoUrl;
        if (previousKey is null) return;
        company.LogoUrl = null;
        await repository.SaveAsync(ct);
        await storage.DeleteAsync(previousKey, ct);
    }

    private static string GetLogoExtension(byte[] content, string? fileName)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        var png = content.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var jpeg = content.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF });
        if (png && extension == ".png") return ".png";
        if (jpeg && extension is ".jpg" or ".jpeg") return ".jpg";
        throw new ArgumentException("Upload a valid PNG or JPEG company logo.");
    }
}
