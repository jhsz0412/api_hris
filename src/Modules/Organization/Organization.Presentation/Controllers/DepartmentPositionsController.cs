using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Services;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization/department-positions")]
public sealed class DepartmentPositionsController(DepartmentPositionService assignments) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:positions.read")]
    public Task<List<DepartmentPositionResponse>> List(
        [FromQuery] Guid? departmentId, [FromQuery] Guid? positionId, CancellationToken ct) =>
        assignments.ListAsync(departmentId, positionId, ct);

    [HttpGet("{id:guid}"), Authorize(Policy = "permission:positions.read")]
    public Task<DepartmentPositionResponse> Get(Guid id, CancellationToken ct) =>
        assignments.GetAsync(id, ct);

    [HttpPost, Authorize(Policy = "permission:positions.manage")]
    public Task<DepartmentPositionResponse> Create(DepartmentPositionRequest request, CancellationToken ct) =>
        assignments.SaveAsync(null, request, ct);

    [HttpPut("{id:guid}"), Authorize(Policy = "permission:positions.manage")]
    public Task<DepartmentPositionResponse> Update(Guid id, DepartmentPositionRequest request, CancellationToken ct) =>
        assignments.SaveAsync(id, request, ct);

    [HttpPut("{id:guid}/status"), Authorize(Policy = "permission:positions.manage")]
    public Task<DepartmentPositionResponse> Status(Guid id, DepartmentPositionStatusRequest request, CancellationToken ct) =>
        assignments.SetStatusAsync(id, request, ct);

    [HttpDelete("{id:guid}"), Authorize(Policy = "permission:positions.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await assignments.DeleteAsync(id, ct);
        return NoContent();
    }
}
