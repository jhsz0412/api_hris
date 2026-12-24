using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/sso"), EnableRateLimiting("sso")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SsoController(SsoService sso, CurrentAccess access) : ControllerBase
{
    [AllowAnonymous, HttpPost("{provider}/start")]
    public Task<IActionResult> Start(string provider, CancellationToken ct) => Begin(provider, null, ct);

    [AllowAnonymous, HttpPost("complete")]
    public async Task<IActionResult> Complete(CancellationToken ct) =>
        LoginResults.Complete(HttpContext, await sso.CompleteAsync(ct));

    [Authorize(Policy = "recent"), HttpPost("{provider}/link/start")]
    public Task<IActionResult> StartLink(string provider, CancellationToken ct) => Begin(provider, Session(), ct);

    [Authorize(Policy = "recent"), HttpPost("link/complete")]
    public async Task<IActionResult> CompleteLink(CancellationToken ct) =>
        await sso.CompleteLinkAsync(Session(), ct) ? NoContent() : Forbid();

    [Authorize(Policy = "recent"), Authorize(Policy = "permission:identity.users.manage")]
    [Authorize(Policy = "permission:identity.grants.manage"), HttpPost("{provider}/provision/{userId:guid}")]
    public async Task<IActionResult> Provision(string provider, Guid userId, ProvisionExternalLoginRequest request, CancellationToken ct) =>
        await sso.ProvisionAsync(Session(), userId, provider, request, ct) ? NoContent() : Forbid();

    private SsoSession Session() => new(access.Id, access.SessionId!.Value,
        new DateTimeOffset(access.AuthenticatedAtUtc, TimeSpan.Zero).ToUnixTimeSeconds());

    private async Task<IActionResult> Begin(string provider, SsoSession? session, CancellationToken ct) =>
        await sso.BeginAsync(provider, session, ct) is string url ? Ok(new { url }) : NotFound();
}
