namespace Identity.Domain.Entities;

public sealed class RevokedToken
{
    public Guid Id { get; init; }
    public DateTime ExpiresUtc { get; init; }
}
