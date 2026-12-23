using Identity.Application.DTOs;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/roles")]
public sealed class RolesController(AdministrationService admin) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:roles.read")]
    public Task<IEnumerable<RoleResponse>> List(CancellationToken ct) => admin.RolesAsync(ct);

    [HttpPost, Authorize(Policy = "permission:roles.manage")]
    public Task<RoleResponse> Create(NameRequest request, CancellationToken ct) => admin.CreateRoleAsync(request.Name, ct);

    [HttpPut("{id:guid}/permissions"), Authorize(Policy = "permission:roles.manage"), ProducesResponseType(204)]
    public async Task<IActionResult> Permissions(Guid id, AssignmentRequest request, CancellationToken ct)
    {
        await admin.SetPermissionsAsync(id, request.Ids, ct);
        return NoContent();
    }
}
