using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>A WhatsApp message waiting to be sent (automatically, or by hand from the admin panel).</summary>
public class OutgoingMessage : BaseEntity
{
    /// <summary>Unique per event (e.g. "shoot:5:2026-12-20"), so the same reminder is never queued twice.</summary>
    public string Key { get; set; } = string.Empty;
    public MessageType Type { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>JSON array of the WhatsApp template parameters.</summary>
    public string Parameters { get; set; } = "[]";
    public MessageStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime? SentAt { get; set; }
}