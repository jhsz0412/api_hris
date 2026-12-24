using System.ComponentModel.DataAnnotations;

namespace Identity.Application.DTOs;

public sealed record ProvisionExternalLoginRequest(
    [Required, MaxLength(512)] string Issuer,
    [Required, MaxLength(255)] string Subject);

public sealed record SsoSession(Guid UserId, Guid SessionId, long AuthTime)
{
    public bool IsRecent(long now) =>
        UserId != Guid.Empty && SessionId != Guid.Empty && AuthTime >= now - 300 && AuthTime <= now;
}

public sealed record SsoProof(string ProviderKey, string Issuer, string Subject, SsoSession? LinkSession)
{
    public bool CanLink(SsoSession current, long now) =>
        LinkSession == current && current.IsRecent(now);
}
