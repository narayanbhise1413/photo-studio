using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>Studio staff member. Logs in with the linked Identity account (role "Employee").</summary>
public class Employee : BaseEntity
{
    public string UserId { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;
    public string? Designation { get; set; }

    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }

    public DateOnly JoiningDate { get; set; }

    /// <summary>Check-ins after ShiftStart (plus a grace period) are marked late.</summary>
    public TimeOnly ShiftStart { get; set; } = new(10, 0);
    public TimeOnly ShiftEnd { get; set; } = new(19, 0);

    public bool IsActive { get; set; } = true;

    /// <summary>Fixed monthly salary; 0 for staff paid only per shoot.</summary>
    public decimal MonthlySalary { get; set; }

    public ICollection<Attendance> Attendances { get; set; } = new List<Attendance>();
    public ICollection<EmployeeTransaction> Transactions { get; set; } = new List<EmployeeTransaction>();
    public ICollection<LeaveRequest> LeaveRequests { get; set; } = new List<LeaveRequest>();
}
