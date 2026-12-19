using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>
/// One line of an employee's salary account. Earnings (salary, shoot fee, bonus…) increase what the studio owes;
/// payments, advances and deductions reduce it. Balance due = earnings − payments − deductions.
/// </summary>
public class EmployeeTransaction : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public DateOnly Date { get; set; }
    public TransactionType Type { get; set; }
    public decimal Amount { get; set; }

    /// <summary>How the money was paid (payments and advances only).</summary>
    public PaymentMode? Mode { get; set; }

    /// <summary>First day of the month a salary entry is for – prevents adding the same month's salary twice.</summary>
    public DateOnly? ForMonth { get; set; }

    public string? Note { get; set; }
}
