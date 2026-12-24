namespace Identity.Domain.Entities;

public sealed class ExternalIdentityProvider
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public required string ProviderKey { get; init; }
    public required string Authority { get; init; }
    public required string ClientId { get; init; }
    public required string SecretReference { get; init; }
    public bool IsEnabled { get; init; }
    public DateTime CreatedAtUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
}
