using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.IdentityModel.Tokens;

namespace Identity.Infrastructure.Security;

public sealed record JwtSettings(string Issuer, string Audience, SymmetricSecurityKey Key, int Minutes);

public sealed class JwtTokenService(JwtSettings settings) : ITokenService
{
    public ServiceToken Issue(UserSession session) => Create(session.UserId, "human", session.AbsoluteExpiresAtUtc,
        [new("sid", session.Id.ToString()), new("amr", session.MfaSatisfiedAtUtc.HasValue ? "mfa" :
            session.AuthenticationMethod == "password" ? "pwd" : "oidc"),
         new("auth_time", new DateTimeOffset(DateTime.SpecifyKind(session.AuthenticatedAtUtc, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString(),
            ClaimValueTypes.Integer64)]);

    public ServiceToken IssueService(Guid accountId, Guid credentialId, DateTime expiresUtc) =>
        Create(accountId, "service", expiresUtc, [new("credential_id", credentialId.ToString())]);

    private ServiceToken Create(Guid id, string type, DateTime limit, Claim[] assurance)
    {
        var now = DateTime.UtcNow;
        var expires = new[] { now.AddMinutes(settings.Minutes), DateTime.SpecifyKind(limit, DateTimeKind.Utc) }.Min();
        Claim[] claims = [new("sub", id.ToString()), new("principal_type", type),
            new("jti", Guid.NewGuid().ToString()), new("iat", EpochTime.GetIntDate(now).ToString(), ClaimValueTypes.Integer64),
            .. assurance];
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now, expires,
            new SigningCredentials(settings.Key, SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public string GenerateSecret() => Base64UrlEncoder.Encode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    public string Digest(string secret) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(secret)));
}
