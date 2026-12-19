using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>A booking / enquiry raised by a registered customer.</summary>
public class Inquiry : BaseEntity
{
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;

    public int? StudioServiceId { get; set; }
    public StudioService? StudioService { get; set; }

    public DateTime? EventDate { get; set; }
    public string? EventLocation { get; set; }
    public decimal? Budget { get; set; }
    public string Message { get; set; } = string.Empty;

    public InquiryStatus Status { get; set; } = InquiryStatus.New;
    public string? AdminNote { get; set; }
    public bool WhatsAppSent { get; set; }
}
