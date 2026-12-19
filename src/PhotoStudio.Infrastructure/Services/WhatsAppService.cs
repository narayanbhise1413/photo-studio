using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PhotoStudio.Application.Common.Interfaces;

namespace PhotoStudio.Infrastructure.Services;

public class WhatsAppSettings
{
    public const string SectionName = "WhatsApp";

    /// <summary>Studio number that receives inquiries (e.g. 919876543210).</summary>
    public string AdminNumber { get; set; } = "";
    public string DefaultCountryCode { get; set; } = "91";

    /// <summary>Set true + fill the Cloud API values to send messages automatically from the server.</summary>
    public bool CloudApiEnabled { get; set; }
    public string ApiVersion { get; set; } = "v21.0";
    public string PhoneNumberId { get; set; } = "";
    public string AccessToken { get; set; } = "";

    /// <summary>Message type → name of the template approved by Meta.</summary>
    public Dictionary<string, string> Templates { get; set; } = [];
    public string TemplateLanguage { get; set; } = "en";
}

/// <summary>
/// WhatsApp integration:
///  1. Click-to-chat links (https://wa.me/...) – always works, no account needed.
///  2. Meta WhatsApp Cloud API – optional automatic server-side messages.
/// </summary>
public class WhatsAppService(HttpClient http, IOptions<WhatsAppSettings> options, ILogger<WhatsAppService> logger) : IWhatsAppService
{
    private readonly WhatsAppSettings _settings = options.Value;

    public string AdminNumber => Normalize(_settings.AdminNumber);

    public string BuildChatLink(string mobileNumber, string message) =>
        $"https://wa.me/{Normalize(mobileNumber)}?text={Uri.EscapeDataString(message)}";

    public bool IsAutomatic => _settings.CloudApiEnabled && !string.IsNullOrWhiteSpace(_settings.AccessToken) && !string.IsNullOrWhiteSpace(_settings.PhoneNumberId);

    public Task<bool> SendMessageAsync(string mobileNumber, string message, CancellationToken cancellationToken = default)
    {
        var to = Normalize(mobileNumber);
        return PostAsync(to, new { messaging_product = "whatsapp", to, type = "text", text = new { preview_url = false, body = message } }, cancellationToken);
    }

    public Task<bool> SendTemplateAsync(string mobileNumber, string template, IReadOnlyList<string> parameters, CancellationToken cancellationToken = default)
    {
        if (!_settings.Templates.TryGetValue(template, out var name) || string.IsNullOrWhiteSpace(name))
        {
            logger.LogWarning("No WhatsApp template is configured for {Type} (WhatsApp:Templates).", template);
            return Task.FromResult(false);
        }

        var to = Normalize(mobileNumber);
        return PostAsync(to, new
        {
            messaging_product = "whatsapp",
            to,
            type = "template",
            template = new
            {
                name,
                language = new { code = _settings.TemplateLanguage },
                components = new[] { new { type = "body", parameters = parameters.Select(p => new { type = "text", text = string.IsNullOrWhiteSpace(p) ? "-" : p }) } }
            }
        }, cancellationToken);
    }

    private async Task<bool> PostAsync(string to, object payload, CancellationToken cancellationToken)
    {
        if (!IsAutomatic || string.IsNullOrEmpty(to))
        {
            logger.LogInformation("WhatsApp Cloud API disabled – message to {To} not sent automatically.", to);
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://graph.facebook.com/{_settings.ApiVersion}/{_settings.PhoneNumberId}/messages")
            {
                Content = JsonContent.Create(payload)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);

            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode) return true;

            logger.LogWarning("WhatsApp API returned {Status}: {Body}", response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "WhatsApp API call failed");
            return false;
        }
    }

    /// <summary>"+91 98765-43210" / "09876543210" / "9876543210" → "919876543210".</summary>
    private string Normalize(string number)
    {
        var digits = new string((number ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits.StartsWith('0')) digits = digits[1..];
        if (digits.Length == 10) digits = _settings.DefaultCountryCode + digits;
        return digits;
    }
}
