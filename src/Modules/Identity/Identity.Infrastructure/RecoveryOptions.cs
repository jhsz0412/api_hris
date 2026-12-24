using System.Net.Mail;

namespace Identity.Infrastructure;

internal sealed class RecoveryOptions
{
    public bool Enabled { get; set; }
    public string FrontendOrigin { get; set; } = "";
    public string From { get; set; } = "";
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public string SmtpUsername { get; set; } = "";
    public string SmtpPassword { get; set; } = "";
    public int PasswordResetMinutes { get; set; } = 15;
    public int VerificationMinutes { get; set; } = 1440;
    public int InvitationMinutes { get; set; } = 1440;

    public bool IsValid() => !Enabled ||
        (Uri.TryCreate(FrontendOrigin, UriKind.Absolute, out var origin) &&
         origin.Scheme == Uri.UriSchemeHttps && origin.AbsolutePath == "/" &&
         origin.UserInfo.Length == 0 && origin.Fragment.Length == 0 && origin.Query.Length == 0 &&
         MailAddress.TryCreate(From, out var sender) && sender.Address == From &&
         Uri.CheckHostName(SmtpHost) != UriHostNameType.Unknown && SmtpPort is >= 1 and <= 65535 &&
         !string.IsNullOrWhiteSpace(SmtpUsername) && !string.IsNullOrWhiteSpace(SmtpPassword) &&
         PasswordResetMinutes is >= 1 and <= 60 && VerificationMinutes is >= 1 and <= 1440 &&
         InvitationMinutes is >= 1 and <= 10080);
}
