using System.Security.Claims;
using Identity.Application.DTOs;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/mfa"), EnableRateLimiting("mfa")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MfaController(MfaService mfa, AccountService accounts) : ControllerBase
{
    [AllowAnonymous, HttpPost("verify")]
    [ProducesResponseType<LoginResponse>(200), ProducesResponseType(401)]
    public async Task<IActionResult> Verify(VerifyMfaRequest request, CancellationToken ct)
    {
        var verified = await mfa.VerifyAsync(request.ChallengeToken, request.Code, ct);
        var login = verified is { } proof
            ? await accounts.AfterMfaAsync(proof.UserId, proof.Method, proof.SecurityStamp, ct)
            : null;
        return LoginResults.Complete(HttpContext, login);
    }

    [AllowAnonymous, HttpPost("enroll/start")]
    [ProducesResponseType<MfaEnrollment>(200), ProducesResponseType(401)]
    public async Task<IActionResult> Start(StartMfaEnrollmentRequest request, CancellationToken ct)
    {
        var result = await mfa.StartAsync(request.ChallengeToken, Session(), ct);
        return result is null ? Unauthorized() : Ok(result);
    }

    [AllowAnonymous, HttpPost("enroll/confirm")]
    [ProducesResponseType<MfaRecoveryCodes>(200), ProducesResponseType(401)]
    public async Task<IActionResult> Confirm(ConfirmMfaEnrollmentRequest request, CancellationToken ct)
    {
        var result = await mfa.ConfirmAsync(request.ChallengeToken, Session(), request.Code, ct);
        return result is null ? Unauthorized() : Ok(result);
    }

    [Authorize, HttpPost("recovery-codes/regenerate")]
    [ProducesResponseType<MfaRecoveryCodes>(200), ProducesResponseType(403)]
    public async Task<IActionResult> Regenerate(CancellationToken ct)
    {
        var result = await mfa.RegenerateAsync(Session(), ct);
        return result is null ? Forbid() : Ok(result);
    }

    [Authorize, HttpPost("remove"), ProducesResponseType(204), ProducesResponseType(403)]
    public async Task<IActionResult> Remove(CancellationToken ct) =>
        await mfa.RemoveAsync(Session(), ct) ? NoContent() : Forbid();

    [Authorize(Policy = "permission:identity.mfa.manage")]
    [Authorize(Policy = "permission:identity.grants.manage")]
    [HttpPost("admin/{userId:guid}/reset"), ProducesResponseType(204), ProducesResponseType(403)]
    public async Task<IActionResult> AdminReset(Guid userId, CancellationToken ct) =>
        await mfa.AdminResetAsync(Session(), userId, ct) ? NoContent() : Forbid();

    private MfaSession? Session()
    {
        if (User.Identity?.IsAuthenticated != true || !User.HasClaim("principal_type", "human") ||
            User.HasClaim("mustChange", "true") || !Guid.TryParse(User.FindFirstValue("sub"), out var userId) ||
            !Guid.TryParse(User.FindFirstValue("sid"), out var sessionId) ||
            !long.TryParse(User.FindFirstValue("auth_time"), out var authTime)) return null;
        return new(userId, sessionId, authTime, User.HasClaim("amr", "mfa"));
    }
}
