using System.Net;
using System.Net.Mail;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Security;

internal sealed class SmtpAccountActionEmail(IOptions<RecoveryOptions> options) : IAccountActionEmail
{
    private RecoveryOptions Settings => options.Value;
    public bool DeliveryEnabled => Settings.Enabled;

    public async Task SendAsync(string recipient, AccountActionPurpose purpose, string secret, CancellationToken ct)
    {
        if (!DeliveryEnabled) throw new InvalidOperationException("Account email delivery is disabled.");
        if (!MailAddress.TryCreate(recipient, out var address) || address.Address != recipient)
            throw new ArgumentException("Invalid recipient.");

        var (subject, path, minutes) = purpose switch
        {
            AccountActionPurpose.ResetPassword => ("Reset your HRIS password", "reset-password", Settings.PasswordResetMinutes),
            AccountActionPurpose.VerifyEmail => ("Verify your HRIS email", "verify-email", Settings.VerificationMinutes),
            AccountActionPurpose.AcceptInvitation => ("Accept your HRIS invitation", "accept-invitation", Settings.InvitationMinutes),
            _ => throw new ArgumentOutOfRangeException(nameof(purpose))
        };
        var link = new Uri(new Uri(Settings.FrontendOrigin), $"/{path}#token={Uri.EscapeDataString(secret)}");
        using var message = new MailMessage(new MailAddress(Settings.From), address)
        {
            Subject = subject,
            Body = $"{subject} using this one-time link within {minutes} minutes:\n\n{link.AbsoluteUri}\n\n" +
                "If you did not expect this message, ignore it. Never share this link."
        };
        using var smtp = new SmtpClient(Settings.SmtpHost, Settings.SmtpPort)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(Settings.SmtpUsername, Settings.SmtpPassword)
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await smtp.SendMailAsync(message, timeout.Token);
    }
}
