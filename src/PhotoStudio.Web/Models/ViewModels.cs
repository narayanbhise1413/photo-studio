using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Categories;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Employees;
using PhotoStudio.Application.Features.Feedbacks;
using PhotoStudio.Application.Features.Inquiries;
using PhotoStudio.Application.Features.Payroll;
using PhotoStudio.Application.Features.Photos;
using PhotoStudio.Application.Features.Reels;
using PhotoStudio.Application.Features.Services;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Web.Models;

public record PagerModel(int Page, int TotalPages);

// ───────────── Public site ─────────────

public class HomeViewModel
{
    public List<PhotoDto> Featured { get; set; } = [];
    public List<ReelDto> Reels { get; set; } = [];
    public List<CategoryDto> Categories { get; set; } = [];
    public List<ServiceDto> Services { get; set; } = [];
    public List<FeedbackDto> Reviews { get; set; } = [];
    public RatingSummaryDto Rating { get; set; } = new(0, 0, new int[5]);
    public ContactFormViewModel Contact { get; set; } = new();
}

public class GalleryViewModel
{
    public List<CategoryDto> Categories { get; set; } = [];
    public PaginatedList<PhotoDto> Photos { get; set; } = null!;
    public CategoryDto? Active { get; set; }
}

public class ReviewsViewModel
{
    public List<FeedbackDto> Reviews { get; set; } = [];
    public RatingSummaryDto Rating { get; set; } = new(0, 0, new int[5]);
}

public class ContactFormViewModel
{
    [Required, StringLength(100), Display(Name = "Your Name")]
    public string Name { get; set; } = "";

