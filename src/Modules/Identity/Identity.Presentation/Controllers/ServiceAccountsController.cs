using System.Security.Claims;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/service-accounts")]
[Authorize(Policy = "permission:identity.services.manage")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ServiceAccountsController(ServiceAccountService accounts) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue("sub")!);

    [AllowAnonymous, HttpPost("authenticate"), EnableRateLimiting("integration")]
    [ProducesResponseType<ServiceToken>(200), ProducesResponseType(401), ProducesResponseType(429)]
    public async Task<IActionResult> Authenticate(ServiceAuthenticationRequest request, CancellationToken ct)
    {
        var token = await accounts.AuthenticateAsync(request, ct);
        return token is null ? Problem(statusCode: 401, title: "Invalid service credentials.") : Ok(token);
    }

    [HttpGet]
    public Task<PageResult<ServiceAccountResponse>> List([FromQuery] PageQuery page, CancellationToken ct) =>
        accounts.ListAsync(page, ct);

    [HttpGet("{id:guid}")]
    public Task<ServiceAccountDetails> Get(Guid id, CancellationToken ct) => accounts.GetAsync(id, ct);

    [HttpPost]
    public Task<IssuedServiceCredential> Create(CreateServiceAccountRequest request, CancellationToken ct) =>
        accounts.CreateAsync(Actor, request, ct);

    [HttpPut("{id:guid}"), ProducesResponseType(204)]
    public async Task<IActionResult> Update(Guid id, UpdateServiceAccountRequest request, CancellationToken ct)
    {
        await accounts.UpdateAsync(id, Actor, request, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/status"), ProducesResponseType(204)]
    public async Task<IActionResult> Status(Guid id, ServiceAccountStatusRequest request, CancellationToken ct)
    {
        await accounts.SetStatusAsync(id, Actor, request, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/credentials/rotate")]
    public Task<IssuedServiceCredential> Rotate(Guid id, RotateServiceCredentialRequest request, CancellationToken ct) =>
        accounts.RotateAsync(id, Actor, request, ct);

    [HttpPost("{id:guid}/credentials/{credentialId:guid}/revoke"), ProducesResponseType(204)]
    public async Task<IActionResult> Revoke(Guid id, Guid credentialId, RevokeServiceCredentialRequest request, CancellationToken ct)
    {
        await accounts.RevokeAsync(id, credentialId, Actor, request, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/permissions"), Authorize(Policy = "permission:identity.grants.manage"), ProducesResponseType(204)]
    public async Task<IActionResult> Permissions(Guid id, ServicePermissionsRequest request, CancellationToken ct)
    {
        await accounts.SetPermissionsAsync(id, Actor, request, ct);
        return NoContent();
    }
}
