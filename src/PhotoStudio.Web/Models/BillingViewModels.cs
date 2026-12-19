using System.ComponentModel.DataAnnotations;
using PhotoStudio.Application.Features.Billing;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Web.Models;

public class BillFormViewModel
{
    public int? Id { get; set; }
    public int? InquiryId { get; set; }

    [Display(Name = "Registered customer (optional)")]
    public string? CustomerId { get; set; }

    [Required, StringLength(100), Display(Name = "Customer Name")]
    public string CustomerName { get; set; } = "";

    [Required, Display(Name = "Mobile Number"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    [Required, StringLength(120), Display(Name = "Work / Event")]
    public string Title { get; set; } = "";

    [Display(Name = "Event Date")]
    public DateOnly? EventDate { get; set; }

    [Range(1, 100000000, ErrorMessage = "Enter the total amount."), Display(Name = "Total Amount (₹)")]
    public decimal TotalAmount { get; set; }

    [Range(0, 100000000), Display(Name = "Discount (₹)")]
    public decimal Discount { get; set; }

    /// <summary>Only used when creating a bill.</summary>
    [Range(0, 100000000), Display(Name = "Advance received now (₹)")]
    public decimal Advance { get; set; }

    [Display(Name = "Advance paid by")]
    public PaymentMode AdvanceMode { get; set; }

    [StringLength(500)]
    public string? Note { get; set; }

    public List<CustomerDto> Customers { get; set; } = [];
}

public class AdminBillsViewModel
{
    public BillingOverviewDto Overview { get; set; } = null!;
    public string? Search { get; set; }
    public BillStatus? Status { get; set; }
}
