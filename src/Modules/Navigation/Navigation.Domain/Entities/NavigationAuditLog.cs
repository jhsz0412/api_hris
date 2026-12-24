namespace Navigation.Domain.Entities;

public sealed class NavigationAuditLog
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string EntityType { get; init; } = "";
    public Guid EntityId { get; init; }
    public string Action { get; init; } = "";
    public string? OldValues { get; init; }
    public string? NewValues { get; init; }
    public Guid? PerformedByUserId { get; init; }
    public DateTime PerformedAtUtc { get; init; }
    public string? CorrelationId { get; init; }
}
