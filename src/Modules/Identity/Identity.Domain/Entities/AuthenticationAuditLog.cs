namespace Identity.Domain.Entities;

public sealed class AuthenticationAuditLog
{
    public Guid? CompanyId { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
    public required string EventType { get; init; }
    public required string Outcome { get; init; }
    public Guid? ActorUserId { get; init; }
    public Guid? ActorServiceAccountId { get; init; }
    public Guid? TargetUserId { get; init; }
    public Guid? SessionId { get; init; }
    public string? CorrelationId { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
    public string? ReasonCode { get; init; }
    public string? Metadata { get; init; }
}
