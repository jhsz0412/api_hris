using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs;
using Organization.Application.Interfaces;

namespace Organization.Presentation.Controllers;

[ApiController, Route("api/organization")]
public sealed class DirectoryController(IOrganizationRepository directory) : ControllerBase
{
    [HttpGet("work-locations"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> WorkLocations(CancellationToken ct) => directory.WorkLocationsAsync(ct);

    [HttpGet("separation-reasons"), Authorize(Policy = "permission:employees.read")]
    public Task<List<DirectoryItem>> SeparationReasons(CancellationToken ct) => directory.SeparationReasonsAsync(ct);
}
