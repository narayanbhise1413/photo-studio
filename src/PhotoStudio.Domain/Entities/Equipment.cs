using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

public class Equipment : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? SerialNumber { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<EquipmentLoan> Loans { get; set; } = new List<EquipmentLoan>();
}

/// <summary>Who took an item, and when it came back.</summary>
public class EquipmentLoan : BaseEntity
{
    public int EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public DateTime IssuedAt { get; set; }
    public DateOnly? DueOn { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public string? Note { get; set; }
}