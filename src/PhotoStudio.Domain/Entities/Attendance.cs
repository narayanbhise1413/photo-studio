using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>One check-in / check-out per employee per day; the admin approves or rejects it.</summary>
public class Attendance : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    /// <summary>Studio-local (IST) calendar date.</summary>
    public DateOnly Date { get; set; }

    public DateTime CheckInAt { get; set; }
    public DateTime? CheckOutAt { get; set; }
    public string? Note { get; set; }
    public bool IsLate { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>Distance from the studio at check-in.</summary>
    public int? DistanceMeters { get; set; }

    /// <summary>Checked in away from the studio on a day with an assigned shoot.</summary>
    public bool AtShoot { get; set; }
    public string? SelfieKey { get; set; }

    public AttendanceStatus Status { get; set; } = AttendanceStatus.Pending;
    public string? AdminRemark { get; set; }
    public DateTime? ReviewedAt { get; set; }
}
