using Identity.Application.DTOs;

namespace Identity.Application.Interfaces;

public interface IMfaAuthenticator
{
    (MfaEnrollment Enrollment, string ProtectedSecret) Create(Guid userId, string username);
    long? Match(Guid userId, string protectedSecret, string code, DateTime now);
}
