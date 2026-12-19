using System.ComponentModel.DataAnnotations;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Api.Contracts;

// ───────────── Auth ─────────────

public record RegisterRequest(string FullName, string Email, string MobileNumber, string? City, string Password, string ConfirmPassword);

public record LoginRequest(string Email, string Password);

// ───────────── Multipart forms (endpoints that accept images) ─────────────

public class CategoryForm
{
    [Required, MaxLength(80)] public string Name { get; set; } = string.Empty;
    [MaxLength(500)] public string? Description { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public IFormFile? CoverImage { get; set; }
}

public class ServiceForm
{
    [Required, MaxLength(80)] public string Name { get; set; } = string.Empty;
    [MaxLength(400)] public string? ShortDescription { get; set; }

    /// <summary>Bootstrap icon class, e.g. "bi-camera". Defaults to "bi-camera".</summary>
    [MaxLength(60)] public string? Icon { get; set; }
    [Range(0, double.MaxValue)] public decimal StartingPrice { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public IFormFile? Image { get; set; }
}

public class PhotoUploadForm
{
    public int CategoryId { get; set; }
    [MaxLength(120)] public string? Title { get; set; }
    [MaxLength(1000)] public string? Description { get; set; }
    public bool IsFeatured { get; set; }

    /// <summary>1 – 30 images (JPG, PNG, WEBP, GIF; max 10 MB each).</summary>
    public List<IFormFile> Files { get; set; } = [];
}

public class PhotoUpdateForm
{
    public int CategoryId { get; set; }
    [Required, MaxLength(120)] public string Title { get; set; } = string.Empty;
    [MaxLength(1000)] public string? Description { get; set; }
    public bool IsFeatured { get; set; }
    public int DisplayOrder { get; set; }

    /// <summary>Optional replacement image.</summary>
    public IFormFile? NewImage { get; set; }
}

// ───────────── JSON bodies ─────────────

public record UpdateInquiryRequest(int? ServiceId, DateTime? EventDate, string? EventLocation, decimal? Budget, string Message, string MobileNumber);

public record UpdateInquiryStatusRequest(InquiryStatus Status, string? AdminNote, bool NotifyCustomer = false);

public record UpdateFeedbackRequest(int Rating, string Comment);

public record FeedbackApprovalRequest(bool Approved);

public record FeedbackReplyRequest(string? Reply);

public record DeletePhotosRequest([property: Required, MinLength(1)] List<int> Ids);

// ───────────── Responses ─────────────

public record CreatedResponse(int Id);

public record CountResponse(int Count);

public record FeaturedResponse(int Id, bool IsFeatured);

public record WhatsAppLinkResponse(string WhatsAppLink);
