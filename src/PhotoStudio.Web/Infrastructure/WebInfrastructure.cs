using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using PhotoStudio.Application.Common.Exceptions;
using PhotoStudio.Application.Common.Interfaces;
using PhotoStudio.Application.Common.Models;
using PhotoStudio.Application.Features.Attendances;
using PhotoStudio.Application.Features.Billing;
using PhotoStudio.Domain.Enums;

namespace PhotoStudio.Web.Infrastructure;

/// <summary>Base MVC controller: MediatR access + toast notifications + validation helpers.</summary>
public abstract class AppController : Controller
{
    private ISender? _mediator;
    protected ISender Mediator => _mediator ??= HttpContext.RequestServices.GetRequiredService<ISender>();

    protected void Toast(string message, string type = "success")
    {
        TempData["Toast"] = message;
        TempData["ToastType"] = type;
    }

    protected void AddErrors(Result result)
    {
        foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error);
    }
}

public static class RateLimitPolicies
{
    /// <summary>Forgot-password form: 5 requests per minute per IP, so it cannot be used to spam emails.</summary>
    public const string PasswordReset = "password-reset";

    /// <summary>Gallery PIN: 10 tries per minute per IP, so it cannot be guessed.</summary>
    public const string GalleryPin = "gallery-pin";
}

public static class ModelStateExtensions
{
    public static void AddErrors(this ModelStateDictionary modelState, ValidationException ex)
    {
        foreach (var (key, errors) in ex.Errors)
            foreach (var error in errors)
                modelState.AddModelError(key, error);
    }
}

public static class FormFileExtensions
{
    public static FileUpload? ToFileUpload(this IFormFile? file) =>
        file is null || file.Length == 0 ? null : new FileUpload(file.OpenReadStream(), file.FileName, file.ContentType, file.Length);
}

/// <summary>
/// Turns application exceptions that a controller did not handle into friendly results:
/// validation / bad image → error toast + back to the previous page, not found → 404 page, forbidden → 403.
/// </summary>
public class ApplicationExceptionFilter(ITempDataDictionaryFactory tempDataFactory) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        switch (context.Exception)
        {
            case ValidationException ex:
                ToastAndGoBack(context, string.Join(" ", ex.Errors.SelectMany(e => e.Value)));
                break;

            case InvalidOperationException ex when ex.Message.Contains("image", StringComparison.OrdinalIgnoreCase):
                ToastAndGoBack(context, ex.Message);
                break;

            case NotFoundException:
                context.Result = new ViewResult { ViewName = "~/Views/Shared/NotFound.cshtml", StatusCode = 404 };
                context.ExceptionHandled = true;
                break;

            case ForbiddenAccessException:
                context.Result = new ForbidResult();
                context.ExceptionHandled = true;
                break;
        }
    }

    private void ToastAndGoBack(ExceptionContext context, string message)
    {
        var tempData = tempDataFactory.GetTempData(context.HttpContext);
        tempData["Toast"] = message;
        tempData["ToastType"] = "danger";

        var referer = context.HttpContext.Request.Headers.Referer.ToString();
        context.Result = new RedirectResult(string.IsNullOrEmpty(referer) ? "/" : referer);
        context.ExceptionHandled = true;
    }
}

public static class Ui
{
    public static string StatusClass(InquiryStatus status) => status switch
    {
        InquiryStatus.New => "bg-info text-dark",
        InquiryStatus.Contacted => "bg-primary",
        InquiryStatus.Confirmed => "bg-success",
        InquiryStatus.Completed => "bg-secondary",
        InquiryStatus.Cancelled => "bg-danger",
        _ => "bg-light text-dark"
    };

