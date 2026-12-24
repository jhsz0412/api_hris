using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs;

public sealed record ForgotPasswordRequest([Required, EmailAddress, MaxLength(254)] string Email);

public sealed record AccountLinkRequest([Required, MaxLength(128)] string Token);

public sealed record SetPasswordFromLinkRequest(
    [Required, MaxLength(128)] string Token,
    [Required, MaxLength(128)] string NewPassword);
