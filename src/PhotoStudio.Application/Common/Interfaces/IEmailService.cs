namespace PhotoStudio.Application.Common.Interfaces;

public interface IEmailService
{
    /// <summary>True when an SMTP server is configured, so emails can actually be delivered.</summary>
    bool IsConfigured { get; }

    /// <summary>Sends an HTML email. Returns false when not configured or sending failed.</summary>
    Task<bool> SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default);
}
