using System.ComponentModel.DataAnnotations;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Customers;
using PhotoStudio.Application.Features.Galleries;
using PhotoStudio.Application.Features.Shoots;

namespace PhotoStudio.Web.Models;

public class ShootCalendarViewModel
{
    public DateOnly Month { get; set; }
    public List<ShootDto> Shoots { get; set; } = [];
}

public class ShootFormViewModel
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

    [Display(Name = "Date")]
    public DateOnly Date { get; set; } = StudioClock.Today;

    [Display(Name = "Last day (if more than one day)")]
    public DateOnly? EndDate { get; set; }

    [Display(Name = "Start time")]
    public TimeOnly? StartTime { get; set; }

    [StringLength(200)]
    public string? Location { get; set; }

    [StringLength(1000), Display(Name = "Note for the team")]
    public string? Note { get; set; }

    public bool AllowClash { get; set; }
    public List<CustomerDto> Customers { get; set; } = [];
}

public class GalleryDetailsViewModel
{
    public GalleryDto Gallery { get; set; } = null!;
    public List<GalleryPhotoDto> Photos { get; set; } = [];

    /// <summary>Public page only: guests may just search their own face.</summary>
    public bool IsGuest { get; set; }
}
