using PhotoStudio.Domain.Common;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Domain.Entities;

/// <summary>The agreed price of one customer booking. Remaining = total − discount − payments.</summary>
public class CustomerBill : BaseEntity
{
    /// <summary>Login of the customer; null for walk-in customers without an account.</summary>
    public string? CustomerId { get; set; }

    public int? InquiryId { get; set; }
    public Inquiry? Inquiry { get; set; }

    public string CustomerName { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateOnly? EventDate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal Discount { get; set; }
    public string? Note { get; set; }

    public ICollection<CustomerPayment> Payments { get; set; } = new List<CustomerPayment>();
}

/// <summary>One amount received from a customer against a bill.</summary>
public class CustomerPayment : BaseEntity
{
    public int CustomerBillId { get; set; }
    public CustomerBill CustomerBill { get; set; } = null!;

    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public PaymentMode Mode { get; set; }

    /// <summary>Payment gateway id of an online payment (unique, so it is never recorded twice).</summary>
    public string? GatewayPaymentId { get; set; }
    public string? Note { get; set; }
}
