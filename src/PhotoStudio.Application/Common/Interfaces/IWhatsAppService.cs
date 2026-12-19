namespace PhotoStudio.Application.Common.Interfaces;

public interface IWhatsAppService
{
    /// <summary>Studio / admin WhatsApp number (country code + number, digits only).</summary>
    string AdminNumber { get; }

    /// <summary>Sends a message through the WhatsApp Cloud API. Returns false when not configured or failed.</summary>
    Task<bool> SendMessageAsync(string mobileNumber, string message, CancellationToken cancellationToken = default);

    /// <summary>True when the Cloud API is configured, so messages are sent by the server.</summary>
    bool IsAutomatic { get; }

    /// <summary>Sends an approved Meta template (the only kind allowed for messages the customer did not ask for).</summary>
    Task<bool> SendTemplateAsync(string mobileNumber, string template, IReadOnlyList<string> parameters, CancellationToken cancellationToken = default);

    /// <summary>Builds a click-to-chat link (https://wa.me/...) with a pre-filled message.</summary>
    string BuildChatLink(string mobileNumber, string message);
}
