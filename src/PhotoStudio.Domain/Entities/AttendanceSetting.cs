using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>Check-in rules (single row).</summary>
public class AttendanceSetting : BaseEntity
{
    public bool RequireSelfie { get; set; }
    public bool RequireLocation { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int RadiusMeters { get; set; } = 200;
}