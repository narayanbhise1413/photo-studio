using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Interfaces;

namespace PhotoStudio.Infrastructure.Services;

public class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>SMTP server, e.g. smtp.gmail.com. Empty = emails are not sent (only logged).</summary>
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;

    /// <summary>SMTP login (for Gmail: your address + an App Password).</summary>
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";

    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "Abhi Kolekar Photography";
}

/// <summary>Sends email through any SMTP server (Gmail, Outlook, Zoho, your hosting provider...).</summary>
public class SmtpEmailService(IOptions<EmailSettings> options, ILogger<SmtpEmailService> logger) : IEmailService
{
    private readonly EmailSettings _settings = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_settings.Host);

    public async Task<bool> SendAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
        {
            logger.LogInformation("SMTP not configured – email \"{Subject}\" to {To} not sent.", subject, toEmail);
            return false;
        }

        try
        {
            var from = string.IsNullOrWhiteSpace(_settings.FromEmail) ? _settings.UserName : _settings.FromEmail;
            using var message = new MailMessage
            {
                From = new MailAddress(from, _settings.FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };
            message.To.Add(toEmail);

            using var client = new SmtpClient(_settings.Host, _settings.Port) { EnableSsl = _settings.EnableSsl };
            if (!string.IsNullOrWhiteSpace(_settings.UserName))
                client.Credentials = new NetworkCredential(_settings.UserName, _settings.Password);

            await client.SendMailAsync(message, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Sending email \"{Subject}\" to {To} failed", subject, toEmail);
            return false;
        }
    }
}
