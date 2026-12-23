using Identity.Application.DTOs;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/permissions")]
public sealed class PermissionsController(AdministrationService admin) : ControllerBase
{
    [HttpGet, Authorize(Policy = "permission:permissions.read")]
    public Task<IEnumerable<PermissionResponse>> List(CancellationToken ct) => admin.PermissionsAsync(ct);

    [HttpPost, Authorize(Policy = "permission:permissions.manage")]
    public Task<PermissionResponse> Create(NameRequest request, CancellationToken ct) =>
        admin.CreatePermissionAsync(request.Name, ct);
}
