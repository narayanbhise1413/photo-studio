using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>A photography package offered by the studio (Wedding, Pre-Wedding, Maternity...).</summary>
public class StudioService : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? ShortDescription { get; set; }
    public string? Icon { get; set; }
    public string? ImageUrl { get; set; }
    public decimal StartingPrice { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Inquiry> Inquiries { get; set; } = new List<Inquiry>();
}
