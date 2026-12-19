using PhotoStudio.Domain.Common;

namespace PhotoStudio.Domain.Entities;

/// <summary>A payment gateway order started by a customer.</summary>
public class OnlinePayment : BaseEntity
{
    public int CustomerBillId { get; set; }
    public CustomerBill CustomerBill { get; set; } = null!;
    public string OrderId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IsPaid { get; set; }
}