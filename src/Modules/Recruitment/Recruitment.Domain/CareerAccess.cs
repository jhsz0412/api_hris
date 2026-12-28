namespace Recruitment.Domain;

public sealed record EmployeeApplicationDocument(Guid CompanyId, Guid ApplicationId, Guid EmployeeId,
    Guid DocumentId, Guid VersionId, DateTime LinkedAtUtc);

public sealed class CareerVerification(Guid companyId, Guid postingId, string email, string normalizedEmail,
    string tokenHash, DateTime issuedAtUtc, DateTime expiresAtUtc)
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; } = companyId;
    public Guid PostingId { get; private set; } = postingId;
    public string Email { get; private set; } = email;
    public string NormalizedEmail { get; private set; } = normalizedEmail;
    public string TokenHash { get; private set; } = tokenHash;
    public DateTime IssuedAtUtc { get; private set; } = issuedAtUtc;
    public DateTime ExpiresAtUtc { get; private set; } = expiresAtUtc;
    public Guid? SubmissionKey { get; private set; }

    public void Consume(Guid key, DateTime now)
    {
        if (ExpiresAtUtc <= now || key == Guid.Empty || SubmissionKey.HasValue && SubmissionKey != key)
            throw new UnauthorizedAccessException();
        SubmissionKey = key;
    }
}

public sealed class CareerAccessGrant(Guid companyId, Guid postingId, Guid submissionKey, Guid? applicationId,
    string reference, string verifiedEmail, string tokenHash, DateTime issuedAtUtc, DateTime expiresAtUtc)
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; } = companyId;
    public Guid PostingId { get; private set; } = postingId;
    public Guid SubmissionKey { get; private set; } = submissionKey;
    public Guid? ApplicationId { get; private set; } = applicationId;
    public string Reference { get; private set; } = reference;
    public string VerifiedEmail { get; private set; } = verifiedEmail.Trim();
    public string TokenHash { get; private set; } = tokenHash;
    public DateTime IssuedAtUtc { get; private set; } = issuedAtUtc;
    public DateTime ExpiresAtUtc { get; private set; } = expiresAtUtc;
    public DateTime? RevokedAtUtc { get; private set; }

    public bool IsValid(DateTime now) => RevokedAtUtc is null && ExpiresAtUtc > now;

    public void Rotate(string hash, DateTime now)
    {
        if (!IsValid(now)) throw new UnauthorizedAccessException();
        TokenHash = hash;
    }

    public void RenewForOffer(string hash, DateTime expiresAtUtc, DateTime now)
    {
        if (RevokedAtUtc.HasValue || hash is not { Length: 64 } ||
            !hash.All(char.IsAsciiHexDigit) || expiresAtUtc <= now)
            throw new UnauthorizedAccessException("A revoked or invalid applicant access grant cannot be renewed for an offer.");
        TokenHash = hash;
        ExpiresAtUtc = expiresAtUtc;
    }

    public void ExtendForPreEmployment(DateTime expiresAtUtc, DateTime now)
    {
        if (RevokedAtUtc.HasValue || ExpiresAtUtc <= now || expiresAtUtc <= now || !ApplicationId.HasValue)
            throw new UnauthorizedAccessException("The applicant access grant cannot be extended for pre-employment.");
        if (expiresAtUtc > ExpiresAtUtc) ExpiresAtUtc = expiresAtUtc;
    }

    public void Revoke(DateTime now) => RevokedAtUtc ??= now;
}
