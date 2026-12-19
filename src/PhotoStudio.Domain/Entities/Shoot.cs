using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>A confirmed booking in the studio calendar.</summary>
public class Shoot : BaseEntity
{
    public string Title { get; set; } = string.Empty;

    /// <summary>Login of the customer; null for walk-in customers.</summary>
    public string? CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;

    public int? InquiryId { get; set; }
    public Inquiry? Inquiry { get; set; }

    public DateOnly Date { get; set; }
    public DateOnly EndDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public string? Location { get; set; }
    public string? Note { get; set; }

    public WorkStage Stage { get; set; }
    public DateOnly? DeliveredOn { get; set; }
    public bool IsCancelled { get; set; }

    public ICollection<ShootAssignment> Assignments { get; set; } = new List<ShootAssignment>();
}

/// <summary>An employee working on a shoot.</summary>
public class ShootAssignment : BaseEntity
{
    public int ShootId { get; set; }
    public Shoot Shoot { get; set; } = null!;
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public string Job { get; set; } = string.Empty;
    public decimal Fee { get; set; }

    /// <summary>The fee is already in the employee's salary account.</summary>
    public bool FeeAdded { get; set; }
}