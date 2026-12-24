using System.Security.Claims;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Identity.Presentation.Controllers;

[ApiController, Route("api/users"), EnableRateLimiting("recovery")]
public sealed class AccountActionsController(AccountActionService actions, IPasswordRecoveryQueue requests) : ControllerBase
{
    [AllowAnonymous, HttpPost("forgot-password")]
    [ProducesResponseType(202), ProducesResponseType(400), ProducesResponseType(503)]
    public IActionResult ForgotPassword(ForgotPasswordRequest request)
    {
        if (!requests.TryEnqueue(request.Email))
            return Problem(statusCode: 503, title: "Please try again later.");
        return Accepted(new { message = "If this address is eligible, you will receive a password reset link." });
    }

    [AllowAnonymous, HttpPost("reset-password")]
    [ProducesResponseType(204), ProducesResponseType(400)]
    public async Task<IActionResult> ResetPassword(SetPasswordFromLinkRequest request, CancellationToken ct) =>
        Completed(await actions.ResetPasswordAsync(request.Token, request.NewPassword, ct));

    [AllowAnonymous, HttpPost("verify-email")]
    [ProducesResponseType(204), ProducesResponseType(400)]
    public async Task<IActionResult> VerifyEmail(AccountLinkRequest request, CancellationToken ct) =>
        Completed(await actions.VerifyEmailAsync(request.Token, ct));

    [AllowAnonymous, HttpPost("accept-invitation")]
    [ProducesResponseType(204), ProducesResponseType(400)]
    public async Task<IActionResult> AcceptInvitation(SetPasswordFromLinkRequest request, CancellationToken ct) =>
        Completed(await actions.AcceptInvitationAsync(request.Token, request.NewPassword, ct));

    [Authorize, HttpPost("resend-verification")]
    [ProducesResponseType(204), ProducesResponseType(400), ProducesResponseType(401), ProducesResponseType(403)]
    public async Task<IActionResult> ResendVerification(CancellationToken ct)
    {
        if (!User.HasClaim("principal_type", "human") || !Guid.TryParse(User.FindFirstValue("sub"), out var id))
            return Forbid();
        return await actions.ResendVerificationAsync(id, ct)
            ? NoContent()
            : Problem(statusCode: 400, title: "Unable to send a verification link.");
    }

    private IActionResult Completed(bool success) => success
        ? NoContent()
        : Problem(statusCode: 400, title: "The link is invalid or has expired.");
}
