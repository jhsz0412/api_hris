namespace Identity.Application.Interfaces;

public interface ITransactionalEmail
{
    bool DeliveryEnabled { get; }
    Task SendAsync(string recipient, string subject, string message, CancellationToken ct);
}
