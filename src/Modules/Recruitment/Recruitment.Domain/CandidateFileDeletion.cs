namespace Recruitment.Domain;

public sealed class CandidateFileDeletion
{
    private CandidateFileDeletion() { }

    public CandidateFileDeletion(Guid companyId, string storageKey, DateTime now)
    {
        if (companyId == Guid.Empty || string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Length > 300 || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A company, storage key, and UTC creation time are required.");
        CompanyId = companyId;
        StorageKey = storageKey;
        CreatedAtUtc = NextAttemptAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CompanyId { get; private set; }
    public string StorageKey { get; private set; } = "";
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Retry(DateTime now)
    {
        Attempts++;
        NextAttemptAtUtc = now.AddMinutes(Math.Min(360, 1 << Math.Min(Attempts, 8)));
    }
}
