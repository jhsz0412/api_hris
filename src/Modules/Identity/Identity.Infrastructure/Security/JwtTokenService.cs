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
    public LoginResponse Issue(User user, EmployeeAccess? employee)
    {
        var profile = Profile.From(user, employee?.DepartmentId);
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(settings.Minutes);
        Claim[] claims = [
            new("sub", user.Id.ToString()), new("jti", Guid.NewGuid().ToString()),
            new("sstamp", user.AccessVersion(employee?.AccessStamp)), new("name", user.Username)
        ];
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now, expires,
            new SigningCredentials(settings.Key, SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), expires, profile);
    }
}