    /// <summary>Renders 5 Bootstrap-icon stars (full / half / empty) for a rating.</summary>
    public static Microsoft.AspNetCore.Html.IHtmlContent Stars(double rating)
    {
        var sb = new System.Text.StringBuilder("<span class=\"stars\" title=\"" + rating.ToString("0.#") + " / 5\">");
        for (var i = 1; i <= 5; i++)
            sb.Append(rating >= i ? "<i class=\"bi bi-star-fill\"></i>"
                : rating >= i - 0.5 ? "<i class=\"bi bi-star-half\"></i>"
                : "<i class=\"bi bi-star\"></i>");
        return new Microsoft.AspNetCore.Html.HtmlString(sb.Append("</span>").ToString());
    }

    public static string StatusClass(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Approved => "bg-success",
        AttendanceStatus.Rejected => "bg-danger",
        _ => "bg-warning text-dark"
    };

    public static string StatusClass(BillStatus status) => status switch
    {
        BillStatus.Paid => "bg-success",
        BillStatus.Partial => "bg-warning text-dark",
        _ => "bg-danger"
    };

    public static string Label(BillStatus status) => status switch
    {
        BillStatus.Paid => "Full Paid",
        BillStatus.Partial => "Part Paid",
        _ => "Not Paid"
    };

    public static string StatusClass(LeaveStatus status) => status switch
    {
        LeaveStatus.Approved => "bg-success",
        LeaveStatus.Rejected => "bg-danger",
        LeaveStatus.Cancelled => "bg-secondary",
        _ => "bg-warning text-dark"
    };

    /// <summary>CSS modifier (day-*) and label for a calendar / report day.</summary>
    public static (string Css, string Label) Day(DayKind kind) => kind switch
    {
        DayKind.Present => ("present", "Present"),
        DayKind.Late => ("late", "Late"),
        DayKind.Pending => ("pending", "Pending"),
        DayKind.Rejected => ("rejected", "Rejected"),
        DayKind.Leave => ("leave", "On Leave"),
        DayKind.Absent => ("absent", "Absent"),
        DayKind.NotMarked => ("notmarked", "Not checked in"),
        DayKind.WeeklyOff => ("off", "Weekly Off"),
        DayKind.NotJoined => ("off", "Not joined"),
        _ => ("upcoming", "")
    };

    /// <summary>UTC timestamp shown in studio time (IST), e.g. "09:58 AM".</summary>
    public static string Time(DateTime? utc) => utc is null ? "—" : StudioClock.ToLocal(utc.Value).ToString("hh:mm tt");

    public static string Duration(TimeSpan? span) => span is null ? "—" : $"{(int)span.Value.TotalHours}h {span.Value.Minutes:D2}m";

    private static readonly System.Globalization.CultureInfo India = new("en-IN");

    /// <summary>Indian rupee format with lakh grouping, e.g. "₹1,25,000" (paise shown only when present).</summary>
    public static string Money(decimal amount) =>
        (amount < 0 ? "-₹" : "₹") + Math.Abs(amount).ToString(amount % 1 == 0 ? "N0" : "N2", India);

    /// <summary>Enum name as words: ShootFee → "Shoot Fee", BankTransfer → "Bank Transfer".</summary>
    public static string Words(Enum value) =>
        System.Text.RegularExpressions.Regex.Replace(value.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    /// <summary>Ways to pay that are chosen by hand (online payments are recorded by the gateway).</summary>
    public static IEnumerable<PaymentMode> PaymentModes => Enum.GetValues<PaymentMode>().Where(m => m != PaymentMode.Online);

    public static string ImageType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };

    public static string StatusClass(MessageStatus status) => status switch
    {
        MessageStatus.Sent => "bg-success",
        MessageStatus.Failed => "bg-danger",
        MessageStatus.Cancelled => "bg-secondary",
        _ => "bg-warning text-dark"
    };

    public static string Initials(string name) =>
        string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    public static string Ago(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} hr ago";
        if (span.TotalDays < 30) return $"{(int)span.TotalDays} days ago";
        return utc.ToLocalTime().ToString("dd MMM yyyy");
    }
}
