using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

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
}
