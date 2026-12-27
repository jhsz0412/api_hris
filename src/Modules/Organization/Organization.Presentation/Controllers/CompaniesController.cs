using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;
using Organization.Presentation.Models;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/companies")]
public sealed class CompaniesController(CompanyService companies) : ControllerBase
{
    [HttpGet("available"), Authorize]
    public Task<List<CompanyResponse>> Available(CancellationToken ct) => companies.AvailableAsync(ct);
    [HttpGet, Authorize(Policy = "permission:companies.read")]
    public Task<List<CompanyResponse>> List(CancellationToken ct) => companies.ListAsync(ct);
    [HttpGet("{id:guid}"), Authorize(Policy = "permission:companies.read")]
    public Task<CompanyResponse> Get(Guid id, CancellationToken ct) => companies.GetAsync(id, ct);
    [HttpPost, Authorize(Policy = "permission:companies.manage")]
    public Task<CompanyResponse> Create(CompanyRequest request, CancellationToken ct) => companies.SaveAsync(null, request, ct);
    [HttpPut("{id:guid}"), Authorize(Policy = "permission:companies.manage")]
    public Task<CompanyResponse> Update(Guid id, CompanyRequest request, CancellationToken ct) => companies.SaveAsync(id, request, ct);
    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:companies.manage")]
    public Task<CompanyResponse> Status(Guid id, CompanyStatusRequest request, CancellationToken ct) => companies.SetStatusAsync(id, request, ct);
    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:companies.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) { await companies.DeleteAsync(id, ct); return NoContent(); }

    [HttpPut("{id:guid}/logo"), Authorize(Policy = "permission:companies.manage"), RequestSizeLimit(CompanyService.MaxLogoSizeBytes + 64 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadLogo(Guid id, [FromForm] CompanyLogoUploadForm form, CancellationToken ct)
    {
        if (form.File is null) throw new ArgumentException("Choose a PNG or JPEG logo.");
        if (form.File.Length > CompanyService.MaxLogoSizeBytes) throw new ArgumentException("Company logos must be 2 MB or smaller.");
        await using var stream = new MemoryStream();
        await form.File.CopyToAsync(stream, ct);
        await companies.UploadLogoAsync(id, form.File.FileName, stream.ToArray(), ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/logo"), Authorize]
    public async Task<IActionResult> Logo(Guid id, CancellationToken ct)
    {
        var logo = await companies.OpenLogoAsync(id, ct);
        if (logo is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(logo.Value.Content, logo.Value.ContentType);
    }

    [HttpDelete("{id:guid}/logo"), Authorize(Policy = "permission:companies.manage")]
    public async Task<IActionResult> RemoveLogo(Guid id, CancellationToken ct)
    {
        await companies.RemoveLogoAsync(id, ct);
        return NoContent();
    }
}
