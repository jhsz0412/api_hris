namespace Identity.Domain.Entities;

public enum AuditRetentionUnit { Days = 1, Months = 2, Years = 3 }

public sealed class AuditRetentionPolicy
{
    public const int SingletonId = 1;

    public int Id { get; init; } = SingletonId;
    public bool IsEnabled { get; private set; } = true;
    public int RetentionValue { get; private set; } = 30;
    public AuditRetentionUnit RetentionUnit { get; private set; } = AuditRetentionUnit.Days;
    public DateTime? LastCleanedAtUtc { get; private set; }
    public int? LastDeletedCount { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public DateTime Cutoff(DateTime nowUtc) => Cutoff(nowUtc, RetentionValue, RetentionUnit);

    public static DateTime Cutoff(DateTime nowUtc, int value, AuditRetentionUnit unit) => unit switch
    {
        AuditRetentionUnit.Days => nowUtc.AddDays(-value),
        AuditRetentionUnit.Months => nowUtc.AddMonths(-value),
        AuditRetentionUnit.Years => nowUtc.AddYears(-value),
        _ => throw new ArgumentException("Unknown retention unit.")
    };

    public void Update(bool isEnabled, int value, AuditRetentionUnit unit, Guid? actorUserId, DateTime nowUtc)
    {
        IsEnabled = isEnabled;
        RetentionValue = value;
        RetentionUnit = unit;
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = actorUserId;
    }

    public void RecordCleanup(DateTime nowUtc, int deletedCount)
    {
        LastCleanedAtUtc = nowUtc;
        LastDeletedCount = deletedCount;
    }
}
