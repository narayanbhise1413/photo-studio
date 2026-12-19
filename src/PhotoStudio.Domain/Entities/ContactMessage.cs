using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>Quick message from the public contact form (no login needed).</summary>
public class ContactMessage : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
}
