using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/permissions")]
public sealed class PermissionsController(AdministrationService admin) : ControllerBase
{
    private CurrentAccess Actor => HttpContext.Items[CurrentAccess.HttpContextKey] as CurrentAccess
        ?? throw new UnauthorizedAccessException();

    [HttpGet, Authorize(Policy = "permission:identity.permissions.read")]
    public Task<PermissionResponse[]> List(CancellationToken ct) => admin.PermissionsAsync(Actor, ct);
}
