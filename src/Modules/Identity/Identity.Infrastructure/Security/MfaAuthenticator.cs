using System.Security.Cryptography;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;
using OtpNet;

namespace Identity.Infrastructure.Security;

public sealed class MfaAuthenticator(IDataProtectionProvider protection) : IMfaAuthenticator
{
    private IDataProtector Protector(Guid userId) =>
        protection.CreateProtector("HrisSys.Identity.Totp.v1", userId.ToString("N"));

    public (MfaEnrollment Enrollment, string ProtectedSecret) Create(Guid userId, string username)
    {
        var secret = Base32Encoding.ToString(RandomNumberGenerator.GetBytes(20));
        var uri = $"otpauth://totp/HrisSys:{Uri.EscapeDataString(username)}?secret={secret}&issuer=HrisSys&algorithm=SHA1&digits=6&period=30";
        return (new(secret, uri), Protector(userId).Protect(secret));
    }

    public long? Match(Guid userId, string protectedSecret, string code, DateTime now)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return null;
        try
        {
            var key = Base32Encoding.ToBytes(Protector(userId).Unprotect(protectedSecret));
            return new Totp(key).VerifyTotp(now, code, out var step, new VerificationWindow(1, 1)) ? step : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
