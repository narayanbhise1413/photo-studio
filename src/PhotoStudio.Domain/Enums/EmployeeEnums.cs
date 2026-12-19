namespace PhotoStudio.Domain.Enums;

/// <summary>Approval state of a daily check-in.</summary>
public enum AttendanceStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum LeaveStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3
}

/// <summary>Salary account entry types. Salary, ShootFee, Bonus and Overtime are earnings; the rest reduce the balance due.</summary>
public enum TransactionType
{
    Salary = 0,
    ShootFee = 1,
    Bonus = 2,
    Overtime = 3,
    Payment = 10,
    Advance = 11,
    Deduction = 12
}

public enum PaymentMode
{
    Cash = 0,
    UPI = 1,
    BankTransfer = 2,
    Cheque = 3,

    /// <summary>Paid by the customer through the payment gateway – never chosen by hand.</summary>
    Online = 4
}

public enum LeaveType
{
    Casual = 0,
    Sick = 1,
    Paid = 2,
    Unpaid = 3
}
