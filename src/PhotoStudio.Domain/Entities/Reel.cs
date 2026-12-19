using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>A short vertical video (Instagram-style reel) uploaded by the admin.</summary>
public class Reel : BaseEntity
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string VideoUrl { get; set; } = string.Empty;

    /// <summary>Optional cover image; without it the first video frame is shown.</summary>
    public string? ThumbnailUrl { get; set; }

    /// <summary>Featured reels are shown on the home page.</summary>
    public bool IsFeatured { get; set; }

    /// <summary>Hidden reels stay in the admin panel but are not shown on the website.</summary>
    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }
}
