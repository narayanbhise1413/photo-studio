using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

public class Photo : BaseEntity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }
    public int DisplayOrder { get; set; }

    public int CategoryId { get; set; }
    public Category? Category { get; set; }
}
