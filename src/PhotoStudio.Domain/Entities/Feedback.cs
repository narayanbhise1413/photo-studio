using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>Customer review + star rating for the studio. Shown publicly once approved by admin.</summary>
public class Feedback : BaseEntity
{
    public string CustomerId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public bool IsApproved { get; set; }
    public string? AdminReply { get; set; }
}
