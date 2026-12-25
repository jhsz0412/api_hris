using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/departments")]
public sealed class DepartmentsController(DepartmentService departments) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:departments.read")]
    public Task<List<DepartmentResponse>> List(CancellationToken ct) => departments.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:departments.read")]
    public Task<DepartmentResponse> Get(Guid id, CancellationToken ct) => departments.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:departments.manage")]
    public Task<DepartmentResponse> Create(DepartmentRequest request, CancellationToken ct) =>
        departments.SaveAsync(null, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:departments.manage")]
    public Task<DepartmentResponse> Update(Guid id, DepartmentRequest request, CancellationToken ct) =>
        departments.SaveAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:departments.manage")]
    public Task<DepartmentResponse> Status(Guid id, DepartmentStatusRequest request, CancellationToken ct) =>
        departments.SetStatusAsync(id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:departments.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await departments.DeleteAsync(id, ct);
        return NoContent();
    }
}
