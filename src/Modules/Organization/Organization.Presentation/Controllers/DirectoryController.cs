using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization")]
public sealed class DirectoryController(IOrganizationRepository directory) : ControllerBase
{
    [HttpGet("departments"), Authorize(Policy = "permission:departments.read")]
    public Task<List<DirectoryItem>> Departments(CancellationToken ct) => directory.DepartmentsAsync(ct);

    [HttpPost("departments"), Authorize(Policy = "permission:departments.manage")]
    public Task<DirectoryItem> CreateDepartment(DirectoryRequest request, CancellationToken ct) =>
        directory.SaveDepartmentAsync(null, request, ct);

    [HttpPut("departments/{id:guid}"), Authorize(Policy = "permission:departments.manage")]
    public Task<DirectoryItem> UpdateDepartment(Guid id, DirectoryRequest request, CancellationToken ct) =>
        directory.SaveDepartmentAsync(id, request, ct);

    [HttpGet("positions"), Authorize(Policy = "permission:positions.read")]
    public Task<List<DirectoryItem>> Positions(CancellationToken ct) => directory.PositionsAsync(ct);

    [HttpPost("positions"), Authorize(Policy = "permission:positions.manage")]
    public Task<DirectoryItem> CreatePosition(DirectoryRequest request, CancellationToken ct) =>
        directory.SavePositionAsync(null, request, ct);

    [HttpPut("positions/{id:guid}"), Authorize(Policy = "permission:positions.manage")]
    public Task<DirectoryItem> UpdatePosition(Guid id, DirectoryRequest request, CancellationToken ct) =>
        directory.SavePositionAsync(id, request, ct);

    [HttpGet("employment-types"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> EmploymentTypes(CancellationToken ct) => directory.EmploymentTypesAsync(ct);

    [HttpGet("employment-statuses"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> EmploymentStatuses(CancellationToken ct) => directory.EmploymentStatusesAsync(ct);

    [HttpGet("work-locations"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> WorkLocations(CancellationToken ct) => directory.WorkLocationsAsync(ct);

    [HttpGet("separation-reasons"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> SeparationReasons(CancellationToken ct) => directory.SeparationReasonsAsync(ct);
}
