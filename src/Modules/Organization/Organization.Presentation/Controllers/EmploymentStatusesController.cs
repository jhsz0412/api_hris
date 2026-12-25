using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/employment-statuses")]
public sealed class EmploymentStatusesController(EmploymentStatusService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:employment.read")]
    public Task<List<EmploymentStatusResponse>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:employment.read")]
    public Task<EmploymentStatusResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:employment.manage")]
    public Task<EmploymentStatusResponse> Create(EmploymentStatusRequest request, CancellationToken ct) =>
        service.SaveAsync(null, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:employment.manage")]
    public Task<EmploymentStatusResponse> Update(Guid id, EmploymentStatusRequest request, CancellationToken ct) =>
        service.SaveAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:employment.manage")]
    public Task<EmploymentStatusResponse> Status(Guid id, EmploymentStatusStateRequest request, CancellationToken ct) =>
        service.SetStatusAsync(id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:employment.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