    [Required, Phone, Display(Name = "Mobile Number"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    [EmailAddress]
    public string? Email { get; set; }

    [Required, StringLength(1500)]
    public string Message { get; set; } = "";
}

public class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ForgotPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    /// <summary>Set after submit: the request was accepted (the page shows the "check your email" message).</summary>
    public bool Submitted { get; set; }

    /// <summary>Development only: reset link shown on screen when no SMTP server is configured.</summary>
    public string? DevResetLink { get; set; }
}

public class ResetPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Token { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password), Display(Name = "New Password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = "";
}

public class RegisterViewModel
{
    [Required, StringLength(100), Display(Name = "Full Name")]
    public string FullName { get; set; } = "";

    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, Display(Name = "Mobile (WhatsApp)"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    [StringLength(80)]
    public string? City { get; set; }

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

// ───────────── Customer area ─────────────

public class CustomerDashboardViewModel
{
    public CustomerDto Profile { get; set; } = null!;
    public List<InquiryDto> Inquiries { get; set; } = [];
    public List<FeedbackDto> Feedbacks { get; set; } = [];
}

public class InquiryFormViewModel
{
    public int? Id { get; set; }

    [Display(Name = "Service")]
    public int? ServiceId { get; set; }

    [DataType(DataType.Date), Display(Name = "Event Date")]
    public DateTime? EventDate { get; set; }

    [StringLength(200), Display(Name = "Event Location")]
    public string? EventLocation { get; set; }

    [Range(0, 100000000), Display(Name = "Budget (₹)")]
    public decimal? Budget { get; set; }

    [Required(ErrorMessage = "Please tell us about your event."), StringLength(2000), Display(Name = "Tell us about your event")]
    public string Message { get; set; } = "";

    [Required, Display(Name = "WhatsApp Mobile Number"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    public List<SelectListItem> Services { get; set; } = [];
}

public class FeedbackFormViewModel
{
    public int? Id { get; set; }

    [Range(1, 5, ErrorMessage = "Please select a rating from 1 to 5 stars.")]
    public int Rating { get; set; } = 5;

    [Required, StringLength(1000, MinimumLength = 10), Display(Name = "Your Review")]
    public string Comment { get; set; } = "";
}

public class ProfileViewModel
{
    [Required, StringLength(100), Display(Name = "Full Name")]
    public string FullName { get; set; } = "";

    public string Email { get; set; } = "";

    [Required, Display(Name = "Mobile (WhatsApp)"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    [StringLength(80)]
    public string? City { get; set; }
}

public class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current Password")]
    public string CurrentPassword { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 6), DataType(DataType.Password), Display(Name = "New Password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = "";
}

// ───────────── Admin area ─────────────

public class CategoryFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    [StringLength(500)]
    public string? Description { get; set; }

    [Display(Name = "Display Order")]
    public int DisplayOrder { get; set; }

    [Display(Name = "Active (visible on website)")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Cover Image")]
    public IFormFile? CoverImage { get; set; }

    public string? ExistingImageUrl { get; set; }
}

public class AdminPhotosViewModel
{
    public PaginatedList<PhotoDto> Photos { get; set; } = null!;
    public List<SelectListItem> Categories { get; set; } = [];
    public int? CategoryId { get; set; }
    public string? Search { get; set; }
    public bool FeaturedOnly { get; set; }
}

public class PhotoUploadViewModel
{
    [Required(ErrorMessage = "Please select a category."), Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [StringLength(120), Display(Name = "Title (optional)")]
    public string? Title { get; set; }

    [StringLength(1000)]
    public string? Description { get; set; }

    [Display(Name = "Show on home page (featured)")]
    public bool IsFeatured { get; set; }

    [Display(Name = "Images")]
    public List<IFormFile> Files { get; set; } = [];

    public List<SelectListItem> Categories { get; set; } = [];
}

public class PhotoEditViewModel
{
    public int Id { get; set; }

    [Required, Display(Name = "Category")]
    public int CategoryId { get; set; }

    [Required, StringLength(120)]
    public string Title { get; set; } = "";

    [StringLength(1000)]
    public string? Description { get; set; }

    [Display(Name = "Featured on home page")]
    public bool IsFeatured { get; set; }

    [Display(Name = "Display Order")]
    public int DisplayOrder { get; set; }

    [Display(Name = "Replace Image")]
    public IFormFile? NewImage { get; set; }

    public string ImageUrl { get; set; } = "";
    public List<SelectListItem> Categories { get; set; } = [];
}

public class ReelFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(120)]
    public string Title { get; set; } = "";

    [StringLength(1000), Display(Name = "Caption / Description")]
    public string? Description { get; set; }

    [Display(Name = "Show on home page (featured)")]
    public bool IsFeatured { get; set; } = true;

    [Display(Name = "Visible on website")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Display Order")]
    public int DisplayOrder { get; set; }

    [Display(Name = "Reel Video (MP4 / MOV / WEBM, max 150 MB)")]
    public IFormFile? Video { get; set; }

    [Display(Name = "Cover Image (optional)")]
    public IFormFile? Thumbnail { get; set; }

    [Display(Name = "Remove cover image")]
    public bool RemoveThumbnail { get; set; }

    public string? ExistingVideoUrl { get; set; }
    public string? ExistingThumbnailUrl { get; set; }
}

public class ServiceFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    [StringLength(400), Display(Name = "Short Description")]
    public string? ShortDescription { get; set; }

    [StringLength(60), Display(Name = "Bootstrap Icon (e.g. bi-heart-fill)")]
    public string? Icon { get; set; } = "bi-camera";

    [Range(0, 100000000), Display(Name = "Starting Price (₹)")]
    public decimal StartingPrice { get; set; }

    [Display(Name = "Display Order")]
    public int DisplayOrder { get; set; }

    [Display(Name = "Active (visible on website)")]
    public bool IsActive { get; set; } = true;

    public IFormFile? Image { get; set; }
    public string? ExistingImageUrl { get; set; }
}

public class AdminInquiriesViewModel
{
    public PaginatedList<InquiryDto> Inquiries { get; set; } = null!;
    public InquiryStatus? Status { get; set; }
    public string? Search { get; set; }
}

public class InquiryStatusViewModel
{
    public int Id { get; set; }
    public InquiryStatus Status { get; set; }

    [StringLength(1000), Display(Name = "Note for customer")]
    public string? AdminNote { get; set; }

    [Display(Name = "Send automatic WhatsApp update (Cloud API)")]
    public bool NotifyCustomer { get; set; }
}

public class AdminInquiryDetailsViewModel
{
    public InquiryDto Inquiry { get; set; } = null!;
    public InquiryStatusViewModel Form { get; set; } = new();
    public string ReplyLink { get; set; } = "";
}

// ───────────── Admin: team ─────────────

public class EmployeeFormViewModel
{
    public int? Id { get; set; }
    public string? EmployeeCode { get; set; }

    [Required, StringLength(100), Display(Name = "Full Name")]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(256), Display(Name = "Email (login ID)")]
    public string Email { get; set; } = "";

    [Required, Display(Name = "Mobile Number"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    /// <summary>Required when creating; on edit the password is changed with the separate reset form.</summary>
    [StringLength(100, MinimumLength = 6), DataType(DataType.Password)]
    public string? Password { get; set; }

    [Display(Name = "Department")]
    public int? DepartmentId { get; set; }

    [StringLength(80), Display(Name = "Designation / Role")]
    public string? Designation { get; set; }

    [Display(Name = "Joining Date")]
    public DateOnly JoiningDate { get; set; } = StudioClock.Today;

    [Display(Name = "Shift Start")]
    public TimeOnly ShiftStart { get; set; } = new(10, 0);

    [Display(Name = "Shift End")]
    public TimeOnly ShiftEnd { get; set; } = new(19, 0);

    [Display(Name = "Active (can login)")]
    public bool IsActive { get; set; } = true;

    [Range(0, 10000000), Display(Name = "Monthly Salary (₹)")]
    public decimal MonthlySalary { get; set; }

    public List<SelectListItem> Departments { get; set; } = [];
}

public class AdminEmployeesViewModel
{
    public List<EmployeeDto> Employees { get; set; } = [];
    public List<SelectListItem> Departments { get; set; } = [];
    public string? Search { get; set; }
    public int? DepartmentId { get; set; }
}

public class DepartmentFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    [StringLength(300)]
    public string? Description { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

public class AdminAttendanceViewModel
{
    public PaginatedList<AttendanceDto> Items { get; set; } = null!;
    public List<SelectListItem> Employees { get; set; } = [];
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int? EmployeeId { get; set; }
    public AttendanceStatus? Status { get; set; }
}

// ───────────── Employee area ─────────────

public class LeaveFormViewModel
{
    [Display(Name = "Leave Type")]
    public LeaveType Type { get; set; } = LeaveType.Casual;

    [Display(Name = "From")]
    public DateOnly FromDate { get; set; } = StudioClock.Today;

    [Display(Name = "To")]
    public DateOnly ToDate { get; set; } = StudioClock.Today;

    [Required, StringLength(500)]
    public string Reason { get; set; } = "";
}

public class EmployeeProfileViewModel
{
    [Required, StringLength(100), Display(Name = "Full Name")]
    public string FullName { get; set; } = "";

    [Required, Display(Name = "Mobile Number"), RegularExpression(@"^(\+?91|0)?[6-9]\d{9}$", ErrorMessage = "Enter a valid 10 digit mobile number.")]
    public string MobileNumber { get; set; } = "";

    public EmployeeDto? Employee { get; set; }
}
// ───────────── Admin: payroll ─────────────

public class TransactionFormViewModel
{
    public int EmployeeId { get; set; }
    public TransactionType Type { get; set; } = TransactionType.Payment;
    public DateOnly Date { get; set; } = StudioClock.Today;

    [Range(0.01, 10000000, ErrorMessage = "Enter an amount more than 0.")]
    public decimal Amount { get; set; }

    public PaymentMode? Mode { get; set; } = PaymentMode.Cash;

    /// <summary>yyyy-MM from an &lt;input type="month"&gt; (salary entries only).</summary>
    public string? SalaryMonth { get; set; }

    [StringLength(300)]
    public string? Note { get; set; }
}

public class PayrollAccountViewModel
{
    public EmployeeAccountDto Account { get; set; } = null!;
    public SalarySuggestionDto Suggestion { get; set; } = null!;
}