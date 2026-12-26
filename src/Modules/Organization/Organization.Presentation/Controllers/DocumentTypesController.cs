using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/document-types")]
public sealed class DocumentTypesController(EmployeeDocumentTypeService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:employees.read")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<List<EmployeeDocumentTypeResponse>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:employees.read")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeDocumentTypeResponse> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public async Task<EmployeeDocumentTypeResponse> Create(EmployeeDocumentTypeRequest request, CancellationToken ct)
    {
        var created = await service.SaveAsync(null, request, ct);
        return created;
    }

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeDocumentTypeResponse> Update(Guid id, EmployeeDocumentTypeRequest request,
        CancellationToken ct) => service.SaveAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public Task<EmployeeDocumentTypeResponse> SetStatus(Guid id, EmployeeDocumentTypeStatusRequest request,
        CancellationToken ct) => service.SetStatusAsync(id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:employees.manage")]
    [Authorize(Policy = "permission:employees.private")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
