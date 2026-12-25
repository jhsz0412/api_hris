using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization")]
public sealed class DirectoryController(IOrganizationRepository directory) : ControllerBase
{
    [HttpGet("employment-types"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> EmploymentTypes(CancellationToken ct) => directory.EmploymentTypesAsync(ct);

    [HttpGet("employment-statuses"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> EmploymentStatuses(CancellationToken ct) => directory.EmploymentStatusesAsync(ct);

    [HttpGet("work-locations"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> WorkLocations(CancellationToken ct) => directory.WorkLocationsAsync(ct);

    [HttpGet("separation-reasons"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> SeparationReasons(CancellationToken ct) => directory.SeparationReasonsAsync(ct);
}
