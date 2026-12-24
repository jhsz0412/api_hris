namespace Identity.Application.DTOs;

public sealed record VerifyMfaRequest(string? ChallengeToken, string? Code);
public sealed record StartMfaEnrollmentRequest(string? ChallengeToken = null);
public sealed record ConfirmMfaEnrollmentRequest(string? Code, string? ChallengeToken = null);
public sealed record MfaEnrollment(string Secret, string AuthenticatorUri);
public sealed record MfaRecoveryCodes(string[] RecoveryCodes);

public sealed record MfaSession(Guid UserId, Guid SessionId, long AuthTime, bool MfaSatisfied);
